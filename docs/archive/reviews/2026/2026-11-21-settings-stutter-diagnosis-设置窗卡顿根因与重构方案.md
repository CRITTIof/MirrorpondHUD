# 设置窗卡顿根因诊断与重构方案：MirrorpondHUD v2.51.0（2026-11-21）

> **基线**：`c512fb6`（2.51.0）+ 工作树 97 项未提交改动，其中已包含 2026-11-20 审计的 P0-01（设置窗改不透明）与 P1 四项、2.52.0 的 `UiLoadShed` 降载。本报告**不修改任何源码**。
>
> **范围**：设置窗打开、再次打开（Reload）、切页、换主题 / 换外观包、滚动、连续滑动与颜色输入；以及设置窗可见期间同一个 UI 线程上的后台负载。
>
> **方式**：AOCI 全量认知 → 代码逐条取证 → 真实进程实测。实测用仓库既有立即模式 `--screenshot-settings` 连跑 3 次，读取 `bin/Release/mirrorpond.log` 时间戳；用 PowerShell 每 500ms 采一次进程累计 CPU；用 OS 级调用单独测 `DriveInfo.IsReady`。**没有修改代码，也没有在修复后复测。**
>
> **口径**：P0–P3 按“用户可感知的卡顿 / 掉帧”定级；每条给出机制、证据（`文件:行`）、修复方向与验收口径。

---

## 0. 一页结论

设置窗的卡顿不是单点 bug，而是**一条同步阻塞 I/O 链 + 一条全量重载链 + 一批逐帧分配**叠在同一个 UI 线程上。2026-11-20 的审计修掉的是渲染路径（分层窗、整页动画、开窗资源重写），本轮找到的是**数据路径与生命周期**，它才是“打开要卡好几秒、换主题像卡死”的主因。

| 级别 | 编号 | 结论 | 直接后果 |
| --- | --- | --- | --- |
| P0 | P0-01 | `EnumerateFixedDrives` 在判断 `DriveType` 之前先求 `DriveInfo.IsReady`；本机存在断开的映射网络盘 `Z:`，单次 `IsReady` 实测阻塞 **7366ms**，而 `LoadUi → FillDrives` 在 UI 线程同步调用它 | 打开设置、`Reload`、换主题 / 换外观包时 UI 线程冻结 0–8 秒；CPU 为 0，像“死机” |
| P0 | P0-02 | 换主题 / 换外观包不是增量应用，而是重新走 `LoadUi(next)` 全量重载 | 每次换肤都重付 P0-01 + PDH 120ms + 卡片编辑器重建 + 预览重渲染，约 0.3–8 秒 |
| P0 | P0-03 | 采样线程同样走 `GetDriveSnapshot`，`DriveCacheMs=5000`，缓存过期即再次阻塞 8 秒；枚举在锁外且无单飞 | `ShowDisk` 开启时缓存每 5 秒过期、过期后采样线程阻塞 8 秒（约 13 秒里有 8 秒不采样），指标长时间不更新；与 UI 线程可并发各卡 8 秒 |
| P1 | P1-01 | 开窗路径同步串行：`InitializeComponent` 构造全部 5 页（1680 行 XAML、924 个元素起始标签，外观页 543 个）→ 包裹 23 个折叠组 → 字体 / 设备 / 卡片编辑器 / 预览 → 首次布局 → 整窗 opacity+scale 动画 | 实测“命令开始→分组生成”0.46–0.61 秒；首帧前还有首次布局与整窗动画 |
| P1 | P1-02 | 每次 `UiChanged` 都 `UpdateSwatches`：新建 6 个未冻结 `SolidColorBrush` 并重跑 `ThemeResolver`；160ms 后再新建一个 `OverlaySurface`（含 `DropShadowEffect`）与 2× `RenderTargetBitmap` | 拖动滑块 / 连续输入时持续分配与重绘，产生掉帧与 GC 抖动 |
| P1 | P1-03 | 「预览底色」每输入一个合法字符就 `ApplySettingsAppearance`：重写 `Application.Resources`（101 处 `DynamicResource` 失效）、改导航宽度 / 字体 / 圆角、`NavList.UpdateLayout()`、刷新所有编辑器 | 逐字符整窗重新布局，输入体验一顿一顿 |
| P1 | P1-04 | 外观页是单个非虚拟化 `StackPanel`（581–1437 行、543 个元素起始标签）；「内容」页 `ItemsControl` 也不虚拟化，9 张卡及其插件设置区块在首次布局全部实化 | 切页 / 首次滚动要整页 `Measure/Arrange`；首次进入内容页会创建全部编辑器区块 |
| P1 | P1-05 | 设置窗可见时只有 `GlassFeed` 降载；音频可视化仍在 `CompositionTarget.Rendering` 上跑 60fps、粒子层用 Render 优先级定时器、等高线 33ms、渲染调度 120ms，且都没有遮挡判断 | 设置窗与背后卡片抢同一个 UI 线程，交互帧被后台动画吃掉 |
| P2 | P2-01 | 每次 `SizeChanged` 都新建圆角 `RectangleGeometry` 并给整个 `FrameContent` 挂 `Clip` | 拖动改尺寸时每帧建几何 + 非矩形裁剪，放大整窗重绘成本 |
| P2 | P2-02 | 切页对整页根节点做 8px / 130ms 位移；开窗对整窗根节点做 0→1 opacity + 0.985→1 缩放 | 动画期间整窗逐帧重新合成，属于最贵的一类动画 |
| P2 | P2-03 | `BuildCollapsibleSections` 在构造期递归 5 页并把子元素 `RemoveAt/Insert` 进 `Expander` | 开窗固定成本的一部分（包裹 23 组），且让首帧布局更重 |
| P2 | P2-04 | `LoadUi` / `IsDirty` / `CaptureCleanSnapshot` 多次 `Json.Serialize` 整棵设置树 | 每次判脏、保存、打开都要多轮反射序列化 |
| P3 | P3-01 | `WindowChrome.CornerRadius` 与 DWM 圆角双写；`UseLayoutRounding` 与 `SnapsToDevicePixels` 同开；底部 100px 渐变 `OpacityMask` 压在滚动内容上 | 小成本，但无收益且叠加重混合 |

**一句话根因**：设置窗把「读设置、枚举设备、建视图、算预览」全部放在 UI 线程的同步调用链里，而这条链上有一个可能阻塞到 SMB 超时的磁盘查询；换肤又整条链重跑一遍。渲染路径的修复（2.52.0）把“每帧成本”降下来了，但“每次操作要跑多长”没变。

**关键反直觉点**：`CompositionTarget.Rendering` 的帧节奏看起来仍是 60Hz，因为那是合成时钟，不代表 UI 线程有空渲染。日志里真正的证据是**零 CPU 的空档**（见 §2.2），它只能来自 I/O 或锁等待，不可能来自“画得慢”。

---

## 1. 与 2026-11-20 审计的关系

既有审计已经完成并被本轮确认有效的部分：

- 设置窗已改不透明：`SettingsWindow.xaml:7-8`，`AllowsTransparency="False"`、`Background="{DynamicResource WindowBg}"`；真实进程 `WS_EX_LAYERED=False`。分层窗的 2.3× / 4.0× 合成成本不再成立。
- 降载闸门已存在：`src/UiKit/UiLoadShed.cs`，设置窗可见时 `GlassFeed` 降到 2fps（`GlassFeed.cs:465`、`OverlayController.cs:892`）。
- P1 四项已改：整页淡入改位移（`SettingsMotion.cs:196`）、分组高度动画改内容淡入、外观资源应用去重（`SettingsWindow.xaml.cs:652-685`）、滚动区 `IsDeferredScrollingEnabled=True`。

