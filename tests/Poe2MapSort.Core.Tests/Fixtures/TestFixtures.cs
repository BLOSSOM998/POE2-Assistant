using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Rules;

namespace Poe2MapSort.Core.Tests;

internal static class TestFixtures
{
    public static readonly LocaleDefinition Locale = new(
        "zh-TW-demo",
        @"^物品種類:\s*(?<value>.+)$",
        @"^階級:\s*(?<value>\d+)$",
        @"^稀有度:\s*(?<value>.+)$",
        @"^未鑑定$",
        [new MapClassDefinition("waystone", ["換界石", "引路石"])],
        [
            new RarityLabelDefinition("普通", MapRarity.Normal),
            new RarityLabelDefinition("魔法", MapRarity.Magic),
            new RarityLabelDefinition("稀有", MapRarity.Rare),
            new RarityLabelDefinition("傳奇", MapRarity.Unique)
        ],
        [@"^-+$", @"^物品等級:", @"^品質:", @"^已汙染$"],
        [
            new AffixDefinition("item_rarity", "%", [@"^物品稀有度:\s*\+?(?<value>\d+(?:\.\d+)?)%$"]),
            new AffixDefinition(
                "pack_size",
                "%",
                [
                    @"^怪物群大小:\s*\+?(?<value>\d+(?:\.\d+)?)%$",
                    @"^怪群大小:.*\+(?<value>\d+(?:\.\d+)?)%$"
                ]),
            new AffixDefinition(
                "waystone_drop",
                "%",
                [
                    @"^增加\s*(?<value>\d+(?:\.\d+)?)%\s*此區域找到的換界石$",
                    @"^換界石掉落機率:.*\+(?<value>\d+(?:\.\d+)?)%$"
                ]),
            new AffixDefinition("monster_rarity", "%", [@"^怪物稀有度:\s*\+?(?<value>\d+(?:\.\d+)?)%$"]),
            new AffixDefinition("monster_damage", "%", [@"^怪物傷害:\s*\+?(?<value>\d+(?:\.\d+)?)%$"]),
            new AffixDefinition(
                "monster_effectiveness",
                "%",
                [@"^怪物效.{0,2}:.*\+(?<value>\d+(?:\.\d+)?)%$"])
        ]);

    public static ItemTextParser CreateParser() => new(Locale);

    public static StoredItem Item(
        string id,
        int tier = 15,
        string rarity = "稀有",
        bool unidentified = false,
        params string[] affixLines)
    {
        var parser = CreateParser();
        var lines = new List<string>
        {
            "物品種類: 換界石",
            $"階級: {tier}",
            $"稀有度: {rarity}",
            "物品等級: 80",
            "--------"
        };
        if (unidentified)
        {
            lines.Add("未鑑定");
        }
        else
        {
            lines.AddRange(affixLines);
        }

        var result = parser.Parse(string.Join('\n', lines));
        if (result.Map is null)
        {
            throw new InvalidOperationException(
                $"Fixture item could not be parsed: {string.Join("; ", result.Issues.Select(issue => issue.Code))}");
        }

        return new StoredItem(id, result.Fingerprint, result.Map);
    }

    public static StoredItem UnidentifiedItem(string id, int tier = 15) =>
        Item(id, tier, unidentified: true);

    public static StorageRegion Region(
        string id,
        int tier = 15,
        int columns = 4,
        int rows = 4,
        params (StoredItem Item, int Column, int Row)[] items) =>
        new(
            id,
            tier,
            columns,
            rows,
            items.Select(entry => new StoredItemAtCell(
                entry.Item,
                new GridCell(entry.Column, entry.Row))).ToArray());

    public static StashSnapshot Snapshot(params StorageRegion[] regions) =>
        new(regions);

    public static RulePack Pack(params RuleGroup[] groups) =>
        new(1, "zh-TW-demo", groups, []);

    public static RuleGroup Move(
        string id,
        MatchSpec match,
        string target,
        SortKey[]? sort = null,
        string? queryId = null) =>
        new(id, match, GroupAction.Move, target, sort ?? [], queryId);

    public static RuleGroup Leave(string id, MatchSpec match, SortKey[]? sort = null) =>
        new(id, match, GroupAction.Leave, null, sort ?? []);

    public static MatchSpec All(params AffixCondition[] conditions) =>
        new(MatchMode.All, conditions);

    public static MatchSpec Any(params AffixCondition[] conditions) =>
        new(MatchMode.Any, conditions);

    public static MatchSpec Always() => new(MatchMode.All, []);

    public static AffixCondition Condition(string affixId, ComparisonOperator op, decimal value) =>
        new(affixId, op, value);

    public static SortKey Sort(
        string affixId,
        SortDirection direction = SortDirection.Descending,
        AffixSelection selection = AffixSelection.Highest) =>
        new(affixId, direction, selection);

    public static string PriceLine(decimal value) => $"物品稀有度: +{value}%";

    public static (string RegionId, GridCell Cell)? FindItem(StashSnapshot snapshot, string itemId)
    {
        foreach (var region in snapshot.Regions)
        {
            foreach (var entry in region.Items)
            {
                if (entry.Item.Id == itemId)
                {
                    return (region.Id, entry.Cell);
                }
            }
        }

        return null;
    }

    public static IReadOnlyList<string> AllItemIds(StashSnapshot snapshot) =>
        snapshot.Regions
            .SelectMany(region => region.Items)
            .Select(entry => entry.Item.Id)
            .Order(StringComparer.Ordinal)
            .ToArray();
}
