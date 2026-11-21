# 设置窗卡顿重构审阅（2026-11-21）

> 审阅对象：`docs/archive/reviews/2026/2026-11-21-settings-stutter-diagnosis-设置窗卡顿根因与重构方案.md` §7.2 批次 A–E。
> 审阅方式：作者 ≠ 审阅者；每个批次独立成节、独立给 verdict。定级 P0–P3，P0/P1 存在即 `needs_revision`。
> 审阅基线：当前工作树（批次 A–E 未提交改动共存）。本报告只读代码与文档，不修改生产代码。
> 运行时段（`--selftest` / 截图 / `--perf-settings`）按团队约定由 Lead 串行执行，本报告不做运行时结论。
> 单测与构建使用任务 verify 的 `Global\MirrorpondHUDBuild` 命名互斥体命令执行。

---

## 批次 A：磁盘与设备枚举后台化（t1，P0-01 / P0-03）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（无 P0/P1；P2 × 2、P3 × 3）

### A.1 结论摘要

- 报告 §3 P0-01 的根因链已按修复方向逐条落地：`DriveType` 先过滤、卷查询移出 UI 线程、单盘/整轮超时、单飞、失败保留旧快照并节流告警。
- P0-03 的采样锯齿已消除：`SampleDrives` 只触发后台刷新并读不可变快照，采样线程不等待任何卷查询。
- 设置窗侧全部改为「读快照 + 冷缓存占位 + 后台回填」，并且占位项按设置值补齐下标，`ReadUi` 不会把用户原 GPU / 网卡 / 磁盘选择静默洗成默认值。
- 未触碰 AGENTS 红线（DTO / P-Invoke / XAML 契约、零 NuGet、空 catch、中文注释）；失败可见语义基本成立，但**已有快照后的刷新失败在 UI 侧不可见**（A-02）与**单盘慢盘会让整轮作废**（A-01）两处需要后续收紧，均不构成阻断。
- 报告中「断网盘下开窗 < 800ms」「采样间隔 ±20%、连续 60s 无 >1s 空档」属运行时段验收，本审阅只做代码级证明，实测留给 t11 / Lead 串行复测。

### A.2 逐条核对 t1 acceptance

| # | t1 验收项 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | 网络盘 / 光驱 / 可移动盘不会被 `IsReady` 探测，固定盘枚举结果正确 | 通过 | `src/Metrics/MetricEngine.cs:458-470`（只收集 `Name` + `DriveType`）→ `:493-500`（仅 `Fixed` 进候选）→ `:600-619`（只对候选做 `IsReady`）；`tests/MirrorpondHUD.Tests/SettingsDeviceProviderTests.cs:27-62` 覆盖 `Network/Removable/CDRom/NoRootDirectory` 均不进入 probe |
| 2 | 断网盘场景下 `LoadUi` 路径不再出现 >100ms 的同步磁盘查询，不再出现 8 秒空档 | 通过（代码级） | UI 调用链 `SettingsWindow.Load.cs:153-164` → `SettingsDeviceCatalog.GetFixedDrives`（`src/Ui/SettingsDeviceCatalog.cs:159-173`）→ `SettingsDeviceProvider.TryGetDrives`（`src/Ui/Settings/SettingsDeviceProvider.cs:89-95`）→ `MetricEngine.ReadDrives` 只 `RequestDriveRefresh()` + 读快照（`src/Metrics/MetricEngine.cs:418-430`）；全仓库 `DriveInfo` 只剩枚举后台线程内两处（`:458`、`:605`）。运行时冻结时长待 t11/Lead 复测 |
| 3 | 采样线程在断网盘下保持 `RefreshMs` ±20%，无 >1s 空档 | 通过（代码级） | `SampleDrives` 只 `RequestDriveRefresh()` + `CurrentDriveSnapshot`（`src/Metrics/MetricEngine.cs:627-646`）；`BackgroundSnapshot.EnsureFresh` 非阻塞、TTL 内直接返回 null（`:815-838`）。60s 采样间隔实测待 Lead |
| 4 | 枚举失败时 `DeviceEnumerationFailed` 置位、状态行提示，用户原 GPU/网卡/磁盘选择不被覆盖 | 基本通过，见 A-02 | GPU/网卡：`SettingsDeviceCatalog.cs:56-97`、`:121-152` + `SettingsWindow.Load.cs:638-650` 的 `_devicesUnreliable` 保存保护；磁盘：占位项让 `ReadUi` 的「全选 = 空列表」语义保持原白名单（`SettingsWindow.Sources.cs:94-126`、`SettingsWindow.Load.cs:652-661`）；冷启动失败的状态行在 `SettingsWindow.Load.cs:161-163`、回填期失败在 `SettingsWindow.Sources.cs:218-227`。**已有快照后的刷新失败不会进状态行，只进节流日志（A-02）** |
| 5 | 零 NuGet、失败可见、未改 `Settings` DTO 与 P/Invoke 布局 | 通过 | `git diff --stat -- src/Contracts` 为空；`git diff --stat -- '*.csproj' '*.props' '*.targets'` 为空；批次 A 6 个文件均无 `StructLayout` / `DllImport` 改动（`MetricEngine.cs` 的 `MemoryStatusEx` 段未在 diff 中出现）；`tools/check-empty-catches.ps1` 输出 `[OK] 空 catch 棘轮通过`（27 = 基线）；新增 catch 全部为 `catch (Exception ex)` 且携带原因（`SettingsDeviceProvider` / `ProbeFixedDrive` 返回 `Fail(warning)`，由 `BackgroundSnapshot` 统一 `LogThrottle`；`MetricEngine` 内直接 `Log.Warn`）；新增注释均为简体中文 |

### A.3 逐条核对报告 §3 / §7.2

| 报告要求 | 结果 | 证据 |
| --- | --- | --- |
| P0-01 修复方向 1：先 `DriveType` 过滤，`IsReady` 只对固定盘求值 | 通过 | `MetricEngine.cs:462-463`（顺序 + 注释）、`:493-500` |
| P0-01 修复方向 2：设备枚举移出 UI 线程，UI 只读不可变快照，冷缓存先占位 | 通过 | `BackgroundSnapshot` 统一在 `Task.Run` 上跑工厂（`MetricEngine.cs:820-838`）；设置窗 `Fill*` 全部读快照 + `SettingsWindow.Sources.cs:60-140` 占位、`:195-228` 回填；`SettingsWindow.Load.cs:153` 只做 `BeginEnumeration`（非阻塞） |
| P0-01 修复方向 3：单盘 200–300ms、整体 1s 封顶；单飞；失败保留原值 + 状态行原因 | 部分通过 | 超时/单飞/保留旧值全部落地（`:69-78`、`:538-581`、`:840-883`）；**「状态行原因」只在「从未成功过」时出现，已有快照后的失败只进日志（A-02）** |
| P0-01 修复方向 4 / P0-03：设置与采样共用同一 provider，采样线程不做可能阻塞的卷查询 | 通过 | 磁盘共用 `MetricEngine.DriveSnapshots`（`SettingsDeviceProvider.cs:89-95`、`:56-62`）；`SampleDrives` 不等待 |
| §7.2 批次 A：`MetricEngine.EnumerateFixedDrives` 顺序；新增后台 provider；`SettingsDeviceCatalog` / `SettingsWindow.Sources` 读快照；`GetDriveSnapshot` 单飞与超时 | 通过 | 见上；旧 `GetDriveSnapshot()` 同步枚举实现已删除（`MetricEngine.cs:414-430` 替换为快照读取） |
| §7.2 验收：断网盘下开窗 < 800ms；采样稳定；无 8 秒空档日志 | 代码级达成，运行时待复测 | 见 A.2 #2/#3；本审阅未运行 `--selftest` / 截图 / `--perf-settings` |

**说明（范围边界）**：报告 P0-02（换主题 / 换外观包仍走 `LoadUi`）属批次 B，本批次不负责；批次 A 只保证这些路径不再重付磁盘/PDH 同步阻塞。因此「换主题 <300ms」不在本批次裁决范围。

### A.4 Findings

#### A-01（P2 / medium）单盘超时或失败会让整轮作废，健康盘数据一并丢弃

- 文件：`src/Metrics/MetricEngine.cs:569-580`（另见 `:480`）
- 问题：`ProbeFixedDrives` 中任一探针超时（`:563-567`）或返回 `Fail`（`:569-574`）都会置 `warning`，最后 `:580` 用 `warning is null ? drives : null` 把**整轮**判为失败。调用方 `EnumerateFixedDrives` 在 `:480` 因此返回 `HasValue=false`，`BackgroundSnapshot` 按「失败保留上一份快照」处理。后果：多固定盘机器上只要有一块慢盘（休眠 HDD 唤醒、BitLocker 解锁、坏盘）持续超过 300ms，健康盘的数据也永远发布不出去；冷启动时表现为「磁盘列表/磁盘卡长期空白，状态行与日志持续报错」。旧实现虽然会卡 8 秒，但最终能拿到数据，这是一处可用性回退。
- 修复要求：把「单盘失败」与「整轮失败」区分开。建议：整轮仍发布**成功盘**的列表（顺序稳定），失败/跳过的盘写入告警并保留上一轮该盘的数据（按盘名合并）；只有当 `DriveInfo.GetDrives()` 本身失败或全部候选盘都失败时才返回 `HasValue=false`。新增单测：两个固定盘、其中一个 probe 超时 → `Drives` 仍包含另一个健康盘且带 warning。

#### A-02（P2 / medium）已有快照后的刷新失败在 UI 侧完全不可见

- 文件：`src/Ui/SettingsDeviceCatalog.cs:60-63`、`:125-135`、`:161-172`；`src/Ui/SettingsWindow.Load.cs:161-163`；`src/Ui/SettingsWindow.Sources.cs:218-227`
- 问题：`TryGetDrives` / `TryGetGpuCount` / `TryGetAdapters` 的契约是「已有成功值即返回 true」，但失败原因 `warning` 只在返回 false 的分支里被 `NotePending` 消费（`SettingsDeviceCatalog.cs:209-219`）。一旦曾经枚举成功，后续刷新失败（例如 PDH 暂时不可用、磁盘枚举超时）就只写 `LogThrottle` 日志，设置窗显示的是**静默陈旧**的列表，状态行没有任何提示；`DeviceEnumerationFailed` 也不会置位。这与报告 §3「失败保留用户原值并**在状态行给出原因**」以及 t1 acceptance #4 的字面要求有差距（原选择确实不会被覆盖，缺的是可见性）。
- 修复要求：给快照增加「最近一轮失败但仍有旧值」的可读状态（例如 `LastWarning` 已有，直接暴露 `HasStaleWarning` / `TryGet(..., out warning, out bool stale)`）。`SettingsDeviceCatalog` 在返回 true 且 `warning` 非空时也置 `DeviceEnumerationFailed`（或在状态行给出「设备列表为上次结果，刷新失败：…」），同时保持「不覆盖用户原选择」的现有行为；若担心误报，可只在 `IsRefreshing == false && warning != null`（即本轮已失败落定）时提示。补一条单测：先成功、后失败 → `TryGet` 仍返回旧值，同时失败状态可被界面读到。

#### A-03（P3 / low）`MetricEngine.GetFixedDrives()` 语义已变且无调用方，容易误用

- 文件：`src/Metrics/MetricEngine.cs:660-666`
- 问题：该 `public static` 方法现在冷启动会**静默返回空数组**（`:662` → `ReadDrives(null)` → 快照未就绪返回空），与旧语义「同步枚举后返回」不同。本仓库内已无调用方（唯一豁免是 `:12` 的注释），但保留公共 API 会让未来的 UI/自检代码把「还没枚举」当成「没有固定磁盘」。
- 修复要求：删除该方法，或改为 `[Obsolete]` 并委托给 `SettingsDeviceProvider` / 明确返回 `null` 表示未就绪；同时更新 `SettingsDeviceProvider.cs:12` 的注释引用。

#### A-04（P3 / low）「刷新网卡」只绕过快照 TTL，不失效 PDH 60s 实例缓存

- 文件：`src/Ui/Settings/SettingsDeviceProvider.cs:97-98`；`src/Metrics/PdhQuery.cs:195-223`
- 问题：`RequestAdapterRefresh` → `Adapters.RefreshNow()` 只忽略 `BackgroundSnapshot` 的 60s TTL；内层 `PdhQuery.EnumerateInstances` 仍有自己的 60s 实例缓存（`:199-207`）。因此按钮在缓存有效期内可能原样返回旧列表，与「强制重查网卡」的文案不完全一致（旧实现同样如此，不是本批次引入的回退）。
- 修复要求：刷新按钮路径在后台 provider 线程先调用 `PdhQuery.InvalidateInstanceCache()` 再枚举（不要在 UI 线程调用，避免 120ms `Sleep` 落回 UI），或把文案/日志改成「按缓存刷新网卡」。二选一，并在注释里写明缓存层级。

