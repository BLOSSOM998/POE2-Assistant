using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Weighted;

public sealed record WeightedCriterionEvaluation(
    string CriterionId,
    bool Hit,
    decimal? SelectedValue,
    decimal NormalizedValue);

public sealed record WeightedMapEvaluation(
    int HitCount,
    decimal Score,
    IReadOnlyList<WeightedCriterionEvaluation> Criteria);

/// <summary>
/// Evaluates independent criteria against parsed affix observations. Only hit criteria
/// contribute to Score; a near-miss value below its threshold contributes nothing.
/// </summary>
public static class WeightedCriteriaEvaluator
{
    public static WeightedMapEvaluation Evaluate(
        MapRecord map,
        WeightedCriteriaPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return Evaluate(map, policy.Criteria);
    }

    public static WeightedMapEvaluation Evaluate(
        MapRecord map,
        IReadOnlyList<WeightedCriterion> criteria)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(criteria);

        var results = new List<WeightedCriterionEvaluation>(criteria.Count);
        var hitCount = 0;
        var score = 0m;

        foreach (var criterion in criteria)
        {
            if (criterion is null)
            {
                throw new ArgumentException("Criteria cannot contain null.", nameof(criteria));
            }

            if (criterion.Threshold <= 0m)
            {
                throw new ArgumentException(
                    $"Criterion '{criterion.Id}' threshold must be greater than zero.",
                    nameof(criteria));
            }

            var observations = map.Affixes
                .Where(observation => string.Equals(
                    observation.AffixId,
                    criterion.AffixId,
                    StringComparison.Ordinal))
                .ToList();

            decimal? selectedValue = null;
            if (observations.Count > 0)
            {
                selectedValue = criterion.Selection switch
                {
                    AffixSelection.Highest => observations.Max(observation => observation.Value),
                    AffixSelection.Lowest => observations.Min(observation => observation.Value),
                    _ => throw new ArgumentException(
                        $"Criterion '{criterion.Id}' must use 'Highest' or 'Lowest' selection.",
                        nameof(criteria))
                };
            }

            var hit = selectedValue is not null && selectedValue.Value >= criterion.Threshold;
            var normalized = hit ? selectedValue!.Value / criterion.Threshold : 0m;
            if (hit)
            {
                hitCount++;
                score += normalized;
            }

            results.Add(new WeightedCriterionEvaluation(
                criterion.Id,
                hit,
                selectedValue,
                normalized));
        }

        return new WeightedMapEvaluation(hitCount, score, results);
    }
}
