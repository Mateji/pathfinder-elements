using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class CombatInitiativeTests
{
    [Fact]
    public void SortsByTotalThenModifierAndRerollsOnlyThoseStillTied()
    {
        var firstPlayer = Participant("characters", 2);
        var secondPlayer = Participant("characters", 2);
        var thirdPlayer = Participant("characters", 2);
        var higherModifier = Participant("characters", 5);
        var negativeResult = Participant("characters", 0);
        var monster = Participant("monsters", -1);
        var largestModifier = Participant("monsters", int.MaxValue);
        CombatantSnapshot[] roster = [firstPlayer, secondPlayer, thirdPlayer, higherModifier, negativeResult, monster, largestModifier];
        var rolls = new Queue<int>([13, 20, 17, 17, 3, 1, 20]);
        var initiative = CombatInitiative.RollNpcs(roster, rolls.Dequeue);
        var players = new Dictionary<Guid, long>
        {
            [firstPlayer.Id] = 12,
            [secondPlayer.Id] = 12,
            [thirdPlayer.Id] = 12,
            [higherModifier.Id] = 12,
            [negativeResult.Id] = -2
        };

        var confirmed = initiative.Confirm(roster, players, Guid.NewGuid(), DateTimeOffset.UtcNow, rolls.Dequeue);
        var order = Assert.IsType<InitiativeConfirmation>(confirmed.Confirmation).Order;
        Assert.Equal(new[]
        {
            largestModifier.Id, higherModifier.Id, secondPlayer.Id, firstPlayer.Id, thirdPlayer.Id, monster.Id, negativeResult.Id
        }, order.Select(entry => entry.CombatantId));
        Assert.Equal((long)int.MaxValue + 20, order[0].Result);
        Assert.Empty(order[1].DecidingRolls);
        Assert.Equal(new[] { 17, 20 }, order[2].DecidingRolls);
        Assert.Equal(new[] { 17, 1 }, order[3].DecidingRolls);
        Assert.Equal(new[] { 3 }, order[4].DecidingRolls);
        Assert.All(order.Skip(1).Take(4), entry =>
        {
            Assert.Equal(12, entry.Result);
            Assert.Null(entry.DieRoll);
        });
        Assert.Equal(13, order[5].DieRoll);
        Assert.Equal(12, order[5].Result);
        Assert.Equal(-2, order[6].Result);
        Assert.Empty(rolls);
    }

    private static CombatantSnapshot Participant(string kind, int modifier)
    {
        var statistics = new CombatStatistics(6, modifier, 12, 12, 10, 0, 0, 0);
        return new CombatantSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), kind, 1, "#C8192F", kind, statistics, 6, 0, []);
    }
}
