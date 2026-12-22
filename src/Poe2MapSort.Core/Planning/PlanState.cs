using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Planning;

/// <summary>
/// Mutable logical stash used while generating and validating a plan. It never contains
/// screen coordinates or game-specific input behavior.
/// </summary>
internal sealed class PlanState
{
    private readonly List<string> _regionOrder = [];
    private readonly Dictionary<string, RegionState> _regions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StoredItem> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemLocation> _locations = new(StringComparer.Ordinal);

    private PlanState()
    {
    }

    public IReadOnlyList<string> RegionOrder => _regionOrder;

    public static bool TryBuild(
        StashSnapshot snapshot,
        List<Diagnostic> diagnostics,
        out PlanState? state)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var candidate = new PlanState();
        if (snapshot.Regions is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "invalid-snapshot",
                "Snapshot regions are missing."));
            state = null;
            return false;
        }

        foreach (var region in snapshot.Regions)
        {
            if (region is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "invalid-region",
                    "Snapshot contains a null region."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(region.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-region-id",
                    "A storage region has no id."));
                continue;
            }

            if (candidate._regions.ContainsKey(region.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-region-id",
                    $"Storage region '{region.Id}' appears more than once."));
                continue;
            }

            if (region.Columns <= 0 || region.Rows <= 0)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "invalid-region-size",
                    $"Region '{region.Id}' must have positive dimensions.",
                    RegionId: region.Id));
                continue;
            }

            int capacity;
            try
            {
                capacity = checked(region.Columns * region.Rows);
            }
            catch (OverflowException)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "region-too-large",
                    $"Region '{region.Id}' is too large to model.",
                    RegionId: region.Id));
                continue;
            }

            var regionState = new RegionState(region.Id, region.Tier, region.Columns, region.Rows, capacity);
            candidate._regions.Add(region.Id, regionState);
            candidate._regionOrder.Add(region.Id);

            foreach (var entry in region.Items)
            {
                if (entry is null || entry.Item is null)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "invalid-item",
                        $"Region '{region.Id}' contains a null item.",
                        RegionId: region.Id));
                    continue;
                }

                var item = entry.Item;
                if (string.IsNullOrWhiteSpace(item.Id))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "missing-item-id",
                        $"Region '{region.Id}' contains an item without an id.",
                        RegionId: region.Id));
                    continue;
                }

                if (candidate._items.ContainsKey(item.Id))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "duplicate-item-id",
                        $"Item id '{item.Id}' appears more than once.",
                        item.Id,
                        region.Id));
                    continue;
                }

                if (entry.Cell.Column >= region.Columns || entry.Cell.Row >= region.Rows)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "item-outside-region",
                        $"Item '{item.Id}' has a cell outside region '{region.Id}'.",
                        item.Id,
                        region.Id));
                    continue;
                }

                if (!regionState.TryAdd(entry.Cell, item.Id))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "cell-conflict",
                        $"More than one item is present at {entry.Cell} in region '{region.Id}'.",
                        item.Id,
                        region.Id));
                    continue;
                }

                if (item.Map is not null && item.Map.Tier != region.Tier)
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "item-region-tier-mismatch",
                        $"Item '{item.Id}' is tier {item.Map.Tier} but region '{region.Id}' is tier {region.Tier}.",
                        item.Id,
                        region.Id));
                }

                candidate._items.Add(item.Id, item);
                candidate._locations.Add(item.Id, new ItemLocation(region.Id, entry.Cell));
            }
        }

        state = diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            ? null
            : candidate;
        return state is not null;
    }

    public RegionState? FindRegionState(string regionId) =>
        _regions.TryGetValue(regionId, out var region) ? region : null;

    public ItemLocation GetLocation(string itemId) => _locations[itemId];

    public IEnumerable<StoredItem> EnumerateItemsInRegion(string regionId)
    {
        var region = _regions[regionId];
        foreach (var cell in region.Occupied.Keys.OrderBy(cell => cell))
        {
            yield return _items[region.Occupied[cell]];
        }
    }

    public bool ApplyMove(MoveStep step, List<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (!_items.TryGetValue(step.ItemId, out var item))
        {
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "unknown-item",
                $"Plan refers to item '{step.ItemId}', which is not in the snapshot.",
                step.ItemId));
            return false;
        }

        if (!string.Equals(item.Fingerprint, step.Fingerprint, StringComparison.Ordinal))
        {
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "fingerprint-mismatch",
                $"Item '{step.ItemId}' does not have the fingerprint recorded in the step.",
                step.ItemId,
                step.From.RegionId));
            return false;
        }

        var current = _locations[step.ItemId];
        if (current != step.From)
        {
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "move-source-mismatch",
                $"Item '{step.ItemId}' is at {current.RegionId}{current.Cell}, not {step.From.RegionId}{step.From.Cell}.",
                step.ItemId,
                step.From.RegionId));
            return false;
        }

        if (!_regions.TryGetValue(step.To.RegionId, out var destination))
        {
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-destination-region",
                $"Destination region '{step.To.RegionId}' does not exist.",
                step.ItemId,
                step.To.RegionId));
            return false;
        }

        if (step.To.Cell.Column >= destination.Columns || step.To.Cell.Row >= destination.Rows)
        {
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "move-outside-region",
                $"Destination {step.To.Cell} is outside region '{step.To.RegionId}'.",
                step.ItemId,
                step.To.RegionId));
            return false;
        }

        var source = _regions[step.From.RegionId];
        if (!source.TryRemove(step.From.Cell, step.ItemId))
        {
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "move-source-empty",
                $"Region '{step.From.RegionId}' does not contain item '{step.ItemId}' at {step.From.Cell}.",
                step.ItemId,
                step.From.RegionId));
            return false;
        }

        if (!destination.TryAdd(step.To.Cell, step.ItemId))
        {
            source.TryAdd(step.From.Cell, step.ItemId);
            diagnostics?.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "destination-occupied",
                $"Region '{step.To.RegionId}' already has an item at {step.To.Cell}.",
                step.ItemId,
                step.To.RegionId));
            return false;
        }

        _locations[step.ItemId] = step.To;
        return true;
    }

    public StashSnapshot ToSnapshot()
    {
        var regions = new List<StorageRegion>(_regionOrder.Count);
        foreach (var regionId in _regionOrder)
        {
            var region = _regions[regionId];
            var items = region.Occupied
                .OrderBy(pair => pair.Key)
                .Select(pair => new StoredItemAtCell(_items[pair.Value], pair.Key))
                .ToArray();
            regions.Add(new StorageRegion(
                region.Id,
                region.Tier,
                region.Columns,
                region.Rows,
                items));
        }

        return new StashSnapshot(regions);
    }

    internal sealed class RegionState
    {
        public RegionState(
            string id,
            int tier,
            int columns,
            int rows,
            int capacity)
        {
            Id = id;
            Tier = tier;
            Columns = columns;
            Rows = rows;
            Capacity = capacity;
        }

        public string Id { get; }

        public int Tier { get; }

        public int Columns { get; }

        public int Rows { get; }

        public int Capacity { get; }

        public Dictionary<GridCell, string> Occupied { get; } = [];

        public bool TryAdd(GridCell cell, string itemId) =>
            Occupied.TryAdd(cell, itemId);

        public bool TryRemove(GridCell cell, string itemId)
        {
            if (!Occupied.TryGetValue(cell, out var occupant) ||
                !string.Equals(occupant, itemId, StringComparison.Ordinal))
            {
                return false;
            }

            Occupied.Remove(cell);
            return true;
        }

        public GridCell? FirstEmptyCell()
        {
            for (var row = 0; row < Rows; row++)
            {
                for (var column = 0; column < Columns; column++)
                {
                    var cell = new GridCell(column, row);
                    if (!Occupied.ContainsKey(cell))
                    {
                        return cell;
                    }
                }
            }

            return null;
        }
    }
}