#### A-05（P3 / low）冷缓存单测依赖静态 provider「从未预热」的测试顺序

- 文件：`tests/MirrorpondHUD.Tests/SettingsDeviceProviderTests.cs:198-232`
- 问题：三条冷缓存断言（GPU / 网卡 / 磁盘占位）依赖「本测试进程里没有任何人调用过 `SettingsDeviceCatalog.BeginDeviceEnumeration`」这一隐含前提（文件注释已自认）。一旦未来新增测试或自检预热了静态 provider，这三条会按执行顺序偶发失败，属于测试自身脆弱，而非生产缺陷。
- 修复要求：给 `SettingsDeviceProvider` / `SettingsDeviceCatalog` 增加仅测试可见的重置入口（`internal static void ResetForTests()`，`InternalsVisibleTo("MirrorpondHUD.Tests")` 已存在），在每条冷缓存测试的构造/清理里显式重置；或改用可注入 provider 实例，避免断言依赖测试全集行为。

> 备注（不计 finding）：t1 初报「新增 11 条单测」经其在补充观察中更正为 **10 条**，与本审阅实际计数一致（`SettingsDeviceProviderTests.cs` 共 10 个 `[Fact]`，全部 PASS）。该更正不改变实现结论。

### A.5 AGENTS 红线核对

| 红线 | 结果 | 证据 |
| --- | --- | --- |
| 序列化 DTO（`Settings` / `PluginManifest` / `Extras`）不改形状 | 通过 | `git diff --stat -- src/Contracts` 为空；批次 A changedPaths 不含 Contracts |
| P/Invoke 结构体字段顺序/类型/可见性/`StructLayout` 不改 | 通过 | `MetricEngine.cs` diff 未触碰 `MemoryStatusEx` / `[DllImport]`；新增 `DriveCandidate` 是纯托管结构 |
| XAML `x:Class` / `x:Name` / 事件方法名 / 资源键不改 | 通过（批次 A 无 XAML 改动） | t1 changedPaths 不含 `*.xaml`；工作树中的 XAML 改动属批次 B/C/D，不在本批次审阅对象内 |
| 零 NuGet（生产代码） | 通过 | `git diff --stat -- '*.csproj' '*.props' '*.targets'` 为空；测试工程 xunit 属既有测试期依赖 |
| 禁止空 catch | 通过 | `tools/check-empty-catches.ps1` → `[OK] 空 catch 棘轮通过`（27 = 基线）；`MetricEngine.cs:150` 的 `catch { }` 为基线既有代码，非本批次新增 |
| 中文注释「写为什么」 | 通过 | 6 个文件新增注释均为简体中文，且解释了顺序修复、超时取舍、单飞/失败保留动机与评审编号（P0-01/P0-03、S-05、X-9） |
| 失败必须可见 | 基本通过，见 A-02 | 后台枚举失败：`LogThrottle` 失败/恢复各一条（`MetricEngine.cs:874-880`）；冷启动失败：状态行 + `DeviceEnumerationFailed` 保存保护；持续失败不刷屏 |
| 异步回调校验代次 + 停止条件 | 通过 | `SettingsWindow.Sources.cs:165-192` 用 `_deviceSnapshotGeneration` 作废晚到回填，并检查 `Dispatcher.HasShutdownStarted`；`RetryDeviceSnapshot` 上限 16×120ms ≈ 2s |
| 禁止 UI 线程无界 Join / 同步磁盘枚举 | 通过 | UI 路径无 `Join`、无 `DriveInfo`；枚举全部在 `Task.Run` 中完成，单盘/整轮均有上限 |

### A.6 本次审阅的验证证据

| 命令 | 结果 |
| --- | --- |
| `dotnet build -c Release`（`Global\MirrorpondHUDBuild` 互斥体） | exit 0，`0 个警告 0 个错误`，耗时 00:00:03.61（2026-11-21 14:10 CST） |
| `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`（同一互斥体） | exit 0，`passed=53 failed=0 skipped=0`；批次 A 10 条 `SettingsDeviceProviderTests` 全部 PASS |
| `powershell -NoProfile -File tools/check-empty-catches.ps1` | `[OK] 空 catch 棘轮通过`（27 = 基线） |

> 说明：14:07 首次 build 曾失败于 `src/Ui/SettingsWindow.Theme.cs:707`（`perfPreview` 未定义），该文件同时段正被批次 B/E 的并行改动编辑，14:07:51 补齐变量后重跑即绿；该失败与批次 A 的 6 个文件无关，不计 finding。
> 按团队约定，本审阅未运行 `--selftest` / `--screenshot-*` / `--perf-settings`，未 `git commit`，未修改任何生产代码。

### A.7 审阅基线（文件 revision）

| 文件 | revision（审阅时） |
| --- | --- |
| `src/Metrics/MetricEngine.cs` | `1df9bf532399eaa7d78f07c08e934e26f07a69695cec3ed74dd0fec8bb87c62a` |
| `src/Metrics/PdhQuery.cs` | 以行号引用（本批次仅注释改动） |
| `src/Ui/Settings/SettingsDeviceProvider.cs` | `1b47f5ba635f5676df16d99423a39c9f3b70e052d1a05f69342c4823c024b7c9` |
| `src/Ui/SettingsDeviceCatalog.cs` | `a5abb7e0e0e6976f979315ffb225c62d8d9c23deb79dfeee1785dca902ca0a71` |
| `src/Ui/SettingsWindow.Sources.cs` | `203ddddfaee0a37c2c45d1a2c692ea7e5caa26ed56c153f2434de9bf733b5a37` |
| `src/Ui/SettingsWindow.Load.cs` | `59d91b302e44daca452cad3bc1568d7db4d107ab2f86d032e085fd8ada86a938` |
| `tests/MirrorpondHUD.Tests/SettingsDeviceProviderTests.cs` | `9c4ee5dd9ec901771ef111c6d12ae4c16ab4c0175e0b152276b983af37b7cae6` |

### A.8 给 Lead / t11 的复测建议

1. 断网盘（本机 `Z:`）保持断开：分别测「首次打开设置」「Reload」「换主题」到首帧/首张截图的耗时，目标 < 800ms；同时确认日志不再出现 7s 级空档。
2. `ShowDisk = true` 连续 60 秒记录 `MetricsSnapshot.Timestamp`，最大间隔 < 1s（P0-03 验收）。
3. 冷启动设置截图：确认「数据源」页未把「固定磁盘正在检测…」/「GPU x（正在检测）」占位文案拍进第一页（Loaded 同步回填的验证点）。
4. 多固定盘 + 一块休眠/慢盘场景：验证 A-01 的整轮作废是否可接受；若磁盘卡长期空白，按 A-01 修复后再复测。
5. 已有快照后制造一次刷新失败（如临时禁用 PDH 计数器或断开一块固定盘）：验证 A-02 修复前的现状与修复后的状态行提示。

---

## 批次 B：换肤增量化与渲染循环（t2，P0-02 / P1-02 / P1-03 / P2-01 / P2-02）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（无 P0/P1；P2 × 2、P3 × 2）

### B.1 结论摘要

- 换肤四条路径（主题下拉 / 卡片外观包 / 导入主题 / 还原默认外观）已彻底脱离 `LoadUi`，改为 `ApplyAppearanceDelta`：只搬 Style / Cli / Overlay 圆角阴影 / 设置页外观三元组，不枚举设备、不重建卡片列表与热键面板、不清脏标记、不整树替换 `_working`。`FillGpuCombo` / `FillDrives` 只剩 `LoadUi` 一个调用方，主题路径不再触碰。
- 设置页外观资源已改为逐键差异应用：调色板只在（明暗, 外观包）变化时整体重写，只改预览底色时只写 `PreviewBg` 一个键；导航样式差异应用，删除同步 `NavList.UpdateLayout()`，选中态改到 `DispatcherPriority.Loaded` 重放。
- 主题预览已复用单个 `OverlaySurface` + 双 `RenderTargetBitmap`，签名相同整次跳过；色板改为「颜色签名早退 + 进程级冻结画刷 + 引用相同不替换 Background + ToolTip 变化才写」。
- 整窗 opacity+scale 已删除（`PlayWindowIn` → `CancelWindowFade`），切页 4px/60ms，分组展开不再做高度动画；`FrameContent.Clip` 复用单个可写 `RectangleGeometry`。
- 两处 P2 需要后续收紧（均不阻断）：B-01 Clip 复用后「最大化→还原」会永久丢裁切；B-02 预览 surface 的等高线定时器在释放后仍持有它（每次隐藏/再显示累积一个定时器）。
- 运行时段按 Lead §12 集成证据核对：换肤 p95 **210.9ms**（<300ms 目标）、拖动滑块 p95 **2.7ms / >20ms 0 次**；「开窗首帧 <200ms」未达（§12.1 首张截图 1271ms，构造/Show 主导，归批次 C 排除项，见 B.7）。

### B.2 逐条核对 t2 acceptance

| # | t2 验收项 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | 换主题/外观包不触发 `FillGpuCombo`/`FillDrives`/`RebuildCardList`，耗时目标 <300ms | 通过 | 四条路径 `SettingsWindow.Theme.cs:100-311` 改走 `ApplyAppearanceDelta`（`:393-444`）；`FillGpuCombo`/`FillDrives` 仅剩 `SettingsWindow.Load.cs:157/161`（LoadUi）与批次 A 的回填（`Sources.cs:208`）；`RebuildCardList` 不在任何换肤/外观路径上；Lead §12.2 换肤 p95 210.9ms |
| 2 | 连续拖动滑块与输入预览底色无 >20ms 卡顿；画刷创建计数在拖动中为常数 | 通过（代码）/部分（运行证据） | 色板签名早退 `SettingsWindow.Appearance.cs:609-653`，画刷缓存 + Freeze + 引用比较 `:655-681`；预览底色 250ms 防抖 `Theme.cs:773-812`；§12.2 拖动滑块 n=36、p95 2.7ms、>20ms 0 次。注：§12 未单列「输入预览底色」的帧统计与画刷新建计数（Debug 日志已埋，可由 Lead 复跑补证） |
| 3 | 重复渲染同一主题不新建 `OverlaySurface`（计数证据） | 通过（有 B-02/B-03 caveat） | `Theme.cs:666-677`（签名相同整次跳过）、`:689-695`（双 RTB 交替）、`:758-769`（Release）；`_previewSurfaceBuilds`/`_previewBitmapBuilds` 计数写进 `Log.Debug`（`:669`、`:699-700`）。B-02 指出释放并未真正停掉 surface 上的动画；B-03 指出尺寸变化后会多渲染一次 |
| 4 | 开窗不再有整窗 opacity+scale；切页/改尺寸无逐帧新建几何（或几何缓存有注释） | 部分通过 | 整窗动画已删：`SettingsMotion.cs:99-112`（`PlayWindowIn` 删除 → `CancelWindowFade`）、`SettingsWindow.xaml.cs:164-171`；切页 4px/60ms：`SettingsMotion.cs:155-168`、`xaml.cs:282-289`；几何复用 + 注释：`xaml.cs:319-367`。**但复用实现有 B-01 回归（最大化→还原后裁切丢失）** |
| 5 | 静态截图无视觉回归；失败可见；零 NuGet；未改 XAML 契约 | 通过（外观页差异需签收） | `git diff --stat -- src/Contracts` 为空；`'*.csproj/*.props/*.targets'` 为空；批次 B 5 个文件 diff 无 `DllImport/StructLayout/FieldOffset` 改动；XAML 文件 mtime 13:19 早于批次 B（13:21–13:28）改动，`x:Name`/`Click`/`x:Class` 均未变；`check-empty-catches` → `[OK]`（27=基线）；§12.3 内容/数据源/行为/热键四页逐字节相同，外观页唯一差异是预览卡带等高线装饰（复用 surface 的预期变化，需 Lead/产品目视签收） |

### B.3 逐条核对报告 §4 / §5 / §7.2

