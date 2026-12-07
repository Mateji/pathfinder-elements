using System.Collections.Immutable;

namespace PathfinderElements.Api.Combats;

internal sealed record CombatInitiative(ImmutableArray<InitiativeEntry> NpcRolls, InitiativeConfirmation? Confirmation)
{
    internal static CombatInitiative RollNpcs(IEnumerable<CombatantSnapshot> combatants, Func<int> rollD20)
    {
        var rolls = combatants.Where(combatant => combatant.Kind == "monsters").Select(combatant =>
        {
            var roll = rollD20();
            var modifier = combatant.Statistics.InitiativeModifier;
            return new InitiativeEntry(combatant.Id, (long)roll + modifier, modifier, roll, []);
        }).ToImmutableArray();
        return new CombatInitiative(rolls, null);
    }

    internal static bool HasAllPlayerResults(IEnumerable<CombatantSnapshot> combatants, IReadOnlyDictionary<Guid, long> results)
    {
        var playerIds = combatants.Where(combatant => combatant.Kind == "characters").Select(combatant => combatant.Id);
        return results.Count == playerIds.Count() && playerIds.All(results.ContainsKey);
    }

    internal CombatInitiative Confirm(IEnumerable<CombatantSnapshot> combatants, IReadOnlyDictionary<Guid, long> playerResults,
        Guid requestId, DateTimeOffset confirmedAt, Func<int> rollD20)
    {
        var players = combatants.Where(combatant => combatant.Kind == "characters")
            .Select(combatant => new InitiativeEntry(combatant.Id, playerResults[combatant.Id],
                combatant.Statistics.InitiativeModifier, null, []));

        var order = ImmutableArray.CreateBuilder<InitiativeEntry>();
        foreach (var group in NpcRolls.Concat(players).GroupBy(entry => (entry.Result, entry.Modifier))
            .OrderByDescending(group => group.Key.Result).ThenByDescending(group => group.Key.Modifier))
        {
            ResolveTies(group.ToArray(), order, rollD20);
        }

        return this with { Confirmation = new InitiativeConfirmation(requestId, confirmedAt, order.ToImmutable()) };
    }

    private static void ResolveTies(IReadOnlyList<InitiativeEntry> tied, ImmutableArray<InitiativeEntry>.Builder order,
        Func<int> rollD20)
    {
        if (tied.Count == 1)
        {
            order.Add(tied[0]);
            return;
        }

        var rolls = tied.Select(entry => entry with { DecidingRolls = entry.DecidingRolls.Add(rollD20()) });
        foreach (var group in rolls.GroupBy(entry => entry.DecidingRolls[^1]).OrderByDescending(group => group.Key))
        {
            ResolveTies(group.ToArray(), order, rollD20);
        }
    }
}

internal sealed record InitiativeEntry(Guid CombatantId, long Result, int Modifier, int? DieRoll, ImmutableArray<int> DecidingRolls);

internal sealed record InitiativeConfirmation(Guid RequestId, DateTimeOffset ConfirmedAt, ImmutableArray<InitiativeEntry> Order);
