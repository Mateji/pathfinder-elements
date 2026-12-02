using System.Collections.Immutable;

namespace PathfinderElements.Api.Combats;

internal sealed record CombatTurnState(int Round, Guid ActiveCombatantId, ImmutableArray<Guid> Order,
    ImmutableArray<Guid> SurpriseCombatantIds)
{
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
        return Round > (SurpriseCombatantIds.IsEmpty ? 1 : 0) || EligibleOrder(Round)[0] != ActiveCombatantId;
    }

    internal CombatTurnState? Apply(CombatTurnAction action, Guid? combatantId, ImmutableArray<Guid> order)
    {
        return action switch
        {
            CombatTurnAction.Next => Next(),
            CombatTurnAction.Previous => Previous(),
            CombatTurnAction.Jump => Jump(combatantId),
            CombatTurnAction.Reorder => Reorder(order),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }

    private CombatTurnState? Next()
    {
        var eligible = EligibleOrder(Round);
        var index = eligible.IndexOf(ActiveCombatantId);
        if (index < eligible.Length - 1)
        {
            return this with { ActiveCombatantId = eligible[index + 1] };
        }
        return Round == int.MaxValue ? null : this with { Round = Round + 1, ActiveCombatantId = Order[0] };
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
            ? this with { ActiveCombatantId = target }
            : null;
    }

    private CombatTurnState? Reorder(ImmutableArray<Guid> order)
    {
        return order.Length == Order.Length && !Order.SequenceEqual(order) && Order.ToHashSet().SetEquals(order)
            ? this with { Order = order }
            : null;
    }
}

internal enum CombatTurnAction
{
    Next,
    Previous,
    Jump,
    Reorder
}