| 报告要求 | 结果 | 证据 |
| --- | --- | --- |
| P1-02：画刷按 `(token,color)` 缓存并 Freeze，颜色没变不替换 Background | 通过 | `SettingsWindow.Appearance.cs:598-681` |
| P1-02：`UpdateSwatches` 只在颜色字段真正变化时调用 | 通过 | 7 字段签名早退 `Appearance.cs:616-629`；`UiChanged` 其它 tick 直接返回 |
| P1-02：预览复用同一个 OverlaySurface 与同尺寸 RTB，按签名缓存，同一时刻一张在飞 | 部分通过 | 复用/签名/双缓冲/同步渲染已落地（`Theme.cs:655-752`）；**release 不彻底（B-02）** |
| P1-02：「拖动中预览降到轻量色块、松手再渲染」 | 未做 | 不在 t2 acceptance；预览已改 160ms 防抖 + 签名早退，记为可选项 |
| P1-03：资源键收敛到设置窗 `Window.Resources` | 未做 | 仍写 `Application.Resources`（`SettingsAppearanceRuntime.cs:45`）；§7.2 B 未列此条，记为残余 R-3 |
| P1-03：`ApplySettingsAppearance` 差异应用，重布局键单独处理 | 通过 | 三元组早退 `xaml.cs:715-744`；逐键 `WriteIfChanged` `SettingsAppearanceRuntime.cs:61-99`；预览底色只写一个键 `:126-146` |
| P1-03：预览底色输入 200–300ms 防抖 | 通过 | 250ms `Theme.cs:795-812` |
| P1-03：去掉 `NavList.UpdateLayout()`，改用 Loaded 优先级 | 通过 | `xaml.cs:209-240`（`ApplyNavItemStyle` + `ScheduleNavReplay`） |
| P2-01：Clip 几何缓存（半径+尺寸键）或去掉 | 部分通过 | 复用单个可写几何并带注释（`xaml.cs:319-367`）；**但 B-01 使状态切换后 Clip 丢失** |
| P2-02：删掉开窗 opacity/scale；切页 ≤60ms / 4px | 通过 | `SettingsMotion.cs:97-168`；开窗只 `CancelWindowFade`，退场 120ms 保留 |
| §7.2 B：主题三条 `LoadUi` 路径改增量 | 通过（实为四条 + 设置页外观） | `Theme.cs:100-311` |
| §7.2 B：`LoadUi` 拆静态/快照、开窗分片 | 未落地 | 归批次 C / Lead 裁决（§12.4），不计 t2 缺陷（R-2） |
| §7.2 B：预览复用 surface/RTB | 通过（caveat B-02） | `Theme.cs:655-769` |
| §7.2 B：`UpdateSwatches` 缓存 | 通过 | `Appearance.cs:594-682` |
| §7.2 B 验收：换肤 <300ms | 通过（运行实测） | Lead §12.2：换肤 p95 210.9ms |
| §7.2 B 验收：开窗首帧 <200ms | 未达（运行实测） | Lead §12.1：入口→首张截图 1271ms（构造 595–612ms + Show 478ms）；归因批次 C 明确排除的页面模块化，§12.4 已记录；不计 t2 阻断（R-1） |
| §7.2 B 验收：拖动无 >20ms 卡顿 | 通过（运行实测） | Lead §12.2：拖动滑块 p95 2.7ms、>20ms 0 次 |

### B.4 Findings

#### B-01（P2 / medium）`FrameContent.Clip` 复用后，「最大化 → 还原」会永久丢失圆角裁切

- 文件：`src/Ui/SettingsWindow.xaml.cs:349-368`（关联 `:324`、`:692`）
- 问题：`UpdateFrameClip()` 在最大化或宽高 <1 时执行 `FrameContent.Clip = null; return;`（`:345-350`），但还原/尺寸恢复时只在 `_frameClip is null || _frameClip.IsFrozen` 的创建分支里重新赋 `FrameContent.Clip = _frameClip`（`:353-357`）。由于 `_frameClip` 一直非空且从不 Freeze，还原路径只会更新 `Rect`/`RadiusX`，**不会把被置空的 Clip 装回去**。设置窗是 `ResizeMode="CanResize"` 且标题栏有最大化切换（`xaml.cs:692`），用户最大化再还原后，标题栏/页签/内容四角不再被内层圆角裁切（`WindowFrame` 自身圆角仍在），在 Win10 直角窗口或大 `SettingsWindowRadius` 外观包下是可感知的视觉回归。旧实现每次新建几何并赋值，没有这个问题。
- 修复要求：在计算完 `bounds` 后无条件确保 `FrameContent.Clip` 指向 `_frameClip`（例如 `if (!ReferenceEquals(FrameContent.Clip, _frameClip)) FrameContent.Clip = _frameClip;`），或把赋值移出创建分支；补一次「最大化→还原」的人工/截图验证（Lead 串行）。

#### B-02（P2 / medium）预览 `OverlaySurface` 释放不彻底：等高线定时器仍持有 surface，每次隐藏/再显示累积一个

- 文件：`src/Ui/SettingsWindow.Theme.cs:758-769`（`ReleaseThemePreviewCache`）；`src/Ui/OverlaySurface.cs:1123-1155`（`ApplyLoopMotion` → `StartContourLoop`）、`:1196-1218`（创建并启动 `DispatcherTimer`）、`:206`（只有 `Unloaded` 才 `StopContourLoop`）
- 问题：`RenderThemePreview` 复用的离屏 surface 从未加入可视树，`Unloaded` 不会触发；当主题同时启用 `decoration=Contour` 与 `effect=Contour` 时（发布主题 `docs/themes/endfield.mptheme:50,66` 正是这个组合，外观包套用同一文档），`ApplyLoopMotion` 会启动 100ms/33ms 的 `DispatcherTimer`。`ReleaseThemePreviewCache` 只把 `_previewSurface` 置 null，定时器的 `Tick` 委托仍持有 surface → 设置窗隐藏后（`UiLoadShed.Active=false`，间隔回到 33ms）仍持续唤醒 UI 线程并 `SetPhase` 重建等高线几何；下次 Show 再新建 surface 又起一个定时器，**每次隐藏/再显示累积一个**。这与 `:754-757` 的注释「隐藏期间不占内存，surface 一并释放」不符（旧实现每次渲染新建 surface，泄漏更严重；批次 B 已收敛但未清零）。
- 修复要求：预览是静态图，渲染完即可停——在 `RenderThemePreview` 的 `finally` 里调用新增的 `OverlaySurface.StopPreviewAnimations()`（`StopContourLoop()` + 粒子 `Stop()` + 清掉 loop 层 `BeginAnimation`），`ReleaseThemePreviewCache` 再调用一次兜底；可加 Debug 断言「释放后定时器未运行」。修复后按 Lead 复测「打开/关闭设置窗 N 次 CPU 不随次数增长」。

#### B-03（P3 / low）预览签名使用上一帧像素尺寸，尺寸变化后会多渲染一次

- 文件：`src/Ui/SettingsWindow.Theme.cs:666`、`:689-696`、`:735-752`
- 问题：`ThemePreviewSignature()` 在 `Measure` 之前用旧的 `_previewPixelWidth/_previewPixelHeight/_previewDpi` 计算签名并缓存（`:696`），而 `EnsurePreviewBitmaps()` 在渲染时才把这三个字段更新为新尺寸。于是卡片高度/DPI 变化后会先渲染一次、下一次调用签名又不同再渲染一次（多一次完整离屏渲染，非每 tick）。
- 修复要求：先按 `PreviewWidth/PreviewScale` 与实测高度算好本次像素尺寸/DPI，再生成签名并存入；或渲染完成后用新尺寸重算并覆盖 `_previewSignature`。补一条「尺寸变化只渲染一次」的 Debug 计数验证。

#### B-04（P3 / low）`_paletteKey` 静态镜像可能与实际资源失配，导致调色板跳过

- 文件：`src/Ui/SettingsAppearanceRuntime.cs:35`、`:48-59`
- 问题：其它资源键采用「直接读资源字典比较」的免镜像策略（`:114-124` 注释），但调色板保留了一个静态 `_paletteKey` 镜像。若同名外观包定义在运行期被重新加载（`SettingsAppearanceCatalog`/主题文件改动后 Reload），或其它窗口/自检/截图模式改写过调色板资源，静态键仍相同 → 跳过 `SettingsTheme.Apply`，调色板保持旧值。当前单窗口 + 包目录启动期加载使触发概率低，但语义上与「差异应用」的免镜像原则不一致。
- 修复要求：把包版本/文件 mtime 纳入 key，或跳过前校验一个哨兵资源（如 `BorderSoft` 的期望颜色）与实际值一致；也可以在外观包目录重新加载时重置 `_paletteKey`。

### B.5 AGENTS 红线核对

| 红线 | 结果 | 证据 |
| --- | --- | --- |
| 序列化 DTO 不改形状 | 通过 | `git diff --stat -- src/Contracts` 为空；批次 B 5 文件均在 `src/Ui` |
| P/Invoke 结构体布局不改 | 通过 | 批次 B diff 无 `DllImport/StructLayout/FieldOffset` 改动（工作树中 `dwmapi` 声明属既有基线，不在批次 B 行内） |
| XAML `x:Class`/`x:Name`/事件方法名/资源键不改 | 通过 | `SettingsWindow.xaml` mtime 13:19 早于批次 B 改动；diff 无 `x:Class`/`x:Name`/`Click` 变化；批次 B changedPaths 不含 XAML |
| 零 NuGet | 通过 | `git diff --stat -- '*.csproj' '*.props' '*.targets'` 为空 |
| 禁止空 catch | 通过 | `tools/check-empty-catches.ps1` → `[OK]`（27=基线） |
| 中文注释写「为什么」 | 通过 | 五个文件新增注释均为简体中文，解释增量边界/缓存/复用动机与批次编号 |
| 失败必须可见 | 通过 | 预览渲染异常 `Log.Warn`（`Theme.cs:702-705`）；导入/套用失败写 `ThemeStatusText`（`Theme.cs:142-149`、`:274-278`）；颜色非法 `Log.Warn`（`SettingsAppearanceRuntime.cs:134-145`）；无静默吞异常 |

### B.6 本次审阅的验证证据

| 命令/来源 | 结果 |
| --- | --- |
| `dotnet build -c Release`（`Global\MirrorpondHUDBuild` 互斥体） | exit 0，`0 个警告 0 个错误`，00:00:04.28（2026-11-21 14:24 CST） |
| `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`（同一互斥体） | exit 0，`passed=53 failed=0 skipped=0` |
| `powershell -NoProfile -File tools/check-empty-catches.ps1` | `[OK] 空 catch 棘轮通过`（27=基线） |
| Lead §12（集成变更，非本审阅执行） | 换肤 p95 210.9ms；拖动 p95 2.7ms/0 次 >20ms；展开 p95 15.3ms；滚动 p95 0.7ms；开窗 1271ms（残余）；四页截图逐字节一致、外观页预览卡有预期差异 |

> 审阅基线（sha256）：`SettingsWindow.Theme.cs a8a7022d…`、`SettingsWindow.Appearance.cs d24f4992…`、`SettingsAppearanceRuntime.cs 0bf5164e…`、`SettingsMotion.cs 602d4d05…`、`SettingsWindow.xaml.cs a41168b3…`。
> 本审阅未运行 `--selftest` / 截图 / `--perf-settings`，未 `git commit`，未改生产代码。

### B.7 残余风险与复测建议

- **R-1（不阻断，Lead 已记录）**：§7.2 B 的「开窗首帧 <200ms」未达——§12.1 入口→首张截图 1271ms，主因构造 595–612ms + Show 478ms，属批次 C 明确排除的「5 页拆 UserControl / 页面懒构造」；§12.4 已记录，Captain 亦明确不因此判 t2 needs_revision。
- **R-2**：§7.2 B 列出的「`LoadUi` 拆静态/快照、开窗分片」未在批次 B 落地，归批次 C / Lead 裁决。
- **R-3**：P1-03 修复方向第 1 条「资源键收敛到设置窗 `Window.Resources`」未做（仍 `Application.Resources`）。§7.2 B 未列此条，记为后续批次风险：差异应用只能减少写次数，不能限制写的作用域。
- **R-4**：§12.3 外观页截图唯一差异是主题预览卡带等高线装饰；属复用 surface 后的预期变化，需 Lead/产品在串行截图验收时明确签收。
- 复测建议：① 最大化→还原后目视/截图确认四角裁切（B-01）；② 打开/关闭设置窗 10 次，用进程 CPU 与 Debug 日志确认预览定时器不累积（B-02）；③ 拖高度/DPI 变化时确认预览只渲染一次（B-03）；④ 连续输入 `#1A2B3C` 全字符，确认布局次数 ≤1、无光标跳动（P1-03 验收）。

---

## 批次 C：编辑器懒实化与列表复用（t3，P1-01 / P1-04，安全子集）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（无 P0/P1；P2 × 1、P3 × 2）

### C.1 结论摘要

