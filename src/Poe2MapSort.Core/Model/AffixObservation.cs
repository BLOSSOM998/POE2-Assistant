namespace Poe2MapSort.Core.Model;

/// <summary>
/// One numeric value found on an item. An affix may produce several observations when a
/// localized line contains more than one number or several lines belong to the same group.
/// </summary>
public sealed record AffixObservation(
    string AffixId,
    decimal Value,
    string Unit,
    string RawLine);
