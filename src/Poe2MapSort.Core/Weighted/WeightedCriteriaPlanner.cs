using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Planning;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Weighted;

/// <summary>
/// Adapts a weighted criteria policy to the existing deterministic planner. Criteria count
/// independently for the hit count; within a target page the score is the sum of normalized
/// values of hit criteria only. The generated rules are an implementation detail and must not
/// be reused with unaugmented snapshots.
/// </summary>
public static class WeightedCriteriaPlanner
{
    public static PlanResult PlanClassification(
        StashSnapshot snapshot,
        LocaleDefinition locale,
        WeightedCriteriaPolicy policy,
        int tier,
        IReadOnlyList<string> managedRegionIds)
    {
        ArgumentNullException.ThrowIfNull(managedRegionIds);
        return Plan(
            snapshot,
            locale,
            policy,
            tier,
            managedRegionIds,
            stagingRegionId: null,
            rebuild: false);
    }

    public static PlanResult PlanRebuild(
        StashSnapshot snapshot,
        LocaleDefinition locale,
        WeightedCriteriaPolicy policy,
        int tier,
        IReadOnlyList<string> managedRegionIds,
        string stagingRegionId)
    {
        ArgumentNullException.ThrowIfNull(managedRegionIds);
        ArgumentNullException.ThrowIfNull(stagingRegionId);
        return Plan(
            snapshot,
            locale,
            policy,
            tier,
            managedRegionIds,
            stagingRegionId,
            rebuild: true);
    }

    private static PlanResult Plan(
        StashSnapshot snapshot,
        LocaleDefinition locale,
        WeightedCriteriaPolicy policy,
        int tier,
        IReadOnlyList<string> managedRegionIds,
        string? stagingRegionId,
        bool rebuild)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(locale);
        ArgumentNullException.ThrowIfNull(policy);

        var diagnostics = new List<Diagnostic>();
        diagnostics.AddRange(WeightedPolicyValidator.Validate(policy, locale));