但既有审计有两处**适用边界**必须修正：

1. **「同进程再次 Reload 0.10–0.15 秒」只在磁盘枚举缓存命中、且没有断开的网络盘时成立。** 本轮实测同一台机器、同一二进制，打开路径仍会出现 8–14 秒空档；原因不在它审计的渲染路径里，而在 `LoadUi` 的设备枚举里。
2. **既有审计的 P0-02（设置窗可见时后台泵降载）只降了玻璃泵。** 音频可视化、粒子、等高线、渲染调度全部无视 `UiLoadShed`；设置窗可见期间它们仍在跑，且没有遮挡判断。对“设置窗里的交互帧”而言，这是同一个 UI 线程上的直接竞争者。

---

## 2. 实测

### 2.1 开窗路径（真实进程，3 次）

命令：`bin\Release\MirrorpondHUD.exe --screenshot-settings <临时路径>`（仓库既有立即模式；会构造真实 `SettingsWindow`、加载设置、渲染 5 个页）。

| 时间点 | 第 1 次 12:36 | 第 2 次 12:38 | 第 3 次 12:41（PATH 精简） |
| --- | ---: | ---: | ---: |
| 进程启动 | 30.000 | 42.221 | — |
| 立即模式入口 | 31.441 | 43.578 | 35.228 |
| 「设置页已生成 23 个可折叠分组」 | 32.049（+608ms） | 44.076（+498ms） | 35.685（+457ms） |
| 「系统字体枚举完成：125 项」 | 32.200 | 44.197 | 35.815 |
| 「解码器探测：…」 | 46.166（**+13.966s**） | 52.355（**+8.158s**） | 43.890（**+8.075s**） |
| 首张设置界面截图写出 | 46.433 | 52.664 | 44.205 |
| 后续 4 页截图（每页） | 46.8–47.1 | 53.0–53.3 | 44.5–44.8 |
| 进程退出 | 47.125 | 53.324 | 44.817 |
| 进程墙钟（外部计时） | **18.75s** | ~11.5s | **11.16s** |

读法：

- **字体枚举完成之后到解码器探测完成之间，恒定 8.07–13.97 秒**。这个空档里 UI 线程没有日志、没有产出。
- 精简 `PATH`（找不到 ffmpeg）后空档仍是 8.075 秒，**排除“扫 PATH 找 ffmpeg”**。解码器日志只是空档结束后第一个可观测事件，不是空档原因（这是一条容易误判的假线索，记录在此避免后续重复排查）。
- 构造阶段本身（XAML + 外观应用 + 23 组包裹）约 **0.46–0.61 秒**；空档之后到首张截图只有 0.27–0.32 秒，说明设置窗其余装载、首次布局与离屏渲染合计约 0.3 秒量级。

### 2.2 进程 CPU 采样（第 2 次）

每 500ms 读一次 `Get-Process MirrorpondHUD).CPU`（进程累计处理器秒）：

| 采样时刻（自启动） | 累计 CPU |
| --- | ---: |
| 3.6s | 1.859s |
| 4.4s–10.1s | **1.859s（完全不变）** |
| 10.7s | 2.687s |
| 11.5s | 进程已退出 |

3.6–10.7 秒之间累计 CPU 零增长，正好覆盖日志里的 8 秒空档。**零 CPU 意味着 UI 线程在等 I/O 或等锁，而不是在“慢渲染”。** 这排除了“视觉树太大导致画得慢”作为该 8 秒的解释。

### 2.3 磁盘查询单点实测

本机盘符（`net use` + `Win32_LogicalDisk`）：

| 盘符 | 类型 | 目标 |
| --- | --- | --- |
| C: | 固定磁盘 | — |
| D: | 固定磁盘 | 机械 |
| Z: | 网络盘（DriveType=4） | `\\D-D\Photograph`，状态 **Disconnected** |

直接调用：

```text
DriveInfo("Z:").IsReady  → False，耗时 7366 ms
```

紧接着再枚举一次 `GetDrives()+IsReady` 只用 4ms，说明异常状态被系统短暂缓存；**每次新建进程/缓存过期后的第一次查询会重新等 SMB 超时**，这与 3 次独立进程各自出现 8 秒空档吻合。

### 2.4 离屏整页渲染成本（空档之后）

第 3 次：首张截图 44.205，`tab1` 44.518、`tab2` 44.620、`tab3` 44.707、`tab4` 44.783 —— 每页 **76–313ms**（含 `Measure/Arrange/UpdateLayout` + `RenderTargetBitmap.Render` + PNG 编码）。这是离屏软件光栅化，不等于屏上帧时间，但说明“切到一页”不是零成本：真实窗口每次切页都要重新测量/排布整页，并叠加 130ms 整页位移动画。

---

## 3. P0：同步阻塞 I/O 链

### P0-01 断开的网络盘让 UI 线程在 `DriveInfo.IsReady` 上等 8 秒

**调用链（每一环都在 UI 线程）**

```text
SettingsWindow 构造 / Reload / 换主题 / 换外观包
  → LoadUi                                    SettingsWindow.Load.cs:20
    → FillDrives(s.Data.DiskDrives)           SettingsWindow.Load.cs:158
      → SettingsDeviceCatalog.GetFixedDrives  SettingsDeviceCatalog.cs:105
        → MetricEngine.GetFixedDrives         MetricEngine.cs:501
          → ReadDrives(null)                  MetricEngine.cs:399
            → GetDriveSnapshot()              MetricEngine.cs:414
              → EnumerateFixedDrives()        MetricEngine.cs:430
                → if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                                              MetricEngine.cs:441   ← 先 IsReady，后判类型
```

**为什么必然阻塞**

- `DriveInfo.GetDrives()` 会返回所有盘，包括 `DriveType.Network` 的 `Z:`。
- 条件按短路求值：`!drive.IsReady` 在 `drive.DriveType != Fixed` **之前**执行，于是网络盘也会被 `IsReady` 探测。
- 目标 SMB 主机不可达时，`IsReady` 走网络重定向器超时，实测 7.4 秒；Windows 只在短时间内记住失败状态。
- `LoadUi` 在 UI 线程同步调用，整窗冻结，期间不处理输入、不绘制，用户看到的就是“点了没反应 / 白屏几秒”。

**为什么连采样线程也中招**

- `SampleDrives` 每轮采样都调 `GetDriveSnapshot()`（`MetricEngine.cs:205`、`MetricEngine.cs:469-471`）。
- `DriveCacheMs = 5000`（`MetricEngine.cs:64`），缓存过期即重新枚举；`ShowDisk` 默认开启时，缓存每 5 秒过期，过期后采样线程阻塞 8 秒，**指标在大部分时间里停止更新**。
- `GetDriveSnapshot` 的枚举在锁外执行（`MetricEngine.cs:414-427`），且没有单飞：缓存过期后，采样线程与 UI 线程可以**并发**各做一遍枚举，各卡 8 秒。第 1 次 13.97 秒可能是两次枚举叠加/排队（未直接取证），后续稳定在 8 秒。

**环境相关性不等于偶发 bug**

- 断开的映射盘是最坏情况，但代码缺陷本身是通用的：顺序错误会让**任何非固定盘**（网络盘、光驱、可移动盘、休眠中的磁盘）都进入 `IsReady`；UI 线程同步枚举 + 全局可变缓存 + 无超时 + 无单飞，任何慢卷都会冻结界面。
- 同类写法也出现在指标采样路径，所以它同时是“设置卡”和“数据卡不刷新”的共因。

