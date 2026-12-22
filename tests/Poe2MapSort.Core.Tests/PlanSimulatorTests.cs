using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Planning;

namespace Poe2MapSort.Core.Tests;

public sealed class PlanSimulatorTests
{
    [Fact]
    public void Simulate_RejectsAFingerprintMismatch()
    {
        var item = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +35%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("b", columns: 1, rows: 1));
        var plan = new OrganizationPlan(
            OrganizationMode.Classify,
            ["a"],
            null,
            [
                new MoveStep(
                    item.Id,
                    "wrong-fingerprint",
                    new ItemLocation("a", new GridCell(0, 0)),
                    new ItemLocation("b", new GridCell(0, 0)),
                    MovePhase.Classify)
            ],
            []);

        var result = PlanSimulator.Simulate(snapshot, plan);

        Assert.False(result.Success);
        Assert.Null(result.FinalSnapshot);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "fingerprint-mismatch");
    }

    [Fact]
    public void Simulate_RejectsAnOccupiedDestinationAndAnOutOfBoundsDestination()
    {
        var item = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +35%"]);
        var occupyingItem = TestFixtures.Item("item-2", affixLines: ["物品稀有度: +5%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("a", columns: 1, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("b", columns: 1, rows: 1, items: [(occupyingItem, 0, 0)]));
        var occupiedPlan = new OrganizationPlan(
            OrganizationMode.Classify,
            ["a"],
            null,
            [
                new MoveStep(
                    item.Id,
                    item.Fingerprint,
                    new ItemLocation("a", new GridCell(0, 0)),
                    new ItemLocation("b", new GridCell(0, 0)),
                    MovePhase.Classify)
            ],
            []);
        var outsidePlan = occupiedPlan with
        {
            Steps =
            [
                new MoveStep(
                    item.Id,
                    item.Fingerprint,
                    new ItemLocation("a", new GridCell(0, 0)),
                    new ItemLocation("b", new GridCell(99, 0)),
                    MovePhase.Classify)
            ]
        };

        var occupiedResult = PlanSimulator.Simulate(snapshot, occupiedPlan);
        var outsideResult = PlanSimulator.Simulate(snapshot, outsidePlan);

        Assert.Contains(occupiedResult.Diagnostics, diagnostic => diagnostic.Code == "destination-occupied");
        Assert.Contains(outsideResult.Diagnostics, diagnostic => diagnostic.Code == "move-outside-region");
        Assert.Null(occupiedResult.FinalSnapshot);
        Assert.Null(outsideResult.FinalSnapshot);
    }

    [Fact]
    public void Simulate_RejectsAStepWhoseSourceIsNotTheCurrentLocation()
    {
        var item = TestFixtures.Item("item-1", affixLines: ["物品稀有度: +35%"]);
        var snapshot = TestFixtures.Snapshot(
            TestFixtures.Region("a", columns: 2, rows: 1, items: [(item, 0, 0)]),
            TestFixtures.Region("b", columns: 1, rows: 1));
        var plan = new OrganizationPlan(
            OrganizationMode.Classify,
            ["a"],
            null,
            [
                new MoveStep(
                    item.Id,
                    item.Fingerprint,
                    new ItemLocation("a", new GridCell(1, 0)),
                    new ItemLocation("b", new GridCell(0, 0)),
                    MovePhase.Classify)
            ],
            []);

        var result = PlanSimulator.Simulate(snapshot, plan);

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "move-source-mismatch");
    }
}
