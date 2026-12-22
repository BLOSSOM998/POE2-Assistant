using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Parsing;

public sealed record ParsedTooltip(
    string Fingerprint,
    MapRecord? Map,
    IReadOnlyList<ParseIssue> Issues)
{
    /// <summary>
    /// Only fully parsed, identified maps may be moved by an automated plan.
    /// </summary>
    public bool IsAutoManageable =>
        Map is { IsParseComplete: true, IsUnidentified: false } &&
        Issues.Count == 0;
}

public sealed record ParseIssue(
    string Code,
    string Message,
    string? Line = null);
