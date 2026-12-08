using System.Collections.Immutable;

namespace PathfinderElements.Api.Combats;

internal sealed record AppliedCondition(string Kind);

internal sealed record CombatConditionChange(string Kind, ImmutableArray<AppliedCondition>? Before, ImmutableArray<AppliedCondition>? After)
{
    internal bool IsApplied => After is { } conditions && conditions.Any(condition => condition.Kind == Kind);
}