**修复方向**

1. **顺序**：先 `drive.DriveType` 过滤（`Fixed` 才继续），`IsReady` 只对固定盘求值；网络盘、光驱、可移动盘一律跳过。
2. **线程**：设备枚举移出 UI 线程（专用后台单线程 + `Task` + 超时），UI 只读不可变快照；冷缓存时先显示旧值 / “检测中”，不阻塞开窗。
3. **超时与单飞**：每盘查询设上限（建议 200–300ms，整体 1s 封顶）；同一时刻只允许一轮枚举，其余调用方复用同一个 `Task`；失败保留用户原值并在状态行给出原因。
4. **采样侧**：与设置侧共用同一个 provider；`ShowDisk` 为真时也不再在采样线程上做可能阻塞 8 秒的卷查询（固定盘枚举本身很快，慢的是异常卷）。

**验收**

- 断网盘保持断开：打开设置、Reload、换主题的 UI 冻结 < 800ms（目标 < 300ms），日志无 8 秒空档。
- 采样间隔稳定在 `RefreshMs` 的 ±20% 内，连续 60 秒无 > 1 秒的采样空档。
- 拔掉/重连网络盘、插入慢速 U 盘时，设置窗仍可打开，状态行给出“设备列表暂不可用”，原选择不被覆盖。

### P0-02 换主题 / 换外观包 = 一次全量 `LoadUi`

**证据**

- 主题下拉：`SettingsWindow.Theme.cs:175` → `ApplyThemeDocument` → `LoadUi(next)`（`SettingsWindow.Theme.cs:204`）。
- 外观包下拉：`SettingsWindow.Theme.cs:94` → `LoadUi(next)`（`:129`）。
- 导入主题：`SettingsWindow.Theme.cs:266`、`:339`。
- `LoadUi` 内部包含：字体、设备枚举（含 P0-01、PDH）、`BuildCardHotkeyPanel`、`RebuildCardList`、`RenderThemePreview`、`ClearDirty`/`CaptureCleanSnapshot`（`SettingsWindow.Load.cs:20-250`）。

**后果**

- 换主题/换外观包每次都要重付 P0-01（0–8s）+ `GetGpuCount` 的 `Thread.Sleep(120)`（`PdhQuery.cs:246`）+ 9 个 `CardEditor` 重建（`SettingsWindow.Cards.cs:42-65`）+ 主题预览重渲染（`SettingsWindow.Theme.cs:403`）。
- 如果“内容”页当时是当前页，9 个编辑器与插件设置区块都会被重新绑定/实化；媒体卡的设置视图会在构造时启动解码器预热（后台，不阻塞，但增加噪声）。
- 用户视角：换一个主题，窗口白一下/卡几秒，然后所有控件重新闪一遍。

**修复方向**

- 把 `LoadUi` 拆成「静态装载（一次）」+「快照应用（可重复）」+「外观增量（只写变化项）」。
- 换主题/外观包只调用 `ApplyAppearanceDelta`：只改真正变化的资源键，不回灌全部控件、不重建卡片列表、不重跑设备枚举。
- 资源作用域从 `Application.Resources` 收敛到设置窗自己的 `Resources`（见 P1-03），避免换肤波及卡片窗口与全 App 的 `DynamicResource`。
- 若必须保留 `LoadUi` 兼容路径，则给它加“仅外观字段”的快速分支，并在进入前断言不触碰设备/编辑器。

**验收**

- 断网盘下换主题 < 300ms；正常环境下 < 120ms。
- 换肤前后静态截图除预期颜色外逐字节一致（现有截图工具可验收）。
- 换肤不再触发 `FillGpuCombo`/`FillDrives`/`RebuildCardList` 的日志与耗时。

### P0-03 采样线程的 5s/8s 锯齿

与 P0-01 同一处根因，单独列出是因为它影响的不只是设置窗：

- `SampleDrives` 每轮都读缓存，缓存 5 秒过期（`MetricEngine.cs:64`）。
- 过期时采样线程在 `EnumerateFixedDrives` 里等 8 秒，期间 CPU/GPU/内存/网络也停止产出新快照。
- 卡片拿到的 `MetricsSnapshot` 长时间不更新；`RenderScheduler` 即使每 120ms 跑一次，也只能反复渲染同一份旧快照。
- 与设置窗同时发生时，两个线程可并发枚举，延长彼此等待，并让“设置窗可见 → 指标卡冻结”看起来像设置窗把卡片拖死了。

**修复方向**：同 P0-01 的 provider 化；采样侧只读快照，不在采样线程做可能阻塞的卷查询；给 `GetDriveSnapshot` 加单飞与取消。

---

## 4. P1：开窗路径与交互路径

### P1-01 开窗同步串行，且首次布局才实化卡片编辑器

**证据**

- 构造函数顺序（`SettingsWindow.xaml.cs:98-137`）：`InitializeComponent()` → 外观应用 → `BuildCollapsibleSections()` → `HookEvents()` → `BindNumberBoxes()` → `BuildThemeList()` → `BuildColorMirrors()` → `LoadUi(live)` → `LoadCardLayouts()` → 选中导航 → `HookSettingsMotion()`。
- `BuildCollapsibleSections` 递归 5 页、把 `SectionTitle` 之后的子元素搬进 23 个 `Expander`（`SettingsWindow.Sections.cs:15-80`）。实测该阶段（含 XAML 构造）0.46–0.61 秒。
- 首次 `Show()` 后的布局才真正实化「内容」页：`ItemsControl` 非虚拟化（`SettingsWindow.xaml:418`），每张卡的 `ContentControl Content="{Binding SettingsSection}"`（`:562`）都会求值 `CardEditor.SettingsSection`，进而调用插件的 `ICardEditorSection.CreateEditor`（`CardEditor.cs:56-79`）。
- 首次布局同时触发 `RenderThemePreview()`（`SettingsWindow.Load.cs:246`）、字体列表绑定、全部折叠组的模板套用。
- 开窗还叠加整窗 opacity+scale 动画（`SettingsMotion.cs:104-140`），见 P2-02。

**后果**

- 冷启动第一次开窗最重：构造 + 23 组包裹 + LoadUi + 首次布局 + 编辑器实化 + 整窗动画，且全部在一个 Dispatcher 轮次里；窗口没有“先出骨架”的机会。
- 后续 `Reload` 只省掉构造/包裹，仍要全量 `LoadUi`。
- 若“内容”页有 9 张卡，首次布局会同时创建 9 个编辑器区块（媒体、账号、AI、命令行、音频、歌词、数据、中转站、信息文本各自的设置视图）。每个区块都要套模板、绑数据、算布局。

**修复方向**

- **骨架先出**：`Show()` 后先渲染导航 + 当前页空壳 + “正在加载设置…”状态，再按帧预算分片装载。
- **页面模块化/懒构造**：5 个 `TabItem` 内容拆成 `SettingsPage` 工厂，首次选中才 `InitializeComponent`；`BuildCollapsibleSections` 跟着页面工厂走，不再在构造期遍历全部页。
- **分片装载**：把 `LoadUi` 按页/按区块切成 8ms 预算的 `Dispatcher` 批次，状态行显示进度；装载完成前禁用“保存并应用”。
- **编辑器懒实化**：`SettingsSection` 改为折叠展开时按需赋值，或对卡片列表做虚拟化（注意拖拽排序需要容器实化，二者需一起设计）。

