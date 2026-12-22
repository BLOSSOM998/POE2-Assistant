# POE2-Assistant / Poe2MapSort — DSH 项目交接

本文件会在 DSH 打开仓库根目录时作为项目指令自动载入。它是压缩后的工程上下文；详细资料看 [README.md](README.md)、[规则与数据格式](docs/rules.md)、[权重命中与分页排序](docs/weighted-criteria.md) 和 [Windows 文本读取探针](docs/windows-probe.md)，不需要依赖之前的聊天记录。

## 项目边界

- 这是给流放之路2 国际服繁体中文客户端的**外部 Windows 辅助程序**。DSH 只是开发客户端，本项目不是 DSH 插件或组合包，没有 `cordis.patch.yml`、插件清单或 DSH profile 需要维护。
- 核心用 .NET 10，架构分为：`Core`（解析/规则/权重/规划/模拟/捕获编排）、`Windows`（Win32 剪贴板、SendInput、热键、前台窗口）、`Probe`（单物品读取探针）、`Cli`（配置检查）和测试。界面尚未实现。
- 不注入游戏、不读取游戏内存、不修改游戏文件。唯一会向游戏发送输入的是 `Probe`：按下热键后发送一次 Ctrl+C；它不会移动地图。自动化仍有违反游戏服务条款和封号风险。
- 代码通过 SSH 推送到 `github.com/BLOSSOM998/POE2-Assistant` 的 `main`。不要 force push 或改写历史。用户在 Windows 上继续操作。

## 当前状态（2026-12-22 交接）

- 功能基线提交：`608eb5c`。64 个核心测试通过；Windows 项目能在 macOS 上交叉编译，`win-x64` publish 成功。
- **尚未在真实 Windows/游戏中运行验证**：`SendInput` 是否被游戏接受、全局热键是否可靠、真实剪贴板行为都未确认。
- 没有真实地图提示文本。`samples/weighted.locale.json` 的词缀标签是临时的；`怪物效.{0,2}` 的完整标签、物品类别/阶级/稀有度等头部行必须用真实复制文本确认。
- 尚未实现：仓库网格扫描、格子占用判断、跨页搬运、自动执行、执行日志/急停恢复、WPF 主界面和覆盖层。
- 没有真实的仓库页映射或 UI 校准。`samples/weighted-policy.json` 里的 `tier15-hits4` 等区域 ID 是占位名。

## 已确认的业务规则

用户指定的四个命中项，**分别计数**，不要把后两个合并：

1. `怪群大小` ≥ 25（`pack_size`）
2. `換界石掉落機率` ≥ 100（`waystone_drop`）
3. `物品稀有度` ≥ 20（`item_rarity`）
4. `怪物效…` ≥ 20（`monster_effectiveness`；临时正则 `怪物效.{0,2}`）

排序：

- 第一排序键是命中项数量：每个阶级按 4/3/2/1 命中各放一个地图仓库子页；0 命中放该阶级地图仓库的另一个子页。
- 同命中档内按总分降序：每个已命中项贡献 `实际值 ÷ 门槛`，未命中项不计分；恰好等于门槛算命中。0 命中档的分数恒为 0。
- 同一词缀重复出现时用 `highest` 选值；`only` 被策略校验器禁止。每个命中项只计一次。
- 关键字正则仅作为游戏搜索预设保存，原样保留，不参与命中判断或分数计算。四条单项正则之外还保留了“物品稀有度和怪物效…用空格相连”的联合搜索预设。
- 归类模式只保证组所在页，不保证页内排序；需要严格顺序时用重建模式。权重布局当前按一个阶级操作，重建需要同阶级且足够大的暂存区，五个目标页都应纳入管理范围。

这些规则已落地在 `WeightedCriteriaPolicy`、`WeightedCriteriaEvaluator`、`WeightedCriteriaPlanner` 和对应测试中；不要用原始正则在程序里直接算分。

## 不可破坏的安全不变量

- 未鉴定、类别不符、文本解析不完整或无法识别的物品：归类跳过并告警，重建拒绝整个方案。
- 重建前必须验证：文本可信、每个物品有明确目标、排序值齐全、所有目标在管理范围内、暂存区有足够空格。容量不足时拒绝。
- 分类遇到目标全满且无可用移动序列时返回 `classification-deadlock`，不生成部分方案。
- 方案生成后必须经 `PlanSimulator` 验证源格/目标格/指纹/占用；所有方案只能在离线模拟通过后才可能被执行。
- 未验证真实游戏界面和输入前，不要实现或启用自动搬动。当前只允许文本读取探针。

## 代码入口

- `src/Poe2MapSort.Core/Parsing/ItemTextParser.cs`：文本 → `ParsedTooltip`（指纹、`MapRecord`、问题列表）。
- `src/Poe2MapSort.Core/Capture/ClipboardContracts.cs`：`ItemTextCapturer`，比较剪贴板版本，超时不接受旧文本。
- `src/Poe2MapSort.Core/Weighted/`：四个命中项、归一化分数和五档布局。
- `src/Poe2MapSort.Windows/`：`Win32ClipboardTextAccessor`、`Win32CopyCommandSender`（scan/virtual 两种模式）、`Win32HotKey`、前台窗口标题。
- `src/Poe2MapSort.Probe/Program.cs`：Windows 单物品读取探针。
- `tests/Poe2MapSort.Core.Tests/`：解析、规划、模拟、权重规则、剪贴板捕获。`captures/` 是本地样本目录并被 `.gitignore` 忽略，不要把捕获文本提交进去。

## 常用命令

在仓库根目录执行；Windows PowerShell 示例：

```powershell
dotnet test Poe2MapSort.sln
dotnet build Poe2MapSort.sln -c Release
dotnet run --project src/Poe2MapSort.Cli -- check-weighted samples/weighted.locale.json samples/weighted-policy.json
dotnet run --project src/Poe2MapSort.Probe -c Release -- --locale samples/weighted.locale.json --save captures
```

探针用法：切回游戏、打开地图仓库、悬停在某张地图上，等提示出现后按 `F8`（可用 `--key` 改成 F1..F12）。默认用扫描码；`--input-mode virtual` 用于排查兼容性。`--show-text` 打印原文，`--once` 读一次后退出。Windows 上需安装 .NET 10 SDK/运行时；其他平台只能做构建检查，不能验证 Windows 行为。

## 下一步（Windows 上继续）

1. 用探针读出真实地图提示的原始文本，保存到 `captures/`，确认四个词缀的准确标签（尤其 `怪物效…`）和地图头部字段。
2. 用真实样本替换/校准 `samples/weighted.locale.json` 和 `weighted-policy.json`；确认 JSON 校验和 64 个测试仍通过，并为新样张补充解析测试。
3. 确认每个阶级的 4/3/2/1/0 五个目标子页、可用暂存页、网格尺寸、分辨率、窗口模式和 UI 缩放。
4. 再实现仓库网格扫描和占用判断（当前无方案，**不要用合成标记猜占用**），以及 WPF 主界面/覆盖层。
5. 最后才做带确认、急停、日志和失败恢复的搬动执行器；实现前先检查是否需要用户再次明确同意自动输入。
