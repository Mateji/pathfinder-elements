using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using PathfinderElements.Api.Access;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static partial class CombatEndpoints
{
    private const string DetailRoute = "GetCombat";
    private const long MaximumSafeInitiativeResult = 9007199254740991;

    internal static void MapCombatEndpoints(this WebApplication application)
    {
        var combats = application.MapGroup("/api/combats")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireClaim(ClaimTypes.NameIdentifier))
            .ProtectCookieRequests();
        combats.MapGet("/{id:guid}", GetAsync).WithName(DetailRoute);
        combats.MapGet("/active", ListActiveAsync);
        combats.MapGet("/{id:guid}/log", ReadLogAsync);
        combats.MapPut("/{id:guid}/status", CloseAsync);
        combats.MapPut("/{id:guid}/initiative", ConfirmInitiativeAsync);
        combats.MapPost("/{id:guid}/attack-preview", PreviewNpcAttackAsync);
        combats.MapPost("/{id:guid}/attack-review", ReviewNpcAttackAsync);
        combats.MapPost("/{id:guid}/turn-commands", ChangeTurnAsync);
    }

    internal static IResult ToResult(HttpContext context, Combat combat, bool created = false)
    {
        context.Response.Headers.ETag = EntityTag(combat);
        var initiative = combat.Initiative is { } state
            ? new InitiativeResponse(state.NpcRolls, state.Confirmation?.ConfirmedAt,
                state.Confirmation is { } confirmation ? confirmation.Order : null)
            : null;
        var turn = combat.TurnState is { } stateOfTurns
            ? new TurnResponse(stateOfTurns.Round, stateOfTurns.ActiveCombatantId, stateOfTurns.Order,
                stateOfTurns.EligibleOrder(stateOfTurns.Round), stateOfTurns.CanGoBack(), stateOfTurns.Waiting,
                stateOfTurns.ChangedInitiative, stateOfTurns.ManualOrder, stateOfTurns.IsInterrupting)
            : null;
        var savingThrows = combat.Participants.ToDictionary(participant => participant.Id, EffectiveSavingThrows.For);
        var detail = new CombatResponse(combat.Id, combat.SourceEncounterId, combat.Name, combat.Status,
            combat.StartedAt, combat.ClosedAt, combat.Participants, initiative, turn, CombatConditionCatalog.Kinds, savingThrows,
            combat.Participants.ToDictionary(participant => participant.Id, EffectiveArmorClass.For));
        return created
            ? Results.CreatedAtRoute(DetailRoute, new { id = combat.Id }, detail)
            : Results.Ok(detail);
    }

    internal static DateTimeOffset UtcNow()
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    private static async Task<IResult> GetAsync(Guid id, HttpContext context, PathfinderDbContext database)
    {
        var combat = await OwnedCombat(id, context, database).AsNoTracking().SingleOrDefaultAsync(context.RequestAborted);
        return combat is null ? Results.NotFound() : ToResult(context, combat);
    }

    private static async Task<IResult> CloseAsync(Guid id, CloseRequest request, HttpContext context, PathfinderDbContext database)
    {
        CombatStatus? status = request.Status switch
        {
            "completed" => CombatStatus.Completed,
            "aborted" => CombatStatus.Aborted,
            _ => null
        };
        if (status is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["invalidStatus"] });
        }

        var combat = await OwnedCombat(id, context, database).SingleOrDefaultAsync(context.RequestAborted);
        if (combat is null)
        {
            return Results.NotFound();
        }
        if (CheckVersion(context, combat) is { } error)
        {
            return error;
        }
        if (combat.Status == status.Value)
        {
            return ToResult(context, combat);
        }
        if (combat.ClosedAt is not null)
        {
            return Results.Conflict(new { code = "combatAlreadyClosed" });
        }

        combat.Close(status.Value, UtcNow());
        try
        {
            await database.SaveChangesAsync(context.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.StatusCode(StatusCodes.Status412PreconditionFailed);
        }
        return ToResult(context, combat);
    }

    private static async Task<IResult> ConfirmInitiativeAsync(Guid id, ConfirmInitiativeRequest request, HttpContext context,
        PathfinderDbContext database)
    {
        if (request.RequestId == Guid.Empty)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["requestId"] = ["required"] });
        }
        if (request.Characters is null)
        {
            return InvalidCharacterResults();
        }

        var results = new Dictionary<Guid, long>();
        foreach (var character in request.Characters)
        {
            if (character is null || character.Result is < -MaximumSafeInitiativeResult or > MaximumSafeInitiativeResult
                || !results.TryAdd(character.CombatantId, character.Result))
            {
                return InvalidCharacterResults();
            }
        }

        var owned = OwnedCombat(id, context, database);
        var combat = await owned.SingleOrDefaultAsync(context.RequestAborted);
        if (combat is null)
        {
            return Results.NotFound();
        }
        if (combat.Initiative?.Confirmation?.RequestId == request.RequestId)
        {
            return ToResult(context, combat);
        }
        if (CheckVersion(context, combat) is { } error)
        {
            return error;
        }
        if (combat.Status != CombatStatus.Active)
        {
            return Results.Conflict(new { code = combat.Status == CombatStatus.Paused ? "combatPaused" : "combatAlreadyClosed" });
        }
        if (combat.Initiative?.Confirmation is not null)
        {
            return Results.Conflict(new { code = "initiativeAlreadyConfirmed" });
        }
        if (!CombatInitiative.HasAllPlayerResults(combat.Participants, results))
        {
            return InvalidCharacterResults();
        }

        var awareCombatants = (request.AwareCombatantIds ?? []).ToImmutableArray();
        if (!combat.HasValidSurpriseSelection(awareCombatants))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["awareCombatantIds"] = ["invalidSurpriseSelection"] });
        }
        combat.ConfirmInitiative(request.RequestId, UtcNow(), results, awareCombatants);
        try
        {
            await database.SaveChangesAsync(context.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            var saved = await owned.AsNoTracking().SingleOrDefaultAsync(context.RequestAborted);
            return saved?.Initiative?.Confirmation?.RequestId == request.RequestId
                ? ToResult(context, saved)
                : Results.StatusCode(StatusCodes.Status412PreconditionFailed);
        }
        return ToResult(context, combat);
    }

    private static IResult InvalidCharacterResults()
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["characters"] = ["invalidInitiativeResults"] });
    }

    private static IQueryable<Combat> OwnedCombat(Guid id, HttpContext context, PathfinderDbContext database)
    {
        var ownerId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return database.Combats.Where(combat => combat.Id == id && combat.OwnerUserId == ownerId);
    }

    private static string EntityTag(Combat combat)
    {
        return $"\"{combat.Version:N}\"";
    }

    private static IResult? CheckVersion(HttpContext context, Combat combat)
    {
        if (!context.Request.Headers.TryGetValue(HeaderNames.IfMatch, out var ifMatch))
        {
            return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
        }
        return ifMatch.Count == 1 && string.Equals(ifMatch[0]?.Trim(), EntityTag(combat), StringComparison.Ordinal)
            ? null
            : Results.StatusCode(StatusCodes.Status412PreconditionFailed);
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record CloseRequest(string? Status);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ConfirmInitiativeRequest(Guid RequestId, CharacterInitiativeRequest?[]? Characters, Guid[]? AwareCombatantIds);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    internal sealed record CharacterInitiativeRequest(Guid CombatantId, [property: JsonRequired] long Result);

    private sealed record CombatResponse(Guid Id, Guid SourceEncounterId, string Name, CombatStatus Status,
        DateTimeOffset StartedAt, DateTimeOffset? ClosedAt, IReadOnlyList<CombatantSnapshot> Participants, InitiativeResponse? Initiative,
        TurnResponse? Turn, ImmutableArray<string> ConditionKinds, IReadOnlyDictionary<Guid, EffectiveSavingThrows> EffectiveSavingThrows,
        IReadOnlyDictionary<Guid, EffectiveArmorClass> EffectiveArmorClass);

    private sealed record InitiativeResponse(IReadOnlyList<InitiativeEntry> NpcRolls, DateTimeOffset? ConfirmedAt,
        IReadOnlyList<InitiativeEntry>? Order);

    private sealed record TurnResponse(int Round, Guid ActiveCombatantId, IReadOnlyList<Guid> Order,
        IReadOnlyList<Guid> EligibleCombatantIds, bool CanGoBack, IReadOnlyDictionary<Guid, WaitingTurn>? Waiting,
        IReadOnlyDictionary<Guid, long>? ChangedInitiative, bool? ManualOrder, bool IsInterrupting);
}
