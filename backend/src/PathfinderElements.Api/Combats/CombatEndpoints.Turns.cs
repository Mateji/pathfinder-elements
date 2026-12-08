using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static partial class CombatEndpoints
{
    private static async Task<IResult> ChangeTurnAsync(Guid id, TurnRequest request, HttpContext context, PathfinderDbContext database,
        IDataProtectionProvider protection)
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
        CombatTurnCommand? command;
        if (action == CombatTurnAction.NpcAttack)
        {
            var proof = ReadNpcAttackProof(protection, request.ConfirmationToken, combat);
            if (proof is not { Amount: int amount })
            {
                return InvalidNpcAttackReview();
            }
            command = combat.ConfirmNpcAttack(request.RequestId, UtcNow(), proof.SequenceIndex, proof.TargetCombatantId, amount);
        }
        else if (action is CombatTurnAction.HitPoints or CombatTurnAction.PlayerDamage)
        {
            command = combat.ChangeHitPoints(request.RequestId, UtcNow(), request.CombatantId!.Value,
                request.Operation ?? "damage", request.Amount!.Value, action.Value);
            if (command is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["command"] = ["invalidHitPointChange"] });
            }
        }
        else
        {
            command = combat.ChangeTurn(request.RequestId, UtcNow(), action.Value, request.CombatantId,
                (request.Order ?? []).ToImmutableArray(), request.ActionDescription?.Trim(), request.Trigger?.Trim());
        }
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
        if (request.Action != "npcAttack" && request.ConfirmationToken is not null)
        {
            return null;
        }
        if (request.Action != "ready" && (request.ActionDescription is not null || request.Trigger is not null))
        {
            return null;
        }

        if (request.Action == "hitPoints")
        {
            return request.CombatantId is Guid targetId && targetId != Guid.Empty && request.Order is null
                && request.Operation is not null && request.Amount.HasValue ? CombatTurnAction.HitPoints : null;
        }
        if (request.Action == "playerDamage")
        {
            return request.CombatantId is Guid targetId && targetId != Guid.Empty && request.Order is null
                && request.Operation is null && request.Amount is > 0 ? CombatTurnAction.PlayerDamage : null;
        }
        if (request.Operation is not null || request.Amount.HasValue)
        {
            return null;
        }

        return request.Action switch
        {
            "npcAttack" when request.CombatantId is null && request.Order is null
                && request.ConfirmationToken is { Length: > 0 and <= MaximumNpcAttackTokenLength } => CombatTurnAction.NpcAttack,
            "next" when request.CombatantId is null && request.Order is null => CombatTurnAction.Next,
            "previous" when request.CombatantId is null && request.Order is null => CombatTurnAction.Previous,
            "jump" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null => CombatTurnAction.Jump,
            "reorder" when request.CombatantId is null && request.Order is not null => CombatTurnAction.Reorder,
            "delay" when request.CombatantId is null && request.Order is null => CombatTurnAction.Delay,
            "ready" when request.CombatantId is null && request.Order is null
                && request.ActionDescription?.Length <= 256 && request.Trigger?.Length <= 256
                && !string.IsNullOrWhiteSpace(request.ActionDescription) && !string.IsNullOrWhiteSpace(request.Trigger)
                && !request.ActionDescription.Contains('\0') && !request.Trigger.Contains('\0') => CombatTurnAction.Ready,
            "resumeDelay" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null => CombatTurnAction.ResumeDelay,
            "triggerReady" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null => CombatTurnAction.TriggerReady,
            _ => null
        };
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record TurnRequest(Guid RequestId, string? Action, Guid? CombatantId, Guid[]? Order,
        string? ActionDescription, string? Trigger, string? Operation, int? Amount, string? ConfirmationToken);
}
