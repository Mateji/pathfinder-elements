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
            .Where(combat => combat.OwnerUserId == ownerId && combat.Status == CombatStatus.Active)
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
        if (!await OwnedCombat(id, context, database).AnyAsync(cancellationToken))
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
        return Results.Ok(new
        {
            entries = page.Take(LogPageSize).Select(command => new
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
                command.Change.Target,
                command.Change.HitPoints,
                command.Change.AttackSequenceName,
                initiative = command.Change.Target is Guid target &&
                    command.Change.ChangedInitiative is { } counts && counts.TryGetValue(target, out var value)
                        ? (long?)value : null
            }),
            nextBefore = page.Count > LogPageSize ? page[LogPageSize - 1].Sequence.ToString(CultureInfo.InvariantCulture) : null
        });
    }

    private static string LogAction(CombatTurnAction action)
    {
        return action switch
        {
            CombatTurnAction.HitPoints => "hitPoints",
            CombatTurnAction.PlayerDamage => "playerDamage",
            CombatTurnAction.NpcAttack => "npcAttack",
            CombatTurnAction.Next => "next",
            CombatTurnAction.Previous => "previous",
            CombatTurnAction.Jump => "jump",
            CombatTurnAction.Reorder => "reorder",
            CombatTurnAction.Delay => "delay",
            CombatTurnAction.Ready => "ready",
            CombatTurnAction.ResumeDelay => "resumeDelay",
            CombatTurnAction.TriggerReady => "triggerReady",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