**验收**

- 冷启动首次开窗到可交互 < 1.2s（不含进程启动）；窗口在 200ms 内可见。
- 打开过程中能响应拖动/关闭；状态行有进度。
- 内容页有 9 张卡时，首次进入不再一次性创建全部插件设置区块（日志/计数器可验收）。

### P1-02 每次 `UiChanged` 的固定分配与预览重渲染

**证据**

- `UiChanged`（`SettingsWindow.xaml.cs:482-490`）→ `UpdateSwatches()`（`SettingsWindow.Appearance.cs:594-634`）。
- `UpdateSwatches` 每次都 `new SolidColorBrush(...)` 至少 6 个（`:597-599`、`:615`、`:622`、`:629`），并 `new StyleSettings` + `ThemeResolver.Resolve`（`:604-612`）。没有缓存、没有 `Freeze`。
- `RequestThemePreview` 160ms 防抖（`SettingsWindow.Theme.cs:381-400`），到点后 `RenderThemePreview` **新建** `OverlaySurface`、`Measure/Arrange/UpdateLayout`、2× `RenderTargetBitmap`（`:403-425`）。
- `OverlaySurface` 在阴影开启时会创建 `DropShadowEffect`（`OverlaySurface.cs:900`）；预览每渲染一次就重建一次效果对象。
- 滑块 `ValueChanged` 直接挂 `UiChanged`（`SettingsWindow.xaml.cs:378`、`:390-392`、`:395-397`、`:429-434`、`:447-450` 等）。

**后果**

- 拖动滑块时每个 tick：6 个画刷 + 1 个 `StyleSettings` + `ThemeResolver` + 4 个 Swatch 的 `Background` 替换（触发重绘）。量不大，但**每个 tick 都做**，叠加 GC 与布局，表现为“拖起来不跟手”。
- 停手 160ms 后的一次预览：新 surface + 新效果 + 2× RTB，约几十毫秒；如果同时还有 P1-05 的后台动画，就会掉帧。
- `UpdateSwatches` 里 `FgSwatch/BgSwatch/...` 每次替换 `Background`，即使颜色没变也会让 WPF 重新解析画刷引用。

**修复方向**

- 画刷按 `(token, color)` 缓存并 `Freeze`；颜色没变直接返回，不替换 `Background`。
- `UpdateSwatches` 只在颜色字段真正变化时调用（给 `FgBox/BgBox/OutlineColorBox/...` 各自做上次值比较），而不是所有 `UiChanged`。
- 预览复用同一个 `OverlaySurface` 与同尺寸 `RenderTargetBitmap`；按 `(主题/尺寸/DPI/阴影开关)` 缓存结果；同一时刻只允许一张在飞。
- 把“拖动中”的预览降到只更新一个轻量色块，松手后再渲染完整缩略图。

**验收**

- 连续拖动字号/圆角/模糊滑块 2 秒：无 GC Gen0 峰值异常、无 > 20ms 的 UI 卡顿；拖动结束后 1 帧内出预览。
- 画刷创建计数（可加临时计数器）在连续拖动中为常数，不随 tick 增长。

### P1-03 「预览底色」逐字符重写全局资源

**证据**

- `ThemePreviewBgChanged`（`SettingsWindow.Theme.cs:435-448`）：输入合法 `#RRGGBB` 就改 `_previewBg` 并调用 `ApplySettingsAppearance()`。
- `ApplySettingsAppearance`（`SettingsWindow.xaml.cs:652-685`）→ `SettingsAppearanceRuntime.Apply`（`SettingsAppearanceRuntime.cs:26`）写 `Application.Resources` 的 `SettingsWindowRadius`、`SettingsInnerRadius`、`SettingsCardRadius`、`SettingsNavItemRadius`、`SettingsPrimaryButtonRadius`、`SettingsNavWidth`、`SettingsNavItemHeight`、`SettingsNavBarWidth`、`SettingsDividerThickness`、`SettingsDividerMargin`、`AppFontFamily`、`SettingsSectionMarker`、`SettingsTextureBrush`、`SectionTitle`。
- 随后 `RefreshNavSelection()` 强制 `NavList.UpdateLayout()`（`SettingsWindow.xaml.cs:201`）、`UpdateFrameClip()`、逐编辑器 `RefreshHeaderCorner()`、`RefreshEditorThemes()`（可能 `RebuildCardList`）。
- `SettingsWindow.xaml` 中 `DynamicResource` 共 **101 处**；导航宽度、字体、圆角变化会触发整窗 `Measure/Arrange`。

**后果**

- 用户输入第 7 个字符开始，每多打一个字符就整窗重排一次，输入框光标都会跳。
- 即使颜色没变（`ThemePreviewBgChanged` 会先比较 `_previewBg`），只要外观包/明暗变了也会走同一条重路径。

**修复方向**

- 资源键收敛到设置窗 `Window.Resources`，换肤只影响设置窗，不波及卡片与全 App。
- `ApplySettingsAppearance` 改成差异应用：比较新旧的每个键，只写变化项；导航宽度/字体这类“重布局键”单独处理（改模板或一次性重建，不做逐键 `UpdateLayout`）。
- 预览底色输入加 200–300ms 防抖；防抖期间只更新色块，不写资源。
- 去掉 `NavList.UpdateLayout()` 的同步强制；需要重放选中态时用 `DispatcherPriority.Loaded` 异步一次。

**验收**

- 连续输入 `#1A2B3C` 全字符：布局次数 ≤ 1（防抖后），无光标跳动。
- 切换明暗/外观包：除预期的颜色变化外，滚动位置、焦点、折叠状态不丢失。

### P1-04 非虚拟化与全量实化

**证据**

- 外观页：`SettingsWindow.xaml:581-1437`，`ScrollViewer` + 单个 `StackPanel`，543 个元素起始标签，无 `VirtualizingStackPanel`、无 `ItemsPanel`。
- 内容页：`SettingsWindow.xaml:415-571`，`ScrollViewer` + `ItemsControl`（`:418`），非虚拟化；`DataTemplate` 内含标题栏、名称/常驻/热键/间距、预设、内容编辑、`ContentControl`（`:562`）。
- 数据源 / 行为 / 热键页同样是非虚拟化 `ScrollViewer + StackPanel`（`:1441-1648`）。
- 整个窗口 XAML 1680 行、924 个元素起始标签；`BuildCollapsibleSections` 又包 23 组。
- `IsDeferredScrollingEnabled=True` 只影响拖动滚动条拇指，鼠标滚轮/触摸滚动仍逐帧重绘。

**后果**

- 切页 = 整页 `Measure/Arrange`（页面重新挂到 `ContentPresenter`）+ 130ms 位移动画；首次进入还要实化该页模板与折叠组。
- 滚动 = 大 `StackPanel` 的可视区重绘；节点越多，单帧越容易超过 16.7ms。
- 内容页首次布局会实化全部 9 张卡与插件编辑器（见 P1-01）。

**修复方向**

- 长页拆分：外观页按分组拆成 3–4 个 `SettingsGroup`（每个是 `UserControl`），只实化可视区附近；或改为 `ItemsControl` + `VirtualizingStackPanel` + `DataTemplate`（工作量大，需产品确认交互）。
- 卡片列表上 `VirtualizingStackPanel`（`VirtualizationMode=Recycling`）；拖拽排序改为基于索引的 `DragOver` 计算，避免依赖已实化容器。
- 分组默认折叠（产品决定）或“只展开第一个”，可立即降低首帧节点数。
- 保留 `IsDeferredScrollingEnabled`，并补 `CanContentScroll=False` 的控制项，避免误用。

