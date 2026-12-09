using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PathfinderElements.Api.Combats;

internal sealed record AppliedCondition(string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConditionExpiry? Expiry = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record ConditionDuration([property: JsonRequired] int Rounds, Guid CombatantId, string? Boundary);

internal sealed record ConditionExpiry(int EarliestRound, Guid CombatantId, string Boundary);

internal sealed record ExpiredConditions(Guid TargetId, ImmutableArray<AppliedCondition> Before,
    ImmutableArray<AppliedCondition> After);

internal static class CombatConditionCatalog
{
    private static readonly ImmutableArray<ConditionRule> Rules =
    [
        new("shaken", -2, -2, 0),
        new("sickened", -2, -2, -2)
    ];

    internal static ImmutableArray<string> Kinds { get; } = [.. Rules.Select(rule => rule.Kind)];

    internal static CombatConditionModifiers GetModifiers(ImmutableArray<AppliedCondition>? conditions)
    {
        var active = conditions.GetValueOrDefault();
        if (active.IsDefaultOrEmpty)
        {
            return default;
        }

        var attackPenalty = 0;
        var savingThrowPenalty = 0;
        var weaponDamagePenalty = 0;
        foreach (var rule in Rules)
        {
            if (active.Any(condition => condition.Kind == rule.Kind))
            {
                attackPenalty += rule.AttackPenalty;
                savingThrowPenalty += rule.SavingThrowPenalty;
                weaponDamagePenalty += rule.WeaponDamagePenalty;
            }
        }

        return new CombatConditionModifiers(attackPenalty, savingThrowPenalty, weaponDamagePenalty);
    }

    private sealed record ConditionRule(string Kind, int AttackPenalty, int SavingThrowPenalty, int WeaponDamagePenalty);
}

internal readonly record struct CombatConditionModifiers(int AttackPenalty, int SavingThrowPenalty, int WeaponDamagePenalty);

internal sealed record EffectiveSavingThrows(long FortitudeSave, long ReflexSave, long WillSave, int ConditionPenalty)
{
    internal static EffectiveSavingThrows For(CombatantSnapshot participant)
    {
        var penalty = CombatConditionCatalog.GetModifiers(participant.Conditions).SavingThrowPenalty;
        var statistics = participant.Statistics;
        return new EffectiveSavingThrows((long)statistics.FortitudeSave + penalty, (long)statistics.ReflexSave + penalty,
            (long)statistics.WillSave + penalty, penalty);
    }
}

internal sealed record CombatConditionChange(string Kind, ImmutableArray<AppliedCondition>? Before, ImmutableArray<AppliedCondition>? After)
{
    internal bool IsApplied => After is { } conditions && conditions.Any(condition => condition.Kind == Kind);
}
