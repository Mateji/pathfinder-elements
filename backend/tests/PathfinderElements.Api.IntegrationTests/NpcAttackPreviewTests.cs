using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class NpcAttackPreviewTests
{
    private static readonly CombatStatistics TargetStatistics = new(12, 0, 20, 12, 15, 0, 0, 0);
    private static readonly AttackDefinition Bite = new("Bite", AttackMode.Melee, true, 1, false, 19, 2,
        [new AttackDamage(1, 6, 2, "piercing", true), new AttackDamage(1, 4, 0, "fire", false)], null);

    [Theory]
    [InlineData(1, 100, 20, "miss")]
    [InlineData(19, -10, 20, "miss")]
    [InlineData(12, 0, 12, "hit")]
    public void NaturalOneAlwaysMissesAndAnExpandedThreatOnlyCountsIfTheRollHits(int die, int bonus, int armorClass, string outcome)
    {
        var attack = Bite with { AttackBonus = bonus, Damage = [] };
        var roll = Assert.Single(Preview([attack], [die], TargetStatistics with { ArmorClass = armorClass }).Attacks);
        Assert.Equal(outcome, roll.Outcome);
        Assert.Null(roll.Confirmation);
        Assert.Empty(roll.Damage);
    }

    [Fact]
    public void NaturalTwentyHitsAndConfirmsEvenIfTheTotalsAreBelowArmorClass()
    {
        var attack = Bite with { AttackBonus = -50 };
        var roll = Assert.Single(Preview([attack], [20, 20, 2, 5, 3], TargetStatistics).Attacks);

        Assert.Equal("critical", roll.Outcome);
        Assert.Equal(new long[] { 4, 7 }, roll.Damage[0].RollTotals.ToArray());
        Assert.Equal(3L, Assert.Single(roll.Damage[1].RollTotals));
        Assert.Equal(14L, roll.DamageTotal);
    }

    [Fact]
    public void ResolvesAnOrderedSequenceAndUsesTouchArmorClassWhenTheAttackSpecifiesIt()
    {
        var touch = Bite with { Name = "Touch", TargetsTouchArmorClass = true, Damage = [] };
        var roll = Preview([Bite, touch], [19, 1, 3, 2, 12], TargetStatistics);

        Assert.Equal(new[] { "Bite", "Touch" }, roll.Attacks.Select(attack => attack.Name).ToArray());
        Assert.Equal("hit", roll.Attacks[0].Outcome);
        Assert.False(roll.Attacks[0].Confirmation!.Hits);
        Assert.Equal(7L, roll.Attacks[0].DamageTotal);
        Assert.Equal("hit", roll.Attacks[1].Outcome);
        Assert.Equal(12, roll.Attacks[1].ArmorClass);
    }

    [Fact]
    public void ReportsNonlethalMinimumWhenPenaltiesReduceTheDamageBelowOne()
    {
        var attack = Bite with { Damage = [new AttackDamage(1, 6, -4, "piercing", true)] };
        var roll = Assert.Single(Preview([attack], [18, 2], TargetStatistics with { ArmorClass = 15 }).Attacks);

        Assert.Equal(0L, roll.DamageTotal);
        Assert.True(roll.NonlethalMinimum);
    }

    private static NpcAttackPreview Preview(AttackDefinition[] attacks, int[] dice, CombatStatistics defense)
    {
        var target = new CombatantSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "characters", 2, "#000000",
            "Scout", defense, 12, 0, []);
        var sequence = new AttackSequence("Sequence", [.. attacks]);
        var attacker = target with { Id = Guid.NewGuid(), Kind = "monsters", Name = "Goblin", Number = 1, AttackSequences = [sequence] };
        var remaining = new Queue<int>(dice);
        var preview = NpcAttackPreview.Roll(attacker, target, sequence, sides =>
        {
            var value = remaining.Dequeue();
            Assert.InRange(value, 1, sides);
            return value;
        });
        Assert.Empty(remaining);
        return preview;
    }
}
