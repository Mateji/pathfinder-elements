using System.Collections.Immutable;

namespace PathfinderElements.Api.Combats;

internal sealed class CombatTurnCommand
{
    private CombatTurnCommand()
    {
    }

    internal CombatTurnCommand(Guid combatId, Guid requestId, CombatTurnAction action, DateTimeOffset executedAt,
        CombatTurnState? before, CombatTurnState? after, Guid? target, string? actionDescription, string? trigger,
        HitPointChange? hitPoints = null, string? attackSequenceName = null, long? undoneSequence = null,
        CombatConditionChange? condition = null, ImmutableArray<NpcAttackTargetResult>? attackTargets = null,
        ImmutableArray<ExpiredConditions>? expiredConditions = null, InjuryChange? injury = null)
    {
        CombatId = combatId;
        RequestId = requestId;
        Action = action;
        ExecutedAt = executedAt;
        Change = new CombatTurnChange(before?.Round, before?.ActiveCombatantId, after?.Round, after?.ActiveCombatantId,
            before?.Order != after?.Order ? before?.Order : null, before?.Order != after?.Order ? after?.Order : null,
            target, actionDescription, trigger, before?.Waiting == after?.Waiting ? null : before?.Waiting,
            before?.Waiting == after?.Waiting ? null : after?.Waiting,
            before?.ChangedInitiative == after?.ChangedInitiative ? null : after?.ChangedInitiative, hitPoints, attackSequenceName,
            action == CombatTurnAction.Undo || before == after ? null : before, undoneSequence, condition, attackTargets, expiredConditions, injury);
    }

    public Guid CombatId { get; private set; }
    public Guid RequestId { get; private set; }
    public long Sequence { get; private set; }
    public CombatTurnAction Action { get; private set; }
    public DateTimeOffset ExecutedAt { get; private set; }
    public CombatTurnChange Change { get; private set; } = null!;

    internal bool CanUndo => Action != CombatTurnAction.Undo &&
        (Change.BeforeTurn is not null || Change.AttackTargets is { IsDefaultOrEmpty: false } ||
            (Change.Target is not null && (Change.HitPoints is not null || Change.Condition is not null || Change.Injury is not null)));
}

internal sealed record CombatTurnChange(int? BeforeRound, Guid? BeforeCombatantId, int? AfterRound, Guid? AfterCombatantId,
    ImmutableArray<Guid>? BeforeOrder, ImmutableArray<Guid>? AfterOrder, Guid? Target = null, string? ActionDescription = null,
    string? Trigger = null, ImmutableDictionary<Guid, WaitingTurn>? BeforeWaiting = null,
    ImmutableDictionary<Guid, WaitingTurn>? AfterWaiting = null, ImmutableDictionary<Guid, long>? ChangedInitiative = null,
    HitPointChange? HitPoints = null, string? AttackSequenceName = null, CombatTurnState? BeforeTurn = null, long? UndoneSequence = null,
    CombatConditionChange? Condition = null, ImmutableArray<NpcAttackTargetResult>? AttackTargets = null,
    ImmutableArray<ExpiredConditions>? ExpiredConditions = null, InjuryChange? Injury = null);
