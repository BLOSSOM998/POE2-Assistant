using System.Globalization;
using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Planning;
using Poe2MapSort.Core.Rules;
using Poe2MapSort.Core.Serialization;
using Poe2MapSort.Core.Weighted;

namespace Poe2MapSort.Core.Tests;

public sealed class WeightedCriteriaTests
{
    private static readonly SearchPreset[] PolicyQueries =
    [
        new("q-pack", "怪群大小", "pack-regex"),
        new("q-drop", "換界石掉落機率", "drop-regex"),
        new("q-rarity", "物品稀有度", "rarity-regex"),
        new("q-effect", "怪物效能", "effect-regex")
    ];

    [Fact]
    public void Evaluate_NormalizesOnlyHitCriteriaAndExcludesNearMisses()
    {
        var item = Rated(
            "item",
            pack: 30m,
            drop: 99m,
            rarity: 40m,
            effect: 25m);

        var evaluation = WeightedCriteriaEvaluator.Evaluate(item.Map!, CreatePolicy());

        Assert.Equal(3, evaluation.HitCount);
        Assert.Equal(4.45m, evaluation.Score);
        var drops = evaluation.Criteria.Single(criterion => criterion.CriterionId == "drop-100");
        Assert.False(drops.Hit);
        Assert.Equal(99m, drops.SelectedValue);
        Assert.Equal(0m, drops.NormalizedValue);
        Assert.Equal(3, evaluation.Criteria.Count(criterion => criterion.Hit));
    }

    [Fact]
    public void Evaluate_AtThresholdCountsAndDuplicateAffixCountsOnlyOnce()
    {
        var atThreshold = Rated("at-threshold", pack: 25m, drop: 100m, rarity: 20m, effect: 20m);
        var duplicate = TestFixtures.Item(
            "duplicate",
            affixLines: ["物品稀有度: +10%", "物品稀有度: +30%"]);
        var policy = CreatePolicy();

        var thresholdEvaluation = WeightedCriteriaEvaluator.Evaluate(atThreshold.Map!, policy);
        var duplicateEvaluation = WeightedCriteriaEvaluator.Evaluate(duplicate.Map!, policy);

        Assert.Equal(4, thresholdEvaluation.HitCount);
        Assert.Equal(4m, thresholdEvaluation.Score);
        Assert.Equal(1, duplicateEvaluation.HitCount);
        Assert.Equal(1.5m, duplicateEvaluation.Score);
        var rarity = duplicateEvaluation.Criteria.Single(criterion => criterion.CriterionId == "rarity-20");
        Assert.True(rarity.Hit);
        Assert.Equal(30m, rarity.SelectedValue);
    }

