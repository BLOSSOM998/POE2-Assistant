namespace Poe2MapSort.Core.Model;

/// <summary>
/// Parsed facts about a map item. Parse completeness is separate from item identity: an
/// incomplete record is retained for display and occupancy, but must not be auto-moved.
/// </summary>
public sealed record MapRecord(
    string ClassId,
    int Tier,
    MapRarity Rarity,
    bool IsUnidentified,
    bool IsParseComplete,
    IReadOnlyList<AffixObservation> Affixes,
    IReadOnlyList<string> UnparsedLines);