- `CardEditor.SettingsSection` 已改为「折叠返回 null、展开时才创建」；展开由 `IsExpanded` 主动 Raise `SettingsSection` / `SettingsSectionVisibility`，折叠不销毁已建区块（复用同一实例），`RecreateSettingsSection()` 只用于外观包切换后的插件自绘区块单块重建。绑定路径（`SettingsWindow.xaml` 的 `ContentControl`）未改契约，只加注释。
- `RebuildCardList` 已改为「同一 `CardSettings` 实例 + 同一模块 Kind」才复用编辑器，否则新建；保存 / Reload 后的全新克隆树仍全部新建（不向旧树写，符合 AGENTS §6.2）。拖拽落点、上移/下移、应用布局、增删/复制都走同一入口，`_working.Cards.IndexOf(editor.Config)` 的引用不变量成立。
- `RefreshFromConfig` 补齐了「外部直接改 CardSettings 后让绑定重读」的回归点；`RefreshEditorThemes` 不再整表重建，只对返回 false 的插件自绘区块 `RecreateSettingsSection()`。
- 计数/日志证据已埋：区块创建 Info（`CardEditor.cs:104`）、列表刷新 Info（复用/新建/移除/已实化数，`Cards.cs:77-80`）；Lead §12.1 记录「当前已实化设置区块 0 个，随后只为展开的卡片创建 3 个」。
- 一个 P2 需要产品裁决（不阻断）：`_expanded` 不落盘且默认值为 `true`，因此**冷启动首次进入内容页时所有卡片都算展开**，9 张卡仍会在首帧创建全部插件区块；懒创建只对「用户本次折叠过的卡片」生效，P1-01 的「9 卡首次进入不再一次性创建全部区块」在默认场景未完全达成。
- 虚拟化按 t3 说明未启用（保留像素滚动，避免破坏拖拽命中/让位），与任务允许的「可回退项」一致；`ScrollViewer.IsDeferredScrollingEnabled` 属基线改动，不属本批次。

### C.2 逐条核对 t3 acceptance

| # | t3 验收项 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | 首次进入内容页，折叠卡片不创建插件设置区块（计数或日志证据） | 通过（限「折叠卡片」） | `CardEditor.cs:63-66`（`if (!_expanded) return null;`）、`:337-356`（展开时才 Raise）；`Cards.cs:86-87`（`IsCardExpanded`）；`EnsureSettingsSection` 创建时 `Log.Info`（`:104`）；§12.1 记录「已实化 0 个 → 只为展开的卡创建」。**默认全展开场景见 C-01** |
| 2 | 9 张卡时展开/折叠、拖拽排序、搜索过滤、空态、呼出热键无回归 | 代码级通过；交互待 Lead | 折叠→展开复用同一区块（`_sectionCreated` 不清、`EnsureSettingsSection` 直接返回）；拖拽索引全部用 `_working.Cards.IndexOf(editor.Config)`（`Cards.cs:408/466-517/536-556`），复用时引用相等；搜索只走 `ApplyCardFilter`（`:134-155`）不重建；`EmptyHint` 逻辑未变；热键面板（`BuildCardHotkeyPanel`）本批次未触碰。运行时交互按契约由 Lead 串行验收（§12 未覆盖拖拽/搜索/热键） |
| 3 | RebuildCardList 复用编辑器实例（计数证据），搜索不重建 | 通过（代码 + 日志） | `Cards.cs:46-84`（复用/新建计数 + Info 日志）、`:117-133`（`MergeCardEditors` 的实例 + Kind 双条件）；`SearchBoxTextChanged` 仅 `ApplyCardFilter`（`:158-162`）。运行期计数待 Lead 复跑日志 |
| 4 | 静态截图与交互自查无回归；零 NuGet；未改 XAML 契约 | 通过 | §12.3 内容页截图逐字节相同；t3 对 XAML 仅加注释（ContentControl 绑定未动；XAML 文件其余 diff 属基线/其它批次）；`git diff --stat -- '*.csproj' '*.props' '*.targets'` 为空；`check-empty-catches` [OK] |

### C.3 逐条核对报告 §4 P1-01 / P1-04 与 §7.2 批次 C

| 报告要求 | 结果 | 证据 |
| --- | --- | --- |
| P1-01：首次布局不再实化全部插件设置区块（懒实化） | 部分通过 | 折叠卡不再创建（`CardEditor.cs:63-66`）；但默认 `_expanded=true` 且不持久化，冷启动所有卡展开 → 首帧仍创建全部（C-01） |
| P1-01：卡片列表虚拟化 / 页面模块化 | 未做（明确的安全子集/可回退项） | t3 输出第 6、7 条：虚拟化会破坏拖拽命中，保留像素滚动；页面模块化归后续批次 |
| P1-04：卡片编辑器列表复用，不整表重建 | 通过 | `RebuildCardList` 按 Id + 实例 + Kind 复用；拖拽/增删/应用布局/保存后刷新均走该入口（`Cards.cs:220/253/291/335/500`、`Drop`、`Load.cs:249`、`Save.cs:145`）；`RefreshEditorThemes` 只单块重建（`:959-982`） |
| P1-04：复用后外部改配置要刷新绑定 | 通过 | `RefreshFromConfig`（`CardEditor.cs:142-149`）在 `RebuildCardList` 对所有复用编辑器调用（`Cards.cs:69-72`）；`ApplyLayout` 复用同一批 `CardSettings` 实例（`CardLayoutStore.Apply` 用 `byId` 重排现有实例） |
| §7.2 C：页面模块化 / 懒构造 | 未做（安全子集排除） | R-1 |
| §7.2 C：卡片编辑器懒实化 | 通过（见 C-01 caveat） | 同上 |
| §7.2 C：去掉整块 Clip | 已由批次 B 完成（P2-01） | 见批次 B B-01（Lead 已修复） |
| §7.2 C 验收：切页 p95 <16.7ms；首次进入内容页 <100ms；改尺寸无逐帧建几何 | 未达（运行实测） | §12.2 切页 p95 248.8ms、首次切页 407.7ms（页面模块化被排除，§12.4 已记录）；改尺寸几何已在批次 B 复用。记为残余 R-1，不归 t3 安全子集 |

### C.4 Findings

#### C-01（P2 / medium）默认全展开且 `_expanded` 不落盘，冷启动首次进入仍一次性创建全部插件区块

- 文件：`src/Ui/SettingsWindow.Cards.cs:27`、`:86-87`；`src/Ui/CardEditor.cs:63-66`
- 问题：`_expanded` 是窗口内 `Dictionary<string,bool>`，没有从设置/状态文件加载，也没有保存；`IsCardExpanded` 在键不存在时返回 `true`。因此每次冷启动/新窗口实例，所有卡片都按展开处理，首次进入「内容」页时 `SettingsSection` 绑定会为**每一张卡**创建插件区块——9 张卡就是 9 个区块，P1-01 想消除的首帧实化成本在默认场景仍然存在。懒创建只在「用户在同一次窗口会话里手动折叠过」之后生效。§12.1 的「0 个 → 只为 3 张卡创建」是因为该机器只有 3 张卡且全部展开，不能证明折叠卡不创建（也不能证明 9 卡场景达标）。
- 修复要求：需要产品裁决二选一：① 默认只展开第一张（或全部折叠），把「展开」变成用户显式动作；② 把 `_expanded` 持久化（随 `settings.json`/卡片布局或 `CardStateStore`），冷启动沿用上次状态。二者都需要在首次进入内容页时补计数证据（已实化区块数 < 卡片数）。若维持现状，请在 §12 验收口径里明确「P1-01 在默认全展开场景未达成，收益依赖用户折叠/页面模块化」。

#### C-02（P3 / low）`RefreshFromConfig` 每次重建都会触发全部复用编辑器的 `Summary` 求值

- 文件：`src/Ui/CardEditor.cs:142-149`、`src/Ui/SettingsWindow.Cards.cs:69-72`
- 问题：为覆盖「应用布局/上移下移写常驻、热键、间距」的刷新，`RebuildCardList` 对每个复用编辑器统一 Raise 6 个属性；其中 `Summary` 会调用插件 `ICardSummary.Summary(_config)`（可能拼字符串/读服务）。拖拽/排序 9 卡时是 9×6 次通知，成本不大但可避免；异常虽被 catch + Log.Warn，仍会造成一次无谓求值。
- 修复要求：按实际变化字段分别 Raise（例如 ApplyLayout/移动只 Raise 常驻/热键/间距），或在 `RebuildCardList` 传入「需要刷新的字段集合」；`Summary` 仅在 `Resident/Hotkey` 变化时 Raise。

#### C-03（P3 / low）`MergeCardEditors` 每次重建的防御性拷贝与 HashSet 可省略

- 文件：`src/Ui/SettingsWindow.Cards.cs:50`、`:56`、`:117-133`
- 问题：`previousEditors = new HashSet<CardEditor>(_editors)` 只用于判断「是否复用」，可直接复用 `merged` 的成员关系；`new List<CardEditor>(_editors)` 也是多余拷贝。当前列表规模 ≤9，属微优化；无正确性问题。
- 修复要求：可合并为一次遍历（`merged` 构建时记录 `reused` 并复用），或在 `MergeCardEditors` 返回 `HashSet`/标记；非必须。

### C.5 AGENTS 红线核对

| 红线 | 结果 | 证据 |
| --- | --- | --- |
| 序列化 DTO 不改形状 | 通过 | 批次 C 仅 `src/Ui` 3 个文件；`git diff --stat -- src/Contracts` 为空 |
| P/Invoke 结构体布局不改 | 通过 | 批次 C diff 无 `DllImport/StructLayout/FieldOffset` 改动 |
| XAML `x:Class`/`x:Name`/事件方法名/资源键不改 | 通过 | `SettingsWindow.xaml` 仅注释 + 基线改动；`ContentControl` 的 `Content`/`Visibility` 绑定未变；无 `x:Class`/`x:Name`/`Click` 变化 |
| 零 NuGet | 通过 | `'*.csproj/*.props/*.targets'` diff 为空 |
| 禁止空 catch | 通过 | `check-empty-catches` → `[OK]`（27=基线）；`EnsureSettingsSection` 失败走 `catch (Exception ex)` + `Log.Warn` + `BuildSettingsError` 可见占位 |
| 中文注释写「为什么」 | 通过 | 新增注释均解释懒创建边界、复用条件（AGENTS §6.2）、通知时机与评审编号 |
| 失败必须可见 | 通过 | 区块创建失败：Log.Warn + 错误区块 UI；克隆失败：Log.Warn（`Cards.cs:933-945`）；摘要失败：Log.Warn |

### C.6 本次审阅的验证证据

| 命令/来源 | 结果 |
| --- | --- |
| `dotnet build -c Release`（`Global\MirrorpondHUDBuild` 互斥体） | exit 0，`0 个警告 0 个错误`，00:00:03.46（2026-11-21 15:2x CST） |
| `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`（同一互斥体） | exit 0，`passed=53 failed=0 skipped=0` |
| `powershell -NoProfile -File tools/check-empty-catches.ps1` | `[OK] 空 catch 棘轮通过`（27=基线） |
| Lead §12（集成变更） | §12.1 首屏「已实化设置区块 0 个 → 只为展开的 3 张卡创建」；§12.3 内容页截图逐字节相同 |

> 本审阅未运行 `--selftest` / 截图 / `--perf-settings`，未 `git commit`，未改生产代码。

### C.7 残余风险与复测建议

- **R-1（C 安全子集范围）**：§7.2 C 的「5 页拆 UserControl / 页面懒构造/虚拟化」未做，切页 p95 248.8ms、首次切页 407.7ms 未达 §7.2 C 目标；§12.4 已记录为后续独立批次。虚拟化明确保留像素滚动，避免拖拽命中回归。
- **R-2**：C-01 需要产品裁决（默认折叠 vs 持久化展开状态）；在裁决前，P1-01 的「9 卡首帧不全建」只在用户折叠后成立。
- 复测建议：① 9 卡配置下折叠 6 张 → 重开内容页/Reload，确认只实化 3 个区块且日志计数匹配；② 拖拽 3 次、搜索过滤、清空搜索、删除到只剩 1 张、复制卡片，确认编辑器实例复用、无「元素已有父级」异常、空态文案正确；③ 应用布局后确认常驻/热键/间距在复用卡片编辑器上立即刷新；④ 冷启动 9 卡（默认全展开）记录首帧区块创建数，作为 C-01 裁决依据。

---

## 批次 D：统一帧预算与遮挡感知降载（t4，P1-05）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（无 P0/P1；P2 × 1、P3 × 2）

### D.1 结论摘要

