using System.Collections.Immutable;
using System.Globalization;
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
        var undoSequence = ParseUndoSequence(request.UndoSequence);
        var action = ParseTurnAction(request, undoSequence);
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
        CombatTurnCommand? command;
        if (action is CombatTurnAction.Pause or CombatTurnAction.Resume)
        {
            command = combat.ChangePause(request.RequestId, UtcNow(), action.Value);
            if (command is null)
            {
                return Results.Conflict(new { code = "invalidPauseChange" });
            }
        }
        else if (combat.Status != CombatStatus.Active || combat.TurnState is null)
        {
            return Results.Conflict(new { code = "turnNotAvailable" });
        }
        else if (action == CombatTurnAction.Undo)
        {
            var latest = await LatestGameplayCommand(database, id).FirstOrDefaultAsync(cancellationToken);
            if (latest is null || latest.Sequence != undoSequence ||
                combat.UndoTurnCommand(request.RequestId, UtcNow(), latest) is not { } undo)
            {
                return Results.Conflict(new { code = "undoNotAvailable" });
            }
            command = undo;
        }
        else if (action == CombatTurnAction.NpcAttack)
        {
            var proof = ReadNpcAttackProof(protection, request.ConfirmationToken, combat);
            if (proof is null || proof.IsPreview)
            {
                return InvalidNpcAttackReview();
            }
            command = combat.ConfirmNpcAttack(request.RequestId, UtcNow(), proof.SequenceIndex, proof.Targeting, proof.Amount, proof.DamageByTarget);
        }
        else if (action is CombatTurnAction.HitPoints or CombatTurnAction.PlayerDamage or CombatTurnAction.PlayerAction)
        {
            var target = request.CombatantId!.Value;
            var executedAt = UtcNow();
            command = action == CombatTurnAction.HitPoints
                ? combat.ChangeHitPoints(request.RequestId, executedAt, target, request.Operation!, request.Amount!.Value)
                : combat.ApplyPlayerAction(request.RequestId, executedAt, target, request.Amount, request.Condition, request.ConditionDuration);
            if (command is null)
            {
                var code = action == CombatTurnAction.PlayerAction ? "invalidPlayerAction" : "invalidHitPointChange";
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["command"] = [code] });
            }
        }
        else if (action == CombatTurnAction.ApplyCondition)
        {
            command = combat.ApplyCondition(request.RequestId, UtcNow(), request.CombatantId!.Value, request.Condition!, request.ConditionDuration);
        }
        else if (action == CombatTurnAction.Injury)
        {
            command = combat.ConfirmInjury(request.RequestId, UtcNow(), request.CombatantId!.Value, request.Injury!);
        }
        else if (action == CombatTurnAction.RemoveCondition)
        {
            command = combat.RemoveCondition(request.RequestId, UtcNow(), request.CombatantId!.Value, request.Condition!);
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

    private static CombatTurnAction? ParseTurnAction(TurnRequest request, long? undoSequence)
    {
        if (request.Action != "injury" && request.Injury is not null)
        {
            return null;
        }
        if (request.Action is not ("removeCondition" or "playerAction" or "applyCondition") && request.Condition is not null)
        {
            return null;
        }
        if (request.Action is not ("playerAction" or "applyCondition") && request.ConditionDuration is not null)
        {
            return null;
        }
        if (request.Action != "undo" && request.UndoSequence is not null)
        {
            return null;
        }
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
        if (request.Action == "playerAction")
        {
            return request.CombatantId is Guid targetId && targetId != Guid.Empty && request.Order is null &&
                request.Operation is null && (request.Amount is null or > 0) &&
                request.Condition is { Length: > 0 and <= 64 } ? CombatTurnAction.PlayerAction : null;
        }
        if (request.Operation is not null || request.Amount.HasValue)
        {
            return null;
        }

        return request.Action switch
        {
            "injury" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null
                && request.Injury is not null => CombatTurnAction.Injury,
            "applyCondition" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null
                && request.Condition is { Length: > 0 and <= 64 } => CombatTurnAction.ApplyCondition,
            "removeCondition" when request.CombatantId is Guid target && target != Guid.Empty && request.Order is null
                && request.Condition is { Length: > 0 and <= 64 } => CombatTurnAction.RemoveCondition,
            "undo" when request.CombatantId is null && request.Order is null && undoSequence is not null =>
                CombatTurnAction.Undo,
            "npcAttack" when request.CombatantId is null && request.Order is null
                && request.ConfirmationToken is { Length: > 0 and <= MaximumNpcAttackTokenLength } => CombatTurnAction.NpcAttack,
            "next" when request.CombatantId is null && request.Order is null => CombatTurnAction.Next,
            "previous" when request.CombatantId is null && request.Order is null => CombatTurnAction.Previous,
            "pause" when request.CombatantId is null && request.Order is null => CombatTurnAction.Pause,
            "resume" when request.CombatantId is null && request.Order is null => CombatTurnAction.Resume,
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

    private static long? ParseUndoSequence(string? value)
    {
        return value is { Length: > 0 and <= 19 } &&
            long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var sequence) && sequence > 0 ? sequence : null;
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record TurnRequest(Guid RequestId, string? Action, Guid? CombatantId, Guid[]? Order,
        string? ActionDescription, string? Trigger, string? Operation, int? Amount, string? ConfirmationToken, string? UndoSequence,
        string? Condition, ConditionDuration? ConditionDuration, InjuryAssessment? Injury = null);
}
