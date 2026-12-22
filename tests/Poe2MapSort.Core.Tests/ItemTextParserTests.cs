using Poe2MapSort.Core.Model;
using Poe2MapSort.Core.Parsing;

namespace Poe2MapSort.Core.Tests;

public sealed class ItemTextParserTests
{
    [Fact]
    public void Parse_ValidTooltip_ExtractsTypedFactsAndValues()
    {
        var parser = TestFixtures.CreateParser();
        var tooltip = string.Join(
            '\n',
            "物品種類: 換界石",
            "階級: 15",
            "稀有度: 稀有",
            "物品等級: 80",
            "--------",
            "物品稀有度: +35%",
            "怪物群大小: +25%",
            "增加 40% 此區域找到的換界石",
            "已汙染");

        var result = parser.Parse(tooltip);

        Assert.NotNull(result.Map);
        Assert.Empty(result.Issues);
        Assert.True(result.IsAutoManageable);
        Assert.Equal(64, result.Fingerprint.Length);
        var map = result.Map!;
        Assert.Equal("waystone", map.ClassId);
        Assert.Equal(15, map.Tier);
        Assert.Equal(MapRarity.Rare, map.Rarity);
        Assert.False(map.IsUnidentified);
        Assert.True(map.IsParseComplete);
        Assert.Empty(map.UnparsedLines);
        Assert.Equal(3, map.Affixes.Count);
        Assert.Equal(35m, Assert.Single(map.Affixes, a => a.AffixId == "item_rarity").Value);
        Assert.Equal(25m, Assert.Single(map.Affixes, a => a.AffixId == "pack_size").Value);
        Assert.Equal(40m, Assert.Single(map.Affixes, a => a.AffixId == "waystone_drop").Value);
        Assert.All(map.Affixes, observation => Assert.Equal("%", observation.Unit));
    }

    [Fact]
    public void Parse_FullWidthDigitsAndPunctuation_ProduceSameFacts()
    {
        var parser = TestFixtures.CreateParser();
        const string ascii = "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n物品稀有度: +35%";
        const string fullWidth = "物品種類: 換界石\n階級: １５\n稀有度: 稀有\n物品稀有度： ＋３５％";

        var asciiResult = parser.Parse(ascii);
        var fullWidthResult = parser.Parse(fullWidth);

        Assert.True(asciiResult.IsAutoManageable);
        Assert.True(fullWidthResult.IsAutoManageable);
        Assert.Equal(asciiResult.Fingerprint, fullWidthResult.Fingerprint);
        Assert.Equal(15, fullWidthResult.Map!.Tier);
        Assert.Equal(35m, Assert.Single(fullWidthResult.Map.Affixes).Value);
    }

    [Fact]
    public void Parse_WhitespaceAndLineEndingDifferences_DoNotChangeFingerprint()
    {
        var parser = TestFixtures.CreateParser();
        const string baseline = "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n物品稀有度: +35%";
        const string variant = "物品種類:   換界石  \r\n\r\n 階級: 15\r\n稀有度: 稀有\r\n\r\n物品稀有度:  +35%  \r\n";

        var baselineResult = parser.Parse(baseline);
        var variantResult = parser.Parse(variant);

        Assert.Equal(baselineResult.Fingerprint, variantResult.Fingerprint);
        Assert.True(variantResult.IsAutoManageable);
    }

    [Fact]
    public void Parse_UnknownLine_MakesTheRecordIncompleteInsteadOfGuessing()
    {
        var parser = TestFixtures.CreateParser();
        const string tooltip = "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n未知詞綴: +1%";

        var result = parser.Parse(tooltip);

        Assert.NotNull(result.Map);
        Assert.False(result.Map!.IsParseComplete);
        Assert.False(result.IsAutoManageable);
        Assert.Contains(result.Issues, issue => issue.Code == "unparsed-line");
        Assert.Equal(["未知詞綴: +1%"], result.Map.UnparsedLines);
    }

    [Fact]
    public void Parse_UnidentifiedMap_IsRetainedButNeverAutoManageable()
    {
        var parser = TestFixtures.CreateParser();
        var item = TestFixtures.UnidentifiedItem("item-1");
        Assert.NotNull(item.Map);
        Assert.True(item.Map!.IsUnidentified);

        var result = parser.Parse("物品種類: 換界石\n階級: 15\n稀有度: 稀有\n未鑑定");

        Assert.True(result.Map!.IsUnidentified);
        Assert.False(result.IsAutoManageable);
        Assert.True(item.Map.IsParseComplete);
    }

    [Fact]
    public void Parse_UnsupportedItemKind_ReturnsNoMap()
    {
        var parser = TestFixtures.CreateParser();

        var result = parser.Parse("物品種類: 通貨\n物品等級: 1");

        Assert.Null(result.Map);
        Assert.Contains(result.Issues, issue => issue.Code == "unsupported-class");
        Assert.False(result.IsAutoManageable);
    }

    [Fact]
    public void Parse_MissingTier_ReturnsNoMap()
    {
        var parser = TestFixtures.CreateParser();

        var result = parser.Parse("物品種類: 換界石\n稀有度: 稀有");

        Assert.Null(result.Map);
        Assert.Contains(result.Issues, issue => issue.Code == "missing-tier");
    }

    [Fact]
    public void Parse_RepeatedAffix_KeepsEveryObservation()
    {
        var parser = TestFixtures.CreateParser();
        const string tooltip =
            "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n物品稀有度: +35%\n物品稀有度: +50%";

        var result = parser.Parse(tooltip);

        Assert.True(result.IsAutoManageable);
        Assert.Equal(2, result.Map!.Affixes.Count);
        Assert.Equal([35m, 50m], result.Map.Affixes.Select(observation => observation.Value).ToArray());
    }

    [Fact]
    public void Parse_LineMatchingSeveralAffixIds_IsFlaggedAsAmbiguous()
    {
        var ambiguousLocale = TestFixtures.Locale with
        {
            Affixes = TestFixtures.Locale.Affixes
                .Append(new AffixDefinition("duplicate_item_rarity", "%", [@"^物品稀有度:\s*\+?(?<value>\d+)%$"]))
                .ToArray()
        };
        var parser = new ItemTextParser(ambiguousLocale);
        const string tooltip = "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n物品稀有度: +35%";

        var result = parser.Parse(tooltip);

        Assert.Contains(result.Issues, issue => issue.Code == "ambiguous-affix-line");
        Assert.False(result.Map!.IsParseComplete);
        Assert.False(result.IsAutoManageable);
    }

    [Fact]
    public void Parser_RejectsPatternsWithoutAValueCaptureGroup()
    {
        var invalid = TestFixtures.Locale with
        {
            Affixes =
            [
                new AffixDefinition("bad", "%", [@"^物品稀有度:\s*\+?\d+%$"])
            ]
        };

        var exception = Assert.Throws<ArgumentException>(() => new ItemTextParser(invalid));
        Assert.Contains("value", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