**验收**

- 外观页 / 内容页切页 p95 < 16.7ms（60Hz，目标无掉帧）。
- 滚动 2 秒：> 20ms 的帧数 < 5%；内容页 9 卡时首次进入 < 100ms 出首屏。

### P1-05 后台每帧消费者没有统一降载/遮挡策略

**证据**

- `UiLoadShed` 只被 `GlassFeed` 使用（`GlassFeed.cs:465`、`OverlayController.cs:892`）。
- 音频可视化：`CompositionTarget.Rendering += OnRendering`（`AudioVisualizerView.cs:209`），30fps 目标，可见即跑。
- 粒子层：`DispatcherTimer(DispatcherPriority.Render)`（`ParticleTextLayer.cs:179`）。
- 等高线：`DispatcherTimer(DispatcherPriority.Background)`，33/66ms（`OverlaySurface.cs:1208`，AOCI 记录 33ms 两档）。
- 渲染调度：120ms（`RenderScheduler.cs`，AOCI 记录）。
- 设置窗覆盖大部分屏幕，但没有“遮挡即暂停”的判断；`ShowSettings` 只做 `Show/Activate/Topmost`（`OverlayController.cs:841-880`）。

**后果**

- 设置窗交互时，UI 线程还要分时间给：音频柱状图、粒子、等高线、卡片文本刷新、玻璃泵（2fps）。
- 这些动画大多在设置窗后面不可见，属于纯浪费的帧预算；在低端机/4K 高 DPI 上足以把 16.7ms 吃光。
- 与 P1-01 的首帧、P1-02 的拖动叠加时，表现为“有时候顺、有时候一顿一顿”。

**修复方向**

- 把 `UiLoadShed` 升级为统一的「前台模式 / 帧预算」：
  - 设置窗、`HudDialog`、命令行等前台窗口可见时，按原因集合登记；
  - 音频可视化降到 15fps 或暂停；等高线降到 10fps；粒子/循环效果暂停；`RenderScheduler` 从 120ms 降到 250–500ms；
  - 用设置窗矩形与卡片矩形的交集判断“是否被遮挡”，被完全遮住的卡片暂停，露出的卡片继续（避免用户看到冻结画面）。
- 恢复时不要一次性全速重启：给每个泵 1 帧的错峰。

**验收**

- 设置窗可见期间，后台每帧消费者的 CPU 占比 < 3%（目标 < 1%）。
- 关闭设置窗后 1 秒内，卡片动画恢复且无跳帧/闪回。
- 设置窗只遮住部分卡片时，露出的卡片仍正常动画。

---

## 5. P2 / P3：渲染与细节

### P2-01 整块内容圆角 `Clip` 每次尺寸变化重建

- 证据：`UpdateFrameClip`（`SettingsWindow.xaml.cs:277-303`）每次 `SizeChanged` 新建 `RectangleGeometry(..., radius, radius)` 并赋给 `FrameContent.Clip`；`FrameContentSizeChanged` 挂在 `SettingsWindow.xaml:215`。
- 机制：窗口已不透明，外轮廓由 DWM 圆角（Win11）或直角（Win10）决定；内层 `WindowFrame` 已有 `CornerRadius`。再给整块内容挂非矩形 `Clip`，等于让每个绘制图元都参与几何裁剪，且尺寸变化时每帧重建几何 + 全窗失效。
- 修复：去掉 `FrameContent.Clip`，只让 `WindowFrame` 的 `CornerRadius` 负责内层圆角；若必须裁内容，只裁标题栏/底栏两个小区域。尺寸变化时缓存几何（半径+尺寸键）或干脆不裁。
- 风险：Win10 四角为直角时，内层圆角与外层直角的 1px 空隙需要目视确认。

### P2-02 整窗 / 整页动画

- 证据：`PlayWindowIn` 对 `WindowRoot` 做 opacity 0→1 与 scale 0.985→1（`SettingsMotion.cs:104-140`，每次 `IsVisibleChanged`）；`SlideIn` 对 `Tabs.SelectedContent` 做 8px 位移（`SettingsMotion.cs:196-209`，`SettingsWindow.xaml.cs:245`）。
- 机制：整窗 opacity 会强制中间表面，整窗缩放会重采样整块内容；在 1400×1025@125% 下每帧成本与内容复杂度无关，只与面积有关。切页位移同理，只是幅度小。
- 修复：删掉开窗 opacity/scale（保留 120ms 内容淡入可接受），切页改硬切或 ≤60ms / 4px；分组展开已是内容淡入，保持。
- 备注：这与既有审计 P1-01 的结论一致，只是它把“开窗 200ms 内容淡入”留作可再评估项；本轮认为应一并删除。

### P2-03 构造期包裹 23 个折叠组

- 证据：`SettingsWindow.Sections.cs:15-80`。递归遍历逻辑树、`RemoveAt/Insert` 搬移子元素、创建 `Expander` 并挂事件。
- 机制：构造期固定成本（实测 0.46–0.61 秒含 XAML 构造），且改变了逻辑树结构，让首次布局的测量路径更长。
- 修复：随页面模块化，把分组包裹移到页面工厂/首次加载时；不要遍历未显示页；对已包裹结果做幂等保护。

### P2-04 多次 `Json.Serialize` 整棵设置树

- 证据：`CaptureCleanSnapshot`（`SettingsWindow.xaml.cs:508-516`）、`IsDirty` 里 `ReadUiCore` + `Json.Serialize`（`:522-548`）、`RefreshEditorThemes` 里 `Json.Serialize(editorSettings.Style)`（`SettingsWindow.Cards.cs:906`）。
- 机制：手写反射序列化，设置树含 9 卡与 `Extras`；每次判脏/保存/换肤都序列化一次。单次可能只有几毫秒，但叠在 8 秒空档后的恢复阶段会被感知为“最后再顿一下”。
- 修复：判脏用“控件值版本号 + 显式 `_dirty`”替代整树序列化；快照只在保存成功后生成；样式签名用轻量结构体比较，不序列化 JSON。

### P3

- `WindowChrome.CornerRadius`（`SettingsWindow.xaml:13-16`）与 DWM `DWMWA_WINDOW_CORNER_PREFERENCE`（`SettingsWindow.xaml.cs:333-351`）双写；保留一处即可。
- `UseLayoutRounding="True"` 与 `SnapsToDevicePixels="True"` 同开（`SettingsWindow.xaml:11`），无额外收益。
- 底部 100px 渐变 `OpacityMask`（`SettingsWindow.xaml:1650-1663`）压在滚动内容上，滚动时每帧参与重混合；可改成实心遮罩或画在固定层。
- `ShowSettings` 里 `Topmost = true; Topmost = false`（`OverlayController.cs:875-877`）连续两次改 z 序，可能造成额外 DWM 重排；可只用一次 `Activate` + 需要时再置顶。

---

## 6. 根因因果链（一张图）

