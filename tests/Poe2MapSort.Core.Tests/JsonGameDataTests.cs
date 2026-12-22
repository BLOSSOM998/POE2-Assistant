using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Rules;
using Poe2MapSort.Core.Serialization;

namespace Poe2MapSort.Core.Tests;

public sealed class JsonGameDataTests
{
    private static string SamplesDirectory =>
        Path.Combine(AppContext.BaseDirectory, "samples");

    [Fact]
    public void SampleFiles_LoadStrictlyAndProduceUsableParserData()
    {
        var locale = JsonGameData.ReadLocale(
            Path.Combine(SamplesDirectory, "demo.locale.json"));
        var pack = JsonGameData.ReadRulePack(
            Path.Combine(SamplesDirectory, "rules.json"));

        Assert.Equal("zh-TW-demo", locale.Locale);
        Assert.Equal("high-rarity", pack.Groups[0].Id);
        Assert.Equal(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m), pack.Groups[0].Match.Conditions[0]);
        Assert.Equal("q-high-rarity", pack.Groups[0].QueryId);
        Assert.Equal("物品稀有度.*[3-9][0-9]%", pack.Queries[0].Pattern);
        Assert.DoesNotContain(
            RulePackValidator.Validate(pack),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        var parser = new ItemTextParser(locale);
        var result = parser.Parse(
            "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n物品稀有度: +35%\n怪物群大小: +25%");

        Assert.True(result.IsAutoManageable);
        Assert.Equal(MapRarity.Rare, result.Map!.Rarity);
        Assert.Equal(35m, Assert.Single(result.Map.Affixes, affix => affix.AffixId == "item_rarity").Value);
    }

    [Fact]
    public void ReadRulePack_RejectsUnknownFieldsInsteadOfIgnoringTypos()
    {
        var path = Path.Combine(Path.GetTempPath(), $"poe2-rules-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(
                path,
                """
                {
                  "schemaVersion": 1,
                  "locale": "zh-TW-demo",
                  "groups": [],
                  "queries": [],
                  "surprise": true
                }
                """);

            var exception = Assert.Throws<InvalidDataException>(() => JsonGameData.ReadRulePack(path));
            Assert.Contains("surprise", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadRulePack_RequiresExplicitSelectionAndThresholdInsteadOfUsingDefaults()
    {
        var missingSelection = Path.Combine(Path.GetTempPath(), $"poe2-rules-{Guid.NewGuid():N}.json");
        var missingThreshold = Path.Combine(Path.GetTempPath(), $"poe2-rules-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(
                missingSelection,
                """
                {
                  "schemaVersion": 1,
                  "locale": "zh-TW-demo",
                  "groups": [
                    {
                      "id": "sort",
                      "match": { "mode": "all", "conditions": [] },
                      "action": "move",
                      "targetRegionId": "a",
                      "sort": [{ "affixId": "item_rarity", "direction": "descending" }]
                    }
                  ],
                  "queries": []
                }
                """);
            File.WriteAllText(
                missingThreshold,
                """
                {
                  "schemaVersion": 1,
                  "locale": "zh-TW-demo",
                  "groups": [
                    {
                      "id": "match",
                      "match": {
                        "mode": "all",
                        "conditions": [{ "affixId": "item_rarity", "op": "gte" }]
                      },
                      "action": "move",
                      "targetRegionId": "a",
                      "sort": []
                    }
                  ],
                  "queries": []
                }
                """);

            Assert.Throws<InvalidDataException>(() => JsonGameData.ReadRulePack(missingSelection));
            Assert.Throws<InvalidDataException>(() => JsonGameData.ReadRulePack(missingThreshold));
        }
        finally
        {
            File.Delete(missingSelection);
            File.Delete(missingThreshold);
        }
    }

    [Fact]
    public void ReadRulePack_RejectsUnknownEnumValues()
    {
        var path = Path.Combine(Path.GetTempPath(), $"poe2-rules-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(
                path,
                """
                {
                  "schemaVersion": 1,
                  "locale": "zh-TW-demo",
                  "groups": [
                    {
                      "id": "bad",
                      "match": { "mode": "sometimes", "conditions": [] },
                      "action": "move",
                      "targetRegionId": "a",
                      "sort": []
                    }
                  ],
                  "queries": []
                }
                """);

            Assert.Throws<InvalidDataException>(() => JsonGameData.ReadRulePack(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
