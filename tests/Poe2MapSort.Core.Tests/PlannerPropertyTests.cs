using System.Globalization;
using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Planning;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Tests;

public sealed class PlannerPropertyTests
{
    [Fact]
    public void Rebuild_IsDeterministicConservingAndSortedAcrossRandomLayouts()
    {
        var random = new Random(20261222);

        for (var iteration = 0; iteration < 100; iteration++)
        {
            var itemCount = random.Next(0, 9);
            var cells = Enumerable.Range(0, 16)
                .OrderBy(_ => random.Next())
                .Take(itemCount)
                .ToArray();
            var items = new List<(StoredItem Item, int Column, int Row)>();
            var values = new Dictionary<string, (decimal Rarity, decimal Pack)>(StringComparer.Ordinal);

            for (var index = 0; index < itemCount; index++)
            {
                var rarity = random.Next(0, 6) * 10m;
                var packValue = random.Next(0, 5) * 10m;
                var id = $"item-{index:D2}";
                var item = TestFixtures.Item(
                    id,
                    affixLines:
                    [
                        $"物品稀有度: +{rarity.ToString(CultureInfo.InvariantCulture)}%",
                        $"怪物群大小: +{packValue.ToString(CultureInfo.InvariantCulture)}%"
                    ]);
                items.Add((
                    item,
                    cells[index] % 4,
                    cells[index] / 4));
                values[id] = (rarity, packValue);
            }

            var snapshot = TestFixtures.Snapshot(
                TestFixtures.Region("t15", columns: 4, rows: 4, items: items.ToArray()),
                TestFixtures.Region("stage", columns: 4, rows: 4));
            var pack = TestFixtures.Pack(
                TestFixtures.Move(
                    "high-rarity",
                    TestFixtures.All(TestFixtures.Condition("item_rarity", ComparisonOperator.Gte, 30m)),
                    "t15",
                    [TestFixtures.Sort("item_rarity", SortDirection.Descending, AffixSelection.Highest)]),
                TestFixtures.Move(
                    "rest",
                    TestFixtures.Always(),
                    "t15",
                    [TestFixtures.Sort("pack_size", SortDirection.Descending, AffixSelection.Highest)]));

            var result = OrganizationPlanner.PlanRebuild(
                snapshot,
                pack,
                new RebuildRequest(["t15"], "stage"));

            Assert.True(
                result.Succeeded,
                $"Iteration {iteration}: {string.Join(" | ", result.Diagnostics.Select(d => d.Message))}");
            var plan = result.Plan!;
            var simulation = PlanSimulator.Simulate(snapshot, plan);
            Assert.True(simulation.Success, $"Iteration {iteration}: final simulation failed");
            var final = simulation.FinalSnapshot!;

            Assert.Equal(TestFixtures.AllItemIds(snapshot), TestFixtures.AllItemIds(final));
            Assert.Equal(itemCount * 2, plan.Steps.Count);

            var finalOrder = final.FindRegion("t15")!.Items
                .OrderBy(entry => entry.Cell)
                .Select(entry => entry.Item)
                .ToArray();
            Assert.Equal(itemCount, finalOrder.Length);

            var previousGroup = -1;
            var previousValue = decimal.MaxValue;
            foreach (var item in finalOrder)
            {
                var (rarity, packSize) = values[item.Id];
                var group = rarity >= 30m ? 0 : 1;
                var sortingValue = group == 0 ? rarity : packSize;

                Assert.True(
                    group >= previousGroup,
                    $"Iteration {iteration}: groups are interleaved at item '{item.Id}'.");
                if (group == previousGroup)
                {
                    Assert.True(
                        sortingValue <= previousValue,
                        $"Iteration {iteration}: values are not descending at item '{item.Id}'.");
                }

                previousGroup = group;
                previousValue = sortingValue;
            }
        }
    }
}