```text
用户操作                     同步调用链（全部在 UI 线程）                         代价
────────────────────────────────────────────────────────────────────────────────────────
打开 / Reload / 换肤
  └─ LoadUi
       ├─ FillDrives → GetFixedDrives → ReadDrives → GetDriveSnapshot
       │    → EnumerateFixedDrives → DriveInfo.IsReady(Z: 网络盘)      0–8 s（实测 7.4 s）
       ├─ FillGpuCombo → MetricEngine.GetGpuCount → PdhQuery（Sleep 120）  120 ms
       ├─ RebuildCardList（9 个 CardEditor）                            ~ms，首次布局再实化插件区块
       ├─ RenderThemePreview（new OverlaySurface + 2×RTB + DropShadow）  几十 ms
       └─ 首次布局（5 页/23 组/编辑器）                                数百 ms
  └─ PlayWindowIn（整窗 opacity+scale）                                每帧整窗合成，~200 ms
  └─ SlideIn（整页 8px）                                              每帧整页合成，130 ms

连续滑动 / 输入
  └─ UiChanged
       ├─ UpdateSwatches：6 个新 Brush + ThemeResolver              每 tick 分配
       ├─ ClearThemeName（可能改下拉索引）
       └─ RequestThemePreview（160ms 后 new OverlaySurface + 2×RTB）    每次停手几十 ms
  └─ 预览底色输入 → ApplySettingsAppearance → 101 处 DynamicResource
       + NavList.UpdateLayout + 全编辑器刷新                          逐字符整窗重排

后台（设置窗可见期间仍在跑）
  ├─ GlassFeed 2fps（已降载）
  ├─ AudioVisualizer 60fps（CompositionTarget.Rendering）
  ├─ 粒子层 Render 优先级定时器
  ├─ 等高线 33/66ms
  └─ RenderScheduler 120ms
```

---

## 7. 重构方案（本次不实现）

### 7.1 目标结构

```text
SettingsWindow（只负责窗口外壳、导航、状态行、关闭/保存）
  ├─ SettingsPageHost
  │    ├─ SettingsPageContent      ← 首次选中才构造
  │    ├─ SettingsPageAppearance
  │    ├─ SettingsPageSources
  │    ├─ SettingsPageBehavior
  │    └─ SettingsPageHotkeys
  ├─ SettingsSnapshotBinder（LoadUi 的替代：Apply(snapshot) 差异更新）
  └─ SettingsServices
       ├─ SettingsDataProvider（后台单线程、TTL、单飞、超时、状态）
       │    ├─ DriveCatalog      ← DriveType 先判，固定盘才 IsReady，单盘超时
       │    ├─ GpuCatalog / AdapterCatalog / MonitorCatalog
       │    ├─ FontCatalog / DecoderCatalog
       │    └─ ThemePreviewService（复用 surface/bitmap，后台渲染，合并请求）
       └─ SettingsAppearanceService（窗口级资源、差异键、无强制布局）
```

设计原则：

1. **UI 线程只做 UI**：任何可能阻塞的枚举/文件/进程/注册表调用都不得在 UI 线程同步执行。
2. **先出骨架，再填内容**：窗口 200ms 内可见，装载按帧预算分片，状态行可见。
3. **只应用差异**：开窗、换肤、切页都不重跑全量 `LoadUi`；设备/字体/主题列表只拿快照。
4. **资源作用域最小化**：设置页外观只写设置窗资源，不写 `Application.Resources`。
5. **帧预算统一管理**：前台窗口可见时，后台动画按遮挡与优先级降载。
6. **可观测**：每个阶段有耗时日志与 `--perf-settings` 探针，回归可量化。

### 7.2 分批落地

| 批次 | 内容 | 主要改动点 | 验收 |
| --- | --- | --- | --- |
| A（P0，最小改动） | 磁盘枚举修复 + 设备枚举后台化 + 采样单飞 | `MetricEngine.EnumerateFixedDrives` 顺序；新增 `DeviceCatalog` 后台 provider；`SettingsDeviceCatalog`/`SettingsWindow.Sources` 改为读快照；`GetDriveSnapshot` 单飞与超时 | 断网盘下开窗 < 800ms；采样间隔稳定；无 8 秒空档日志 |
| B（P0/P1） | 换肤增量化 + 开窗分片 + 预览复用 + 删整窗动画 | `SettingsWindow.Theme` 三条 `LoadUi` 路径改增量；`LoadUi` 拆静态/快照；`SettingsMotion.PlayWindowIn` 删除或缩小；`ThemePreview` 复用 surface/RTB；`UpdateSwatches` 缓存 | 换肤 < 300ms；开窗首帧 < 200ms；拖动无 > 20ms 卡顿 |
| C（P1/P2） | 页面模块化/懒构造 + 卡片编辑器懒实化 + 去掉整块 Clip | 5 个页面拆 `UserControl`；`BuildCollapsibleSections` 随页面；`CardEditor.SettingsSection` 按需；`UpdateFrameClip` 简化 | 切页 p95 < 16.7ms；首次进入内容页 < 100ms；改尺寸无逐帧建几何 |
| D（P1/P2） | 统一帧预算 + 遮挡感知 | `UiLoadShed` 扩展为前台模式；音频/粒子/等高线/调度接入；卡片矩形与设置窗矩形求交 | 设置窗可见时后台 CPU < 1%；关闭后 1s 恢复 |
| E（P3） | 细节清理与观测门禁 | `WindowChrome`/DWM 二选一、`SnapsToDevicePixels`、底部渐变、Topmost；`--perf-settings` 与分段日志 | 基线可复跑；CI/人工门禁通过 |

> 依赖关系：A 必须先做（否则 B 的验收数据会被 8 秒噪声淹没）；B 与 C 可并行但共享 `SettingsWindow` 外壳，建议同一人串行；D 依赖 B/C 的页面结构；E 最后。

### 7.3 不建议的做法

- **只给 `IsReady` 包 try/catch**：SMB 超时不会抛异常，仍会等 8 秒；必须换线程 + 超时 + 顺序修复。
- **把整个设置窗挂 `BitmapCache`**：外观页高数千 DIP，150% 下单页缓存 > 20MB；任何子控件变化都会重栅格化整页，内存与重绘双输（既有审计 §9.3 已论证）。
- **用 `Thread.Sleep` 或同步 `Dispatcher.Invoke` 做“分帧”**：只是把卡顿挪到另一个线程，仍会阻塞。
- **设置窗打开时全局冻结所有卡片动画**：露在设置窗外的卡片会突然静止，用户会当成新 bug；应按遮挡/可见性降载。
- **换肤时继续走 `LoadUi` 但加 `_suppress`**：`_suppress` 只挡脏标记，不挡设备枚举、编辑器重建与布局。

### 7.4 兼容与红线

- 不改 `Settings` DTO 形状、`PluginManifest`、`Extras` DTO；不改 P/Invoke 结构布局；不改 XAML `x:Class`/`x:Name`/资源键；不引入 NuGet。
- 插件 ABI 不变：`ICardEditorSection`、`ICardFormControl`、`ICardModule` 的公共形状保持；页面模块化只在宿主内做。
- 新增 UI 前先查 `tools\find-control.ps1`，优先复用 UiKit 控件（AGENTS §4.1）。
- 失败可见：设备枚举失败保留用户原值、状态行给出原因、日志用 `Log.Warn`；不允许空 catch。

---

## 8. 复测口径（修复后）

1. **开窗 / Reload**：同一机器、同一 `settings.json`，用日志时间戳测「立即模式入口 → 首张截图」；断网盘保持断开，连续跑 3 次取中位数。
2. **真实窗口交互**：`--perf-settings`（批次 E 已实现，用法与计时口径见 §11）或临时探针，记录打开、切 5 页、滚动 1.5s、展开/折叠 5 组、拖动 3 个滑块、切换主题/外观包/明暗的 CPU、p50/p95、>20ms 帧数。
3. **帧节奏**：不要用 `CompositionTarget.Rendering` 间隔判断掉帧（它跟合成时钟）；用 `Stopwatch` 包 `Render`/`CompositionTarget.Rendering` 的实际工作耗时与进程 CPU。
4. **采样稳定性**：`ShowDisk=true` 时连续 60 秒记录 `MetricsSnapshot` 时间戳，最大间隔 < 1s。
5. **回归**：`--screenshot-settings` 5 页静态图与改动前逐字节对比（动画删除不影响静态图）；`--selftest --isolated` 0 失败；单测通过。

