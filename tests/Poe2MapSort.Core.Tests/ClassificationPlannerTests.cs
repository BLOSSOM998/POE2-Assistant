using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Planning;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Tests;

public sealed class ClassificationPlannerTests
{
    [Fact]
    public void PlanClassification_MovesOnlyTrustedMatchesAndPreservesEverythingElse()
    {
        var high = TestFixtures.Item(
            "high",
            affixLines: ["物品稀有度: +35%", "怪物群大小: +25%"]);
        var unmatched = TestFixtures.Item(
            "unmatched",
            affixLines: ["物品稀有度: +10%", "怪物群大小: +10%"]);
        var leaving = TestFixtures.Item(
            "leaving",
            affixLines: ["物品稀有度: +10%", "怪物群大小: +25%"]);
        var unidentified = TestFixtures.UnidentifiedItem("unidentified");
        var unknown = TestFixtures.Item(
            "unknown",
            affixLines: ["物品稀有度: +35%", "未知詞綴: +1%"]);
        var existing = TestFixtures.Item(
            "existing",
            affixLines: ["物品稀有度: +5%"]);
        var source = TestFixtures.Region(
            "t15-a",
            items:
            [
                (high, 0, 0),
                (unmatched, 1, 0),
                (leaving, 2, 0),
                (unidentified, 3, 0),
                (unknown, 0, 1)
            ]);
        var target = TestFixtures.Region(
            "t15-b",
            items: [(existing, 0, 0)]);
        var snapshot = TestFixtures.Snapshot(source, target);
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "high-rarity",
                TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
                "t15-b",
                [TestFixtures.Sort("item_rarity")]),
            TestFixtures.Leave(
                "keep-pack",
                TestFixtures.All(TestFixtures.Condition("pack_size", ComparisonOperator.Gte, 20m))));

        var result = OrganizationPlanner.PlanClassification(
            snapshot,
            pack,
            new ClassificationRequest(["t15-a"]));

        Assert.True(result.Succeeded);
        var plan = Assert.IsType<OrganizationPlan>(result.Plan);
        Assert.Equal(OrganizationMode.Classify, plan.Mode);
        var step = Assert.Single(plan.Steps);
        Assert.Equal("high", step.ItemId);
        Assert.Equal(new ItemLocation("t15-a", new GridCell(0, 0)), step.From);
        Assert.Equal(new ItemLocation("t15-b", new GridCell(1, 0)), step.To);
        Assert.Equal(MovePhase.Classify, step.Phase);

        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "high" &&
            assignment.GroupId == "high-rarity" &&
            assignment.TargetRegionId == "t15-b");
        Assert.Contains(plan.Assignments, assignment =>
            assignment.ItemId == "leaving" &&
            assignment.GroupId == "keep-pack" &&
            assignment.TargetRegionId is null);
        Assert.DoesNotContain(plan.Assignments, assignment => assignment.ItemId == "unmatched");
        Assert.DoesNotContain(plan.Assignments, assignment => assignment.ItemId == "unknown");

        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Code == "overlapping-rules" && diagnostic.ItemId == "high");
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Code == "skipped-untrusted-item" && diagnostic.ItemId == "unidentified");
        Assert.Contains(result.Diagnostics, diagnostic =>
            diagnostic.Code == "skipped-untrusted-item" && diagnostic.ItemId == "unknown");

        var simulation = PlanSimulator.Simulate(snapshot, plan);
        Assert.True(simulation.Success);
        var final = simulation.FinalSnapshot!;
        Assert.Equal(TestFixtures.AllItemIds(snapshot), TestFixtures.AllItemIds(final));
        Assert.Equal(
            ("t15-b", new GridCell(1, 0)),
            TestFixtures.FindItem(final, "high")!.Value);
        Assert.Equal(
            ("t15-a", new GridCell(1, 0)),
            TestFixtures.FindItem(final, "unmatched")!.Value);
        Assert.Equal(
            ("t15-a", new GridCell(2, 0)),
            TestFixtures.FindItem(final, "leaving")!.Value);
        Assert.Equal(
            ("t15-a", new GridCell(3, 0)),
            TestFixtures.FindItem(final, "unidentified")!.Value);
        Assert.Equal(
            ("t15-a", new GridCell(0, 1)),
            TestFixtures.FindItem(final, "unknown")!.Value);
        Assert.Equal(
            ("t15-b", new GridCell(0, 0)),
            TestFixtures.FindItem(final, "existing")!.Value);
    }

    [Fact]
    public void PlanClassification_RefusesWhenFullTargetRegionsFormACycle()
    {
        var a = TestFixtures.Item("a", affixLines: ["物品稀有度: +35%"]);
        var b = TestFixtures.Item("b", affixLines: ["怪物群大小: +25%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("a", columns: 1, rows: 1, items: [(a, 0, 0)]),
            TestFixtures.Region("b", columns: 1, rows: 1, items: [(b, 0, 0)]));
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "to-b",
                TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
                "b"),
            TestFixtures.Move(
                "to-a",
                TestFixtures.All(TestFixtures.Condition("pack_size", ComparisonOperator.Gte, 20m)),
                "a"));

        var result = OrganizationPlanner.PlanClassification(
            snapshot,
            pack,
            new ClassificationRequest(["a", "b"]));

        Assert.False(result.Succeeded);
        Assert.Null(result.Plan);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "classification-deadlock");
    }

    [Fact]
    public void PlanClassification_RejectsATargetFromAnotherTier()
    {
        var item = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +35%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15", tier: 15, items: [(item, 0, 0)]),
            TestFixtures.Region("t14", tier: 14));
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "high-rarity",
                TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
                "t14"));

        var result = OrganizationPlanner.PlanClassification(
            snapshot,
            pack,
            new ClassificationRequest(["t15"]));

        Assert.False(result.Succeeded);
        Assert.Null(result.Plan);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "target-tier-mismatch");
    }
}
