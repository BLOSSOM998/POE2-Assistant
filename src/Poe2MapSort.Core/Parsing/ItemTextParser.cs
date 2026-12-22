using System.Globalization;
using System.Text.RegularExpressions;
using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Parsing;

/// <summary>
/// Parses copied game tooltips using an explicit, versioned locale definition. It does not
/// infer unknown affixes: every unparsed line makes the record incomplete and therefore
/// ineligible for automatic movement.
/// </summary>
public sealed class ItemTextParser
{
    private const string ValueGroupName = "value";
    private static readonly TimeSpan DefaultRegexTimeout = TimeSpan.FromMilliseconds(250);

    private readonly Regex _kindPattern;
    private readonly Regex _tierPattern;
    private readonly Regex _rarityPattern;
    private readonly Regex? _unidentifiedPattern;
    private readonly IReadOnlyDictionary<string, string> _classByLabel;
    private readonly IReadOnlyDictionary<string, MapRarity> _rarityByLabel;
    private readonly IReadOnlyList<CompiledAffix> _affixes;
    private readonly IReadOnlyList<Regex> _ignoredPatterns;

    public ItemTextParser(
        LocaleDefinition definition,
        TimeSpan? regexTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var timeout = regexTimeout ?? DefaultRegexTimeout;
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(regexTimeout), "Regex timeout must be positive.");
        }

        if (string.IsNullOrWhiteSpace(definition.Locale))
        {
            throw new ArgumentException("Locale must be set.", nameof(definition));
        }

        _kindPattern = CompileWithValueGroup(definition.KindPattern, "kind", timeout);
        _tierPattern = CompileWithValueGroup(definition.TierPattern, "tier", timeout);
        _rarityPattern = CompileWithValueGroup(definition.RarityPattern, "rarity", timeout);
        _unidentifiedPattern = string.IsNullOrWhiteSpace(definition.UnidentifiedPattern)
            ? null
            : Compile(definition.UnidentifiedPattern, "unidentified", timeout);

        _classByLabel = BuildClassLookup(definition.MapClasses);
        _rarityByLabel = BuildRarityLookup(definition.RarityLabels);
        _affixes = BuildAffixLookup(definition.Affixes, timeout);
        _ignoredPatterns = (definition.IgnoredPatterns ?? [])
            .Select((pattern, index) => Compile(pattern, $"ignored[{index}]", timeout))
            .ToArray();
    }

    public ParsedTooltip Parse(string tooltipText)
    {
        ArgumentNullException.ThrowIfNull(tooltipText);

        var lines = TextNormalizer.SplitAndNormalizeLines(tooltipText);
        var fingerprint = TextNormalizer.Fingerprint(lines);
        var issues = new List<ParseIssue>();
        var affixes = new List<AffixObservation>();
        var unparsedLines = new List<string>();

        string? kindLabel = null;
        int? tier = null;
        MapRarity? rarity = null;
        var isUnidentified = false;

        try
        {
            foreach (var line in lines)
            {
                var consumed = false;

                if (TryCaptureHeader(_kindPattern, line, out var capturedKind))
                {
                    consumed = true;
                    if (kindLabel is not null)
                    {
                        issues.Add(new ParseIssue(
                            "duplicate-kind",
                            "Multiple item-kind lines were found.",
                            line));
                    }
                    else
                    {
                        kindLabel = capturedKind;
                    }
                }

                if (TryCaptureHeader(_tierPattern, line, out var capturedTier))
                {
                    consumed = true;
                    if (!int.TryParse(capturedTier, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedTier))
                    {
                        issues.Add(new ParseIssue(
                            "invalid-tier",
                            "The item tier is not a valid integer.",
                            line));
                    }
                    else if (tier is not null)
                    {
                        issues.Add(new ParseIssue(
                            "duplicate-tier",
                            "Multiple item-tier lines were found.",
                            line));
                    }
                    else
                    {
                        tier = parsedTier;
                    }
                }

                if (TryCaptureHeader(_rarityPattern, line, out var capturedRarity))
                {
                    consumed = true;
                    if (!_rarityByLabel.TryGetValue(capturedRarity, out var parsedRarity))
                    {
                        issues.Add(new ParseIssue(
                            "unknown-rarity-label",
                            $"Rarity label '{capturedRarity}' is not present in the locale definition.",
                            line));
                    }
                    else if (rarity is not null)
                    {
                        issues.Add(new ParseIssue(
                            "duplicate-rarity",
                            "Multiple rarity lines were found.",
                            line));
                    }
                    else
                    {
                        rarity = parsedRarity;
                    }
                }

                if (_unidentifiedPattern is not null && _unidentifiedPattern.IsMatch(line))
                {
                    consumed = true;
                    isUnidentified = true;
                }

                var lineAffixes = MatchAffixes(line, issues);
                if (lineAffixes.Count > 0)
                {
                    consumed = true;
                    affixes.AddRange(lineAffixes);
                }

                if (!consumed && _ignoredPatterns.Any(pattern => pattern.IsMatch(line)))
                {
                    consumed = true;
                }

                if (!consumed)
                {
                    unparsedLines.Add(line);
                    issues.Add(new ParseIssue(
                        "unparsed-line",
                        "The line did not match any header, affix, or ignored-line pattern.",
                        line));
                }
            }
        }
        catch (RegexMatchTimeoutException exception)
        {
            issues.Add(new ParseIssue(
                "regex-timeout",
                $"A locale pattern timed out while matching '{exception.Input}'."));
            return new ParsedTooltip(fingerprint, null, issues);
        }

        if (kindLabel is null)
        {
            issues.Add(new ParseIssue("missing-kind", "No item-kind line was found."));
        }
        else if (!_classByLabel.TryGetValue(kindLabel, out var classId))
        {
            issues.Add(new ParseIssue(
                "unsupported-class",
                $"Item kind '{kindLabel}' is not configured as a map class."));
            kindLabel = null;
        }

        if (tier is null)
        {
            issues.Add(new ParseIssue("missing-tier", "No valid item-tier line was found."));
        }

        if (rarity is null)
        {
            issues.Add(new ParseIssue("missing-rarity", "No valid rarity line was found."));
        }

        if (kindLabel is null || tier is null)
        {
            return new ParsedTooltip(fingerprint, null, issues);
        }

        var map = new MapRecord(
            _classByLabel[kindLabel],
            tier.Value,
            rarity ?? MapRarity.Unknown,
            isUnidentified,
            IsParseComplete: issues.Count == 0,
            affixes,
            unparsedLines);

        return new ParsedTooltip(fingerprint, map, issues);
    }

    private List<AffixObservation> MatchAffixes(string line, List<ParseIssue> issues)
    {
        var matches = new Dictionary<string, AffixObservation>(StringComparer.Ordinal);
        var matchedAffixIds = new HashSet<string>(StringComparer.Ordinal);
        var matchedValueWasInvalid = false;

        foreach (var affix in _affixes)
        {
            foreach (var pattern in affix.Patterns)
            {
                var match = pattern.Regex.Match(line);
                if (!match.Success)
                {
                    continue;
                }

                matchedAffixIds.Add(affix.Definition.Id);
                var capturedValue = match.Groups[ValueGroupName].Value.Trim();
                if (!decimal.TryParse(
                        capturedValue,
                        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,
                        out var value))
                {
                    matchedValueWasInvalid = true;
                    issues.Add(new ParseIssue(
                        "invalid-number",
                        $"Affix '{affix.Definition.Id}' captured a non-numeric value '{capturedValue}'.",
                        line));
                    continue;
                }

                var observation = new AffixObservation(
                    affix.Definition.Id,
                    value,
                    affix.Definition.Unit,
                    line);
                matches.TryAdd(observationKey(observation), observation);
            }
        }

        if (matchedAffixIds.Count > 1)
        {
            issues.Add(new ParseIssue(
                "ambiguous-affix-line",
                $"One line matched several affix ids: {string.Join(", ", matchedAffixIds.Order(StringComparer.Ordinal))}.",
                line));
        }

        if (matchedAffixIds.Count > 0 && matchedValueWasInvalid && matches.Count == 0)
        {
            // The issue list already marks this record incomplete. No observation is fabricated.
        }

        return matches.Values.ToList();

        static string observationKey(AffixObservation observation) =>
            $"{observation.AffixId}\u001f{observation.Value.ToString(CultureInfo.InvariantCulture)}\u001f{observation.Unit}";
    }

    private static bool TryCaptureHeader(Regex pattern, string line, out string value)
    {
        var match = pattern.Match(line);
        if (match.Success)
        {
            value = match.Groups[ValueGroupName].Value.Trim();
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static Dictionary<string, string> BuildClassLookup(IReadOnlyList<MapClassDefinition> definitions)
    {
        var lookup = new Dictionary<string, string>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Id))
            {
                throw new ArgumentException("A map class id cannot be empty.");
            }

            if (!ids.Add(definition.Id))
            {
                throw new ArgumentException($"Duplicate map class id '{definition.Id}'.");
            }

            if (definition.Labels.Count == 0)
            {
                throw new ArgumentException($"Map class '{definition.Id}' has no labels.");
            }

            foreach (var label in definition.Labels)
            {
                var normalized = TextNormalizer.NormalizeLine(label);
                if (normalized.Length == 0)
                {
                    throw new ArgumentException($"Map class '{definition.Id}' has an empty label.");
                }

                if (!lookup.TryAdd(normalized, definition.Id))
                {
                    throw new ArgumentException($"Map class label '{normalized}' is used more than once.");
                }
            }
        }

        return lookup;
    }

    private static Dictionary<string, MapRarity> BuildRarityLookup(IReadOnlyList<RarityLabelDefinition> definitions)
    {
        var lookup = new Dictionary<string, MapRarity>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (definition.Rarity == MapRarity.Unknown)
            {
                throw new ArgumentException("Rarity labels must map to a known rarity.");
            }

            var normalized = TextNormalizer.NormalizeLine(definition.Label);
            if (normalized.Length == 0)
            {
                throw new ArgumentException("A rarity label cannot be empty.");
            }

            if (!lookup.TryAdd(normalized, definition.Rarity))
            {
                throw new ArgumentException($"Rarity label '{normalized}' is used more than once.");
            }
        }

        return lookup;
    }

    private static IReadOnlyList<CompiledAffix> BuildAffixLookup(
        IReadOnlyList<AffixDefinition> definitions,
        TimeSpan timeout)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<CompiledAffix>(definitions.Count);

        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Id))
            {
                throw new ArgumentException("An affix id cannot be empty.");
            }

            if (!ids.Add(definition.Id))
            {
                throw new ArgumentException($"Duplicate affix id '{definition.Id}'.");
            }

            if (definition.Patterns.Count == 0)
            {
                throw new ArgumentException($"Affix '{definition.Id}' has no patterns.");
            }

            var patterns = definition.Patterns
                .Select((pattern, index) =>
                    new CompiledPattern(
                        CompileWithValueGroup(pattern, $"affix '{definition.Id}' pattern [{index}]", timeout),
                        pattern))
                .ToArray();

            result.Add(new CompiledAffix(definition, patterns));
        }

        return result;
    }

    private static Regex CompileWithValueGroup(string pattern, string name, TimeSpan timeout)
    {
        var regex = Compile(pattern, name, timeout);
        if (regex.GroupNumberFromName(ValueGroupName) < 0)
        {
            throw new ArgumentException(
                $"Pattern '{name}' must contain a named capture group '{ValueGroupName}'.");
        }

        return regex;
    }

    private static Regex Compile(string pattern, string name, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            throw new ArgumentException($"Pattern '{name}' cannot be empty.");
        }

        try
        {
            return new Regex(pattern, RegexOptions.CultureInvariant, timeout);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException($"Invalid regex for '{name}': {exception.Message}", exception);
        }
    }

    private sealed record CompiledPattern(Regex Regex, string Source);

    private sealed record CompiledAffix(
        AffixDefinition Definition,
        IReadOnlyList<CompiledPattern> Patterns);
}
