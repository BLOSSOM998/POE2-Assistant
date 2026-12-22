using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Weighted;

public static class WeightedPolicyValidator
{
    public static IReadOnlyList<Diagnostic> Validate(WeightedCriteriaPolicy policy) =>
        ValidateCore(policy, null);

    public static IReadOnlyList<Diagnostic> Validate(
        WeightedCriteriaPolicy policy,
        LocaleDefinition locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        return ValidateCore(policy, locale);
    }

    private static IReadOnlyList<Diagnostic> ValidateCore(
        WeightedCriteriaPolicy policy,
        LocaleDefinition? locale)
    {
        ArgumentNullException.ThrowIfNull(policy);

        var diagnostics = new List<Diagnostic>();
        if (policy.SchemaVersion != 1)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "unsupported-weighted-schema",
                $"Weighted policy schema version {policy.SchemaVersion} is not supported. Expected version 1."));
        }

        if (string.IsNullOrWhiteSpace(policy.Locale))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-locale",
                "Weighted policy locale is required."));
        }
        else if (locale is not null &&
                 !string.Equals(policy.Locale, locale.Locale, StringComparison.Ordinal))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "locale-mismatch",
                $"Policy locale '{policy.Locale}' does not match catalog locale '{locale.Locale}'."));
        }

        var criteriaSeen = 0;
        var criterionIds = new HashSet<string>(StringComparer.Ordinal);
        var catalogAffixIds = locale?.Affixes
            .Select(definition => definition.Id)
            .ToHashSet(StringComparer.Ordinal);
        var queryReferences = new List<(string CriterionId, string QueryId)>();

        foreach (var criterion in policy.Criteria ?? [])
        {
            criteriaSeen++;
            if (criterion is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "null-criterion",
                    "Criteria array contains a null entry."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(criterion.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-criterion-id",
                    $"Criterion at index {criteriaSeen - 1} has no id."));
            }
            else if (!criterionIds.Add(criterion.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-criterion-id",
                    $"Criterion id '{criterion.Id}' is used more than once."));
            }

            if (string.IsNullOrWhiteSpace(criterion.AffixId))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-criterion-affix",
                    $"Criterion '{criterion.Id}' has no affix id."));
            }
            else
            {
                if (criterion.AffixId.StartsWith(WeightedMetricIds.Prefix, StringComparison.Ordinal))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "reserved-criterion-affix",
                        $"Criterion '{criterion.Id}' uses reserved affix id '{criterion.AffixId}'."));
                }

                if (catalogAffixIds is not null && !catalogAffixIds.Contains(criterion.AffixId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "unknown-criterion-affix",
                        $"Criterion '{criterion.Id}' refers to affix '{criterion.AffixId}', which is not in the locale catalog."));
                }
            }

            if (criterion.Threshold <= 0m)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "invalid-criterion-threshold",
                    $"Criterion '{criterion.Id}' threshold must be greater than zero."));
            }

            if (!Enum.IsDefined(criterion.Selection))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "invalid-affix-selection",
                    $"Criterion '{criterion.Id}' has an invalid affix selection."));
            }
            else if (criterion.Selection == AffixSelection.Only)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "unsupported-affix-selection",
                    $"Criterion '{criterion.Id}' cannot use selection 'Only': a repeated affix would make its" +
                    " score ambiguous. Use 'Highest' or 'Lowest'."));
            }

            if (!string.IsNullOrWhiteSpace(criterion.QueryId))
            {
                queryReferences.Add((criterion.Id, criterion.QueryId));
            }
        }

        if (criteriaSeen == 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-criteria",
                "At least one weighted criterion is required."));
        }

        var queryIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var query in policy.Queries ?? [])
        {
            if (query is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "null-query",
                    "Queries array contains a null entry."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(query.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-id",
                    "A search preset has no id."));
            }
            else if (!queryIds.Add(query.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-query-id",
                    $"Search preset id '{query.Id}' is used more than once."));
            }

            if (string.IsNullOrWhiteSpace(query.Name))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-name",
                    $"Search preset '{query.Id}' has no name."));
            }

            if (query.Pattern is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-pattern",
                    $"Search preset '{query.Id}' has no pattern."));
            }
        }

        foreach (var (criterionId, queryId) in queryReferences)
        {
            if (!queryIds.Contains(queryId))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-reference",
                    $"Criterion '{criterionId}' refers to search preset '{queryId}', which does not exist."));
            }
        }

        var layouts = policy.Layouts ?? [];
        if (layouts.Count == 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-layouts",
                "At least one tier layout is required."));
        }

        var tiers = new HashSet<int>();
        var regionTiers = new Dictionary<string, int>(StringComparer.Ordinal);
        var maxHitCount = criteriaSeen > 0 ? criteriaSeen : 0;

        foreach (var layout in layouts)
        {
            if (layout is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "null-layout",
                    "Layouts array contains a null entry."));
                continue;
            }

            if (layout.Tier <= 0)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "invalid-layout-tier",
                    $"Tier {layout.Tier} is not a valid map tier."));
            }
            else if (!tiers.Add(layout.Tier))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-layout-tier",
                    $"Tier {layout.Tier} has more than one layout."));
            }

            if (layout.Targets is null || layout.Targets.Count == 0)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-layout-targets",
                    $"Tier {layout.Tier} layout has no page targets."));
                continue;
            }

            var targetCounts = new HashSet<int>();
            foreach (var target in layout.Targets)
            {
                if (target is null)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "null-layout-target",
                        $"Tier {layout.Tier} layout contains a null target."));
                    continue;
                }

                if (target.HitCount < 0 || target.HitCount > maxHitCount)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "hit-count-out-of-range",
                        $"Tier {layout.Tier} target hit count {target.HitCount} is outside 0..{maxHitCount}."));
                }
                else if (!targetCounts.Add(target.HitCount))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "duplicate-hit-count",
                        $"Tier {layout.Tier} defines hit count {target.HitCount} more than once."));
                }

                if (string.IsNullOrWhiteSpace(target.RegionId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "missing-target-region",
                        $"Hit count {target.HitCount} for tier {layout.Tier} has no target region."));
                }
                else if (regionTiers.TryGetValue(target.RegionId, out var existingTier) &&
                         existingTier != layout.Tier)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "region-tier-conflict",
                        $"Region '{target.RegionId}' is used by both tier {existingTier} and tier {layout.Tier}."));
                }
                else
                {
                    regionTiers[target.RegionId] = layout.Tier;
                }
            }

            for (var hitCount = 0; hitCount <= maxHitCount; hitCount++)
            {
                if (!targetCounts.Contains(hitCount))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "missing-hit-count",
                        $"Tier {layout.Tier} layout does not assign a target to hit count {hitCount}."));
                }
            }
        }

        return diagnostics;
    }
}
