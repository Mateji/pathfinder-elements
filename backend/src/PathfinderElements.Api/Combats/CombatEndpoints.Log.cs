using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static partial class CombatEndpoints
{
    private const int LogPageSize = 30;

    private static async Task<IResult> ListActiveAsync(HttpContext context, PathfinderDbContext database)
    {
        var ownerId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var active = await database.Combats.AsNoTracking()
            .Where(combat => combat.OwnerUserId == ownerId && combat.ClosedAt == null)
            .OrderByDescending(combat => combat.StartedAt).ThenBy(combat => combat.Id)
            .Select(combat => new { combat.Id, combat.Name, combat.Status, combat.StartedAt, combat.ClosedAt })
            .ToListAsync(context.RequestAborted);
        return Results.Ok(active);
    }

    private static async Task<IResult> ReadLogAsync(Guid id, long? before, HttpContext context, PathfinderDbContext database)
    {
        if (before is <= 0)
        {
            return Results.BadRequest();
        }

        var cancellationToken = context.RequestAborted;
        var combat = await OwnedCombat(id, context, database).Select(entry => new { entry.Status })
            .SingleOrDefaultAsync(cancellationToken);
        if (combat is null)
        {
            return Results.NotFound();
        }

        var commands = database.CombatTurnCommands.AsNoTracking().Where(command => command.CombatId == id);
        if (before is long sequence)
        {
            commands = commands.Where(command => command.Sequence < sequence);
        }

        var page = await commands.OrderByDescending(command => command.Sequence)
            .Take(LogPageSize + 1).ToListAsync(cancellationToken);
        long? undoableSequence = null;
        if (combat.Status == CombatStatus.Active && await LatestGameplayCommand(database, id).FirstOrDefaultAsync(cancellationToken)
            is { CanUndo: true } latest)
        {
            undoableSequence = latest.Sequence;
        }
        return Results.Ok(new
        {
            entries = page.Take(LogPageSize).Select(command =>
            {
                var attackTargets = command.Change.AttackTargets;
                var singleTarget = attackTargets is { Length: 1 } targets ? targets[0] : null;
                return new
                {
                    sequence = command.Sequence.ToString(CultureInfo.InvariantCulture),
                    action = LogAction(command.Action),
                    command.ExecutedAt,
                    command.Change.BeforeRound,
                    command.Change.BeforeCombatantId,
                    command.Change.AfterRound,
                    command.Change.AfterCombatantId,
                    command.Change.ActionDescription,
                    command.Change.Trigger,
                    command.Change.AfterOrder,
                    Target = singleTarget?.TargetId ?? command.Change.Target,
                    HitPoints = singleTarget?.HitPoints ?? command.Change.HitPoints,
                    AttackTargets = attackTargets,
                    condition = command.Change.Condition is { } condition
                        ? new { condition.Kind, condition.IsApplied, condition.After?.FirstOrDefault(entry => entry.Kind == condition.Kind)?.Expiry }
                        : null,
                    expiredConditions = command.Change.ExpiredConditions?.Select(change => new
                    {
                        change.TargetId,
                        Conditions = change.Before.Where(condition => !change.After.Contains(condition))
                    }),
                    command.Change.Injury,
                    command.Change.AttackSequenceName,
                    undoneSequence = command.Change.UndoneSequence?.ToString(CultureInfo.InvariantCulture),
                    canUndo = command.Sequence == undoableSequence,
                    initiative = command.Change.Target is Guid target &&
                        command.Change.ChangedInitiative is { } counts && counts.TryGetValue(target, out var value)
                            ? (long?)value : null
                };
            }),
            nextBefore = page.Count > LogPageSize ? page[LogPageSize - 1].Sequence.ToString(CultureInfo.InvariantCulture) : null
        });
    }

    private static IQueryable<CombatTurnCommand> LatestGameplayCommand(PathfinderDbContext database, Guid id)
    {
        return database.CombatTurnCommands.AsNoTracking()
            .Where(command => command.CombatId == id && command.Action != CombatTurnAction.Pause && command.Action != CombatTurnAction.Resume)
            .OrderByDescending(command => command.Sequence);
    }

    private static string LogAction(CombatTurnAction action)
    {
        return action switch
        {
            CombatTurnAction.ApplyCondition => "applyCondition",
            CombatTurnAction.Injury => "injury",
            CombatTurnAction.HitPoints => "hitPoints",
            CombatTurnAction.PlayerDamage => "playerDamage",
            CombatTurnAction.PlayerAction => "playerAction",
            CombatTurnAction.RemoveCondition => "removeCondition",
            CombatTurnAction.NpcAttack => "npcAttack",
            CombatTurnAction.Undo => "undo",
            CombatTurnAction.Next => "next",
            CombatTurnAction.Previous => "previous",
            CombatTurnAction.Jump => "jump",
            CombatTurnAction.Reorder => "reorder",
            CombatTurnAction.Delay => "delay",
            CombatTurnAction.Ready => "ready",
            CombatTurnAction.ResumeDelay => "resumeDelay",
            CombatTurnAction.TriggerReady => "triggerReady",
            CombatTurnAction.Pause => "pause",
            CombatTurnAction.Resume => "resume",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