- `UiLoadShed` 已从「全局布尔/计数」升级为「原因集合 + 按原因遮挡矩形 + owner 窗口豁免 + 三档判定」；`Enter/Exit` 按原因去重，重复 Enter/Exit 幂等，`Exit` 同时丢弃该原因的遮挡矩形（不会留下幽灵遮挡）；所有状态在 `Sync` 锁内，`Active/LevelFor/IsOccluded` 可安全被 UI tick 读取。
- 遮挡判定为「完全覆盖才算」的保守语义；量不到矩形（离屏/未挂载/拆树）按未遮挡处理并节流打点；`ScreenRect` 用物理像素，与 `PointToScreen` + DPI 缩放口径一致；设置窗内部元素通过 owner 窗口豁免，不会被误冻结。
- Z 序守卫正确：默认 `Overlay.Topmost=true` 时卡片在设置窗之上，`AnyCardAboveSettings` 用 `GW_HWNDPREV` 检查后不登记遮挡矩形（只降频不冻结）；设置窗最小化/关闭后无幽灵矩形。
- 四类每帧消费者已接入：音频 30→15fps（Occluded 不推进）、粒子 30→15fps（Occluded 暂停）、等高线 33→100ms（Occluded 250ms 巡检且停相位）、`RenderScheduler` 120→500ms 且跳过完全被遮卡片；降载→全速各有「首帧空一帧」错峰（音频 Occluded 路径除外，见 D-03）。
- 单测 14 条覆盖重复 Enter/Exit、多原因隔离、未知原因、空原因、未登记原因不接受遮挡、完全覆盖判定、无前台原因时不遮挡、幽灵遮挡清理、按原因独立矩形、量不到矩形回退、`ScreenRect.Contains` 边界。
- 1 个 P2 需要后续收紧（不阻断）：设置窗**最小化**（而不是关闭）时 `IsVisible` 仍为 true，降载原因不会退出，后台泵在设置窗不可见期间仍按前台降频运行。

### D.2 逐条核对 t4 acceptance

| # | t4 验收项 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | 设置窗可见时后台每帧消费者 CPU 明显下降（给出前后对比方法或数据） | 代码级接入通过；数据待 Lead | 4 类消费者全部按 `UiLoadShed.LevelFor/Active/IsOccluded` 降频（音频 `AudioVisualizerView.cs:237-266`、粒子 `ParticleTextLayer.cs:1091-1115`、等高线 `OverlaySurface.cs:1247-1281`、调度 `RenderScheduler.cs:129-160`）；对比方法见报告 §8.3（进程 CPU 采样）/§12.2（`--perf-settings`）。t4 明确运行时 CPU A/B deferred，报告 §12 未给出该数据（R-1） |
| 2 | 关闭后动画恢复，无冻结/闪回；露在设置窗外的卡片继续动画 | 代码级通过；运行目视待 Lead | `SyncSettingsLoadShed` 在不可见时 `Exit`（`OverlayController.cs:903-916`），`Exit` 同时清遮挡（`UiLoadShed.cs:157-171`）；全速/降载恢复各有错峰（音频 `:246-253`、粒子 `:1107-1117`、等高线 `OverlaySurface.cs:1251-1267`、调度 `RenderScheduler.cs:141-144`）；只冻结「完全覆盖」元素（`UiLoadShed.cs:45-48`、`:239-243`），Z 序守卫 `:937-952` 保证默认置顶卡片不被误冻结 |
| 3 | 重复 Enter 幂等、多原因互不影响；单测覆盖 | 通过 | `UiLoadShed.cs:132-171`（原因集合 + 去重 + Exit 只移除自身）；`UiLoadShedTests.cs` 14 条 `[Fact]`，含 `RepeatedEnterIsIdempotentAndSingleExitClears`、`DifferentReasonsKeepShedActiveUntilAllReleased`、`ExitOfUnknownReasonDoesNotReleaseOthers`、`ExitDropsItsOccluderSoCardsCannotStayFrozen`、`EachReasonKeepsItsOwnOccluder` 等；TestRunner 全绿 |
| 4 | 不改卡片插件；零 NuGet；失败可见 | 通过 | changedPaths 不含 `src/Plugins/**`（`AudioVisualizerView` 是 UiKit 宿主控件，不是插件 DLL）；`*.csproj/*.props/*.targets` diff 为空；遮挡矩形读取失败 `_occluderFailure.Failure`（30s 节流，`OverlayController.cs:928-935`）、量不到元素矩形 `BoundsFailure.Failure`（30s 节流，`UiLoadShed.cs:321-327`）、Enter/Exit 各一条 Info（`:147`、`:170`） |

### D.3 逐条核对报告 §4 P1-05 / §7.2 批次 D

| 报告要求 | 结果 | 证据 |
| --- | --- | --- |
| P1-05：`UiLoadShed` 升级为「前台模式/帧预算」原因集合 | 通过 | `UiLoadShed.cs:70-171`（原因集合 + 幂等 + 遮挡按原因挂载） |
| P1-05：设置窗/命令行/HudDialog 可见时登记原因 | 通过（宿主侧） | 设置窗 `OverlayController.cs:864-867`、命令行 `:127-128`、宿主提示弹窗 `:1006-1021`；Dispose 兜底清全部原因 `:1107-1111`。设置窗内部自建弹窗未登记属 t4 明示的 out-of-scope 限制（R-3） |
| P1-05：音频 30→15fps/暂停、等高线 10fps、粒子暂停、调度 250–500ms、玻璃维持 2fps | 通过 | 音频 `ShedFrameSeconds=1/15`（`:34`）、等高线 `ShedIntervalMs=100`（`ContourDecoration.cs:63`）、粒子隔帧（`:1104-1115`）、调度 `ShedRenderIntervalMs=500`（`RenderScheduler.cs:46`）；玻璃本批未动（2.52.0 已是 2fps） |
| P1-05：卡片矩形与设置窗矩形求交，被完全遮住才暂停，露出的继续 | 通过 | `UiLoadShed.IsOccluded(ScreenRect)` 完全包含（`:45-48`、`:231-245`）+ `AnyCardAboveSettings` Z 序守卫（`OverlayController.cs:942-952`）+ owner 豁免（`:949-952`、`UiLoadShed.cs:276-291`） |
| P1-05：恢复时每泵错峰，不一帧全速重启 | 通过（一处例外见 D-03） | 音频/粒子/等高线/调度各有 resume 首帧 skip；音频 Occluded 直接返回未置 `_shedWasActive`（D-03，影响小） |
| §7.2 D 验收：设置窗可见时后台 CPU < 1%；关闭后 1 秒恢复；只遮部分时露出卡片仍动画 | 代码级通过；运行数据待 Lead | §12 未含该 CPU A/B；t4 已明确 deferred（R-1）。代码上可见卡片不冻结、关闭即 Exit |

### D.4 Findings

#### D-01（P2 / medium）设置窗**最小化**后降载原因不退出，后台泵在设置窗不可见期间仍按前台档运行

- 文件：`src/Ui/OverlayController.cs:864-867`（只挂 `IsVisibleChanged` / `LocationChanged` / `SizeChanged`）、`:903-916`（`SyncSettingsLoadShed` 只用 `IsVisible` 判定）
- 问题：WPF 窗口最小化时 `IsVisible` 仍为 true，且没有挂 `StateChanged`；因此设置窗最小化到任务栏后 `UiLoadShed.Enter("设置窗口")` 的原因不会被 `Exit`。后台音频/粒子/等高线/调度在整个最小化期间继续按 `Foreground` 档降频（15fps / 100ms / 500ms），而用户此时看不到设置窗，卡片动画却被无谓降速；这与「关闭后恢复」的验收意图不一致（最小化是常见操作，且窗口标题栏提供最小化按钮）。同时 `UpdateSettingsOccluder` 在最小化时用 `GetWindowRect` 得到的屏幕外矩形登记遮挡，虽然不会误冻结别的卡片（矩形在屏幕外），但会让 `AnyCardAboveSettings`/调试状态更难理解。
- 修复要求：在 `SyncSettingsLoadShed` 里把 `WindowState.Minimized` 视同不可见（`Exit` + `ClearOccluder`），并挂 `StateChanged`（Normal/Maximized → Enter + UpdateSettingsOccluder；Minimized → Exit）；或直接在 `IsVisible && WindowState != Minimized` 判定。补一条手工复测：最小化设置窗 10 秒，确认卡片动画恢复全速、`UiLoadShed.Current` 不含「设置窗口」。

#### D-02（P3 / low）粒子层前台降帧时重置时钟，动画总时长被拉长约一倍（与注释不符）

- 文件：`src/Ui/ParticleTextLayer.cs:1104-1117`（Foreground 分支 `_clock.Restart()` 后 return，随后正常帧用 `dt = _clock.Elapsed`）
- 问题：隔帧跳过时把 `_clock` 重置，等于丢弃被跳过那一帧的时间；粒子推进按 `dt` 累加，实际动画总时长在降载期间约为原来的 2 倍，注释「跳过的那一帧重置时钟，动画总时长不变」不成立。用户在设置窗/命令行前台时看到的是「粒子聚字变慢」，不是单纯掉帧。
- 修复要求：跳过帧不要 `Restart`（让 dt 自然累积到下一次），或把跳过帧的 elapsed 计入一个 carry 后一次性推进（配合 `dt > 0.1` 上限防跳变）。补一条降载/非降载总时长对比的单测或临时探针。

#### D-03（P3 / low）音频 Occluded 分支未更新 `_shedWasActive`，遮挡解除时不会走「首帧空一帧」错峰

- 文件：`src/UiKit/Audio/AudioVisualizerView.cs:237-253`
- 问题：`if (level == Occluded) return;` 在 `_shedWasActive = shed` 之前返回。若元素从「可见」直接进入「完全被遮」（`_shedWasActive` 仍为 false），解除遮挡后 `resumeAfterShed=false`，不会执行首帧 skip；这与报告 P1-05「恢复时每泵各空一帧」不完全一致（`dt` 上限 0.5 已避免大跳变，视觉影响小）。
- 修复要求：在 Occluded 分支返回前把 `_shedWasActive = true`（或先计算 `shed` 再判断 Occluded），保证遮挡解除后的第一帧走 resume 路径；同样检查粒子层是否有同类状态遗漏。

### D.5 AGENTS 红线核对

| 红线 | 结果 | 证据 |
| --- | --- | --- |
| 序列化 DTO 不改形状 | 通过 | changedPaths 无 `src/Contracts/**`；`git diff --stat -- src/Contracts` 为空 |
| P/Invoke 结构体布局不改 | 通过 | 批次 D 未改 `Native.cs`；`GetWindow/GetWindowRect/Rect` 为既有声明，仅新增调用 |
| XAML `x:Class`/`x:Name`/事件方法名/资源键不改 | 通过 | changedPaths 无 `*.xaml` |
| 零 NuGet | 通过 | `'*.csproj/*.props/*.targets'` diff 为空 |
| 禁止空 catch | 通过 | `check-empty-catches` → `[OK]`（27=基线）；`TryGetScreenBounds` 收窄到 `InvalidOperationException` + `LogThrottle.Failure` |
| 中文注释写「为什么」 | 通过 | `UiLoadShed.cs` / `OverlayController.cs` / 各消费者新增注释均中文，解释原因集合、Z 序、owner 豁免、错峰与评审编号 |
| 失败必须可见 | 通过 | 遮挡矩形读取失败、元素矩形失败均 30s 节流 `Failure`；Enter/Exit Info；量不到矩形按未遮挡继续（安全方向） |

### D.6 本次审阅的验证证据

| 命令/来源 | 结果 |
| --- | --- |
| `dotnet build -c Release`（`Global\MirrorpondHUDBuild` 互斥体） | exit 0，`0 个警告 0 个错误`，00:00:03.61 |
| `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`（同一互斥体） | exit 0，`passed=53 failed=0 skipped=0`（含 `UiLoadShedTests` 14 条） |
| `powershell -NoProfile -File tools/check-empty-catches.ps1` | `[OK] 空 catch 棘轮通过`（27=基线） |

> 审阅基线（sha256）：`UiLoadShed.cs cd662857…`、`OverlayController.cs 8b857c69…`、`AudioVisualizerView.cs bc7e9fd9…`、`ParticleTextLayer.cs f3dac82f…`、`RenderScheduler.cs d2b22286…`、`OverlaySurface.cs 549ef34f…`、`ContourDecoration.cs 3fe9c035…`、`UiLoadShedTests.cs 8f0827fb…`。
> 本审阅未运行 `--selftest` / 截图 / `--perf-settings`，未 `git commit`，未改生产代码。

### D.7 残余风险与复测建议

- **R-1（运行数据）**：t4 acceptance #1 的 CPU 前后对比数据与 §7.2 D 的「CPU < 1%、关闭后 1s 恢复」尚未实测；t4 已明确 deferred。建议 Lead 按 §8.3/§12.2 在真实桌面（设置窗覆盖卡片、关闭 Overlay.Topmost 与开启两种配置）各采样 30s CPU 与恢复时间。
- **R-2（默认置顶配置）**：默认 `Overlay.Topmost=true` 时卡片在设置窗之上，遮挡冻结不生效（属正确行为），收益来自前台降频；「完全被遮即冻结」只在关闭置顶/仅桌面模式出现。t4 已在交付说明记录，验收时应按两种配置分别复测。
- **R-3（范围限制）**：`src/UiKit/HudDialog.cs`、`SettingsWindow*`、`CommandModeController` 不在本批 inScope；设置窗内部自建弹窗未登记原因，命令行原因挂在宿主适配器（覆盖已知两种退出路径）。记为已知缺口，不计 t4 缺陷。
- 复测建议：① 最小化设置窗 10s → 确认 `UiLoadShed.Current` 不含「设置窗口」、卡片动画恢复（D-01）；② 关闭置顶并让设置窗完全盖住一张卡 → 确认该卡停止刷新、露出的卡继续动、关闭后 1s 恢复；③ 命令行打开时 Esc 内部退出 → 确认「命令行」原因成对退出；④ 连续开关设置窗 20 次 → `UiLoadShed.ReasonCount` 回到 0，无幽灵遮挡。

