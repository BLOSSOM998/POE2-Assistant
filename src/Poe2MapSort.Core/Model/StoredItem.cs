namespace Poe2MapSort.Core.Model;

/// <summary>
/// An item captured at a point in time. <see cref="Fingerprint"/> is the normalized tooltip
/// hash used to verify a physical item before moving it. Id is local to a snapshot and is
/// never treated as a stable in-game identity.
/// </summary>
public sealed record StoredItem(
    string Id,
    string Fingerprint,
    MapRecord? Map);