    [Fact]
    public void Classification_UsesTheTargetPageForEachExactHitCount()
    {
        var fourHits = Rated("four", pack: 30m, drop: 150m, rarity: 40m, effect: 50m);
        var threeHits = Rated("three", pack: 25m, drop: 99m, rarity: 20m, effect: 20m);
        var twoHits = Rated("two", pack: 26m, drop: 99m, rarity: 19m, effect: 25m);
        var oneHit = Rated("one", pack: 24m, drop: 100m, rarity: 19m, effect: 19m);
        var zeroHits = Rated("zero", pack: 24m, drop: 99m, rarity: 19m, effect: 19m);
        var snapshot = BuildPages(
            TestFixtures.Region(
                "source",
                items:
                [
                    (fourHits, 0, 0),
                    (threeHits, 1, 0),
                    (twoHits, 2, 0),
                    (oneHit, 3, 0),
                    (zeroHits, 0, 1)
                ]));

        var result = WeightedCriteriaPlanner.PlanClassification(
            snapshot,
            TestFixtures.Locale,
            CreatePolicy(),
            tier: 15,
            managedRegionIds: ["source"]);

        Assert.True(result.Succeeded, string.Join(" | ", result.Diagnostics.Select(d => d.Message)));
        Assert.Empty(result.Diagnostics);
        var plan = result.Plan!;
        Assert.Equal(5, plan.Steps.Count);
        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "four" &&
            assignment.GroupId == "weighted-hits-4" &&
            assignment.TargetRegionId == "t15-h4");
        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "three" &&
            assignment.GroupId == "weighted-hits-3" &&
            assignment.TargetRegionId == "t15-h3");
        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "two" &&
            assignment.GroupId == "weighted-hits-2" &&
            assignment.TargetRegionId == "t15-h2");
        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "one" &&
            assignment.GroupId == "weighted-hits-1" &&
            assignment.TargetRegionId == "t15-h1");
        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "zero" &&
            assignment.GroupId == "weighted-hits-0" &&
            assignment.TargetRegionId == "t15-h0");

        var simulation = PlanSimulator.Simulate(snapshot, plan);
        Assert.True(simulation.Success);
        var final = simulation.FinalSnapshot!;
        Assert.Equal(TestFixtures.AllItemIds(snapshot), TestFixtures.AllItemIds(final));
        Assert.Equal(("t15-h4", new GridCell(0, 0)), TestFixtures.FindItem(final, "four")!.Value);
        Assert.Equal(("t15-h3", new GridCell(0, 0)), TestFixtures.FindItem(final, "three")!.Value);
        Assert.Equal(("t15-h2", new GridCell(0, 0)), TestFixtures.FindItem(final, "two")!.Value);
        Assert.Equal(("t15-h1", new GridCell(0, 0)), TestFixtures.FindItem(final, "one")!.Value);
        Assert.Equal(("t15-h0", new GridCell(0, 0)), TestFixtures.FindItem(final, "zero")!.Value);
    }

    [Fact]
    public void Rebuild_SortsEachHitPageByNormalizedScoreDescending()
    {
        var fourHigh = Rated("four-high", pack: 100m, drop: 100m, rarity: 100m, effect: 100m);
        var fourLow = Rated("four-low", pack: 25m, drop: 100m, rarity: 20m, effect: 20m);
        var threeHigh = Rated("three-high", pack: 50m, drop: 100m, rarity: 19m, effect: 20m);
        var threeLow = Rated("three-low", pack: 25m, drop: 100m, rarity: 10m, effect: 20m);
        var two = Rated("two", pack: 25m, drop: 99m, rarity: 20m, effect: 19m);
        var one = Rated("one", pack: 24m, drop: 99m, rarity: 20m, effect: 19m);
        var zero = Rated("zero", pack: 24m, drop: 99m, rarity: 19m, effect: 19m);
        var snapshot = BuildPages(
            TestFixtures.Region(
                "t15-h4",
                items:
                [
                    (fourLow, 0, 0),
                    (threeLow, 1, 0),
                    (zero, 2, 0),
                    (fourHigh, 3, 0),
                    (two, 0, 1),
                    (one, 1, 1),
                    (threeHigh, 2, 1)
                ]));

        var result = WeightedCriteriaPlanner.PlanRebuild(
            snapshot,
            TestFixtures.Locale,
            CreatePolicy(),
            tier: 15,
            managedRegionIds: ["t15-h4", "t15-h3", "t15-h2", "t15-h1", "t15-h0"],
            stagingRegionId: "t15-stage");

        Assert.True(result.Succeeded, string.Join(" | ", result.Diagnostics.Select(d => d.Message)));
        Assert.Empty(result.Diagnostics);
        var plan = result.Plan!;
        Assert.Equal(14, plan.Steps.Count);
        Assert.Equal(7, plan.Steps.Count(step => step.Phase == MovePhase.ToStaging));
        Assert.Equal(7, plan.Steps.Count(step => step.Phase == MovePhase.ToFinal));

        var simulation = PlanSimulator.Simulate(snapshot, plan);
        Assert.True(simulation.Success);
        var final = simulation.FinalSnapshot!;
        Assert.Equal(TestFixtures.AllItemIds(snapshot), TestFixtures.AllItemIds(final));
        Assert.Equal(("t15-h4", new GridCell(0, 0)), TestFixtures.FindItem(final, "four-high")!.Value);
        Assert.Equal(("t15-h4", new GridCell(1, 0)), TestFixtures.FindItem(final, "four-low")!.Value);
        Assert.Equal(("t15-h3", new GridCell(0, 0)), TestFixtures.FindItem(final, "three-high")!.Value);
        Assert.Equal(("t15-h3", new GridCell(1, 0)), TestFixtures.FindItem(final, "three-low")!.Value);
        Assert.Equal(("t15-h2", new GridCell(0, 0)), TestFixtures.FindItem(final, "two")!.Value);
        Assert.Equal(("t15-h1", new GridCell(0, 0)), TestFixtures.FindItem(final, "one")!.Value);
        Assert.Equal(("t15-h0", new GridCell(0, 0)), TestFixtures.FindItem(final, "zero")!.Value);
    }

    [Fact]
    public void Classification_LeavesUnidentifiedMapsOutOfAllBuckets()
    {
        var good = Rated("good", pack: 25m, drop: 100m, rarity: 20m, effect: 20m);
        var unidentified = TestFixtures.UnidentifiedItem("unidentified");
        var snapshot = BuildPages(
            TestFixtures.Region(
                "source",
                items: [(good, 0, 0), (unidentified, 1, 0)]));

        var result = WeightedCriteriaPlanner.PlanClassification(
            snapshot,
            TestFixtures.Locale,
            CreatePolicy(),
            tier: 15,
            managedRegionIds: ["source"]);

        Assert.True(result.Succeeded, string.Join(" | ", result.Diagnostics.Select(d => d.Message)));
        Assert.DoesNotContain(result.Plan!.Steps, step => step.ItemId == "unidentified");
        Assert.DoesNotContain(result.Plan.Assignments, assignment => assignment.ItemId == "unidentified");
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Code == "skipped-untrusted-item" && diagnostic.ItemId == "unidentified");
    }

    [Fact]
    public void PolicyValidator_ReportsMissingHitCountsInvalidCriteriaAndRegionConflicts()
    {
        var policy = CreatePolicy() with
        {
            Criteria =
            [
                new("bad-threshold", "pack_size", 0m, AffixSelection.Highest),
                new("only", "pack_size", 25m, AffixSelection.Only)
            ],
            Layouts =
            [
                new(
                    15,
                    [
                        new WeightedPageTarget(1, "same-region"),
                        new WeightedPageTarget(2, "same-region")
                    ]),
                new(
                    14,
                    [
                        new WeightedPageTarget(0, "same-region"),
                        new WeightedPageTarget(1, "same-region"),
                        new WeightedPageTarget(2, "same-region")
                    ])
            ]
        };

        var codes = WeightedPolicyValidator.Validate(policy)
            .Select(diagnostic => diagnostic.Code)
            .ToArray();

        Assert.Contains("invalid-criterion-threshold", codes);
        Assert.Contains("unsupported-affix-selection", codes);
        Assert.Contains("missing-hit-count", codes);
        Assert.Contains("region-tier-conflict", codes);
    }

    [Fact]
    public void PolicyValidator_CrossChecksAffixIdsAndLocale()
    {
        var policy = CreatePolicy() with
        {
            Locale = "zh-TW-other",
            Criteria =
            [
                new("missing-affix", "not_in_catalog", 10m, AffixSelection.Highest, "missing-query")
            ]
        };

        var codes = WeightedPolicyValidator.Validate(policy, TestFixtures.Locale)
            .Select(diagnostic => diagnostic.Code)
            .ToArray();

        Assert.Contains("locale-mismatch", codes);
        Assert.Contains("unknown-criterion-affix", codes);
        Assert.Contains("missing-query-reference", codes);
    }

    [Fact]
    public void Planner_RejectsMissingTargetPagesEvenWhenNoMapWouldUseThem()
    {
        var item = Rated("item", pack: 25m, drop: 100m, rarity: 20m, effect: 20m);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15-h4", items: [(item, 0, 0)]),
            TestFixtures.Region("t15-h3"),
            TestFixtures.Region("t15-h2"),
            TestFixtures.Region("t15-h1"),
            TestFixtures.Region("t15-stage"));

        var result = WeightedCriteriaPlanner.PlanClassification(
            snapshot,
            TestFixtures.Locale,
            CreatePolicy(),
            tier: 15,
            managedRegionIds: ["t15-h4"]);

        Assert.False(result.Succeeded);
        Assert.Null(result.Plan);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "weighted-target-missing");
    }

    [Fact]
    public void SampleWeightedFiles_LoadPreserveRegexesAndParseTheFourAffixes()
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples");
        var locale = JsonGameData.ReadLocale(Path.Combine(samples, "weighted.locale.json"));
        var policy = JsonGameData.ReadWeightedPolicy(Path.Combine(samples, "weighted-policy.json"));

        Assert.DoesNotContain(
            WeightedPolicyValidator.Validate(policy, locale),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Equal("怪群大小:.*\\+(2[5-9]|[3-9][0-9]|[0-9]{3,})%", policy.Queries[0].Pattern);
        Assert.Equal(
            "換界石掉落機率:.*\\+(10[0-9]|1[1-9][0-9]|[2-9][0-9][0-9]|[0-9]{4,})%",
            policy.Queries[1].Pattern);
        Assert.Equal("物品稀有度:.*\\+([2-9][0-9]|[0-9]{3,})%", policy.Queries[2].Pattern);
        Assert.Equal("怪物效.{0,2}:.*\\+([2-9][0-9]|[0-9]{3,})%", policy.Queries[3].Pattern);
        Assert.Equal(
            "物品稀有度:.*\\+([2-9][0-9]|[0-9]{3,})% 怪物效.{0,2}:.*\\+([2-9][0-9]|[0-9]{3,})%",
            policy.Queries[4].Pattern);
        Assert.Equal(4, policy.Criteria.Count);

        var parser = new Poe2MapSort.Core.Parsing.ItemTextParser(locale);
        var result = parser.Parse(
            "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n怪群大小: +30%\n換界石掉落機率: +120%\n" +
            "物品稀有度: +40%\n怪物效能: +25%");

        Assert.True(result.IsAutoManageable);
        Assert.Equal(4, result.Map!.Affixes.Count);
        var evaluation = WeightedCriteriaEvaluator.Evaluate(result.Map, policy);
        Assert.Equal(4, evaluation.HitCount);
        Assert.Equal(30m / 25m + 120m / 100m + 40m / 20m + 25m / 20m, evaluation.Score);
    }

    private static WeightedCriteriaPolicy CreatePolicy(int tier = 15) =>
        new(
            1,
            "zh-TW-demo",
            [
                new WeightedCriterion("pack-25", "pack_size", 25m, AffixSelection.Highest, "q-pack"),
                new WeightedCriterion("drop-100", "waystone_drop", 100m, AffixSelection.Highest, "q-drop"),
                new WeightedCriterion("rarity-20", "item_rarity", 20m, AffixSelection.Highest, "q-rarity"),
                new WeightedCriterion("effect-20", "monster_effectiveness", 20m, AffixSelection.Highest, "q-effect")
            ],
            [
                new WeightedTierLayout(
                    tier,
                    [
                        new WeightedPageTarget(4, $"t{tier}-h4"),
                        new WeightedPageTarget(3, $"t{tier}-h3"),
                        new WeightedPageTarget(2, $"t{tier}-h2"),
                        new WeightedPageTarget(1, $"t{tier}-h1"),
                        new WeightedPageTarget(0, $"t{tier}-h0")
                    ])
            ],
            PolicyQueries);

    private static StashSnapshot BuildPages(StorageRegion source)
    {
        var regions = new List<StorageRegion> { source };
        for (var hitCount = 4; hitCount >= 0; hitCount--)
        {
            var regionId = $"t15-h{hitCount}";
            if (!string.Equals(regionId, source.Id, StringComparison.Ordinal))
            {
                regions.Add(TestFixtures.Region(regionId));
            }
        }

        if (!string.Equals("t15-stage", source.Id, StringComparison.Ordinal))
        {
            regions.Add(TestFixtures.Region("t15-stage"));
        }

        return new StashSnapshot(regions);
    }

    private static StoredItem Rated(
        string id,
        decimal? pack = null,
        decimal? drop = null,
        decimal? rarity = null,
        decimal? effect = null)
    {
        var lines = new List<string>();
        Add("怪群大小", pack);
        Add("換界石掉落機率", drop);
        Add("物品稀有度", rarity);
        Add("怪物效能", effect);
        return TestFixtures.Item(id, affixLines: lines.ToArray());

        void Add(string label, decimal? value)
        {
            if (value is not null)
            {
                lines.Add($"{label}: +{value.Value.ToString(CultureInfo.InvariantCulture)}%");
            }
        }
    }
}
