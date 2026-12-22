using System.Text.Json.Serialization;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Weighted;

/// <summary>
/// One independent hit criterion. A value at or above Threshold counts as one hit. When the
/// criterion is hit it contributes value / Threshold to the map's score.
/// </summary>
public sealed record WeightedCriterion(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string AffixId,
    [property: JsonRequired] decimal Threshold,
    [property: JsonRequired] AffixSelection Selection,
    string? QueryId = null);

public sealed record WeightedPageTarget(
    [property: JsonRequired] int HitCount,
    [property: JsonRequired] string RegionId);

public sealed record WeightedTierLayout(
    [property: JsonRequired] int Tier,
    [property: JsonRequired] IReadOnlyList<WeightedPageTarget> Targets);

/// <summary>
/// A policy with independent numeric criteria, hit-count tiers, and search-only regex
/// presets. Search regexes are intentionally not used to decide hits or scores.
/// </summary>
public sealed record WeightedCriteriaPolicy(
    [property: JsonRequired] int SchemaVersion,
    [property: JsonRequired] string Locale,
    [property: JsonRequired] IReadOnlyList<WeightedCriterion> Criteria,
    [property: JsonRequired] IReadOnlyList<WeightedTierLayout> Layouts,
    [property: JsonRequired] IReadOnlyList<SearchPreset> Queries);
