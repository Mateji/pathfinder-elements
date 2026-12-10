using System.Collections.Immutable;
using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class NpcAttackPreviewTests
{
    private static readonly CombatStatistics TargetStatistics = new(12, 0, 20, 12, 15, 0, 0, 0);
    private static readonly AttackDefinition Bite = new("Bite", AttackMode.Melee, true, 1, false, 19, 2,
        [new AttackDamage(1, 6, 2, "piercing", true), new AttackDamage(1, 4, 0, "fire", false)], null);

    [Fact]
    public void SickenedReducesEachCriticalWeaponRollAndKeepsAdditionalDamage()
    {
        var attack = Bite with
        {
            Damage = [Bite.Damage[0] with { IsWeaponDamage = true }, Bite.Damage[1] with { IsWeaponDamage = false }]
        };
        var otherDamage = attack with { Damage = [attack.Damage[1]] };
        var attacker = new CombatantSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "monsters", 1, "#FFFFFF",
            "Goblin", TargetStatistics, 12, 0, [], [new AppliedCondition("sickened")]);
        var target = attacker with { Id = Guid.NewGuid(), Conditions = null };
        var sequence = new AttackSequence("Sequence", [attack, otherDamage, Bite]);
        var preview = NpcAttackPreview.Roll(attacker, target, sequence, (_, _, sides) => sides);

        var marked = preview.Attacks[0];
        Assert.Equal("critical", marked.Outcome);
        Assert.Equal(new long[] { 6, 6 }, marked.Damage[0].RollTotals.ToArray());
        Assert.Equal(-2, marked.Damage[0].WeaponDamagePenalty);
        Assert.Equal(0, marked.Damage[1].WeaponDamagePenalty);
        Assert.Equal(16L, marked.DamageTotal);
        Assert.Equal(0, marked.ManualWeaponDamagePenalty);
        Assert.Equal(4L, preview.Attacks[1].DamageTotal);
        Assert.Equal(0, preview.Attacks[1].ManualWeaponDamagePenalty);
        Assert.Equal(20L, preview.Attacks[2].DamageTotal);
        Assert.Equal(-2, preview.Attacks[2].ManualWeaponDamagePenalty);
    }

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

    [Fact]
    public void CorrectingOneAttackReusesItsExistingDamageDiceAndKeepsOtherRollsStable()
    {
        var (attacker, target, sequence) = CreateSequence([Bite, Bite], TargetStatistics);
        var initial = Assert.IsType<NpcAttackPreview>(NpcAttackPreview.RollFromSeed(attacker, target, sequence, 73,
            [new(0, 18, null, 3), new(1, 18, null, 3)]));
        var corrected = Assert.IsType<NpcAttackPreview>(NpcAttackPreview.RollFromSeed(attacker, target, sequence, 73,
            [new(0, 20, 20, -50), new(1, 18, null, 3)]));

        Assert.Equal("hit", initial.Attacks[0].Outcome);
        Assert.Equal("critical", corrected.Attacks[0].Outcome);
        Assert.Equal(-30L, corrected.Attacks[0].Confirmation!.Total);
        Assert.Equal(initial.Attacks[0].Damage[0].RollTotals[0], corrected.Attacks[0].Damage[0].RollTotals[0]);
        Assert.Equal(2, corrected.Attacks[0].Damage[0].RollTotals.Length);
        Assert.Equal(initial.Attacks[0].Damage[1].RollTotals.ToArray(), corrected.Attacks[0].Damage[1].RollTotals.ToArray());
        Assert.Equal(initial.Attacks[1].Roll, corrected.Attacks[1].Roll);
        Assert.Equal(initial.Attacks[1].Damage[0].RollTotals.ToArray(), corrected.Attacks[1].Damage[0].RollTotals.ToArray());
    }

    [Fact]
    public void RejectsInvalidDiceAndMultipleAdjustmentsForOneStep()
    {
        var (attacker, target, sequence) = CreateSequence([Bite, Bite], TargetStatistics);
        Assert.Null(NpcAttackPreview.RollFromSeed(attacker, target, sequence, 73, [new(0, 21, null, null)]));
        Assert.Null(NpcAttackPreview.RollFromSeed(attacker, target, sequence, 73, [new(2, null, null, null)]));
        Assert.Null(NpcAttackPreview.RollFromSeed(attacker, target, sequence, 73, [new(0, null, null, 1), new(0, 1, null, null)]));
    }

    [Fact]
    public void AppliesEachConditionOnceToAttackAndConfirmationAndLetsTheGmOverrideTheTotal()
    {
        var (attacker, target, sequence) = CreateSequence([Bite with { AttackBonus = 5 }], TargetStatistics);
        attacker = attacker with
        {
            Conditions = ImmutableArray.Create(new AppliedCondition("shaken"), new AppliedCondition("sickened"), new AppliedCondition("shaken"))
        };
        static int RollDie(int attackIndex, int rollIndex, int sides)
        {
            return rollIndex switch { 0 => 19, 1 => 18, _ => 2 };
        }

        var preview = NpcAttackPreview.Roll(attacker, target, sequence, RollDie);
        var attack = Assert.Single(preview.Attacks);
        Assert.Equal(-4, preview.ConditionAttackPenalty);
        Assert.Equal(-2, preview.ManualWeaponDamagePenalty);
        Assert.Equal(1L, attack.AttackBonus);
        Assert.Equal(20L, attack.Roll.Total);
        Assert.Equal(19L, attack.Confirmation!.Total);
        Assert.Equal("hit", attack.Outcome);
        Assert.Equal(6L, attack.DamageTotal);

        var corrected = NpcAttackPreview.Roll(attacker, target, sequence, RollDie,
            new Dictionary<int, NpcAttackAdjustment> { [0] = new(0, null, null, 5) });
        Assert.Equal("critical", Assert.Single(corrected.Attacks).Outcome);
        var saves = EffectiveSavingThrows.For(attacker with
        {
            Statistics = attacker.Statistics with { FortitudeSave = int.MinValue, ReflexSave = 4, WillSave = 0 }
        });
        Assert.Equal(((long)int.MinValue - 4, 0L, -4L, -4),
            (saves.FortitudeSave, saves.ReflexSave, saves.WillSave, saves.ConditionPenalty));
    }

    [Fact]
    public void UsesAttackModeAndCountsOverlappingConditionsOnce()
    {
        var ranged = Bite with { Mode = AttackMode.Ranged, TargetsTouchArmorClass = true };
        var (attacker, target, sequence) = CreateSequence([Bite, ranged], TargetStatistics);
        attacker = attacker with { Conditions = [new("shaken"), new("frightened"), new("dazzled"), new("prone")] };
        target = target with { Conditions = [new("prone"), new("stunned"), new("helpless")] };
        var preview = NpcAttackPreview.Roll(attacker, target, sequence, (_, _, _) => 10);
        Assert.Equal(-3, preview.ConditionAttackPenalty);
        Assert.Equal(Bite.AttackBonus - 7, preview.Attacks[0].AttackBonus);
        Assert.Equal(Bite.AttackBonus - 3, preview.Attacks[1].AttackBonus);
        Assert.Equal(TargetStatistics.FlatFootedArmorClass - 2 - 4, preview.Attacks[0].ArmorClass);
        Assert.Equal(TargetStatistics.TouchArmorClass - 2 + 4, preview.Attacks[1].ArmorClass);
        Assert.Equal(-2, EffectiveSavingThrows.For(attacker).ConditionPenalty);
    }

    [Fact]
    public void EquipmentAndManualMarkersDoNotChangeCombatTotals()
    {
        var modifiers = CombatConditionCatalog.GetModifiers([new("broken"), new("fascinated"), new("bleed")]);
        Assert.Equal(default(CombatConditionModifiers), modifiers);
        var restrained = CombatConditionCatalog.GetModifiers([new("grappled"), new("pinned"), new("entangled")]);
        Assert.Equal(-2, restrained.AttackPenalty);
        Assert.Equal(-4, restrained.ArmorPenalty);
    }

    private static NpcAttackPreview Preview(AttackDefinition[] attacks, int[] dice, CombatStatistics defense)
    {
        var (attacker, target, sequence) = CreateSequence(attacks, defense);
        var remaining = new Queue<int>(dice);
        var preview = NpcAttackPreview.Roll(attacker, target, sequence, (_, _, sides) =>
        {
            var value = remaining.Dequeue();
            Assert.InRange(value, 1, sides);
            return value;
        });
        Assert.Empty(remaining);
        return preview;
    }

    private static (CombatantSnapshot Attacker, CombatantSnapshot Target, AttackSequence Sequence) CreateSequence(
        AttackDefinition[] attacks, CombatStatistics defense)
    {
        var target = new CombatantSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "characters", 2, "#000000",
            "Scout", defense, 12, 0, []);
        var sequence = new AttackSequence("Sequence", [.. attacks]);
        var attacker = target with { Id = Guid.NewGuid(), Kind = "monsters", Name = "Goblin", Number = 1, AttackSequences = [sequence] };
        return (attacker, target, sequence);
    }
}
