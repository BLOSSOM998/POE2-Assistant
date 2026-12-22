namespace Poe2MapSort.Core.Model;

/// <summary>
/// A rectangular, tier-specific storage region such as one map-stash sub-tab. The model is
/// logical: it describes slots and contents, not screen coordinates or input recipes.
/// </summary>
public sealed record StorageRegion(
    string Id,
    int Tier,
    int Columns,
    int Rows,
    IReadOnlyList<StoredItemAtCell> Items)
{
    public int Capacity => checked(Columns * Rows);
}

public sealed record StoredItemAtCell(
    StoredItem Item,
    GridCell Cell);
