using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Tests;

public sealed class RuleEngineTests
{
    [Fact]
    public void FindMatches_ReturnsAllMatchesInRuleOrder()
    {
        var map = TestFixtures.Item(
            "item-1",
            affixLines: ["物品稀有度: +35%", "怪物群大小: +25%"]);
        var highRarity = TestFixtures.Move(
            "high-rarity",
            TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
            "target");
        var fallback = TestFixtures.Leave("fallback", TestFixtures.Always());
        var pack = TestFixtures.Pack(highRarity, fallback);

        var matches = RuleMatcher.FindMatches(map.Map!, pack);

        Assert.Equal(["high-rarity", "fallback"], matches.Select(group => group.Id).ToArray());
    }

    [Fact]
    public void Condition_UsesAnyObservationWhenAnAffixAppearsRepeatedly()
    {
        var map = TestFixtures.Item(
            "item-1",
            affixLines: ["物品稀有度: +20%", "物品稀有度: +40%"]);
        var group = TestFixtures.Move(
            "high-rarity",
            TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
            "target");

        Assert.True(RuleMatcher.MatchesGroup(map.Map!, group));
    }

    [Fact]
    public void MatchMode_AllAndAny_HaveDistinctMeanings()
    {
        var map = TestFixtures.Item(
            "item-1",
            affixLines: ["物品稀有度: +35%", "怪物群大小: +10%"]);
        var conditions = new[]
        {
            TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m),
            TestFixtures.Condition("pack_size", ComparisonOperator.Gte, 20m)
        };
        var all = TestFixtures.Move("all", TestFixtures.All(conditions), "target");
        var any = TestFixtures.Move("any", TestFixtures.Any(conditions), "target");

        Assert.False(RuleMatcher.MatchesGroup(map.Map!, all));
        Assert.True(RuleMatcher.MatchesGroup(map.Map!, any));
    }

    [Theory]
    [InlineData(ComparisonOperator.Gte, 25, 25, true)]
    [InlineData(ComparisonOperator.Gte, 24.9, 25, true)]
    [InlineData(ComparisonOperator.Gte, 25.1, 25, false)]
    [InlineData(ComparisonOperator.Gt, 25, 25, false)]
    [InlineData(ComparisonOperator.Gt, 24.9, 25, true)]
    [InlineData(ComparisonOperator.Lte, 25, 25, true)]
    [InlineData(ComparisonOperator.Lt, 25, 25, false)]
    [InlineData(ComparisonOperator.Eq, 25, 25, true)]
    [InlineData(ComparisonOperator.Eq, 25.1, 25, false)]
    public void Comparators_UseDecimalComparison(
        ComparisonOperator op,
        double threshold,
        double actual,
        bool expected)
    {
        var map = TestFixtures.Item(
            "item-1",
            affixLines: [$"物品稀有度: +{actual.ToString(System.Globalization.CultureInfo.InvariantCulture)}%"]);
        var group = TestFixtures.Move(
            "group",
            TestFixtures.All(TestFixtures.Condition("item_rarity", op, (decimal)threshold)),
            "target");

        Assert.Equal(expected, RuleMatcher.MatchesGroup(map.Map!, group));
    }

    [Fact]
    public void MissingAffix_DoesNotMatchACondition()
    {
        var map = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +35%"]);
        var group = TestFixtures.Move(
            "group",
            TestFixtures.All(TestFixtures.Condition("pack_size", ComparisonOperator.Gte, 1m)),
            "target");

        Assert.False(RuleMatcher.MatchesGroup(map.Map!, group));
    }

    [Fact]
    public void SortValueResolver_RequiresExplicitSelectionForRepeatedAffix()
    {
        var map = TestFixtures.Item(
            "item-1",
            affixLines: ["物品稀有度: +20%", "物品稀有度: +40%"]).Map!;

        Assert.Equal(40m, SortValueResolver.Resolve(
            map,
            TestFixtures.Sort("item_rarity", selection: AffixSelection.Highest)).Value);
        Assert.Equal(20m, SortValueResolver.Resolve(
            map,
            TestFixtures.Sort("item_rarity", selection: AffixSelection.Lowest)).Value);
        Assert.False(SortValueResolver.Resolve(
            map,
            TestFixtures.Sort("item_rarity", selection: AffixSelection.Only)).Success);
    }

    [Fact]
    public void SortValueResolver_MissingAffixFailsInsteadOfReturningZero()
    {
        var map = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +20%"]).Map!;

        var result = SortValueResolver.Resolve(
            map,
            TestFixtures.Sort("pack_size", selection: AffixSelection.Highest));

        Assert.False(result.Success);
        Assert.Contains("pack_size", result.Error);
    }

    [Fact]
    public void RulePackValidator_AcceptsAValidPackWithLinkedQuery()
    {
        var pack = new RulePack(
            1,
            "zh-TW-demo",
            [
                TestFixtures.Move(
                    "high-rarity",
                    TestFixtures.All(),
                    "target",
                    queryId: "q-high")
            ],
            [new SearchPreset("q-high", "High rarity", "物品稀有度.*[3-9][0-9]%")]);

        var diagnostics = RulePackValidator.Validate(pack);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void RulePackValidator_ChecksLocaleAndAffixIdsAgainstTheCatalog()
    {
        var pack = new RulePack(
            1,
            "zh-TW-other",
            [
                TestFixtures.Move(
                    "group",
                    TestFixtures.All(
                        TestFixtures.Condition("not_in_catalog", ComparisonOperator.Gte, 1m)),
                    "target",
                    [TestFixtures.Sort("also_not_in_catalog")])
            ],
            []);

        var codes = RulePackValidator.Validate(pack, TestFixtures.Locale)
            .Select(diagnostic => diagnostic.Code)
            .ToArray();

        Assert.Contains("locale-mismatch", codes);
        Assert.Contains("unknown-condition-affix", codes);
        Assert.Contains("unknown-sort-affix", codes);
    }

    [Fact]
    public void RulePackValidator_ReportsInvalidStructureAndDanglingQuery()
    {
        var pack = new RulePack(
            2,
            "",
            [
                new RuleGroup(
                    "bad",
                    TestFixtures.All(),
                    GroupAction.Move,
                    null,
                    [TestFixtures.Sort("item_rarity"), TestFixtures.Sort("item_rarity")],
                    "missing-query")
            ],
            []);

        var codes = RulePackValidator.Validate(pack).Select(diagnostic => diagnostic.Code).ToArray();

        Assert.Contains("unsupported-rule-schema", codes);
        Assert.Contains("missing-locale", codes);
        Assert.Contains("missing-target-region", codes);
        Assert.Contains("duplicate-sort-affix", codes);
        Assert.Contains("missing-query-reference", codes);
    }
}