---

## 9. 未做与限制

- 本报告**未修改源码**，也未在修复后复测；所有修复收益均为方向性估计，需按 §8 验收。
- 8 秒阻塞是**本机断开的 `Z:` 网络盘**触发；不同机器上的具体秒数会变，但“UI 线程同步枚举 + 先 `IsReady` 后判类型 + 无超时/单飞”是代码级缺陷，与具体盘符无关。
- 设置窗滚动/悬停的**屏上帧时间**未采；本报告的 76–313ms 是离屏整页渲染（含 PNG 编码），不能直接当作屏上帧耗时。建议按 §8.2 补真实窗口采样。
- 主题预览的成本未单独计时；建议在批次 B 里加分段日志后再决定是否进一步缓存。
- 既有审计的屏外 A/B 数据仍可作为“分层窗 vs 不透明窗”的参考，但其“开窗 0.1–0.15s”不适用于断网盘场景。

---

## 10. 证据索引

| 结论 | 证据 |
| --- | --- |
| UI 线程同步枚举磁盘 | `SettingsWindow.Load.cs:158` → `SettingsWindow.Sources.cs:44-48` → `SettingsDeviceCatalog.cs:105-110` → `MetricEngine.cs:501-507` → `MetricEngine.cs:399-401` |
| 先 `IsReady` 后判类型 | `MetricEngine.cs:441` |
| 5 秒缓存 + 无单飞 | `MetricEngine.cs:64`、`:414-427`、`:430-449` |
| 采样每轮读磁盘 | `MetricEngine.cs:205`、`:469-471` |
| 换肤走全量 `LoadUi` | `SettingsWindow.Theme.cs:94-129`、`:175-205`、`:266`、`:339` |
| 开窗构造顺序 | `SettingsWindow.xaml.cs:98-137` |
| 23 组包裹 | `SettingsWindow.Sections.cs:15-96` |
| 卡片编辑器/插件区块懒创建但被模板求值 | `CardEditor.cs:56-79`、`SettingsWindow.xaml:562` |
| 非虚拟化页面 | `SettingsWindow.xaml:415-571`、`:581-1437`、`:1441-1648` |
| 每次 `UiChanged` 建画刷 | `SettingsWindow.xaml.cs:482-490`、`SettingsWindow.Appearance.cs:594-634` |
| 预览新建 surface/RTB | `SettingsWindow.Theme.cs:381-425`、`OverlaySurface.cs:900` |
| 预览底色逐字符重写资源 | `SettingsWindow.Theme.cs:435-448`、`SettingsWindow.xaml.cs:652-685`、`SettingsAppearanceRuntime.cs:26-75` |
| 101 处 `DynamicResource` | `SettingsWindow.xaml` 全文统计 |
| 整窗动画 | `SettingsMotion.cs:104-140`、`:196-209` |
| 整块圆角 Clip | `SettingsWindow.xaml.cs:277-303` |
| 降载只覆盖玻璃 | `UiLoadShed.cs:22`、`GlassFeed.cs:465`、`OverlayController.cs:892` |
| 音频 60fps | `AudioVisualizerView.cs:209` |
| 粒子/等高线定时器 | `ParticleTextLayer.cs:179`、`OverlaySurface.cs:1208` |
| 首次模式入口到分组生成 457–608ms | 三次 `mirrorpond.log` 时间戳（§2.1） |
| 空档 8.07–13.97s、CPU 零增长 | 日志 + `Get-Process CPU` 采样（§2.2） |
| `Z:` `IsReady` 7366ms | PowerShell `DriveInfo` 实测（§2.3） |

---

## 11. 批次 E 观测门禁：`--perf-settings` 探针（已实现）

> 实现范围：`src/Ui/SettingsPerf.cs`（分段计时 API）、`src/Ui/PerformanceProbe.cs`（`SettingsProbe` 立即模式探针）、
> `src/Ui/CommandLineMode.cs` + `src/App.xaml.cs`（参数注册与单实例判定）、`src/SelfTest.cs`（纯逻辑断言）。
> `SettingsWindow.Load.cs` 的埋点由 Lead 集成，本节给出 API 与段名约定。

### 11.1 用法与退出码

```bat
bin\Release\MirrorpondHUD.exe --perf-settings out\settings-perf.txt
bin\Release\MirrorpondHUD.exe --perf-settings=out\settings-perf.txt
```

| 情形 | 退出码 | 行为 |
| --- | --- | --- |
| 无实例、报告写出成功 | 0 | 报告落盘，全文回显到日志 |
| 已有实例在运行 | 2 | App 单实例检查按 `CommandLineMode.HasImmediateMode` 拒绝，不伪造绿灯 |
| 缺路径 / 路径被写成另一个选项 | 1 | `Log.Error` 说明原因，不落回正常启动 |
| 目录不可创建 / 目标是目录 / 文件只读 | 1 | `Log.Error` + 具体路径 |
| 探针内部异常（开窗、布局、写文件） | 1 | `Log.Error` + 异常堆栈 |

报告路径没有扩展名时补 `.txt`，目录不存在会自动创建。探针**只读取并深拷贝** `settings.json`，
所有交互都发生在副本上，不写配置、不改生产行为。

### 11.2 脚本化动作（覆盖范围见 §12.2 的 E-01 注）

| 动作 | 次数 | 说明 |
| --- | --- | --- |
| 切 5 页 | 5（+1 次切到外观页） | 走真实 `NavList.SelectedIndex` → `Tabs.SelectedIndex` 链路 |
| 滚动 | 30 帧 | 外观页 `ScrollViewer` 从顶到底分 30 步推进 |
| 展开/折叠 | 最多 5 组（10 帧） | 每页取第一个 `Expander` 收起再展开 |
| 换肤 | 2 帧 | 真实点击 `SettingsThemeToggle`，明暗往返（走 `ApplySettingsAppearance`） |
| 拖动 | 3 根 × 12 帧 | 外观页 `FontSizeSlider` / `IconScaleSlider` / `PaddingSlider` 属性步进 |

窗口在屏外（`Left/Top = -20000`）创建并显示，避免运行时抢焦点；尺寸取 XAML 默认值，
让 `ScrollViewer` 有真实可滚动高度。

### 11.3 计时口径

- **一帧** = 动作起点 → `Dispatcher` 的 `Render` 优先级队列排空（含 Measure/Arrange 与 UI 线程渲染准备）。
  按 §8.3，不用 `CompositionTarget.Rendering` 的间隔判掉帧（那跟合成时钟），也不含 GPU 合成时间。
- **分段耗时** = `SettingsPerf.Begin/End` 的 Stopwatch；嵌套段各自独立累计，互不覆盖。
- 报告包含：全部帧与每一步骤的 `n / p50 / p95 / 最大 / >20ms（占比）`，以及每段的
  `n / 总 / 平均 / p50 / p95 / 最大 / >20ms`，另附墙钟、进程 CPU 时间与 CPU 占比。
- 单段超过 20ms 时 `End` 写一条 `Log.Warn`（只在 perf 模式产生）。

