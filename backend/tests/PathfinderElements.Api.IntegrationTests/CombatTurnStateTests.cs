using PathfinderElements.Api.Combats;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class CombatTurnStateTests
{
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
}
