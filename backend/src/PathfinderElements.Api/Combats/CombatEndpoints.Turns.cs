using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static partial class CombatEndpoints
{
    private static async Task<IResult> ChangeTurnAsync(Guid id, TurnRequest request, HttpContext context, PathfinderDbContext database)
    {
        var action = ParseTurnAction(request);
        if (request.RequestId == Guid.Empty || action is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["command"] = ["invalidTurnCommand"] });
        }

        var cancellationToken = context.RequestAborted;
        var ownerId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        // Check the command receipt and version under the same row lock as the update.
        var lockedIds = await database.Database.SqlQuery<Guid>($"""
            SELECT id FROM combats WHERE id = {id} AND owner_user_id = {ownerId} FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (lockedIds.Count == 0)
        {
            return Results.NotFound();
        }

        var combat = await OwnedCombat(id, context, database).SingleAsync(cancellationToken);
        if (await database.CombatTurnCommands.AnyAsync(command => command.CombatId == id && command.RequestId == request.RequestId,
            cancellationToken))
        {
            return ToResult(context, combat);
        }

        if (CheckVersion(context, combat) is { } error)
        {
            return error;
        }
        if (combat.Status != CombatStatus.Active || combat.TurnState is null)
        {
            return Results.Conflict(new { code = "turnNotAvailable" });
        }
        var command = combat.ChangeTurn(request.RequestId, UtcNow(), action.Value, request.CombatantId,
            (request.Order ?? []).ToImmutableArray());
        if (command is null)
        {
            return Results.Conflict(new { code = "invalidTurnChange" });
        }

        database.CombatTurnCommands.Add(command);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResult(context, combat);
    }

    private static CombatTurnAction? ParseTurnAction(TurnRequest request)
    {
        return request.Action switch
        {
            "next" when request.CombatantId is null && request.Order is null => CombatTurnAction.Next,
            "previous" when request.CombatantId is null && request.Order is null => CombatTurnAction.Previous,
            "jump" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null => CombatTurnAction.Jump,
            "reorder" when request.CombatantId is null && request.Order is not null => CombatTurnAction.Reorder,
            _ => null
        };
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record TurnRequest(Guid RequestId, string? Action, Guid? CombatantId, Guid[]? Order);
}
