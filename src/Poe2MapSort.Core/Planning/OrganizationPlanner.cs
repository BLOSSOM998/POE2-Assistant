using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Planning;

/// <summary>
/// Generates deterministic, fully simulated plans. Classification only guarantees group
/// membership. Rebuild additionally guarantees the final in-region order, but requires a
/// staging region that can hold every item in the managed scope.
/// </summary>
public static class OrganizationPlanner
{
    public static PlanResult PlanClassification(
        StashSnapshot snapshot,
        RulePack pack,
        ClassificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(request);

        var diagnostics = new List<Diagnostic>();
        diagnostics.AddRange(RulePackValidator.Validate(pack));
        if (!TryValidateManagedRegions(snapshot, request.ManagedRegionIds, diagnostics, out var managedIds))
        {
            return new PlanResult(null, diagnostics);
        }

        if (!PlanState.TryBuild(snapshot, diagnostics, out var state) || state is null)
        {
            return new PlanResult(null, diagnostics);
        }

        if (!RegionsExistInState(state, managedIds, diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var assignments = new List<PlanAssignment>();
        var pending = new List<PendingClassificationMove>();

        foreach (var regionId in managedIds)
        {
            foreach (var item in state.EnumerateItemsInRegion(regionId))
            {
                if (item.Map is null || !item.Map.IsParseComplete || item.Map.IsUnidentified)
                {
                    var reason = item.Map is null
                        ? "its tooltip was not recognized"
                        : item.Map.IsUnidentified
                            ? "it is unidentified"
                            : "its tooltip parse is incomplete";
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Warning,
                        "skipped-untrusted-item",
                        $"Item '{item.Id}' was left untouched because {reason}.",
                        item.Id,
                        regionId));
                    continue;
                }

                var matches = RuleMatcher.FindMatches(item.Map, pack);
                if (matches.Count == 0)
                {
                    continue;
                }

                AddOverlapWarning(item.Id, matches, diagnostics);
                var group = matches[0];
                string? targetRegionId = null;

                if (group.Action == GroupAction.Move)
                {
                    targetRegionId = group.TargetRegionId!;
                    var target = state.FindRegionState(targetRegionId);
                    if (target is null)
                    {
                        diagnostics.Add(new Diagnostic(
                            DiagnosticSeverity.Error,
                            "missing-target-region",
                            $"Group '{group.Id}' targets region '{targetRegionId}', which is not in the snapshot.",
                            item.Id,
                            targetRegionId));
                        continue;
                    }

                    if (target.Tier != item.Map.Tier)
                    {
                        diagnostics.Add(new Diagnostic(
                            DiagnosticSeverity.Error,
                            "target-tier-mismatch",
                            $"Item '{item.Id}' is tier {item.Map.Tier}, but group '{group.Id}' targets tier {target.Tier}.",
                            item.Id,
                            targetRegionId));
                        continue;
                    }
                }

                assignments.Add(new PlanAssignment(item.Id, group.Id, targetRegionId));

                if (group.Action == GroupAction.Move &&
                    !string.Equals(state.GetLocation(item.Id).RegionId, targetRegionId, StringComparison.Ordinal))
                {
                    pending.Add(new PendingClassificationMove(item, targetRegionId!));
                }
            }
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var steps = new List<MoveStep>();
        var madeProgress = true;
        while (pending.Count > 0 && madeProgress)
        {
            madeProgress = false;

            for (var index = 0; index < pending.Count;)
            {
                var candidate = pending[index];
                var target = state.FindRegionState(candidate.TargetRegionId)!;
                var emptyCell = target.FirstEmptyCell();
                if (emptyCell is null)
                {
                    index++;
                    continue;
                }

                var source = state.GetLocation(candidate.Item.Id);
                var step = new MoveStep(
                    candidate.Item.Id,
                    candidate.Item.Fingerprint,
                    source,
                    new ItemLocation(target.Id, emptyCell.Value),
                    MovePhase.Classify);

                if (!state.ApplyMove(step, diagnostics))
                {
                    return new PlanResult(null, diagnostics);
                }

                steps.Add(step);
                pending.RemoveAt(index);
                madeProgress = true;
            }
        }

        if (pending.Count > 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "classification-deadlock",
                $"{pending.Count} matching item(s) could not be moved because their target regions had no" +
                " empty slot and no sequence of moves could free one. Free some space or use a rebuild plan" +
                " with a staging region."));
            return new PlanResult(null, diagnostics);
        }