---

## 批次 E：设置窗分段计时与 --perf-settings（t5）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（无 P0/P1；P2 × 1、P3 × 2）

### E.1 结论摘要

- `SettingsPerf` 契约清晰：只有 `--perf-settings` 调 `Enable()`；普通运行 `Enabled=false`，`Begin` 直接返回 0、`End`/`AddFrame` 首行早退，不建容器、不分配、不写日志。统计为 nearest-rank p50/p95 + `>20ms` 计数，单段 `>20ms` 只在 perf 模式写 WARN；`Report` 未启用返回 null，探针据此明确失败而不是写空报告。
- `--perf-settings` 参数解析覆盖分离式 / 等号式；缺值、把下一个选项当路径、空路径都返回明确错误。`CommandLineMode.TryRunSettingsProbe` 对「参数非法 / 路径非法 / 探针失败」均 `Log.Error` + 退出码 1；App 单实例检查通过 `HasImmediateMode` 让已有实例退出 2；成功写报告退出 0。
- 路径校验（`TryResolveOutputPath`）做绝对路径、补 `.txt`、自动建目录、目录/只读/被占拒绝，并以 OpenOrCreate 探路后清理空文件；探针窗口在屏外（`-20000`）显示，不抢焦点，真实走 `NavList→Tabs`、`ScrollViewer`、`Expander`、`SettingsThemeToggle`、3 根 `Slider`。
- 报告结构完整：帧统计（全部 + 按步骤）、分段耗时（n/总/平均/p50/p95/最大/>20ms）、墙钟/进程 CPU/CPU 占比、口径说明；**未观测到的段会明文列出**（§12.2 的「布局」段未观测即由此可见），不会把缺数据当 0ms。
- SelfTest 新增「设置窗探针」领域 16 组断言（解析四态、HasImmediateMode、路径四态、统计 nearest-rank、格式化、非 perf 零开销），异常与细分失败都写日志；Lead §12.3 已实跑 `--perf-settings` 退出 0 且报告含完整分段。
- 1 个 P2（不阻断）：脚本化「换肤」只点明暗切换，**没有选择主题 / 外观包**（P0-02 与批次 B 增量的核心路径），且拖动帧不含 160ms 防抖后的预览重渲染；§12.2 的「换肤 p95 210.9ms / 拖动 p95 2.7ms」不能代表批次 B 的换肤增量验收。

### E.2 逐条核对 t5 acceptance

| # | t5 验收项 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | `--perf-settings` 无实例时产出报告并退出 0；已有实例退出 2；非法路径非 0 | 通过（运行证据部分） | 成功路径：`CommandLineMode.cs:236-259` → `SettingsProbe.Run` 写报告返回 true → exit 0；Lead §12.3 已实测 exit 0 且报告完整。已有实例：`App.xaml.cs:86-96`（`HasImmediateMode` 含 `--perf-settings` → `Shutdown(2)`）。非法路径：`TryResolveOutputPath` 失败 → `Log.Error` + exit 1（`CommandLineMode.cs:248-253`）；参数缺失/下一个选项：`:239-246`。已有实例/非法路径两条为代码级，SelfTest 覆盖解析与路径分支 |
| 2 | 非 perf 模式无额外分配/日志（代码路径可证） | 通过 | `SettingsPerf.cs:125-129`（`Begin` 首行 `!_enabled` 返回 0，不调用 Stopwatch）、`:135-137`（`End` 首行早退）、`:160-162`（`AddFrame` 首行早退）、`:185-187`（`Report` 返回 null）；容器只在 `Enable()` 创建（`:98-108`）；SelfTest `disabledOk` 断言 `!Enabled && Begin==0 && Report() is null`（`SelfTest.cs:2451-2453`） |
| 3 | 报告含 p50/p95/>20ms 与实际分段耗时；SelfTest 断言覆盖 | 通过（覆盖范围见 E-01） | `SettingsPerf.Report` 输出帧统计 + 按步骤 + 分段 + 未观测段（`:185-225`、`:337-346`）；统计 nearest-rank（`:231-254`）、格式化（`:260-288`）；SelfTest 断言 3 样本与 1..20 的 p50/p95/>20ms、空样本、格式串、零开销（`SelfTest.cs:2437-2462`）。Lead §12.2/§12.3 给出实际分段数据 |
| 4 | 不改生产行为；零 NuGet；失败可见 | 通过 | 探针只在 perf 模式启用；设置树 `ConfigStore.Load` + `TryClone` 后传 `_ => true` 的 apply 回调，从不保存（`PerformanceProbe.cs:322-340`）；关闭走 `CloseForReal`（`_reallyClose`，无保存提示）。changedPaths 无 `*.csproj/*.props`、无 DTO/P-Invoke/XAML；失败路径全部 `Log.Error` + 非 0，缺段写进报告（`SettingsPerf.cs:336-346`） |

### E.3 逐条核对报告 §7.2 批次 E / §8 复测口径

| 报告要求 | 结果 | 证据 |
| --- | --- | --- |
| §7.2 E：分段计时（构造/外观/分组/LoadUi/设备/编辑器/预览/布局/Show/切页/滚动） | 通过（Lead 已集成宿主埋点） | `SettingsPerf.Stages`（`:30-43`）与 `Report` 固定顺序（`:206-215`）；Lead 在 Load.cs 等处的埋点作为集成变更核对，§12.2 已产出各段数据；「布局」段离屏不触发被列为未观测 |
| §7.2 E：`--perf-settings` 探针、基线可复跑 | 通过（覆盖见 E-01） | 探针脚本 `PerformanceProbe.cs:418-482`；报告固定字段顺序 + 机器/运行时/口径（`:599-617`）；Lead §12.2 可复跑出数据 |
| §8.2 复测口径：切页/滚动/展开折叠/换肤/拖动 | 部分通过 | 切页 5 页 + 额外切外观页、滚动 30 步、每页一组展开/折叠、明暗往返、3 根滑块 12 步均已实现；**但「换肤」只有明暗，没有主题/外观包选择（E-01）** |
| §8.3 帧节奏口径：不用 CompositionTarget.Rendering 间隔，用 Stopwatch 包实际工作 | 通过 | `MeasureFrame` = Stopwatch 包动作 + `PumpRender(Render 优先级排空)`（`:484-508`），报告口径行明确「不含 GPU 合成」 |
| §7.2 E 验收：基线可复跑；CI/人工门禁通过 | 部分通过 | 基线可复跑（报告固定字段 + 机器信息）；CI 门禁未建立，人工门禁依赖 Lead 串行执行（R-1） |
| §7.2 E 的 P3 清理项（WindowChrome/DWM 二选一、SnapsToDevicePixels、底部渐变、Topmost） | 未做 | 不在 t5 的 inScope（t5 只做分段计时与探针），R-2 |

### E.4 Findings

#### E-01（P2 / medium）探针「换肤」只覆盖明暗切换，未覆盖主题 / 外观包选择；拖动的防抖预览重渲染也未计入

- 文件：`src/Ui/PerformanceProbe.cs:466-476`（换肤段仅 `RaiseClick(SettingsThemeToggle)` 两次）、`:542-565`（拖动只步进 `Slider.Value`）、`:484-508`（`PumpRender` 用 Render 优先级同步排空）
- 问题：
  1. §8.2 要求「切换主题/外观包/明暗」三类，`RunInteractions` 只实现明暗往返；`ThemeCombo` / `AppearanceCombo` 的切换（批次 B 的 `ApplyAppearanceDelta` 增量路径、P0-02 的核心验收）完全未采样。Lead §12.2 的「换肤 p95 210.9ms」实际是 `ApplySettingsAppearance` 的明暗全量重写，不能代表「换主题/外观包 <300ms」。
  2. 拖动只同步泵 Render 队列，不跑 `DispatcherPriority.Background` 的 160ms 预览防抖定时器（`SettingsWindow.Theme.cs:618-637`）；报告 §11.6 声称「覆盖了拖动引发的逐帧布局与预览重渲染」不准确——实际拖动帧只有布局/色板/判脏，停手后的预览重渲染（约几十 ms）没有记入任何帧或段。
- 修复要求：① 在脚本里真实选择 `ThemeCombo`/`AppearanceCombo` 的不同项各一次（`SettingsWindow` 已暴露这两个控件，`MeasureFrame` 包住 `SelectedIndex` 变化），把「主题切换 / 外观包切换」作为独立步骤或并入换肤；② 每根滑块拖动结束后等待 ≥180ms（`Dispatcher.BeginInvoke` Background 或 await `Task.Delay` 回到 UI 线程）并把 `RenderThemePreview` 的耗时单独记一帧/一段（Lead 已在 `Stages.Preview` 埋点，可直接读）；③ 更新报告 §11.2/§11.6 的覆盖声明。补测后再给出批次 B「换肤 <300ms」结论。

#### E-02（P3 / low）报告只列「未观测到的段」，未列未观测到的交互步骤

- 文件：`src/Ui/SettingsPerf.cs:219-223`、`:309-334`；`src/Ui/PerformanceProbe.cs:421-422`、`:449-450`、`:467-470`、`:523-531`、`:544-547`
- 问题：某个交互步骤样本为 0（例如找不到 `SettingsThemeToggle`、当前页没有 `ScrollViewer`、找不到滑块）时，只有日志 Warn，报告「按步骤」直接省略该行。读者拿到报告文件时无法区分「该步骤 0ms」与「该步骤没采样」，与 §11.4「缺数据是可见的失败」的段级策略不一致。
- 修复要求：与 `AppendMissingStages` 同样输出「未观测到的步骤: …」，或在报告头部列出各步骤的期望样本数/实际样本数（`n=0` 也打印）；探针发现样本不足时同时在报告正文写一句「本报告样本不完整」。

#### E-03（P3 / low）探针失败时旧报告不会被清理/标记，容易被误读成本次结果

- 文件：`src/Ui/PerformanceProbe.cs:284-304`（只校验可写，不处理已存在文件）、`:399-407`（仅成功时 `File.WriteAllText`）
- 问题：若目标路径上已有上一次的报告，而本次探针在后续任一环节失败（返回 false / 退出码 1），该路径仍是旧报告且 mtime 不变；用户按「退出码非 0」排查时容易把旧报告当成新数据（报告内有时间行，但需要主动对比）。
- 修复要求：失败路径删除/改名为 `.stale`（或写 `<path>.failed` 说明），或改为「写临时文件 + 成功后 File.Replace」，保证失败时目标路径不会留下看似本次产物的旧报告；若保留旧报告，至少在 `Log.Error` 里提示「旧报告仍在 path，未更新」。

### E.5 AGENTS 红线核对

| 红线 | 结果 | 证据 |
| --- | --- | --- |
| 序列化 DTO 不改形状 | 通过 | changedPaths 无 `src/Contracts/**`；`git diff --stat -- src/Contracts` 为空 |
| P/Invoke 结构体布局不改 | 通过 | changedPaths 无 P/Invoke 文件；`App.xaml.cs` 仅注释与日志文案 |
| XAML `x:Class`/`x:Name`/事件方法名/资源键不改 | 通过 | changedPaths 无 `*.xaml`；探针通过既有 x:Name 字段访问控件 |
| 零 NuGet | 通过 | `'*.csproj/*.props/*.targets'` diff 为空 |
| 禁止空 catch | 通过 | `check-empty-catches` → `[OK]`（27=基线）；`PerformanceProbe` 的 catch 均带 `Log.Warn/Error`；`SettingsPerf` 无 catch |
| 中文注释写「为什么」 | 通过 | `SettingsPerf` / `PerformanceProbe` / `CommandLineMode` / `SelfTest` 新增注释均为中文，解释零开销契约、退出码、缺失段可见等动机 |
| 失败必须可见 | 通过 | 参数/路径/探针异常/写文件失败全部 `Log.Error` + 非 0；未启用 `Report` 返回 null 并让探针失败；缺段写入报告；写报告成功 `Log.Info` 回显全文 |

### E.6 本次审阅的验证证据

| 命令/来源 | 结果 |
| --- | --- |
| `dotnet build -c Release`（`Global\MirrorpondHUDBuild` 互斥体） | exit 0，`0 个警告 0 个错误`，00:00:03.55 |
| `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`（同一互斥体） | exit 0，`passed=53 failed=0 skipped=0` |
| `powershell -NoProfile -File tools/check-empty-catches.ps1` | `[OK] 空 catch 棘轮通过`（27=基线） |
| Lead §12.2 / §12.3（集成变更，非本审阅执行） | `--perf-settings` 退出 0、报告含完整分段（「布局」段标未观测）；换肤 p95 210.9ms、拖动 p95 2.7ms（覆盖范围见 E-01） |

