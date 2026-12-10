using System.Collections.Immutable;

namespace PathfinderElements.Api.Combats;

internal sealed record CombatTurnState(int Round, Guid ActiveCombatantId, ImmutableArray<Guid> Order,
    ImmutableArray<Guid> SurpriseCombatantIds, ImmutableDictionary<Guid, WaitingTurn>? Waiting = null,
    ImmutableDictionary<Guid, long>? ChangedInitiative = null, bool? ManualOrder = null,
    ImmutableArray<Guid>? InterruptedCombatants = null)
{
    internal bool IsInterrupting => InterruptedCombatants is { IsEmpty: false };
    internal static CombatTurnState Start(ImmutableArray<Guid> order, ImmutableArray<Guid> awareCombatants)
    {
        var surprise = awareCombatants.Length == order.Length ? ImmutableArray<Guid>.Empty : awareCombatants;
        if (surprise.IsEmpty)
        {
            return new CombatTurnState(1, order[0], order, []);
        }

        return new CombatTurnState(0, order.First(surprise.Contains), order, surprise);
    }

    internal ImmutableArray<Guid> EligibleOrder(int round)
    {
        if (round != 0)
        {
            return Order;
        }
        var eligible = SurpriseCombatantIds.ToHashSet();
        return Order.Where(eligible.Contains).ToImmutableArray();
    }

    internal bool CanGoBack()
    {
        return !IsInterrupting && (Round > (SurpriseCombatantIds.IsEmpty ? 1 : 0) || EligibleOrder(Round)[0] != ActiveCombatantId);
    }

    internal CombatTurnState? Apply(CombatTurnAction action, Guid? combatantId, ImmutableArray<Guid> order,
        long activeInitiative = 0, string? actionDescription = null, string? trigger = null)
    {
        if (IsInterrupting && action is not (CombatTurnAction.Next or CombatTurnAction.TriggerReady))
        {
            return null;
        }

        return action switch
        {
            CombatTurnAction.Next => Next(),
            CombatTurnAction.Previous => Previous(),
            CombatTurnAction.Jump => Jump(combatantId),
            CombatTurnAction.Reorder => Reorder(order),
            CombatTurnAction.Delay or CombatTurnAction.Ready => Wait(action, actionDescription, trigger),
            CombatTurnAction.ResumeDelay or CombatTurnAction.TriggerReady => ActivateWaiting(action, combatantId, activeInitiative),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }

    internal IReadOnlyList<(int Round, Guid CombatantId, string Boundary)> CrossedBoundaries(CombatTurnAction action, CombatTurnState after)
    {
        var end = (Round, ActiveCombatantId, "turnEnd");
        var start = (after.Round, after.ActiveCombatantId, "turnStart");
        return action switch
        {
            CombatTurnAction.Next when IsInterrupting => [end],
            CombatTurnAction.Next or CombatTurnAction.Jump or CombatTurnAction.Ready or CombatTurnAction.ResumeDelay => [end, start],
            CombatTurnAction.Delay or CombatTurnAction.TriggerReady => [start],
            _ => []
        };
    }

    private CombatTurnState? Next()
    {
        if (InterruptedCombatants is { IsEmpty: false } interrupted)
        {
            return this with { ActiveCombatantId = interrupted[^1], InterruptedCombatants = interrupted.RemoveAt(interrupted.Length - 1) };
        }

        var eligible = EligibleOrder(Round);
        var index = eligible.IndexOf(ActiveCombatantId);
        if (index < eligible.Length - 1)
        {
            return EnterTurn(Round, eligible[index + 1]);
        }
        return Round == int.MaxValue ? null : EnterTurn(Round + 1, Order[0]);
    }

    private CombatTurnState? Previous()
    {
        var eligible = EligibleOrder(Round);
        var index = eligible.IndexOf(ActiveCombatantId);
        if (index > 0)
        {
            return this with { ActiveCombatantId = eligible[index - 1] };
        }
        if (!CanGoBack())
        {
            return null;
        }

        var previousRound = Round - 1;
        return this with { Round = previousRound, ActiveCombatantId = EligibleOrder(previousRound)[^1] };
    }

    private CombatTurnState? Jump(Guid? combatantId)
    {
        return combatantId is Guid target && target != ActiveCombatantId && EligibleOrder(Round).Contains(target)
            ? EnterTurn(Round, target)
            : null;
    }

    private CombatTurnState? Reorder(ImmutableArray<Guid> order)
    {
        return order.Length == Order.Length && !Order.SequenceEqual(order) && Order.ToHashSet().SetEquals(order)
            ? this with { Order = order }
            : null;
    }

    private CombatTurnState EnterTurn(int round, Guid combatantId)
    {
        return this with { Round = round, ActiveCombatantId = combatantId, Waiting = Waiting?.Remove(combatantId) };
    }

    private CombatTurnState? Wait(CombatTurnAction action, string? actionDescription, string? trigger)
    {
        var waiting = Waiting ?? ImmutableDictionary<Guid, WaitingTurn>.Empty;
        if (waiting.ContainsKey(ActiveCombatantId) || (Round > 0 && Order.Length == 1))
        {
            return null;
        }

        var declared = this with
        {
            Waiting = waiting.Add(ActiveCombatantId, new WaitingTurn(action == CombatTurnAction.Ready, actionDescription, trigger))
        };
        return declared.Next();
    }

    private CombatTurnState? ActivateWaiting(CombatTurnAction action, Guid? combatantId, long activeInitiative)
    {
        if (combatantId is not Guid target || target == ActiveCombatantId || !EligibleOrder(Round).Contains(target)
            || Waiting is null || !Waiting.TryGetValue(target, out var waiting) || waiting.IsReady != (action == CombatTurnAction.TriggerReady))
        {
            return null;
        }

        var order = Order.Remove(target);
        var activeIndex = order.IndexOf(ActiveCombatantId);
        return this with
        {
            Order = order.Insert(waiting.IsReady ? activeIndex : activeIndex + 1, target),
            ActiveCombatantId = target,
            Waiting = Waiting.Remove(target),
            ChangedInitiative = (ChangedInitiative ?? ImmutableDictionary<Guid, long>.Empty).SetItem(target, activeInitiative),
            InterruptedCombatants = waiting.IsReady ? (InterruptedCombatants ?? []).Add(ActiveCombatantId) : InterruptedCombatants
        };
    }
}

internal sealed record WaitingTurn(bool IsReady, string? ActionDescription, string? Trigger);

internal enum CombatTurnAction
{
    Next,
    Previous,
    Jump,
    Reorder,
    Delay,
    Ready,
    ResumeDelay,
    TriggerReady,
    HitPoints,
    PlayerDamage,
    NpcAttack,
    Undo,
    RemoveCondition,
    PlayerAction,
    Pause,
    Resume,
    Injury,
    ApplyCondition
}
