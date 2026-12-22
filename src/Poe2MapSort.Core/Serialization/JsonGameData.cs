using System.Text.Json;
using System.Text.Json.Serialization;
using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Rules;
using Poe2MapSort.Core.Weighted;

namespace Poe2MapSort.Core.Serialization;

/// <summary>
/// Strict JSON readers for the data that is intended to be edited by a user. Unknown fields
/// are rejected so a typo in a rule or locale file cannot silently change behavior.
/// </summary>
public static class JsonGameData
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    public static RulePack ReadRulePack(string path)
    {
        var pack = Deserialize<RulePack>(path);
        if (pack.Groups is null)
        {
            throw new InvalidDataException("Rule pack is missing the required 'groups' array.");
        }

        return pack with
        {
            Queries = pack.Queries ?? []
        };
    }

    public static WeightedCriteriaPolicy ReadWeightedPolicy(string path)
    {
        var policy = Deserialize<WeightedCriteriaPolicy>(path);
        if (policy.Criteria is null || policy.Layouts is null || policy.Queries is null)
        {
            throw new InvalidDataException(
                "Weighted policy must include 'criteria', 'layouts', and 'queries' arrays.");
        }

        return policy;
    }

    public static LocaleDefinition ReadLocale(string path)
    {
        var locale = Deserialize<LocaleDefinition>(path);
        if (locale.MapClasses is null ||
            locale.RarityLabels is null ||
            locale.Affixes is null)
        {
            throw new InvalidDataException(
                "Locale file must include 'mapClasses', 'rarityLabels', and 'affixes' arrays.");
        }

        return locale with
        {
            IgnoredPatterns = locale.IgnoredPatterns ?? []
        };
    }

    private static T Deserialize<T>(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A file path is required.", nameof(path));
        }

        var file = new FileInfo(path);
        if (!file.Exists)
        {
            throw new FileNotFoundException($"File '{path}' was not found.", path);
        }

        if (file.Length > 4 * 1024 * 1024)
        {
            throw new InvalidDataException($"File '{path}' is larger than the 4 MiB configuration limit.");
        }

        try
        {
            using var stream = File.OpenRead(path);
            var value = JsonSerializer.Deserialize<T>(stream, Options);
            return value ?? throw new InvalidDataException($"File '{path}' contains no JSON object.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Invalid JSON in '{path}': {exception.Message}", exception);
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
