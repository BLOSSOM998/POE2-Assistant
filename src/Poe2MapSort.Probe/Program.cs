using System.Globalization;
using System.Text;
using Poe2MapSort.Core.Capture;
using Poe2MapSort.Core.Parsing;
using Poe2MapSort.Core.Serialization;
using Poe2MapSort.Windows.Clipboard;
using Poe2MapSort.Windows.Input;
using Poe2MapSort.Windows.Windowing;

namespace Poe2MapSort.Probe;

internal static class Program
{
    private const int HotKeyId = 0x5045;
    private const uint ModNoRepeat = 0x4000;
    private const string DefaultKey = "F8";

    private static readonly IReadOnlyDictionary<string, uint> FunctionKeys =
        new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["F1"] = 0x70,
            ["F2"] = 0x71,
            ["F3"] = 0x72,
            ["F4"] = 0x73,
            ["F5"] = 0x74,
            ["F6"] = 0x75,
            ["F7"] = 0x76,
            ["F8"] = 0x77,
            ["F9"] = 0x78,
            ["F10"] = 0x79,
            ["F11"] = 0x7A,
            ["F12"] = 0x7B
        };

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        if (args.Contains("--help", StringComparer.Ordinal) ||
            args.Contains("-h", StringComparer.Ordinal))
        {
            PrintUsage();
            return 0;
        }

        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("Poe2MapSort.Probe 只能在 Windows 上运行。");
            return 2;
        }

        if (!TryParseOptions(args, out var options, out var argumentError))
        {
            Console.Error.WriteLine(argumentError);
            PrintUsage();
            return 2;
        }

        try
        {
            var locale = JsonGameData.ReadLocale(options!.LocalePath);
            var parser = new ItemTextParser(locale);
            var sender = new Win32CopyCommandSender(options.InputMode);
            var capturer = new ItemTextCapturer(
                new Win32ClipboardTextAccessor(),
                sender,
                parser);

            if (!Win32HotKey.TryRegister(
                    HotKeyId,
                    ModNoRepeat,
                    FunctionKeys[options.Key],
                    out var hotKey,
                    out var hotKeyError))
            {
                Console.Error.WriteLine(hotKeyError);
                return 2;
            }

            using (hotKey)
            {
                Console.WriteLine($"词缀目录: {locale.Locale}");
                Console.WriteLine($"快捷键: {options.Key}（仅本工具运行期间生效）。");
                Console.WriteLine("请把鼠标悬停在地图上，然后按该键；本程序会发送 Ctrl+C 并读取剪贴板。");
                Console.WriteLine("本程序会读取当前剪贴板内容并可能替换为地图文本。按 Ctrl+C 退出探测程序。");

                while (true)
                {
                    if (!Win32HotKey.WaitForHotKey(HotKeyId, out var waitError))
                    {
                        Console.Error.WriteLine(waitError);
                        return 2;
                    }

                    if (options.WindowTitle is not null)
                    {
                        var title = Win32ForegroundWindow.GetTitle(Win32ForegroundWindow.GetHandle());
                        if (!title.Contains(options.WindowTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            Console.WriteLine(
                                $"当前前台窗口标题为 \"{title}\"，不包含 \"{options.WindowTitle}\"；本次未读取。");
                            if (options.Once)
                            {
                                return 1;
                            }

                            continue;
                        }
                    }

                    var result = capturer.CaptureAsync().GetAwaiter().GetResult();
                    var savedPath = result.Status == ItemTextCaptureStatus.Captured
                        ? TrySave(options.SaveDirectory, result.Text!)
                        : null;

                    PrintResult(result, options.ShowText, savedPath);

                    if (options.Once)
                    {
                        return result.Parsed?.IsAutoManageable == true ? 0 : 1;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is
            FileNotFoundException or
            DirectoryNotFoundException or
            InvalidDataException or
            ArgumentException or
            InvalidOperationException)
        {
            Console.Error.WriteLine($"错误: {exception.Message}");
            return 2;
        }
    }

    private static bool TryParseOptions(
        string[] args,
        out ProbeOptions? options,
        out string? error)
    {
        options = null;
        error = null;

        string? localePath = null;
        string? saveDirectory = null;
        string? windowTitle = null;
        var key = DefaultKey;
        var inputMode = CopyInputMode.ScanCode;
        var once = false;
        var showText = false;

        for (var index = 0; index < args.Length; index++)
        {
            var current = args[index];
            switch (current)
            {
                case "--locale":
                    if (!TryTakeValue(args, ref index, out localePath))
                    {
                        error = "--locale 需要一个文件路径。";
                        return false;
                    }

                    break;
                case "--save":
                    if (!TryTakeValue(args, ref index, out saveDirectory))
                    {
                        error = "--save 需要一个目录路径。";
                        return false;
                    }

                    break;
                case "--window-title":
                    if (!TryTakeValue(args, ref index, out windowTitle))
                    {
                        error = "--window-title 需要一段窗口标题文本。";
                        return false;
                    }

                    break;
                case "--key":
                    if (!TryTakeValue(args, ref index, out var keyName) ||
                        !FunctionKeys.ContainsKey(keyName))
                    {
                        error = "--key 必须是 F1 到 F12。";
                        return false;
                    }

                    key = keyName.ToUpperInvariant();
                    break;
                case "--input-mode":
                    if (!TryTakeValue(args, ref index, out var modeName))
                    {
                        error = "--input-mode 必须是 scan 或 virtual。";
                        return false;
                    }

                    inputMode = modeName.ToLowerInvariant() switch
                    {
                        "scan" => CopyInputMode.ScanCode,
                        "virtual" => CopyInputMode.VirtualKey,
                        _ => inputMode
                    };
                    if (modeName is not ("scan" or "virtual"))
                    {
                        error = "--input-mode 必须是 scan 或 virtual。";
                        return false;
                    }

                    break;
                case "--once":
                    once = true;
                    break;
                case "--show-text":
                    showText = true;
                    break;
                default:
                    error = $"未知参数: {current}";
                    return false;
            }
        }

        if (string.IsNullOrWhiteSpace(localePath))
        {
            error = "必须提供 --locale <locale.json>。";
            return false;
        }

        options = new ProbeOptions(
            Path.GetFullPath(localePath),
            key,
            inputMode,
            once,
            showText,
            saveDirectory is null ? null : Path.GetFullPath(saveDirectory),
            windowTitle);
        return true;
    }

    private static bool TryTakeValue(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            value = string.Empty;
            return false;
        }

        index++;
        value = args[index];
        return true;
    }

    private static string? TrySave(string? directory, string text)
    {
        if (directory is null)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(directory);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var path = Path.Combine(directory, $"capture-{stamp}.txt");
            for (var suffix = 1; File.Exists(path); suffix++)
            {
                path = Path.Combine(directory, $"capture-{stamp}-{suffix}.txt");
            }

            File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"保存原始文本失败: {exception.Message}");
            return null;
        }
    }

    private static void PrintResult(
        ItemTextCaptureResult result,
        bool showText,
        string? savedPath)
    {
        Console.WriteLine();
        if (result.Status != ItemTextCaptureStatus.Captured)
        {
            Console.WriteLine($"读取失败 [{result.Status}]: {result.Error}");
            return;
        }

        Console.WriteLine($"读取成功，原始文本 {result.Text!.Length} 个字符。");
        if (showText)
        {
            Console.WriteLine("----- 原始文本开始 -----");
            Console.WriteLine(result.Text);
            Console.WriteLine("----- 原始文本结束 -----");
        }

        if (savedPath is not null)
        {
            Console.WriteLine($"原始文本已保存: {savedPath}");
        }

        var parsed = result.Parsed!;
        if (parsed.Map is { } map)
        {
            Console.WriteLine($"地图类别: {map.ClassId}");
            Console.WriteLine($"阶级: {map.Tier}");
            Console.WriteLine($"稀有度: {map.Rarity}");
            Console.WriteLine($"未鉴定: {(map.IsUnidentified ? "是" : "否")}");
            Console.WriteLine($"解析完整: {(map.IsParseComplete ? "是" : "否")}");
            Console.WriteLine($"自动整理可用: {(parsed.IsAutoManageable ? "是" : "否")}");
            Console.WriteLine($"词缀数量: {map.Affixes.Count}");
            foreach (var affix in map.Affixes)
            {
                Console.WriteLine(
                    $"  {affix.AffixId} = {affix.Value.ToString(CultureInfo.InvariantCulture)}{affix.Unit}");
            }
        }
        else
        {
            Console.WriteLine("未生成地图记录，文本不是可识别的地图。");
        }

        if (parsed.Issues.Count > 0)
        {
            Console.WriteLine("解析问题:");
            foreach (var issue in parsed.Issues)
            {
                var suffix = issue.Line is null ? string.Empty : $" | {issue.Line}";
                Console.WriteLine($"  [{issue.Code}] {issue.Message}{suffix}");
            }
        }

        Console.WriteLine("可再次悬停并按键，或按 Ctrl+C 退出。");
    }

    private static void PrintUsage()
    {
        Console.WriteLine("用法:");
        Console.WriteLine("  Poe2MapSort.Probe --locale <locale.json> [选项]");
        Console.WriteLine();
        Console.WriteLine("选项:");
        Console.WriteLine("  --key F8               全局热键，只支持 F1..F12；默认 F8");
        Console.WriteLine("  --input-mode scan      发送 Ctrl+C 的方式: scan 或 virtual；默认 scan");
        Console.WriteLine("  --window-title <文本>  仅当前台窗口标题包含该文本时读取（可选）");
        Console.WriteLine("  --save <目录>          把每次成功读取的原始文本保存到该目录");
        Console.WriteLine("  --show-text            在控制台打印原始地图文本");
        Console.WriteLine("  --once                 完成一次读取后退出");
        Console.WriteLine("  --help                 显示本帮助");
        Console.WriteLine();
        Console.WriteLine("用法示例:");
        Console.WriteLine("  dotnet run --project src/Poe2MapSort.Probe -c Release -- " +
                          "--locale samples/weighted.locale.json --save captures");
    }

    private sealed record ProbeOptions(
        string LocalePath,
        string Key,
        CopyInputMode InputMode,
        bool Once,
        bool ShowText,
        string? SaveDirectory,
        string? WindowTitle);
}
