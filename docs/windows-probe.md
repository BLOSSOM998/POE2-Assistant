# Windows 文本读取探针

这一层解决的是“把悬停地图的文本读出来”，还不是自动整理器。它使用游戏的 `Ctrl+C` 复制功能，不使用 OCR、不读取游戏内存、不注入进程。

## 已实现

- 全局热键：在探测程序运行期间临时占用 `F8`（可用 `--key` 改为其他 F 键）。
- 输入：用 Win32 `SendInput` 向前台窗口发送 Ctrl+C；默认使用键盘扫描码，也支持切换成虚拟键模式用于排查兼容性。
- 剪贴板：读取 `CF_UNICODETEXT`；`OpenClipboard` 被其他程序短暂占用时会重试。
- 新鲜度：发送前记录 `GetClipboardSequenceNumber()`，只有序号变化才读取；超时不会把旧剪贴板内容当成结果。
- 解析：把读到的文本交给现有的 `ItemTextParser`，同时保留原始文本、解析结果和未识别行。
- 取证：`--save` 会把读到的原始文本按时间戳保存到本地目录，方便确认字段和格式、补全词缀目录。

核心代码：

- `src/Poe2MapSort.Core/Capture/ClipboardContracts.cs`：`ItemTextCapturer` 及可测试的接口。
- `src/Poe2MapSort.Windows/Clipboard/Win32ClipboardTextAccessor.cs`
- `src/Poe2MapSort.Windows/Input/Win32CopyCommandSender.cs`
- `src/Poe2MapSort.Windows/Input/Win32HotKey.cs`
- `src/Poe2MapSort.Windows/Windowing/Win32ForegroundWindow.cs`
- `src/Poe2MapSort.Probe/Program.cs`

## 在 Windows 上运行

需要 .NET 10 SDK。在仓库根目录打开 PowerShell：

```powershell
dotnet run --project src/Poe2MapSort.Probe -c Release -- `
  --locale samples/weighted.locale.json `
  --save captures
```

启动后：

1. 切回游戏，打开地图仓库，把鼠标悬停在一张地图上，让物品提示显示出来。
2. 按 `F8`。探测程序会发送一次 Ctrl+C，读取剪贴板，并在控制台打印解析结果。
3. 原始文本会保存在 `captures/capture-*.txt`。该目录已被 `.gitignore` 忽略。
4. 可继续悬停并再按 `F8`；按控制台中的 Ctrl+C 退出。退出后 F8 被释放。

如果游戏窗口标题已知，可以加 `--window-title "Path of Exile"`，让探测程序在热键触发时确认前台窗口标题包含该字符串；不加时会把当前前台窗口当作游戏。

也可以先发布成 Windows 可执行文件再运行（需要目标机器安装 .NET 10 运行时）：

```powershell
dotnet publish src/Poe2MapSort.Probe -c Release -r win-x64 --self-contained false -o artifacts\probe
.\artifacts\probe\Poe2MapSort.Probe.exe --locale samples\weighted.locale.json --save captures
```

## 选项

| 选项 | 说明 |
| --- | --- |
| `--locale <file>` | 必填。词缀目录 JSON；当前真实规则可用 `samples/weighted.locale.json`，但其中标签还是临时的 |
| `--save <dir>` | 保存成功读取的原始地图文本 |
| `--show-text` | 在控制台打印原始文本 |
| `--key F1..F12` | 修改热键，默认 `F8`；只注册无修饰键 |
| `--input-mode scan` | 默认。按键盘扫描码发送 Ctrl+C |
| `--input-mode virtual` | 按虚拟键发送 Ctrl+C，用于判断游戏是否忽略扫描码事件 |
| `--window-title <text>` | 只有前台窗口标题包含该文本时才读取 |
| `--once` | 一次读取尝试后退出，成功且可自动处理时退出码为 0 |
| `--help` | 帮助 |

## 结果怎么判断

控制台会输出地图类别、阶级、稀有度、是否未鉴定、解析是否完整、词缀值和解析问题；保存的原始文本是下一步校准词缀目录的依据。

- 显示“读取成功”但解析问题很多：说明文本已经读到了，需要拿原始文本调整词缀目录中的头部行和标签。
- 提示剪贴板序号没有变化：常见原因是光标没有悬停在地图上、物品提示还没出现、游戏不接受合成键盘输入，或前台窗口标题过滤不匹配。
- `OpenClipboard` / `GlobalLock` 失败：剪贴板被其他程序抢占，重试仍失败时可重新按热键。
- 发送输入失败：检查游戏和探测程序是否在同一权限级别（游戏以管理员运行而探测程序不是时会失败）。

## 边界

- 这个程序只读取**鼠标当前悬停的一个物品**，不会自动打开仓库或移动鼠标扫格子。
- 它会修改剪贴板内容，且当前不会恢复用户原来的剪贴板。
- 尚未实现：仓库网格扫描、物品位置与占用判断、WPF 主界面/覆盖层、自动搬动、执行日志和急停。
- 发送合成 Ctrl+C 和后续自动搬动都有违反游戏服务条款及账号处罚的风险；目前只应在确认必要性后用于采集文本样本。

## 当前仍需真实游戏验证

代码可以在 macOS 上交叉编译检查，但 `SendInput`、热键和剪贴板的实际行为只能在 Windows 上验证。还需要用真实复制的地图文本确认 `怪物效…` 的准确标签、物品头部行、阶级字段和数值格式。
