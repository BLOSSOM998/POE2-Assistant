namespace Poe2MapSort.Core.Model;

/// <summary>
/// Point-in-time view of all regions involved in an operation. This is an input to planning;
/// it is not a promise that the game state will still match when execution starts.
/// </summary>
public sealed record StashSnapshot(
    IReadOnlyList<StorageRegion> Regions)
{
    public StorageRegion? FindRegion(string id) =>
        Regions.FirstOrDefault(region => string.Equals(region.Id, id, StringComparison.Ordinal));
}
