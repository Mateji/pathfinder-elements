using System.Collections.Immutable;

namespace PathfinderElements.Api.Combats;

internal sealed class CombatTurnCommand
{
    private CombatTurnCommand()
    {
    }

    internal CombatTurnCommand(Guid combatId, Guid requestId, CombatTurnAction action, DateTimeOffset executedAt,
        CombatTurnState before, CombatTurnState after)
    {
        CombatId = combatId;
        RequestId = requestId;
        Action = action;
        ExecutedAt = executedAt;
        Change = new CombatTurnChange(before.Round, before.ActiveCombatantId, after.Round, after.ActiveCombatantId,
            action == CombatTurnAction.Reorder ? before.Order : null, action == CombatTurnAction.Reorder ? after.Order : null);
    }

    public Guid CombatId { get; private set; }
    public Guid RequestId { get; private set; }
    public long Sequence { get; private set; }
    public CombatTurnAction Action { get; private set; }
    public DateTimeOffset ExecutedAt { get; private set; }
    public CombatTurnChange Change { get; private set; } = null!;
}

internal sealed record CombatTurnChange(int BeforeRound, Guid BeforeCombatantId, int AfterRound, Guid AfterCombatantId,
    ImmutableArray<Guid>? BeforeOrder, ImmutableArray<Guid>? AfterOrder);