        if (tier <= 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "invalid-tier",
                $"Tier {tier} is not a valid map tier."));
        }

        var layout = policy.Layouts?.FirstOrDefault(candidate => candidate.Tier == tier);
        if (layout is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-tier-layout",
                $"Weighted policy has no layout for tier {tier}."));
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var snapshotRegions = snapshot.Regions;
        if (snapshotRegions is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "invalid-snapshot",
                "Snapshot regions are missing."));
            return new PlanResult(null, diagnostics);
        }

        ValidateManagedRegions(snapshot, tier, managedRegionIds, diagnostics);
        ValidateTargetRegions(snapshot, tier, layout!, diagnostics);

        if (rebuild)
        {
            ValidateStagingRegion(snapshot, tier, stagingRegionId!, diagnostics);
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var groups = BuildGroups(layout!);
        var pack = new RulePack(
            1,
            policy.Locale,
            groups,
            policy.Queries);

        var augmented = Augment(snapshot, policy);
        var result = rebuild
            ? OrganizationPlanner.PlanRebuild(
                augmented,
                pack,
                new RebuildRequest(managedRegionIds, stagingRegionId!))
            : OrganizationPlanner.PlanClassification(
                augmented,
                pack,
                new ClassificationRequest(managedRegionIds));

        diagnostics.AddRange(result.Diagnostics);
        return new PlanResult(result.Plan, diagnostics);
    }

    private static IReadOnlyList<RuleGroup> BuildGroups(WeightedTierLayout layout)
    {
        var groups = new List<RuleGroup>(layout.Targets.Count);
        foreach (var target in layout.Targets.OrderByDescending(target => target.HitCount))
        {
            var match = new MatchSpec(
                MatchMode.All,
                [
                    new AffixCondition(
                        WeightedMetricIds.HitCount,
                        ComparisonOperator.Eq,
                        target.HitCount)
                ]);
            groups.Add(new RuleGroup(
                $"weighted-hits-{target.HitCount}",
                match,
                GroupAction.Move,
                target.RegionId,
                [
                    new SortKey(
                        WeightedMetricIds.Score,
                        SortDirection.Descending,
                        AffixSelection.Highest)
                ]));
        }

        return groups;
    }

    private static StashSnapshot Augment(
        StashSnapshot snapshot,
        WeightedCriteriaPolicy policy)
    {
        var regions = new List<StorageRegion>(snapshot.Regions.Count);
        foreach (var region in snapshot.Regions)
        {
            var items = new List<StoredItemAtCell>(region.Items.Count);
            foreach (var entry in region.Items)
            {
                var item = entry.Item;
                if (item.Map is null)
                {
                    items.Add(entry);
                    continue;
                }

                var evaluation = WeightedCriteriaEvaluator.Evaluate(item.Map, policy);
                var affixes = item.Map.Affixes
                    .Where(observation => !observation.AffixId.StartsWith(
                        WeightedMetricIds.Prefix,
                        StringComparison.Ordinal))
                    .ToList();
                affixes.Add(new AffixObservation(
                    WeightedMetricIds.HitCount,
                    evaluation.HitCount,
                    "count",
                    "[weighted]"));
                affixes.Add(new AffixObservation(
                    WeightedMetricIds.Score,
                    evaluation.Score,
                    "ratio",
                    "[weighted]"));

                var augmentedMap = item.Map with { Affixes = affixes };
                items.Add(entry with { Item = item with { Map = augmentedMap } });
            }

            regions.Add(region with { Items = items });
        }

        return new StashSnapshot(regions);
    }

    private static void ValidateManagedRegions(
        StashSnapshot snapshot,
        int tier,
        IReadOnlyList<string> managedRegionIds,
        List<Diagnostic> diagnostics)
    {
        if (managedRegionIds.Count == 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "weighted-missing-managed-regions",
                "At least one managed region is required."));
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in managedRegionIds)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "weighted-missing-region",
                    "A managed region id is empty."));
                continue;
            }

            if (!seen.Add(id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "weighted-duplicate-region",
                    $"Managed region '{id}' is listed more than once.",
                    RegionId: id));
                continue;
            }

            var region = snapshot.FindRegion(id);
            if (region is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "weighted-missing-region",
                    $"Managed region '{id}' is not present in the snapshot.",
                    RegionId: id));
            }
            else if (region.Tier != tier)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "weighted-region-tier-mismatch",
                    $"Managed region '{id}' is tier {region.Tier}, but this operation targets tier {tier}.",
                    RegionId: id));
            }
        }
    }

    private static void ValidateTargetRegions(
        StashSnapshot snapshot,
        int tier,
        WeightedTierLayout layout,
        List<Diagnostic> diagnostics)
    {
        foreach (var target in layout.Targets)
        {
            var region = snapshot.FindRegion(target.RegionId);
            if (region is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "weighted-target-missing",
                    $"Hit count {target.HitCount} targets region '{target.RegionId}', which is not in the snapshot.",
                    RegionId: target.RegionId));
            }
            else if (region.Tier != tier)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "weighted-target-tier-mismatch",
                    $"Hit count {target.HitCount} targets region '{target.RegionId}' of tier {region.Tier}," +
                    $" but this operation targets tier {tier}.",
                    RegionId: target.RegionId));
            }
        }
    }

    private static void ValidateStagingRegion(
        StashSnapshot snapshot,
        int tier,
        string stagingRegionId,
        List<Diagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(stagingRegionId))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "weighted-missing-staging-region",
                "A rebuild plan requires a staging region."));
            return;
        }

        var staging = snapshot.FindRegion(stagingRegionId);
        if (staging is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "weighted-missing-staging-region",
                $"Staging region '{stagingRegionId}' is not in the snapshot.",
                RegionId: stagingRegionId));
        }
        else if (staging.Tier != tier)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "weighted-staging-tier-mismatch",
                $"Staging region '{stagingRegionId}' is tier {staging.Tier}, but this operation targets tier {tier}.",
                RegionId: stagingRegionId));
        }
    }

    private static bool HasErrors(IReadOnlyList<Diagnostic> diagnostics) =>
        diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
}
