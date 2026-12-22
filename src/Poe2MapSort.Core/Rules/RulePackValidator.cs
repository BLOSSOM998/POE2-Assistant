using Poe2MapSort.Core.Parsing;

namespace Poe2MapSort.Core.Rules;

public static class RulePackValidator
{
    public static IReadOnlyList<Diagnostic> Validate(RulePack pack) =>
        ValidateCore(pack);

    /// <summary>
    /// Structural validation plus checks that every referenced affix id exists in the
    /// locale catalog and that both files declare the same locale.
    /// </summary>
    public static IReadOnlyList<Diagnostic> Validate(RulePack pack, LocaleDefinition locale)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(locale);

        var diagnostics = ValidateCore(pack).ToList();
        if (!string.Equals(pack.Locale, locale.Locale, StringComparison.Ordinal))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "locale-mismatch",
                $"Rule pack locale '{pack.Locale}' does not match catalog locale '{locale.Locale}'."));
        }

        var affixIds = locale.Affixes
            .Select(definition => definition.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var group in pack.Groups)
        {
            foreach (var condition in group.Match.Conditions)
            {
                if (!affixIds.Contains(condition.AffixId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "unknown-condition-affix",
                        $"Group '{group.Id}' refers to affix '{condition.AffixId}', which is not in the locale catalog."));
                }
            }

            foreach (var sort in group.Sort)
            {
                if (!affixIds.Contains(sort.AffixId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "unknown-sort-affix",
                        $"Group '{group.Id}' sorts by affix '{sort.AffixId}', which is not in the locale catalog."));
                }
            }
        }

        return diagnostics;
    }

    private static IReadOnlyList<Diagnostic> ValidateCore(RulePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        var diagnostics = new List<Diagnostic>();
        if (pack.SchemaVersion != 1)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "unsupported-rule-schema",
                $"Rule schema version {pack.SchemaVersion} is not supported. Expected version 1."));
        }

        if (string.IsNullOrWhiteSpace(pack.Locale))
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-locale",
                "Rule pack locale is required."));
        }

        var groupIds = new HashSet<string>(StringComparer.Ordinal);
        var groupQueryReferences = new List<(string GroupId, string QueryId)>();
        for (var index = 0; index < pack.Groups.Count; index++)
        {
            var group = pack.Groups[index];
            if (!string.IsNullOrWhiteSpace(group.QueryId))
            {
                groupQueryReferences.Add((group.Id, group.QueryId));
            }

            if (string.IsNullOrWhiteSpace(group.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-group-id",
                    $"Group at index {index} has no id."));
            }
            else if (!groupIds.Add(group.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-group-id",
                    $"Group id '{group.Id}' is used more than once."));
            }

            if (group.Match is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-match",
                    $"Group '{group.Id}' has no match specification."));
            }
            else
            {
                if (!Enum.IsDefined(group.Match.Mode))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "invalid-match-mode",
                        $"Group '{group.Id}' has an invalid match mode."));
                }

                foreach (var condition in group.Match.Conditions)
                {
                    if (string.IsNullOrWhiteSpace(condition.AffixId))
                    {
                        diagnostics.Add(new Diagnostic(
                            DiagnosticSeverity.Error,
                            "missing-condition-affix",
                            $"Group '{group.Id}' has a condition without an affix id."));
                    }

                    if (!Enum.IsDefined(condition.Op))
                    {
                        diagnostics.Add(new Diagnostic(
                            DiagnosticSeverity.Error,
                            "invalid-comparison",
                            $"Group '{group.Id}' has an invalid comparison operator."));
                    }
                }
            }

            if (group.Action == GroupAction.Move && string.IsNullOrWhiteSpace(group.TargetRegionId))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-target-region",
                    $"Move group '{group.Id}' must name a target region."));
            }

            if (group.Action == GroupAction.Leave && !string.IsNullOrWhiteSpace(group.TargetRegionId))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Warning,
                    "ignored-target-region",
                    $"Leave group '{group.Id}' names a target region that will be ignored."));
            }

            var sortIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in group.Sort)
            {
                if (string.IsNullOrWhiteSpace(key.AffixId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "missing-sort-affix",
                        $"Group '{group.Id}' has a sort key without an affix id."));
                }
                else if (!sortIds.Add(key.AffixId))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "duplicate-sort-affix",
                        $"Group '{group.Id}' lists affix '{key.AffixId}' more than once in its sort keys."));
                }

                if (!Enum.IsDefined(key.Direction))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "invalid-sort-direction",
                        $"Group '{group.Id}' has an invalid sort direction."));
                }

                if (!Enum.IsDefined(key.Selection))
                {
                    diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Error,
                        "invalid-affix-selection",
                        $"Group '{group.Id}' has an invalid affix selection."));
                }
            }
        }

        var queryIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var query in pack.Queries)
        {
            if (string.IsNullOrWhiteSpace(query.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-id",
                    "A search preset has no id."));
            }
            else if (!queryIds.Add(query.Id))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "duplicate-query-id",
                    $"Search preset id '{query.Id}' is used more than once."));
            }

            if (query.Pattern is null)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-pattern",
                    $"Search preset '{query.Id}' has no pattern."));
            }
        }

        foreach (var (groupId, queryId) in groupQueryReferences)
        {
            if (!queryIds.Contains(queryId))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Error,
                    "missing-query-reference",
                    $"Group '{groupId}' refers to search preset '{queryId}', which does not exist."));
            }
        }

        return diagnostics;
    }
}
