using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Planning;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Tests;

public sealed class RebuildPlannerTests
{
    [Fact]
    public void PlanRebuild_StagesEverythingThenPlacesGroupsAndValuesInOrder()
    {
        var h1 = TestFixtures.Item("h1", affixLines: ["物品稀有度: +35%"]);
        var h2 = TestFixtures.Item("h2", affixLines: ["物品稀有度: +50%"]);
        var o1 = TestFixtures.Item(
            "o1",
            affixLines: ["物品稀有度: +10%", "怪物群大小: +50%"]);
        var o2 = TestFixtures.Item(
            "o2",
            affixLines: ["物品稀有度: +5%", "怪物群大小: +20%"]);
        var other = TestFixtures.Item("staged-other", affixLines: ["物品稀有度: +99%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region(
                "t15-a",
                columns: 2,
                rows: 2,
                items: [(h1, 0, 0), (h2, 1, 0), (o1, 0, 1), (o2, 1, 1)]),
            TestFixtures.Region(
                "stage",
                columns: 4,
                rows: 4,
                items: [(other, 0, 0)]));
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "high-rarity",
                TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
                "t15-a",
                [TestFixtures.Sort("item_rarity", SortDirection.Descending, AffixSelection.Highest)]),
            TestFixtures.Move(
                "rest",
                TestFixtures.Always(),
                "t15-a",
                [TestFixtures.Sort("pack_size", SortDirection.Descending, AffixSelection.Highest)]));

        var result = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.True(result.Succeeded, string.Join(" | ", result.Diagnostics.Select(d => d.Message)));
        var plan = Assert.IsType<OrganizationPlan>(result.Plan);
        Assert.Equal(OrganizationMode.Rebuild, plan.Mode);
        Assert.Equal("stage", plan.StagingRegionId);
        Assert.Equal(8, plan.Steps.Count);
        Assert.Equal(4, plan.Steps.Count(step => step.Phase == MovePhase.ToStaging));
        Assert.Equal(4, plan.Steps.Count(step => step.Phase == MovePhase.ToFinal));

        Assert.Equal(
            ["h1", "h2", "o1", "o2"],
            plan.Steps.Where(step => step.Phase == MovePhase.ToStaging).Select(step => step.ItemId).ToArray());

        var simulation = PlanSimulator.Simulate(snapshot, plan);
        Assert.True(simulation.Success);
        var final = simulation.FinalSnapshot!;
        Assert.Equal(TestFixtures.AllItemIds(snapshot), TestFixtures.AllItemIds(final));
        Assert.Equal(("t15-a", new GridCell(0, 0)), TestFixtures.FindItem(final, "h2")!.Value);
        Assert.Equal(("t15-a", new GridCell(1, 0)), TestFixtures.FindItem(final, "h1")!.Value);
        Assert.Equal(("t15-a", new GridCell(0, 1)), TestFixtures.FindItem(final, "o1")!.Value);
        Assert.Equal(("t15-a", new GridCell(1, 1)), TestFixtures.FindItem(final, "o2")!.Value);
        Assert.Equal(("stage", new GridCell(0, 0)), TestFixtures.FindItem(final, "staged-other")!.Value);
        Assert.Equal(4, final.FindRegion("t15-a")!.Items.Count);
        Assert.Single(final.FindRegion("stage")!.Items);
    }

    [Fact]
    public void PlanRebuild_RefusesInsufficientStagingCapacity()
    {
        var h = TestFixtures.Item("h", affixLines: ["物品稀有度: +35%"]);
        var o1 = TestFixtures.Item(
            "o1",
            affixLines: ["物品稀有度: +10%", "怪物群大小: +50%"]);
        var o2 = TestFixtures.Item(
            "o2",
            affixLines: ["物品稀有度: +5%", "怪物群大小: +20%"]);
        var staged1 = TestFixtures.Item("staged-1", affixLines: ["物品稀有度: +1%"]);
        var staged2 = TestFixtures.Item("staged-2", affixLines: ["物品稀有度: +2%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region(
                "t15-a",
                columns: 3,
                rows: 1,
                items: [(h, 0, 0), (o1, 1, 0), (o2, 2, 0)]),
            TestFixtures.Region(
                "stage",
                columns: 2,
                rows: 2,
                items: [(staged1, 0, 0), (staged2, 1, 0)]));
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "high-rarity",
                TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
                "t15-a",
                [TestFixtures.Sort("item_rarity")]),
            TestFixtures.Move(
                "rest",
                TestFixtures.Always(),
                "t15-a",
                [TestFixtures.Sort("pack_size")]));

        var result = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.False(result.Succeeded);
        Assert.Null(result.Plan);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "staging-capacity-insufficient");
    }

    [Fact]
    public void PlanRebuild_RefusesUnidentifiedItems()
    {
        var item = TestFixtures.UnidentifiedItem("unidentified");
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15-a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("stage"));
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "all",
                TestFixtures.Always(),
                "t15-a",
                []));

        var result = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "rebuild-untrusted-item");
    }

    [Fact]
    public void PlanRebuild_RefusesUnmatchedAndLeaveItemsInsteadOfTreatingThemAsFallback()
    {
        var item = TestFixtures.Item("item", affixLines: ["物品稀有度: +35%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15-a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("stage"));
        var unmatchedPack = TestFixtures.Pack(
            TestFixtures.Move(
                "unreachable",
                TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Lt, 1m)),
                "t15-a"));
        var leavePack = TestFixtures.Pack(
            TestFixtures.Leave("leave", TestFixtures.Always()));

        var unmatchedResult = OrganizationPlanner.PlanRebuild(
            snapshot,
            unmatchedPack,
            new RebuildRequest(["t15-a"], "stage"));
        var leaveResult = OrganizationPlanner.PlanRebuild(
            snapshot,
            leavePack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.Contains(unmatchedResult.Diagnostics, diagnostic => diagnostic.Code == "rebuild-unmatched-item");
        Assert.Contains(leaveResult.Diagnostics, diagnostic => diagnostic.Code == "rebuild-leave-group");
    }

    [Fact]
    public void PlanRebuild_RefusesAMissingSortValue()
    {
        var item = TestFixtures.Item("item", affixLines: ["物品稀有度: +10%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15-a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("stage"));
        var pack = TestFixtures.Pack(
            TestFixtures.Move(
                "rest",
                TestFixtures.Always(),
                "t15-a",
                [TestFixtures.Sort("pack_size")]));

        var result = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "missing-sort-value");
    }

    [Fact]
    public void PlanRebuild_RefusesATargetOutsideTheManagedScope()
    {
        var item = TestFixtures.Item("item", affixLines: ["物品稀有度: +35%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15-a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("t15-b"),
            TestFixtures.Region("stage"));
        var pack = TestFixtures.Pack(
            TestFixtures.Move("other", TestFixtures.Always(), "t15-b"));

        var result = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "rebuild-target-outside-scope");
    }

    [Fact]
    public void PlanRebuild_RefusesStagingThatIsAlsoManagedOrFromAnotherTier()
    {
        var item = TestFixtures.Item("item", affixLines: ["物品稀有度: +35%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("t15-a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("stage", tier: 14));
        var pack = TestFixtures.Pack(
            TestFixtures.Move("all", TestFixtures.Always(), "t15-a"));

        var overlapResult = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a", "stage"], "stage"));
        var tierResult = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["t15-a"], "stage"));

        Assert.Contains(overlapResult.Diagnostics, diagnostic => diagnostic.Code == "staging-in-managed-scope");
        Assert.Contains(tierResult.Diagnostics, diagnostic => diagnostic.Code == "rebuild-tier-scope-mismatch");
    }

    [Fact]
    public void PlanRebuild_RefusesWhenTheTargetRegionCannotHoldThePlannedItems()
    {
        var item1 = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +35%"]);
        var item2 = TestFixtures.Item("item-2", affixLines: ["物品稀有度: +40%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region(
                "source",
                columns: 2,
                rows: 1,
                items: [(item2, 0, 0), (item1, 1, 0)]),
            TestFixtures.Region("tiny", columns: 1, rows: 1),
            TestFixtures.Region("stage"));
        var pack = TestFixtures.Pack(
            TestFixtures.Move("tiny", TestFixtures.Always(), "tiny"));

        var result = OrganizationPlanner.PlanRebuild(
            snapshot,
            pack,
            new RebuildRequest(["source", "tiny"], "stage"));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "target-capacity-insufficient");
    }
}