> 审阅基线（sha256）：`SettingsPerf.cs 3db88a92…`、`PerformanceProbe.cs 424a7eed…`、`CommandLineMode.cs 8120e4b8…`、`App.xaml.cs 5e37beac…`、`SelfTest.cs 2bec4cf5…`。
> 本审阅未运行 `--selftest` / 截图 / `--perf-settings`，未 `git commit`，未改生产代码。

### E.7 残余风险与复测建议

- **R-1（门禁）**：`--perf-settings` 已可复跑并输出基线，但 CI/自动门禁未建立；人工门禁依赖 Lead 串行执行。建议把「报告字段完整性 + 帧 p95/分段阈值」写成一个可勾选的验收清单。
- **R-2（§7.2 E 的 P3 清理）**：`WindowChrome`/DWM 二选一、`SnapsToDevicePixels`、底部渐变 `OpacityMask`、`Topmost` 双写等不在 t5 inScope，E 批次仅完成计时与探针；剩余清理项留给后续批次或单独提交。
- **R-3（离屏限制）**：探针窗口在屏外显示，`OnContentRendered` 不触发，「布局」段未观测（报告已列出）；帧统计不含 GPU 合成时间，不能当作屏上帧时间。对比时应与 §8.3 口径一起读。
- 复测建议：① 按 E-01 补主题/外观包切换与防抖预览采样后重跑，确认批次 B 的换肤 <300ms 结论；② 人为制造缺控件/短页场景，确认报告出现「未观测到的步骤」而不是静默缺行（E-02）；③ 在已有旧报告路径上制造一次探针失败，确认不会把旧报告误当新结果（E-03）；④ 已有实例运行 `--perf-settings` 验证退出码 2、给只读目录验证退出码 1。

---

## 批次 B 复审（t18，Lead 修复 B-01/B-02 + 行尾修正后的当前字节）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（B-01/B-02 已修复并静态验证；无新 P0/P1；t7 的 B-03/B-04 仍为 P3）
**替代关系**：t7 的 verdict 基于 Lead 修改前的字节（`SettingsWindow.Theme.cs a8a7022d…`、`SettingsWindow.xaml.cs a41168b3…`），当前字节已变化（B-01/B-02 修复 + 注释 + `dotnet format` 行尾修正）。本节按当前字节重新裁决，作为批次 B 的有效结论；第 128 行的「批次 B」节保留为历史记录。

### B18.1 当前审阅基线

| 文件 | 当前 sha256 | 相对 t7 基线 |
| --- | --- | --- |
| `src/Ui/SettingsWindow.Theme.cs` | `1494300532e1ff76be8cfc9cbdc1cec6d7c243cc40b45daa5a8044442546c27c` | 变化：B-02 调用/注释 + 行尾修正 |
| `src/Ui/SettingsWindow.xaml.cs` | `7dab45bce3f9b5a8a1897f57f39dd7fbe73d08fc8a0060f4bc491035cb7ec362` | 变化：B-01 修复 + 行尾修正 |
| `src/Ui/SettingsAppearanceRuntime.cs` | `d4d5fd5b8c4047f9d6dafafce4841d1cc2772ab50399926612fbfd674bb1bb36` | 变化：仅行尾/格式（调色板差异应用逻辑未变） |
| `src/Ui/SettingsWindow.Appearance.cs` | `d24f49925dac57f2bc5808cdab4d5b9bd3d998e72962424eacdd9687ea29cf56` | **字节未变** |
| `src/Ui/SettingsMotion.cs` | `602d4d053b3588cb063f9566ad3240e0c0b8e22fa1d94fbff8050dc9906e19d8` | **字节未变** |
| `src/Ui/OverlaySurface.cs` | `549ef34f63e134a632fd7228ca09193c8fc2907d13c1feeef7849f63a547d8fb` | 新增 `StopPreviewAnimations()`（B-02 配套） |

### B18.2 B-01 验证（`FrameContent.Clip` 最大化→还原必须装回）

- 位置：`src/Ui/SettingsWindow.xaml.cs:347-368`
- 核对结果：**修复正确**。
  - `:347-351`：最大化 / 宽高 <1 时仍按原设计 `FrameContent.Clip = null; return;`（最大化时外轮廓交给 DWM，最大化不应保留内层裁切）。
  - `:353-359`：`_frameClip` 为空/被冻结时创建后，**无条件**执行
    `if (!ReferenceEquals(FrameContent.Clip, _frameClip)) FrameContent.Clip = _frameClip;`，
    然后才更新 `Rect` 与 `RadiusX/Y`（`:361-367`）。还原/尺寸恢复时即使 `_frameClip` 一直非空，也会把被置空的 Clip 重新指向复用几何，不再出现「只更新 Rect/Radius 而 Clip 永久为 null」。
  - 赋值先于 Rect/Radius 更新在同一 Dispatcher 轮次内完成，不存在中间帧；复用几何始终不 Freeze，符合注释意图。
- 复测方法（Lead 串行）：设置窗 → 标题栏最大化 → 还原 → 截图/目视四角圆角；Win10（DWM 直角）或大 `SettingsWindowRadius` 外观包差异最明显。本审阅不再要求改代码。

### B18.3 B-02 验证（预览 surface 渲染/释放后不得残留定时器）

- 位置：`src/Ui/OverlaySurface.cs:1290-1304`（`StopPreviewAnimations`）、`src/Ui/SettingsWindow.Theme.cs:706-711`（渲染 finally）、`:760-764`（释放前）
- 核对结果：**修复正确，且覆盖了此前识别的泄漏路径**。
  - `StopPreviewAnimations()`：`StopContourLoop()`（停 `_contourTimer` + `_contourWatch`）→ `_particleLayer.Stop()` → 清 `_loopLayer` 透明度动画并折叠 → 清 `_loopBand` 透明度动画并折叠 → 清 `_loopBand` 的 `TranslateTransform.Y` 动画。覆盖等高线/粒子/呼吸/脉冲/扫描线五类持续动画。
  - `RenderThemePreview` 的 `finally` 在每次渲染（含签名未变提前返回）后调用 `_previewSurface?.StopPreviewAnimations()`；`ReleaseThemePreviewCache` 在把 `_previewSurface` 置 null 前再调一次兜底。预览是静态图，渲染后停动画不会影响已捕获的位图。
  - 其它潜在定时器复核：`TextCanvas._blink` 的启动条件为 `_cursorVisible && _cursorBlink && IsVisible && IsLoaded`（`TextCanvas.cs:166-176`）；预览 surface 从未加入可视树（`IsLoaded=false`）且预览 `cursor=false`，定时器不会启动；`OverlaySurface` 除 `_contourTimer` 外无其它 `DispatcherTimer`，背景图无 GIF 动画器。因此**每次渲染/每次隐藏都不再累积定时器**，旧 surface 在 Release 后可被回收。
  - 备注：`StopPreviewAnimations` 折叠 loop 层后，下一次 `ApplyLoopMotion` 会按风格重新设置可见性，静态缩略图渲染发生在停止之前，无视觉回归。

### B18.4 剩余 findings（均为 P3，不阻断）

- **B-03（P3，仍存在）**：`SettingsWindow.Theme.cs:666/728-730` 的签名使用上一帧像素尺寸，`EnsurePreviewBitmaps`（`:737-754`）渲染时才更新字段 → 尺寸/DPI 变化后会多渲染一次；修复建议同批次 B B-03。
- **B-04（P3，仍存在）**：`SettingsAppearanceRuntime.cs:35-59` 的 `_paletteKey` 静态镜像可能失配（同名包重载/外部改写资源场景），建议纳入包版本或校验哨兵资源；修复建议同批次 B B-04。
- 原 B-01（P2）/B-02（P2）标记为 **resolved**，不作为残余风险保留。

### B18.5 回归与红线核对

| 项 | 结果 | 证据 |
| --- | --- | --- |
| 构建 / 单测 / 空 catch | 通过 | `dotnet build -c Release` exit 0（0 警告 0 错误，3.30s）；TestRunner `passed=53 failed=0 skipped=0`；`check-empty-catches` → `[OK]`（27=基线） |
| t2 其余文件行为未变 | 通过 | `SettingsWindow.Appearance.cs` / `SettingsMotion.cs` 字节与 t7 基线一致；`SettingsAppearanceRuntime.cs` 调色板/差异应用逻辑未变（仅行尾修正） |
| AGENTS 红线 | 通过 | 本轮修复只在 `OverlaySurface.cs`（新增 internal 方法）/ `xaml.cs` / `Theme.cs` code-behind；无 `src/Contracts/**`、`*.csproj/*.props`、XAML 契约改动；`git diff --stat -- src/Contracts '*.csproj' '*.props' '*.targets'` 为空（XAML 文件的既有 diff 属基线，不是本修复引入）；零 NuGet；中文注释 |
| 失败可见 | 通过 | 预览渲染异常仍 `Log.Warn`；B-02 停止动作无异常吞没；构建/单测/空 catch 门禁绿 |

> 本审阅未运行 `--selftest` / 截图 / `--perf-settings`，未 `git commit`，未改生产代码。
> 可复测方法（供 t11 / Lead）：① 最大化→还原目视/截图四角（B-01）；② 打开设置窗并切主题 → 关闭 → 重复 10 次，用进程 CPU 采样与 `主题预览渲染完成` Debug 日志确认 surface/定时器不随次数增长（B-02）；③ 若需更强证据，可在 `StopPreviewAnimations` 临时加 Debug 计数「start/stop」后复跑，验证每次 start 都有对应 stop。

---

## 集成验证（t11，批次 A–E 集成后的工作树）

**验证人**：reviewer2（独立验证；只读，未改生产代码）
**结论**：**构建/单测门禁通过，跨批次静态核对未发现 P0/P1 回归**；运行时项（`--selftest`、截图、`--perf-settings` 进程级、60s 采样、CPU A/B、真实 GUI 交互）按团队契约由 Lead 串行执行，本文标注为 unknown/partial，不冒充验证通过。

### I.1 门禁结果

| 检查 | 结果 | 证据 |
| --- | --- | --- |
| `dotnet build -c Release`（`Global\MirrorpondHUDBuild` 互斥体） | **passed** | exit 0，`0 个警告 0 个错误`，耗时 00:00:03.36（2026-11-21 15:34 CST） |
| `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`（同一互斥体） | **passed** | exit 0，`passed=53 failed=0 skipped=0`；构成：批次 A `SettingsDeviceProviderTests` 10 + 批次 D `UiLoadShedTests` 14 + 既有 29 = 53 |
| 空 catch 棘轮 | **passed** | `tools/check-empty-catches.ps1` → `[OK]`（27=基线） |
| 契约/依赖红线 | **passed** | `git diff --stat -- src/Contracts '*.csproj' '*.props' '*.targets'` 为空（零 NuGet、DTO 未动）；`SettingsWindow.xaml` 的 diff 无 `x:Class/x:Name/Click/x:Key` 变更（仅既有属性/注释；资源键未动） |

### I.2 跨批次接线静态核对

| 交互 | 结果 | 证据 |
| --- | --- | --- |
| A × B：`LoadUi` 仍先 `BeginDeviceEnumeration` → Fill*，换肤路径不走 `LoadUi` | 通过 | `SettingsWindow.Load.cs:156-161`（设备后台预热 + 快照填充）；`ApplyAppearanceDelta` 不调用 `LoadUi`（t7/t18 已核对） |
| B × C：换肤后编辑器配色刷新不整表重建 | 通过 | `SettingsWindow.Theme.cs:438`（`RefreshEditorThemes`）→ `SettingsWindow.Cards.cs:959-982`（签名早退 / 只 `RecreateSettingsSection`）；`RebuildCardList` 不在换肤/外观路径 |
| B × D：预览 surface 的 `StopPreviewAnimations` 与屏幕卡片等高线降载互不影响 | 通过 | `Theme.cs:710/764` 只针对离屏预览 surface；`OverlaySurface.cs:1249` 的 `UiLoadShed.LevelFor` 仍服务屏上卡片；`StopContourLoop` 可在下次 `ApplyLoopMotion` 重启 |
| C × D：`RenderScheduler` 跳过完全被遮卡片与编辑器复用互不影响 | 通过 | `RenderScheduler.cs:129/159`（Active/IsOccluded）；`SettingsWindow.Cards.cs` 的 `_editors` 复用与 `slot.Window` 无交叠 |
| D × E：perf 探针离屏窗口不引入定时器累积/遮挡异常 | 通过 | 探针只创建 `SettingsWindow`（无卡片）；`SyncSettingsLoadShed` 会登记「设置窗口」原因，但无消费者；`StopPreviewAnimations`（B-02）在每次渲染后停预览动画，未累积定时器 |
| E × 宿主：`SettingsPerf.Begin/End` 配对无重复计数 | 通过 | 审计 `Load.cs`（LoadUi 两条互斥路径 + Devices）、`Sections.cs`（Groups 两条互斥路径）、`Cards.cs`（Editors）、`Theme.cs`（Preview）、`xaml.cs`（Construct/Appearance/Layout）均单次配对；`Layout` 用 token=0 防 `OnContentRendered` 重复收口；异常跳过 End 只会让该段「未观测」，不会写错数据 |

