using PathfinderElements.Api.Combats;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class CombatTurnStateTests
{
    [Fact]
    public void DelayingUntilNextRoundMovesAfterCurrentAndRemovesTheOldTurn()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var last = Guid.NewGuid();
        var state = CombatTurnState.Start([first, second, last], []).Apply(CombatTurnAction.Jump, last, [])!;
        var delayed = state.Apply(CombatTurnAction.Delay, null, [])!;
        Assert.Equal(new[] { (2, first, "turnStart") }, state.CrossedBoundaries(CombatTurnAction.Delay, delayed));
        state = delayed;
        Assert.Equal((2, first), (state.Round, state.ActiveCombatantId));
        var resumed = state.Apply(CombatTurnAction.ResumeDelay, last, [], -3)!;
        Assert.Equal(new[] { (2, first, "turnEnd"), (2, last, "turnStart") },
            state.CrossedBoundaries(CombatTurnAction.ResumeDelay, resumed));
        state = resumed;
        Assert.Equal((2, last), (state.Round, state.ActiveCombatantId));
        Assert.Equal(new[] { first, last, second }, state.Order);
        Assert.Equal(-3, state.ChangedInitiative![last]);
        Assert.Null(state.Apply(CombatTurnAction.ResumeDelay, last, []));
        var next = state.Apply(CombatTurnAction.Next, null, [])!;
        Assert.Equal(new[] { (2, last, "turnEnd"), (2, second, "turnStart") }, state.CrossedBoundaries(CombatTurnAction.Next, next));
        state = next;
        Assert.Equal(second, state.ActiveCombatantId);
        Assert.Equal(3, state.Apply(CombatTurnAction.Next, null, [])!.Round);
    }

    [Fact]
    public void NestedReadiedActionsResumeInReverseOrderAndKeepTheirNewPositions()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var last = Guid.NewGuid();
        var state = CombatTurnState.Start([first, second, last], []);
        state = state.Apply(CombatTurnAction.Ready, null, [], actionDescription: "Move", trigger: "Door opens")!;
        state = state.Apply(CombatTurnAction.Ready, null, [], actionDescription: "Speak", trigger: "Movement")!;
        Assert.Equal("Door opens", state.Waiting![first].Trigger);
        var triggered = state.Apply(CombatTurnAction.TriggerReady, first, [], 7)!;
        Assert.Equal(new[] { (1, first, "turnStart") }, state.CrossedBoundaries(CombatTurnAction.TriggerReady, triggered));
        state = triggered;
        Assert.Equal(new[] { second, first, last }, state.Order);
        Assert.False(state.CanGoBack());
        Assert.Null(state.Apply(CombatTurnAction.Delay, null, []));
        state = state.Apply(CombatTurnAction.TriggerReady, second, [], 7)!;
        Assert.Equal(second, state.ActiveCombatantId);
        var resumed = state.Apply(CombatTurnAction.Next, null, [])!;
        Assert.Equal(new[] { (1, second, "turnEnd") }, state.CrossedBoundaries(CombatTurnAction.Next, resumed));
        state = resumed;
        Assert.Equal(first, state.ActiveCombatantId);
        resumed = state.Apply(CombatTurnAction.Next, null, [])!;
        Assert.Equal(new[] { (1, first, "turnEnd") }, state.CrossedBoundaries(CombatTurnAction.Next, resumed));
        state = resumed;
        Assert.Equal((1, last, false), (state.Round, state.ActiveCombatantId, state.IsInterrupting));
        state = state.Apply(CombatTurnAction.Next, null, [])!;
        Assert.Equal((2, second), (state.Round, state.ActiveCombatantId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WaitingExpiresAtTheNextRegularTurn(bool ready)
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var state = CombatTurnState.Start([first, second], []).Apply(ready ? CombatTurnAction.Ready : CombatTurnAction.Delay, null, [])!;
        state = state.Apply(CombatTurnAction.Next, null, [])!;
        Assert.Equal((2, first), (state.Round, state.ActiveCombatantId));
        Assert.Empty(state.Waiting!);
        Assert.Equal(new[] { first, second }, state.Order);
    }
    [Fact]
    public void SurpriseUsesOnlyAwareCombatantsAndCanStepIntoAndOutOfRoundOne()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        var fourth = Guid.NewGuid();
        var turns = CombatTurnState.Start([first, second, third, fourth], [fourth, second]);
        Assert.Equal((0, second), (turns.Round, turns.ActiveCombatantId));
        Assert.Equal(new[] { second, fourth }, turns.EligibleOrder(turns.Round));
        Assert.False(turns.CanGoBack());
        Assert.Null(turns.Apply(CombatTurnAction.Jump, first, []));
        Assert.Null(turns.Apply(CombatTurnAction.Previous, null, []));

        turns = Assert.IsType<CombatTurnState>(turns.Apply(CombatTurnAction.Next, null, []));
        Assert.Equal((0, fourth), (turns.Round, turns.ActiveCombatantId));
        turns = Assert.IsType<CombatTurnState>(turns.Apply(CombatTurnAction.Next, null, []));
        Assert.Equal((1, first), (turns.Round, turns.ActiveCombatantId));
        Assert.True(turns.CanGoBack());
        turns = Assert.IsType<CombatTurnState>(turns.Apply(CombatTurnAction.Previous, null, []));
        Assert.Equal((0, fourth), (turns.Round, turns.ActiveCombatantId));
        turns = Assert.IsType<CombatTurnState>(turns.Apply(CombatTurnAction.Reorder, null, [fourth, third, second, first]));
        Assert.Equal((0, fourth), (turns.Round, turns.ActiveCombatantId));
        Assert.Equal(new[] { fourth, second }, turns.EligibleOrder(turns.Round));
        Assert.Null(turns.Apply(CombatTurnAction.Reorder, null, [first, second, third, third]));
    }

    [Fact]
    public void AllOrNoAwarenessStartsInRoundOneAndSingleParticipantAdvancesRounds()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var allAware = CombatTurnState.Start([first, second], [second, first]);
        var noneAware = CombatTurnState.Start([first, second], []);
        Assert.Equal((1, first), (allAware.Round, allAware.ActiveCombatantId));
        Assert.Equal((1, first), (noneAware.Round, noneAware.ActiveCombatantId));
        Assert.Empty(allAware.SurpriseCombatantIds);

        var solo = CombatTurnState.Start([first], []);
        var next = Assert.IsType<CombatTurnState>(solo.Apply(CombatTurnAction.Next, null, []));
        Assert.Equal((2, first), (next.Round, next.ActiveCombatantId));
        Assert.Equal(solo, next.Apply(CombatTurnAction.Previous, null, []));
        Assert.Null(solo.Apply(CombatTurnAction.Jump, first, []));
    }

    [Fact]
    public void JumpCountsOnlyTheTurnBeingLeftAndTheTurnBeingEntered()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        var turns = CombatTurnState.Start([first, second, third], []);
        var jumped = Assert.IsType<CombatTurnState>(turns.Apply(CombatTurnAction.Jump, third, []));
        Assert.Equal(new[] { (1, first, "turnEnd"), (1, third, "turnStart") },
            turns.CrossedBoundaries(CombatTurnAction.Jump, jumped));
        var backwards = Assert.IsType<CombatTurnState>(jumped.Apply(CombatTurnAction.Previous, null, []));
        Assert.Empty(jumped.CrossedBoundaries(CombatTurnAction.Previous, backwards));
        var reordered = Assert.IsType<CombatTurnState>(turns.Apply(CombatTurnAction.Reorder, null, [third, first, second]));
        Assert.Empty(turns.CrossedBoundaries(CombatTurnAction.Reorder, reordered));
    }
}
