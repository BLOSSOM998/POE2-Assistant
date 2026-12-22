using System.Text.Json.Serialization;

namespace Poe2MapSort.Core.Rules;

public enum ComparisonOperator
{
    Gte,
    Gt,
    Lte,
    Lt,
    Eq
}

public enum MatchMode
{
    All,
    Any
}

public enum GroupAction
{
    Move,
    Leave
}

public enum SortDirection
{
    Ascending,
    Descending
}

/// <summary>
/// Required when an item has several observations for the same affix id. There is no
/// implicit "first value" or "largest value" rule.
/// </summary>
public enum AffixSelection
{
    Highest,
    Lowest,
    Only
}

public sealed record AffixCondition(
    [property: JsonRequired] string AffixId,
    [property: JsonRequired] ComparisonOperator Op,
    [property: JsonRequired] decimal Value);

public sealed record MatchSpec(
    [property: JsonRequired] MatchMode Mode,
    [property: JsonRequired] IReadOnlyList<AffixCondition> Conditions);

public sealed record SortKey(
    [property: JsonRequired] string AffixId,
    [property: JsonRequired] SortDirection Direction,
    [property: JsonRequired] AffixSelection Selection);

public sealed record RuleGroup(
    [property: JsonRequired] string Id,
    [property: JsonRequired] MatchSpec Match,
    [property: JsonRequired] GroupAction Action,
    string? TargetRegionId,
    [property: JsonRequired] IReadOnlyList<SortKey> Sort,
    string? QueryId = null);

public sealed record SearchPreset(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Pattern);

/// <summary>
/// Ordered groups: the first matching group wins. Search patterns are preserved verbatim and
/// are deliberately separate from the structured match conditions.
/// </summary>
public sealed record RulePack(
    [property: JsonRequired] int SchemaVersion,
    [property: JsonRequired] string Locale,
    [property: JsonRequired] IReadOnlyList<RuleGroup> Groups,
    [property: JsonRequired] IReadOnlyList<SearchPreset> Queries);
