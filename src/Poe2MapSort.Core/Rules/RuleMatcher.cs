using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Rules;

public static class RuleMatcher
{
    /// <summary>
    /// Returns every matching group in pack order. Callers use the first one; keeping all
    /// matches lets the preview surface overlapping rules instead of hiding them.
    /// </summary>
    public static IReadOnlyList<RuleGroup> FindMatches(MapRecord map, RulePack pack)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(pack);

        var matches = new List<RuleGroup>();
        foreach (var group in pack.Groups)
        {
            if (MatchesGroup(map, group))
            {
                matches.Add(group);
            }
        }

        return matches;
    }

    public static bool MatchesGroup(MapRecord map, RuleGroup group)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(group);

        if (group.Match.Conditions.Count == 0)
        {
            return true;
        }

        var results = group.Match.Conditions.Select(condition => MatchesCondition(map, condition));
        return group.Match.Mode switch
        {
            MatchMode.All => results.All(result => result),
            MatchMode.Any => results.Any(result => result),
            _ => throw new ArgumentOutOfRangeException(nameof(group.Match.Mode), group.Match.Mode, null)
        };
    }

    private static bool MatchesCondition(MapRecord map, AffixCondition condition)
    {
        foreach (var observation in map.Affixes)
        {
            if (!string.Equals(observation.AffixId, condition.AffixId, StringComparison.Ordinal))
            {
                continue;
            }

            var passes = condition.Op switch
            {
                ComparisonOperator.Gte => observation.Value >= condition.Value,
                ComparisonOperator.Gt => observation.Value > condition.Value,
                ComparisonOperator.Lte => observation.Value <= condition.Value,
                ComparisonOperator.Lt => observation.Value < condition.Value,
                ComparisonOperator.Eq => observation.Value == condition.Value,
                _ => throw new ArgumentOutOfRangeException(nameof(condition.Op), condition.Op, null)
            };

            if (passes)
            {
                return true;
            }
        }

        return false;
    }
}
