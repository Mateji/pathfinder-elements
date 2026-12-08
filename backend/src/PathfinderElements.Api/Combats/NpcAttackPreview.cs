using System.Collections.Immutable;
using System.Text.Json.Serialization;
using PathfinderElements.Api.Library;

namespace PathfinderElements.Api.Combats;

internal sealed record NpcAttackPreview(Guid AttackerId, Guid TargetId, string SequenceName,
    ImmutableArray<NpcAttackStepPreview> Attacks, int ConditionAttackPenalty, int ManualWeaponDamagePenalty)
{
    private const int AttackRollIndex = 0;
    private const int ConfirmationRollIndex = 1;
    private const int FirstDamageRollIndex = 2;

    internal static NpcAttackPreview? RollFromSeed(CombatantSnapshot attacker, CombatantSnapshot target,
        AttackSequence sequence, int seed, IReadOnlyList<NpcAttackAdjustment?> adjustments)
    {
        if (adjustments.Count > sequence.Attacks.Length)
        {
            return null;
        }

        var adjustmentsByAttack = new Dictionary<int, NpcAttackAdjustment>();
        foreach (var adjustment in adjustments)
        {
            if (adjustment is null || adjustment.AttackIndex < 0 || adjustment.AttackIndex >= sequence.Attacks.Length ||
                adjustment.AttackDie is < 1 or > 20 || adjustment.ConfirmationDie is < 1 or > 20 ||
                !adjustmentsByAttack.TryAdd(adjustment.AttackIndex, adjustment))
            {
                return null;
            }
        }

        var root = new Random(seed);
        // Give each roll and damage component its own stream so changed outcomes cannot shift other dice.
        var dice = sequence.Attacks.Select(attack => Enumerable.Range(0, FirstDamageRollIndex + attack.Damage.Length)
            .Select(_ => new Random(root.Next())).ToArray()).ToArray();
        return Roll(attacker, target, sequence, (attackIndex, rollIndex, sides) => dice[attackIndex][rollIndex].Next(1, sides + 1),
            adjustmentsByAttack);
    }

    internal static NpcAttackPreview Roll(CombatantSnapshot attacker, CombatantSnapshot target,
        AttackSequence sequence, NpcAttackDie rollDie, IReadOnlyDictionary<int, NpcAttackAdjustment>? adjustments = null)
    {
        var modifiers = CombatConditionCatalog.GetModifiers(attacker.Conditions);
        var attacks = sequence.Attacks.Select((attack, attackIndex) => RollAttack(attack, target.Statistics, attackIndex,
            rollDie, adjustments?.GetValueOrDefault(attackIndex), modifiers.AttackPenalty)).ToImmutableArray();
        return new NpcAttackPreview(attacker.Id, target.Id, sequence.Name, attacks, modifiers.AttackPenalty, modifiers.ManualWeaponDamagePenalty);
    }

    private static NpcAttackStepPreview RollAttack(AttackDefinition attack, CombatStatistics defense, int attackIndex,
        NpcAttackDie rollDie, NpcAttackAdjustment? adjustment, int conditionAttackPenalty)
    {
        var armorClass = attack.TargetsTouchArmorClass ? defense.TouchArmorClass : defense.ArmorClass;
        var bonus = adjustment?.AttackBonus is int manualBonus ? manualBonus : (long)attack.AttackBonus + conditionAttackPenalty;
        var die = adjustment?.AttackDie ?? rollDie(attackIndex, AttackRollIndex, 20);
        var attackRoll = RollAgainstArmorClass(die, bonus, armorClass);
        AttackRoll? confirmation = null;
        if (attackRoll.Hits && attackRoll.Die >= attack.CriticalThreatMinimum)
        {
            var confirmationDie = adjustment?.ConfirmationDie ?? rollDie(attackIndex, ConfirmationRollIndex, 20);
            confirmation = RollAgainstArmorClass(confirmationDie, bonus, armorClass);
        }

        var critical = confirmation?.Hits == true;
        var damage = attackRoll.Hits
            ? attack.Damage.Select((part, partIndex) => RollDamage(part, critical && part.MultipliesOnCritical
                ? attack.CriticalMultiplier : 1, sides => rollDie(attackIndex, FirstDamageRollIndex + partIndex, sides))).ToImmutableArray()
            : ImmutableArray<NpcAttackDamagePreview>.Empty;
        var damageTotal = damage.Sum(part => part.RollTotals.Sum());
        var nonlethalMinimum = damageTotal < 1 && damage.Any(part => part.Modifier < 0);

        return new NpcAttackStepPreview(attack.Name, attack.Notes, bonus, armorClass, attack.TargetsTouchArmorClass,
            attackRoll, confirmation, critical ? "critical" : attackRoll.Hits ? "hit" : "miss", damage,
            Math.Max(0, damageTotal), nonlethalMinimum);
    }

    private static AttackRoll RollAgainstArmorClass(int die, long bonus, int armorClass)
    {
        var total = die + bonus;
        return new AttackRoll(die, total, die == 20 || (die != 1 && total >= armorClass));
    }

    private static NpcAttackDamagePreview RollDamage(AttackDamage damage, int repetitions, Func<int, int> rollDie)
    {
        var totals = ImmutableArray.CreateBuilder<long>(repetitions);
        for (var repetition = 0; repetition < repetitions; repetition++)
        {
            long total = damage.Modifier;
            for (var dieIndex = 0; dieIndex < damage.DiceCount; dieIndex++)
            {
                total += rollDie(damage.DieSides);
            }
            totals.Add(total);
        }
        return new NpcAttackDamagePreview(damage.DamageType, damage.Modifier, totals.MoveToImmutable());
    }
}

internal delegate int NpcAttackDie(int attackIndex, int rollIndex, int sides);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record NpcAttackAdjustment([property: JsonRequired] int AttackIndex, int? AttackDie, int? ConfirmationDie, int? AttackBonus);

internal sealed record AttackRoll(int Die, long Total, bool Hits);

internal sealed record NpcAttackStepPreview(string Name, string? Notes, long AttackBonus, int ArmorClass, bool TargetsTouchArmorClass,
    AttackRoll Roll, AttackRoll? Confirmation, string Outcome, ImmutableArray<NpcAttackDamagePreview> Damage,
    long DamageTotal, bool NonlethalMinimum);

internal sealed record NpcAttackDamagePreview(string DamageType, int Modifier, ImmutableArray<long> RollTotals);
