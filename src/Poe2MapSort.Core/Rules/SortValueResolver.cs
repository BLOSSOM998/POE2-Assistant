using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Rules;

public sealed record SortValueResolution(
    bool Success,
    decimal Value,
    string? Error);

public static class SortValueResolver
{
    public static SortValueResolution Resolve(MapRecord map, SortKey key)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(key);

        var observations = map.Affixes
            .Where(observation => string.Equals(observation.AffixId, key.AffixId, StringComparison.Ordinal))
            .ToList();

        if (observations.Count == 0)
        {
            return new SortValueResolution(
                false,
                0m,
                $"Map '{map.ClassId}' tier {map.Tier} has no observation for sort affix '{key.AffixId}'.");
        }

        return key.Selection switch
        {
            AffixSelection.Highest => new SortValueResolution(
                true,
                observations.Max(observation => observation.Value),
                null),
            AffixSelection.Lowest => new SortValueResolution(
                true,
                observations.Min(observation => observation.Value),
                null),
            AffixSelection.Only when observations.Count == 1 => new SortValueResolution(
                true,
                observations[0].Value,
                null),
            AffixSelection.Only => new SortValueResolution(
                false,
                0m,
                $"Sort affix '{key.AffixId}' has {observations.Count} observations but selection is 'Only'."),
            _ => throw new ArgumentOutOfRangeException(nameof(key.Selection), key.Selection, null)
        };
    }
}
