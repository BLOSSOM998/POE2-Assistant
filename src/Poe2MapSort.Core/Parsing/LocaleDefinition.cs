using System.Text.Json.Serialization;
using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Parsing;

/// <summary>
/// Data that maps localized tooltip lines to canonical affix ids and values. Game updates
/// should change this data, not parser code.
/// </summary>
public sealed record LocaleDefinition(
    [property: JsonRequired] string Locale,
    [property: JsonRequired] string KindPattern,
    [property: JsonRequired] string TierPattern,
    [property: JsonRequired] string RarityPattern,
    string? UnidentifiedPattern,
    [property: JsonRequired] IReadOnlyList<MapClassDefinition> MapClasses,
    [property: JsonRequired] IReadOnlyList<RarityLabelDefinition> RarityLabels,
    [property: JsonRequired] IReadOnlyList<string> IgnoredPatterns,
    [property: JsonRequired] IReadOnlyList<AffixDefinition> Affixes);

public sealed record MapClassDefinition(
    [property: JsonRequired] string Id,
    [property: JsonRequired] IReadOnlyList<string> Labels);

public sealed record RarityLabelDefinition(
    [property: JsonRequired] string Label,
    [property: JsonRequired] MapRarity Rarity);

/// <summary>
/// All patterns of an affix must capture exactly one number in the named group "value".
/// Unit is metadata for diagnostics and sort semantics; it is not parsed from the line.
/// </summary>
public sealed record AffixDefinition(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Unit,
    [property: JsonRequired] IReadOnlyList<string> Patterns);
