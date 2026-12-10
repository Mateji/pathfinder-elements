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
    internal static ImmutableArray<string> Kinds { get; } =
    [
        "bleed", "blinded", "broken", "confused", "cowering", "dazed",
        "dazzled", "deafened", "energyDrained", "entangled", "exhausted", "fascinated",
        "fatigued", "flatFooted", "frightened", "grappled", "helpless", "incorporeal",
        "invisible", "nauseated", "panicked", "paralyzed", "petrified", "pinned",
        "prone", "shaken", "sickened", "staggered", "stunned", "unconscious"
    ];

    internal static CombatConditionModifiers GetModifiers(ImmutableArray<AppliedCondition>? conditions)
    {
        if (conditions is not { IsDefaultOrEmpty: false } active)
        {
            return default;
        }
        var kinds = active.Select(entry => entry.Kind).ToHashSet();
        var sickened = kinds.Contains("sickened") ? -2 : 0;
        var fear = kinds.Overlaps(["shaken", "frightened", "panicked"]);
        var attackPenalty = sickened;
        if (fear && !kinds.Contains("panicked"))
        {
            attackPenalty -= 2;
        }
        if (kinds.Contains("dazzled"))
        {
            attackPenalty--;
        }
        if (kinds.Contains("entangled"))
        {
            attackPenalty -= 2;
        }
        if (kinds.Contains("grappled") && !kinds.Contains("pinned"))
        {
            attackPenalty -= 2;
        }

        var armorPenalty = -2 * kinds.Count(kind => kind is "blinded" or "stunned" or "cowering");
        if (kinds.Contains("pinned"))
        {
            armorPenalty -= 4;
        }
        var losesDexterity = kinds.Overlaps(["flatFooted", "blinded", "stunned", "cowering", "pinned"]);
        return new(attackPenalty, sickened + (fear ? -2 : 0), sickened, armorPenalty, losesDexterity,
            kinds.Contains("prone"), kinds.Overlaps(["helpless", "unconscious", "petrified", "paralyzed"]));
    }
}

internal readonly record struct CombatConditionModifiers(int AttackPenalty, int SavingThrowPenalty, int WeaponDamagePenalty,
    int ArmorPenalty, bool LosesDexterityBonus, bool Prone, bool Helpless);

internal sealed record EffectiveArmorClass(long ArmorClass, long TouchArmorClass, long FlatFootedArmorClass)
{
    internal static EffectiveArmorClass For(CombatantSnapshot participant)
    {
        var modifiers = CombatConditionCatalog.GetModifiers(participant.Conditions);
        var statistics = participant.Statistics;
        var normal = modifiers.LosesDexterityBonus || modifiers.Helpless || participant.Injury?.Status is "dying" or "stable"
            ? statistics.FlatFootedArmorClass : statistics.ArmorClass;
        return new((long)normal + modifiers.ArmorPenalty, (long)statistics.TouchArmorClass + modifiers.ArmorPenalty,
            (long)statistics.FlatFootedArmorClass + modifiers.ArmorPenalty);
    }
}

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