### I.3 报告 §7.2 验收口径 × t1–t5 acceptanceResults 核对

> t1–t5 的实现输出与 t6–t10（t7 由 t18 替代）的 acceptanceResults 均已完成且 verdict=pass；下表核对 §7.2 的验收数字与可验证性。**unknown/partial 不是实现失败，而是本验证按契约不能运行对应运行时命令。**

| 批次 | §7.2 验收目标 | 状态 | 说明/证据 |
| --- | --- | --- | --- |
| A | 断网盘下开窗 / Reload / 换主题的 UI 冻结 < 800ms | **unknown（整窗墙钟）/ verified（P0 冻结消失）** | §12.1 设备段 8.5ms（修复前 7366ms）、字体→解码器 277ms（修复前 8.07–13.97s），8 秒空档已消失；但 §12.1 入口→首张截图 1271ms 含构造/Show，整窗墙钟目标未在 §12 单独证明（构造/Show 归批次 C 残余） |
| A | 采样间隔稳定 RefreshMs ±20%，连续 60s 无 >1s 空档 | **unknown** | 需 Lead 按 §8.4 连续 60s 采样；代码路径已证明采样线程只读快照（t6） |
| A | 无 8 秒空档日志 | **verified（Lead §12.1）** | 修复前 8.07–13.97s → 修复后字体→解码器 277ms；设备段 8.5ms |
| B | 换肤 < 300ms | **unknown（主题/外观包）/ partial（明暗）** | §12.2 明暗换肤 p95 210.9ms；但 E-01 指出探针未选主题/外观包，`ApplyAppearanceDelta` 增量路径未实测，不能据此给「换主题/外观包 <300ms」结论 |
| B | 开窗首帧 < 200ms | **not met（已记录残余）** | §12.1 入口→首张截图 1271ms（构造 595–612ms + Show 478ms）；§12.4 已归批次 C 页面模块化排除项，Captain 裁决不阻断 t2/t18 |
| B | 拖动无 >20ms 卡顿 | **partial** | §12.2 拖动滑块 p95 2.7ms、>20ms 0 次；E-01：160ms 防抖后的预览重渲染未计入，完整拖动交互（含预览）仍 unknown |
| C | 切页 p95 < 16.7ms；首次进入内容页 < 100ms | **not met（已记录残余）** | §12.2 切页 p95 248.8ms、首次切页 407.7ms；§12.4 已记录为批次 C 页面模块化/懒构造排除项 |
| C | 改尺寸无逐帧新建几何 | **verified（代码）** | 批次 B `UpdateFrameClip` 复用几何 + t18 B-01 修复（无条件装回 Clip）；运行时改尺寸帧未单独采样 |
| C | 折叠卡片首次进入不创建区块 | **partial** | 代码：折叠返回 null（t8）；§12.1「已实化 0 → 3」来自 3 卡全展开机器，9 卡折叠场景与默认全展开缺口见 C-01 |
| D | 设置窗可见时后台 CPU < 1%；关闭后 1s 恢复 | **unknown** | t4/t9 均确认运行数据 deferred；代码侧 Exit/遮挡清理/恢复错峰已核对；C-01/D-01 另需产品/后续处理 |
| E | 基线可复跑；CI/人工门禁 | **partial** | §12.2/§12.3 已实跑 `--perf-settings` exit 0 且报告完整（布局段未观测可见）；CI 门禁未建立，人工门禁依赖 Lead 串行；E-01/E-02/E-03 为探针覆盖与可见性残余 |

### I.4 残余风险登记（整合 t6–t18）

| 编号 | 级别 | 风险 | 来源 |
| --- | --- | --- | --- |
| A-01 | P2 | 单盘超时/失败使整轮磁盘枚举作废，健康盘一并丢弃；慢固定盘机器可能长期无磁盘快照 | t6 |
| A-02 | P2 | 已有快照后的刷新失败只进日志、状态行不提示 | t6 |
| C-01 | P2 | `_expanded` 不落盘且默认 true，冷启动 9 卡首次进入仍一次性创建全部插件区块；需产品裁决默认折叠或持久化 | t8 |
| D-01 | P2 | 设置窗最小化时降载原因不退出，后台泵在最小化期间仍按前台档降频 | t9 |
| E-01 | P2 | perf 探针未覆盖主题/外观包切换与防抖预览，换肤/拖动运行数据不能代表批次 B 验收 | t10 |
| A-03~A-05 / B-03~B-04 / C-02~C-03 / D-02~D-03 / E-02~E-03 | P3 | 公共 API 语义、PDH 缓存、预览签名、_paletteKey、Summary 刷新、防御性拷贝、粒子/音频降载细节、报告缺步骤/旧报告 | 各批次审阅 |
| B-01/B-02 | resolved | Clip 复用回归、预览定时器泄漏已由 Lead 修复并由 t18 复审确认 | t18 |

### I.5 无法验证项（unknown）

- `--selftest`（含 `--isolated`）、`--screenshot-settings` 等截图、`--perf-settings` 的**进程级**执行：按团队契约由 Lead 串行执行；本验证未运行（§12 的 Lead 实测可作参考，但不是本验证产出）。
- 已有实例运行 `--perf-settings` 退出 2、非法路径退出 1 的进程级验证（代码 + SelfTest 覆盖解析/路径分支，进程退出码未实测）。
- 真实 GUI 交互：最大化→还原（B-01 目视）、真实鼠标拖动/拖拽排序/搜索过滤/空态/呼出热键、设置窗隐藏/再显示的次数相关定时器与内存。
- A 的 60s 采样稳定性、D 的 CPU A/B 与「关闭后 1s 恢复」、B 的主题/外观包切换耗时、C 的 9 卡折叠计数：均需 Lead 运行时复测。
- AOCI：本验证不修改 AOCI 资产，最终由 Lead 收口。

### I.6 后续建议

1. Lead 按 §8 复测口径串行执行：`--selftest --isolated`（0 失败）、`--screenshot-settings`（五页；外观页唯一预期差异=预览卡等高线装饰）、`--perf-settings`（exit 0；报告核对 E-01 的覆盖范围）。
2. 运行时复测按 I.3 的 unknown/partial 项逐条勾选；对 P2（A-01/A-02/C-01/D-01/E-01）决定是「本轮接受为残余」还是排后续修复。
3. 批次 B 的「换主题/外观包 <300ms」建议在 E-01 补采样后单独给结论，避免用明暗换肤数据替代。
4. 交付前保持零 NuGet、Contracts/csproj 零 diff、空 catch 27=基线；不把 `--selftest`/截图结果当作本验证已执行。

---

## 批次 E 复审（t19，E-01 口径更正后的当前字节）

**审阅人**：reviewer2（独立审阅）
**结论**：**pass**（无 P0/P1；代码无新回归；E-01 的 §12.2/§12.4 口径更正准确，但 §11.2 标题与 §11.6 仍残留旧表述 → P3 文档发现）
**替代关系**：t10 的 verdict 基于 Lead 更正前的诊断报告字节；本节按当前字节重新裁决。t5 的 5 个代码文件与 t10 基线**字节完全一致**，因此 t10 的代码结论继续成立，仅报告口径需要复核。

### E19.1 当前审阅基线

| 文件 | 当前 sha256 | 相对 t10 基线 |
| --- | --- | --- |
| `src/Ui/SettingsPerf.cs` | `3db88a923a25a940f6af288fa8874510a87cdc73ad199ed17ba601e97b7ea2ec` | **字节未变** |
| `src/Ui/PerformanceProbe.cs` | `424a7eed0910707fc3c32add9403cc23fbc23e04d3969c021120c720f7b2ae0e` | **字节未变** |
| `src/Ui/CommandLineMode.cs` | `8120e4b862f716eb526eb02dbb820a16acc1c9fc79abd48795fc77a1ac2225a5` | **字节未变** |
| `src/App.xaml.cs` | `5e37beac5967a46d8c9c198fb41d5a1345bdb5db1645af115cf033a3e00fd6f7` | **字节未变** |
| `src/SelfTest.cs` | `2bec4cf5248377a768c30de5f451bf9d92ea02c31a62755ec0d3def269449aec` | **字节未变** |
| 诊断报告 §11/§12 | mtime 15:36 前后由 Lead 更新 | 变化：E-01 口径说明 |

### E19.2 E-01 口径更正核对

| 位置 | 当前表述 | 结论 |
| --- | --- | --- |
| 诊断报告 §12.2 表（`:642`） | `换肤（仅明暗切换）n=2 ... p95 210.9ms` | **准确**：明确限定为明暗切换 |
| 诊断报告 §12.2 注（`:647`） | E-01 审阅残余：探针只切明暗、未选主题/外观包；210.9ms 不能当批次 B 完整验收；拖动帧不含松手后 160ms 防抖预览 | **准确且完整**，与 t10 E-01 结论一致 |
| 诊断报告 §12.4（`:672`） | 换肤路径：明暗实测 p95 211ms；主题/外观包未采样（E-01），只有代码审查证据，不能宣称 B 完整验收 | **准确** |
| 诊断报告 §11.2 标题（`:555`） | 「脚本化动作（与 §8.2 复测口径一一对应）」；表内换肤行（`:562`）已写「真实点击 SettingsThemeToggle，明暗往返」 | **部分不准确**：行内说清了明暗，但标题仍声称与 §8.2（含主题/外观包/明暗）一一对应（E-01a） |
| 诊断报告 §11.6（`:611`） | 「它覆盖了拖动引发的逐帧布局与**预览重渲染**」 | **不准确**：与 §12.2 E-01 注（拖动帧不含 160ms 防抖预览）直接矛盾，本次更正漏改（E-01a） |

### E19.3 代码无新回归核对

| 检查 | 结果 | 证据 |
| --- | --- | --- |
| 构建（互斥体） | **passed** | exit 0，0 警告 0 错误，00:00:03.34 |
| TestRunner（互斥体） | **passed** | exit 0，`passed=53 failed=0 skipped=0` |
| 空 catch | **passed** | `check-empty-catches` → `[OK]`（27=基线） |
| 零 NuGet / 契约 | **passed** | `git diff --stat -- src/Contracts '*.csproj' '*.props' '*.targets'` 为空 |
| 与 t10 代码结论一致性 | **passed** | 5 个代码文件 sha256 与 t10 基线完全一致；无新增 P0/P1 |

### E19.4 Findings

- **E-01a（P3 / low）文档口径残留**：诊断报告 `§11.2:555` 标题仍写「与 §8.2 复测口径一一对应」（§8.2 含主题/外观包/明暗，而探针只测明暗）；`§11.6:611` 仍声称覆盖「预览重渲染」，与 `§12.2:647` 的 E-01 注矛盾。修复要求：把 §11.2 标题改为「对应范围见 §12.2/§12.4」或注明换肤仅明暗；§11.6 改为「拖动覆盖逐帧布局；松手后 160ms 防抖预览未计入，见 E-01」。纯文档，不改代码。
- **E-01b（P2，accepted residual）**：`PerformanceProbe.cs` 的换肤仍只点 `SettingsThemeToggle`（明暗），未选 `ThemeCombo`/`AppearanceCombo`；拖动后未等待 160ms 防抖预览。代码字节未变，t10 的修复建议继续有效；按本轮任务「P2/P3 只记录」不作为阻断项。
- **E-02（P3，仍存在）**：报告只列「未观测到的段」，不列未观测到的交互步骤（`SettingsPerf.cs:219/309-334`）。
- **E-03（P3，仍存在）**：探针失败时旧报告不清理/不标记（`PerformanceProbe.cs:399-407`）。

### E19.5 对 t11 集成结论的影响

- t11「集成验证」节中「B 换肤 <300ms / 拖动无 >20ms」的 **unknown/partial** 判定仍然有效（代码未变；E-01 口径更正只让限制更明确，未产生新数据）。
- t11 残余风险登记中的 E-01 保持不变；补充 E-01a（文档口径残留）为 P3。无需重跑 t11 的命令门禁（本次已复跑 build/TestRunner/空 catch 全绿）。

> 本审阅未运行 `--selftest` / 截图 / `--perf-settings`，未 `git commit`，未改生产代码；仅追加本报告。
