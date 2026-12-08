using System.Collections.Immutable;
using PathfinderElements.Api.Library;

namespace PathfinderElements.Api.Combats;

internal sealed record NpcAttackPreview(Guid AttackerId, Guid TargetId, string SequenceName,
    ImmutableArray<NpcAttackStepPreview> Attacks)
{
    internal static NpcAttackPreview Roll(CombatantSnapshot attacker, CombatantSnapshot target,
        AttackSequence sequence, Func<int, int> rollDie)
    {
        var attacks = sequence.Attacks.Select(attack => RollAttack(attack, target.Statistics, rollDie)).ToImmutableArray();
        return new NpcAttackPreview(attacker.Id, target.Id, sequence.Name, attacks);
    }

    private static NpcAttackStepPreview RollAttack(AttackDefinition attack, CombatStatistics defense, Func<int, int> rollDie)
    {
        var armorClass = attack.TargetsTouchArmorClass ? defense.TouchArmorClass : defense.ArmorClass;
        var attackRoll = RollAgainstArmorClass(attack.AttackBonus, armorClass, rollDie);
        AttackRoll? confirmation = null;
        if (attackRoll.Hits && attackRoll.Die >= attack.CriticalThreatMinimum)
        {
            confirmation = RollAgainstArmorClass(attack.AttackBonus, armorClass, rollDie);
        }

        var critical = confirmation?.Hits == true;
        var damage = attackRoll.Hits
            ? attack.Damage.Select(part => RollDamage(part, critical && part.MultipliesOnCritical
                ? attack.CriticalMultiplier : 1, rollDie)).ToImmutableArray()
            : ImmutableArray<NpcAttackDamagePreview>.Empty;
        var damageTotal = damage.Sum(part => part.RollTotals.Sum());
        var nonlethalMinimum = damageTotal < 1 && damage.Any(part => part.Modifier < 0);

        return new NpcAttackStepPreview(attack.Name, attack.Notes, attack.AttackBonus, armorClass, attack.TargetsTouchArmorClass,
            attackRoll, confirmation, critical ? "critical" : attackRoll.Hits ? "hit" : "miss", damage,
            Math.Max(0, damageTotal), nonlethalMinimum);
    }

    private static AttackRoll RollAgainstArmorClass(int bonus, int armorClass, Func<int, int> rollDie)
    {
        var die = rollDie(20);
        var total = (long)die + bonus;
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

internal sealed record AttackRoll(int Die, long Total, bool Hits);

internal sealed record NpcAttackStepPreview(string Name, string? Notes, int AttackBonus, int ArmorClass, bool TargetsTouchArmorClass,
    AttackRoll Roll, AttackRoll? Confirmation, string Outcome, ImmutableArray<NpcAttackDamagePreview> Damage,
    long DamageTotal, bool NonlethalMinimum);

internal sealed record NpcAttackDamagePreview(string DamageType, int Modifier, ImmutableArray<long> RollTotals);