        var plan = new OrganizationPlan(
            OrganizationMode.Classify,
            managedIds,
            null,
            steps,
            assignments);

        return FinalizePlan(snapshot, plan, diagnostics);
    }

    public static PlanResult PlanRebuild(
        StashSnapshot snapshot,
        RulePack pack,
        RebuildRequest request)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(request);

        var diagnostics = new List<Diagnostic>();
        diagnostics.AddRange(RulePackValidator.Validate(pack));
        if (!TryValidateManagedRegions(snapshot, request.ManagedRegionIds, diagnostics, out var managedIds))
        {
            return new PlanResult(null, diagnostics);
        }

        if (string.IsNullOrWhiteSpace(request.StagingRegionId))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-staging-region",
                "A rebuild plan requires a staging region."));
            return new PlanResult(null, diagnostics);
        }

        var managedSet = managedIds.ToHashSet(StringComparer.Ordinal);
        if (managedSet.Contains(request.StagingRegionId))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "staging-in-managed-scope",
                "The staging region cannot also be a managed source region."));
            return new PlanResult(null, diagnostics);
        }

        if (!PlanState.TryBuild(snapshot, diagnostics, out var state) || state is null)
        {
            return new PlanResult(null, diagnostics);
        }

        if (!RegionsExistInState(state, managedIds, diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var staging = state.FindRegionState(request.StagingRegionId);
        if (staging is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-staging-region",
                $"Staging region '{request.StagingRegionId}' is not in the snapshot."));
            return new PlanResult(null, diagnostics);
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var scopeTier = staging.Tier;
        foreach (var regionId in managedIds)
        {
            var region = state.FindRegionState(regionId)!;
            if (region.Tier != scopeTier)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "rebuild-tier-scope-mismatch",
                    $"Region '{regionId}' is tier {region.Tier}, but the staging region is tier {scopeTier}." +
                    " A rebuild operation must stay within one tier.",
                    RegionId: regionId));
            }
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var assignments = new List<RebuildCandidate>();
        var itemCount = 0;

        foreach (var regionId in managedIds)
        {
            foreach (var item in state.EnumerateItemsInRegion(regionId))
            {
                itemCount++;

                if (item.Map is null || !item.Map.IsParseComplete || item.Map.IsUnidentified)
                {
                    var reason = item.Map is null
                        ? "its tooltip was not recognized"
                        : item.Map.IsUnidentified
                            ? "it is unidentified"
                            : "its tooltip parse is incomplete";
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "rebuild-untrusted-item",
                        $"Item '{item.Id}' cannot be rebuilt because {reason}.",
                        item.Id,
                        regionId));
                    continue;
                }

                var matches = RuleMatcher.FindMatches(item.Map, pack);
                if (matches.Count == 0)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "rebuild-unmatched-item",
                        $"Item '{item.Id}' did not match any group. Rebuild requires every managed item to" +
                        " have an explicit target; use classification to leave unmatched items untouched.",
                        item.Id,
                        regionId));
                    continue;
                }

                AddOverlapWarning(item.Id, matches, diagnostics);
                var group = matches[0];
                var groupIndex = IndexOfGroup(pack, group);

                if (group.Action != GroupAction.Move)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "rebuild-leave-group",
                        $"Item '{item.Id}' matched leave group '{group.Id}', so its final position cannot be" +
                        " planned.",
                        item.Id,
                        regionId));
                    continue;
                }

                var targetRegionId = group.TargetRegionId!;
                if (!managedSet.Contains(targetRegionId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "rebuild-target-outside-scope",
                        $"Group '{group.Id}' targets '{targetRegionId}', which is outside this rebuild scope.",
                        item.Id,
                        targetRegionId));
                    continue;
                }

                var target = state.FindRegionState(targetRegionId);
                if (target is null)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "missing-target-region",
                        $"Group '{group.Id}' targets region '{targetRegionId}', which is not in the snapshot.",
                        item.Id,
                        targetRegionId));
                    continue;
                }

                if (target.Tier != item.Map.Tier)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "target-tier-mismatch",
                        $"Item '{item.Id}' is tier {item.Map.Tier}, but group '{group.Id}' targets tier {target.Tier}.",
                        item.Id,
                        targetRegionId));
                    continue;
                }

                var sortValues = new List<decimal>(group.Sort.Count);
                var sortValuesValid = true;
                foreach (var key in group.Sort)
                {
                    var resolution = SortValueResolver.Resolve(item.Map, key);
                    if (!resolution.Success)
                    {
                        diagnostics.Add(new Diagnostic(
                            DiagnosticSeverity.Error,
                            "missing-sort-value",
                            $"Item '{item.Id}' cannot be ordered by group '{group.Id}': {resolution.Error}",
                            item.Id,
                            regionId));
                        sortValuesValid = false;
                        break;
                    }

                    sortValues.Add(resolution.Value);
                }

                if (!sortValuesValid)
                {
                    continue;
                }

                assignments.Add(new RebuildCandidate(
                    item,
                    item.Map,
                    group,
                    groupIndex,
                    targetRegionId,
                    sortValues));
            }
        }

        if (HasErrors(diagnostics))
        {
            return new PlanResult(null, diagnostics);
        }

        var stagingFreeCells = staging.Capacity - staging.Occupied.Count;
        if (stagingFreeCells < itemCount)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "staging-capacity-insufficient",
                $"Staging region '{staging.Id}' has {stagingFreeCells} free cell(s), but {itemCount} item(s)" +
                " must be staged for a safe rebuild.",
                RegionId: staging.Id));
            return new PlanResult(null, diagnostics);
        }

        var steps = new List<MoveStep>();
        var orderedManagedItems = new List<StoredItem>(itemCount);
        foreach (var regionId in managedIds)
        {
            orderedManagedItems.AddRange(state.EnumerateItemsInRegion(regionId));
        }

        foreach (var item in orderedManagedItems)
        {
            var emptyCell = staging.FirstEmptyCell();
            if (emptyCell is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "staging-capacity-insufficient",
                    $"Staging region '{staging.Id}' filled before every managed item was moved.",
                    item.Id,
                    staging.Id));
                return new PlanResult(null, diagnostics);
            }

            var step = new MoveStep(
                item.Id,
                item.Fingerprint,
                state.GetLocation(item.Id),
                new ItemLocation(staging.Id, emptyCell.Value),
                MovePhase.ToStaging);

            if (!state.ApplyMove(step, diagnostics))
            {
                return new PlanResult(null, diagnostics);
            }

            steps.Add(step);
        }

        foreach (var targetRegionId in managedIds)
        {
            var target = state.FindRegionState(targetRegionId)!;
            var targetItems = assignments
                .Where(candidate => string.Equals(candidate.TargetRegionId, targetRegionId, StringComparison.Ordinal))
                .ToList();
            targetItems.Sort(CompareCandidates);

            if (targetItems.Count > target.Capacity)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "target-capacity-insufficient",
                    $"Region '{targetRegionId}' cannot hold all {targetItems.Count} planned item(s).",
                    RegionId: targetRegionId));
                return new PlanResult(null, diagnostics);
            }

            for (var index = 0; index < targetItems.Count; index++)
            {
                var candidate = targetItems[index];
                var destination = new GridCell(index % target.Columns, index / target.Columns);
                var step = new MoveStep(
                    candidate.Item.Id,
                    candidate.Item.Fingerprint,
                    state.GetLocation(candidate.Item.Id),
                    new ItemLocation(targetRegionId, destination),
                    MovePhase.ToFinal);

                if (!state.ApplyMove(step, diagnostics))
                {
                    return new PlanResult(null, diagnostics);
                }

                steps.Add(step);
            }
        }

        var planAssignments = assignments
            .Select(candidate => new PlanAssignment(candidate.Item.Id, candidate.Group.Id, candidate.TargetRegionId))
            .ToArray();

        var plan = new OrganizationPlan(
            OrganizationMode.Rebuild,
            managedIds,
            staging.Id,
            steps,
            planAssignments);

        return FinalizePlan(snapshot, plan, diagnostics);
    }

    private static PlanResult FinalizePlan(
        StashSnapshot snapshot,
        OrganizationPlan plan,
        List<Diagnostic> diagnostics)
    {
        var simulation = PlanSimulator.Simulate(snapshot, plan);
        diagnostics.AddRange(simulation.Diagnostics);

        if (!simulation.Success)
        {
            return new PlanResult(null, diagnostics);
        }

        return new PlanResult(plan, diagnostics);
    }

    private static bool TryValidateManagedRegions(
        StashSnapshot snapshot,
        IReadOnlyList<string>? requestedIds,
        List<Diagnostic> diagnostics,
        out IReadOnlyList<string> managedIds)
    {
        managedIds = [];
        if (requestedIds is null || requestedIds.Count == 0)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-managed-regions",
                "At least one managed region is required."));
            return false;
        }

        var ids = new List<string>(requestedIds.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in requestedIds)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-region-id",
                    "A managed region id is empty."));
                continue;
            }

            if (!seen.Add(id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-managed-region",
                    $"Managed region '{id}' is listed more than once.",
                    RegionId: id));
                continue;
            }

            ids.Add(id);
        }

        managedIds = ids;
        return ids.Count > 0;
    }

    private static bool RegionsExistInState(
        PlanState state,
        IReadOnlyList<string> regionIds,
        List<Diagnostic> diagnostics)
    {
        var valid = true;
        foreach (var id in regionIds)
        {
            if (state.FindRegionState(id) is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-region",
                    $"Region '{id}' is not present in the snapshot.",
                    RegionId: id));
                valid = false;
            }
        }

        return valid;
    }

    private static void AddOverlapWarning(
        string itemId,
        IReadOnlyList<RuleGroup> matches,
        List<Diagnostic> diagnostics)
    {
        if (matches.Count > 1)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Warning,
                "overlapping-rules",
                $"Item '{itemId}' matches several groups; '{matches[0].Id}' wins by order. Other matches:" +
                $" {string.Join(", ", matches.Skip(1).Select(group => group.Id))}.",
                itemId));
        }
    }

    private static int CompareCandidates(RebuildCandidate left, RebuildCandidate right)
    {
        var groupComparison = left.GroupIndex.CompareTo(right.GroupIndex);
        if (groupComparison != 0)
        {
            return groupComparison;
        }

        for (var index = 0; index < left.SortValues.Count; index++)
        {
            var comparison = left.SortValues[index].CompareTo(right.SortValues[index]);
            if (comparison == 0)
            {
                continue;
            }

            return left.Group.Sort[index].Direction == SortDirection.Descending
                ? -comparison
                : comparison;
        }

        var fingerprintComparison = string.CompareOrdinal(
            left.Item.Fingerprint,
            right.Item.Fingerprint);
        return fingerprintComparison != 0
            ? fingerprintComparison
            : string.CompareOrdinal(left.Item.Id, right.Item.Id);
    }

    private static int IndexOfGroup(RulePack pack, RuleGroup group)
    {
        for (var index = 0; index < pack.Groups.Count; index++)
        {
            if (ReferenceEquals(pack.Groups[index], group) || pack.Groups[index].Id == group.Id)
            {
                return index;
            }
        }

        return -1;
    }

    private static bool HasErrors(IReadOnlyList<Diagnostic> diagnostics) =>
        diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    private sealed record PendingClassificationMove(
        StoredItem Item,
        string TargetRegionId);

    private sealed record RebuildCandidate(
        StoredItem Item,
        MapRecord Map,
        RuleGroup Group,
        int GroupIndex,
        string TargetRegionId,
        IReadOnlyList<decimal> SortValues);
}
