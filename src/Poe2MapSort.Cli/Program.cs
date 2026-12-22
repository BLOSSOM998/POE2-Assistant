using System.Globalization;
using System.Text;
using Poe2MapSort.Core;
using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Serialization;
using Poe2MapSort.Core.Weighted;

namespace Poe2MapSort.Cli;

internal static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return args.Length == 0 ? 2 : 0;
        }

        try
        {
            return args[0] switch
            {
                "parse" when args.Length == 3 => ParseTooltip(args[1], args[2]),
                "check" when args.Length == 3 => CheckRules(args[1], args[2]),
                "check-weighted" when args.Length == 3 => CheckWeightedPolicy(args[1], args[2]),
                _ => PrintUsageAndFail()
            };
        }
        catch (Exception exception) when (exception is
            FileNotFoundException or
            DirectoryNotFoundException or
            InvalidDataException or
            ArgumentException or
            System.Text.RegularExpressions.RegexParseException)
        {
            Console.Error.WriteLine($"错误: {exception.Message}");
            return 2;
        }
    }

    private static int CheckRules(string localePath, string rulesPath)
    {
        var locale = JsonGameData.ReadLocale(localePath);
        _ = new ItemTextParser(locale);
        var pack = JsonGameData.ReadRulePack(rulesPath);
        var diagnostics = Core.Rules.RulePackValidator.Validate(pack, locale);

        Console.WriteLine($"词缀目录: {locale.Locale} ({locale.Affixes.Count} 个词缀定义)");
        Console.WriteLine($"规则包: {pack.Locale} ({pack.Groups.Count} 个组, {pack.Queries.Count} 个搜索预设)");

        if (diagnostics.Count == 0)
        {
            Console.WriteLine("校验通过。");
            return 0;
        }

        foreach (var diagnostic in diagnostics)
        {
            Console.WriteLine($"[{diagnostic.Severity}] {diagnostic.Code}: {diagnostic.Message}");
        }

        return diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) ? 1 : 0;
    }

    private static int CheckWeightedPolicy(string localePath, string policyPath)
    {
        var locale = JsonGameData.ReadLocale(localePath);
        _ = new ItemTextParser(locale);
        var policy = JsonGameData.ReadWeightedPolicy(policyPath);
        var diagnostics = WeightedPolicyValidator.Validate(policy, locale);

        Console.WriteLine($"词缀目录: {locale.Locale} ({locale.Affixes.Count} 个词缀定义)");
        Console.WriteLine($"权重策略: {policy.Criteria.Count} 个命中项, {policy.Layouts.Count} 个阶级布局, {policy.Queries.Count} 个搜索预设");

        if (diagnostics.Count == 0)
        {
            Console.WriteLine("校验通过。");
            return 0;
        }

        foreach (var diagnostic in diagnostics)
        {
            Console.WriteLine($"[{diagnostic.Severity}] {diagnostic.Code}: {diagnostic.Message}");
        }

        return diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error) ? 1 : 0;
    }

    private static int ParseTooltip(string localePath, string tooltipPath)
    {
        var locale = JsonGameData.ReadLocale(localePath);
        var parser = new ItemTextParser(locale);
        var text = File.ReadAllText(tooltipPath);
        var result = parser.Parse(text);

        Console.WriteLine($"指纹: {result.Fingerprint}");
        Console.WriteLine($"自动整理可用: {(result.IsAutoManageable ? "是" : "否")}");

        if (result.Map is { } map)
        {
            Console.WriteLine($"物品类别: {map.ClassId}");
            Console.WriteLine($"阶级: {map.Tier}");
            Console.WriteLine($"稀有度: {map.Rarity}");
            Console.WriteLine($"未鉴定: {(map.IsUnidentified ? "是" : "否")}");
            Console.WriteLine($"解析完整: {(map.IsParseComplete ? "是" : "否")}");
            Console.WriteLine($"词缀数量: {map.Affixes.Count}");
            foreach (var affix in map.Affixes)
            {
                var value = affix.Value.ToString(CultureInfo.InvariantCulture);
                Console.WriteLine($"  {affix.AffixId} = {value}{affix.Unit}");
            }
        }
        else
        {
            Console.WriteLine("未生成地图记录。");
        }

        if (result.Issues.Count > 0)
        {
            Console.WriteLine("问题:");
            foreach (var issue in result.Issues)
            {
                var suffix = issue.Line is null ? string.Empty : $" | {issue.Line}";
                Console.WriteLine($"  [{issue.Code}] {issue.Message}{suffix}");
            }
        }

        return result.IsAutoManageable ? 0 : 1;
    }

    private static int PrintUsageAndFail()
    {
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("用法:");
        Console.WriteLine("  Poe2MapSort.Cli check <locale.json> <rules.json>");
        Console.WriteLine("  Poe2MapSort.Cli check-weighted <locale.json> <policy.json>");
        Console.WriteLine("  Poe2MapSort.Cli parse <locale.json> <tooltip.txt>");
        Console.WriteLine();
        Console.WriteLine("check  校验规则结构、搜索预设引用和词缀 ID。");
        Console.WriteLine("check-weighted  校验命中项、阈值、分页布局和搜索预设。");
        Console.WriteLine("parse  用词缀目录解析游戏内复制的地图文本，并列出未识别行。");
    }
}
