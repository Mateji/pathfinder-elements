using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using PathfinderElements.Api.Access;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static class CombatEndpoints
{
    private const string DetailRoute = "GetCombat";

    internal static void MapCombatEndpoints(this WebApplication application)
    {
        var combats = application.MapGroup("/api/combats")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireClaim(ClaimTypes.NameIdentifier))
            .ProtectCookieRequests();
        combats.MapGet("/{id:guid}", GetAsync).WithName(DetailRoute);
        combats.MapPut("/{id:guid}/status", CloseAsync);
    }

    internal static IResult ToResult(HttpContext context, Combat combat, bool created = false)
    {
        context.Response.Headers.ETag = EntityTag(combat);
        var detail = new CombatResponse(combat.Id, combat.SourceEncounterId, combat.Name, combat.Status,
            combat.StartedAt, combat.ClosedAt, combat.Participants);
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
        if (!context.Request.Headers.TryGetValue(HeaderNames.IfMatch, out var ifMatch))
        {
            return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
        }
        if (ifMatch.Count != 1 || !string.Equals(ifMatch[0]?.Trim(), EntityTag(combat), StringComparison.Ordinal))
        {
            return Results.StatusCode(StatusCodes.Status412PreconditionFailed);
        }
        if (combat.Status == status.Value)
        {
            return ToResult(context, combat);
        }
        if (combat.Status != CombatStatus.Active)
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

    private static IQueryable<Combat> OwnedCombat(Guid id, HttpContext context, PathfinderDbContext database)
    {
        var ownerId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return database.Combats.Where(combat => combat.Id == id && combat.OwnerUserId == ownerId);
    }

    private static string EntityTag(Combat combat)
    {
        return $"\"{combat.Version:N}\"";
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record CloseRequest(string? Status);

    private sealed record CombatResponse(Guid Id, Guid SourceEncounterId, string Name, CombatStatus Status,
        DateTimeOffset StartedAt, DateTimeOffset? ClosedAt, IReadOnlyList<CombatantSnapshot> Participants);
}