### 11.4 分段埋点 API（Lead 集成用）

```csharp
long token = SettingsPerf.Begin(SettingsPerf.Stages.LoadUi);
try
{
    // 可能阻塞 / 重建控件的步骤
}
finally
{
    SettingsPerf.End(SettingsPerf.Stages.LoadUi, token);
}
```

段名常量（`SettingsPerf.Stages`）：`构造 / 外观 / 分组 / LoadUi / 设备 / 编辑器 / 预览 / 布局 / Show / 切页 / 滚动`。
探针自带 `构造 / Show / 切页 / 滚动`；其余由宿主路径埋点，未埋点的段会在报告末尾列出
（`未观测到的段: …`），不会静默当成 0ms。

非 perf 模式：`Enabled` 恒为 false，`Begin` 直接返回 0、`End`/`AddFrame` 立即返回，
不创建字典 / List、不拼字符串、不写日志（代码路径可证，见 `SettingsPerf.Begin/End` 的早退分支）。

### 11.5 自检覆盖

`--selftest` 新增领域「设置窗探针」，断言：

1. `--perf-settings` 分离式 / `=` 式解析；缺值、把下一个选项当路径都返回错误；
2. `HasImmediateMode` 认出 `--perf-settings`（已有实例退出 2 的前提），且不误收 `--perf`；
3. 报告路径：空 / 选项 / 目录拒绝；无扩展名补 `.txt`、目录自动创建；
4. `Summarize` 的 nearest-rank p50/p95、`>20ms` 计数、空样本；
5. `FormatSummary` / `FormatSection` 含 p50/p95/>20ms 与总耗时；
6. 非 perf 模式 `Begin` 返回 0、`Report()` 为 null（零开销契约）。

### 11.6 已知限制

- 「拖动」用 `Slider.Value` 步进模拟，不是真实鼠标捕获；它覆盖拖动引发的逐帧布局，
  但不含鼠标输入线程与松手后 160ms 防抖预览重渲染的开销（见 §12.2 的 E-01 注）。
- 离屏窗口的 GPU 合成可能被系统降级，报告里的帧耗时是 **UI 线程工作量**，不是屏上帧时间；
  跨机器比较有意义，绝对值不要当屏上 FPS。
- 报告只评设置窗，不含卡片动画与采样线程；批次 D 的遮挡降载需另用 CPU 采样验证。

---

## 12. 重构后实测（Lead，2026-11-21 14:04–14:08）

> 环境：同一台机器（ENDMINSTARTOR，8 逻辑处理器，x64，.NET 8.0.32，v2.51.0），工作树含批次 A–E 全部改动；`dotnet build -c Release` 0 警告 0 错误。ops 执行器已升级 0.5.5。

### 12.1 开窗路径（真实进程 `--screenshot-settings`）

| 时间点 | 重构后 | 重构前（§2.1） |
| --- | ---: | ---: |
| 立即模式入口 → 23 个分组生成 | **523 ms** | 457–608 ms |
| 字体枚举完成 → 解码器日志 | **277 ms** | **8.07–13.97 s** |
| 立即模式入口 → 首张截图 | **1271 ms** | 进程墙钟 11.16–18.75 s |
| 进程墙钟 | **4404 ms** | 11160 / 18751 ms |

- **P0-01 的 8 秒空档消失**：`设备` 段实测 **8.5 ms**（重构前 UI 线程同步枚举网络盘 `Z:` 阻塞 7366 ms）。
- 数据源页截图显示真实 `C:\`、`D:\` 固定盘、GPU 汇总项与自动网卡，无 `Z:`、无「正在检测」占位；说明后台快照 + Loaded 回填生效。
- 卡片编辑器懒实化生效：首次布局日志「当前已实化设置区块 0 个」，随后只为展开的 3 张卡创建（命令行 14.5 ms、媒体 14.7 ms、账号 40.7 ms），不再是 9 张一次性创建。

### 12.2 `--perf-settings` 交互基线

| 指标 | 值 |
| --- | --- |
| 全部帧 | n=82，p50 0.6 ms，p95 **62.1 ms**，最大 248.8 ms，>20ms 7 次（8.5%） |
| 切页 | n=6，p50 33.1 ms，p95 **248.8 ms**，>20ms 5 次 |
| 换肤（仅明暗切换） | n=2，p50 188.4 ms，p95 **210.9 ms**，>20ms 2 次 |
| 滚动 | n=30，p95 **0.7 ms**，>20ms 0 次 |
| 展开 / 折叠 | n=8，p95 **15.3 ms**，>20ms 0 次 |
| 拖动滑块 | n=36，p95 **2.7 ms**，>20ms 0 次 |

> E-01（审阅残余）：当前 `--perf-settings` 的「换肤」只切换明暗，**没有选择主题/外观包**，因此上面的 210.9 ms 只是明暗切换成本，不能当作批次 B「换主题/换外观包 <300 ms」的完整验收；拖动帧也不含松手后 160 ms 防抖预览重渲染。主题/外观包路径目前只有代码审查证据（不触发 LoadUi/设备枚举/编辑器重建），运行实测待把 `ThemeCombo`/`AppearanceCombo` 选择加入探针后补。

| 分段 | 实测 |
| --- | ---: |
| 构造 | 595–612 ms（2 次） |
| 外观 | p50 138.4 / p95 154.0 ms（3 次） |
| 分组包裹 | 34.4 ms |
| LoadUi | 124.9 ms |
| 设备 | **8.5 ms** |
| 编辑器 | 2.5 ms |
| 预览 | 86.5 ms |
| Show | 478.3 ms |
| 首次切页 | 407.7 ms（含首次布局） |
| 滚动（30 帧） | 10.1 ms |

### 12.3 门禁与视觉回归

- `--selftest --isolated`：**退出码 0，失败项 0**，墙钟 3.94 s。
- `dotnet build -c Release`：0 警告 0 错误。
- `--screenshot-settings` 五页与重构前对比：内容页、数据源页、行为页、热键页 **逐字节相同**；外观页唯一差异是主题预览卡现在带上等高线装饰（预览复用 surface 后的预期变化），其余像素一致。
- `--perf-settings`：退出码 0，报告含完整分段；「布局」段在离屏窗口下 `OnContentRendered` 不触发，标为未观测。

### 12.4 残余与后续

- 剩余大头是**构造 ~600 ms + Show ~478 ms + 切页 p95 249 ms + 换肤 p95 211 ms**：这正是报告 §7.2 批次 C 中「5 页拆 UserControl / 页面懒构造」被本轮明确排除的部分；当前优化已把 P0 的 8 秒与滚动/拖动/展开降到 16 ms 量级，页面级重构留作独立批次。
- 换肤路径：明暗切换实测 p95 211 ms；主题/外观包选择路径未由探针采样（E-01），只有代码审查证据，不能据此宣称批次 B 的完整验收，需在探针补 `ThemeCombo`/`AppearanceCombo` 选择后复测。
- 批次 D 的遮挡降载收益需在真实桌面（关闭叠层置顶、设置窗覆盖卡片）下用 CPU 采样验证；`UiLoadShed` 日志已带 `+/-设置窗口` 区间，可直接 A/B。
- 审阅发现的 B-01（最大化→还原后 Clip 丢失）与 B-02（预览等高线定时器累积）已由 Lead 修复：Clip 复用后无条件装回；新增 `OverlaySurface.StopPreviewAnimations()` 并在预览渲染完成/缓存释放时调用。复审由 t18 覆盖当前字节。
