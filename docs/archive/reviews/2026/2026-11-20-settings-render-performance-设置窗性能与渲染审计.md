# 设置窗性能与渲染审计：MirrorpondHUD v2.51.0（2026-11-20）

> **基线**：`main` 分支 `c512fb6`（2.51.0）；工作树含 80 项未提交改动（均为文档改名 / 注释链接，与本报告结论无关，已确认 `SettingsMotion.cs` 的差异只是文档路径）。
> **范围**：设置窗渲染路径（`src/Ui/SettingsWindow*`、`SettingsMotion`、`Theme.xaml`、`SettingsAppearanceRuntime`）、设置窗可见期间的后台 UI 线程负载（`GlassFeed` / `OverlaySurface` / `RenderScheduler` / 音频可视化）、布局与同步阻塞点（`SettingsWindow.Load/Save/Theme/Appearance`、`PdhQuery`）、插件卡渲染。
> **方式**：3 个只读切片并行取证（渲染路径 / 后台负载 / 布局与 IO）+ Lead 独立复核 P0、P1 证据 + Lead 屏外 A/B 实测。**除 §6 的批次 1 修复外，未修改任何源码。**
> **口径**：按影响分级 P0–P3；每条含机制、证据（`文件:行`）、修复方向与风险。
> **触发**：用户反馈「设置界面操作能明显感受到帧率低、卡顿」。

---

## 0. 一页结论

设置窗卡顿不是单点 bug，是三层成本叠在同一个 UI 线程上：

1. **窗口本身**：设置窗是 1120×820 的逐像素 alpha 分层窗（`WindowStyle=None` + `AllowsTransparency=True`），整个客户区没有可标记不透明的像素；全仓**零** `CacheMode`/`BitmapCache`。每次滚动 / 悬停 / 切页都要把整窗内容重新合成。**屏外 A/B 实测：同样内容只切换 `AllowsTransparency`，整页位移动画 CPU 为 203ms → 469ms（2.3×）、连续滚动 156ms → 625ms（4.0×）。**
2. **后台负载**：设置窗可见期间没有任何降载闸门，`GlassFeed` 取样泵（10fps，UI 线程上做 StretchBlt + 像素拷贝 + 双轴模糊 + `WritePixels`）照旧全速；叠加 33ms 等高线重建、每帧音频可视化、120ms 渲染调度。
3. **失效范围被放大**：切页、主题切换、折叠分组都把动画做在「整页 / 整窗」上；分组折叠用高度动画，逐帧触发整页 `Measure/Arrange`。

关键反直觉点：**帧率计数器看起来是正常的（60Hz）**，因为 `CompositionTarget.Rendering` 跟的是合成时钟，不代表渲染跟上了。掉的是手感。实测里分组高度动画已经出现 11/86 帧 > 20ms（最大 34ms），这就是"一卡一卡"的物理来源。

另一个被日志直接暴露的问题：**开窗本身要 0.16–3.63 秒**（见 §1.3），这段时间里 UI 线程被构造 / 全局资源重写 / 同步 PDH 采样占满。

### 分项统计

| 级别 | 条目 | 主题 |
| --- | ---: | --- |
| P0 | 2 | 分层透明窗零缓存；设置窗可见时后台泵不降速 |
| P1 | 4 | 整页 opacity 动画；分组高度动画；外观页非虚拟化；开窗全量重写全局资源 |
| P2 | 5 | PDH 同步 Sleep(120)；预览每次 new OverlaySurface + 2×RTB；每 tick 新画刷；整块圆角 Clip；内容页不虚拟化 |
| P3 | 2 | `UseLayoutRounding`+`SnapsToDevicePixels` 同开；底部渐变遮罩每滚动帧重混合 |

> P0-02 已于同日实施（§6）；**P1 四项已于同日实施（§9）**；**P0-01 已于同日实施（§10）**。

---

## 1. 实测

### 1.1 方法

PowerShell 直接托管 WPF（脚本在 `%TEMP%\wpfperf\probe2.ps1`），构造一个与设置窗同构的 1120×820 `WindowChrome` 窗口：30 个分组 × 6 行控件（TextBlock + TextBox / ComboBox / Slider，约 1100 个元素），4 个相位各采 1.5 秒帧间隔与进程 CPU 时间，**只切换 `AllowsTransparency` 一个变量**。窗口放在屏外，不打断桌面。

环境：**WPF RenderTier=2（硬件加速可用）**、`ProcessRenderMode=Default`、`app.manifest` PerMonitorV2、Windows 控制台会话。

### 1.2 结果

| 相位 | 不透明窗 CPU / p95 / >20ms | 分层透明窗 CPU / p95 / >20ms | 结论 |
| --- | --- | --- | --- |
| 整页淡入 180ms | 391ms / 20.9ms / 5 帧 | 469ms / 18.6ms / 3 帧 | 1.2× |
| 整页位移 8px | 203ms / 17.1ms / 1 帧 | 469ms / 19.0ms / 0 帧 | **2.3×** |
| 连续滚动 | 156ms / 29.7ms / 20 帧 | 625ms / 29.5ms / 12 帧 | **4.0×** |
| 分组高度动画 200ms | 562ms / 17.2ms / **0 帧** | 656ms / **24.6ms / 11 帧** | 掉帧出现，最大 34.2ms |

读法：
- 帧节奏（`CompositionTarget.Rendering` 间隔）两边都是 ~60Hz，**不能用来判断是否掉帧**；CPU 与 p95 才是。
- 分层窗的额外成本随**脏区面积 × DPI²** 增长；150% 缩放下同一窗口的合成表面是 1680×1230 ≈ 8.3MB/帧。
- 真实设置窗的元素量是本次合成内容的 3–5 倍（见 P1-03 的 543 个 XAML 节点），因此真实场景下每帧预算（16.7ms）会被吃光。

### 1.3 开窗延迟（真实进程实测）

用默认热键 F10 触发 `open-settings`，日志时间戳相减：

| 场景 | 热键 → 「设置窗口已打开」 |
| --- | --- |
| 冷启后第一次 | **3.63 s** |
| 同进程再次 Reload | 0.98 s |
| 同进程再次 Reload | **2.60 s** |
| 同进程再次 Reload | 0.16 s |

波动极大，说明开窗路径里存在**与「改了什么」相关的重活**（全局资源重写、卡片列表重建、主题预览离屏渲染），不是固定成本。见 P1-04、P2-01、P2-02。

---

## 2. P0

### P0-01 设置窗是「整窗逐像素 alpha」表面，且全仓零 UI 缓存（已实施，见 §10）

- **证据**：[`SettingsWindow.xaml:5-17`](../../../../src/Ui/SettingsWindow.xaml)（`WindowStyle=None` + `AllowsTransparency=True` + `Background=Transparent` + `WindowChrome`）；`grep CacheMode/BitmapCache` 全仓仅命中 `BitmapCacheOption`（无关）；[`SettingsWindow.xaml.cs:263-285`](../../../../src/Ui/SettingsWindow.xaml.cs) 每次尺寸变化给整个内容区套圆角 `RectangleGeometry` Clip。
- **机制**：分层窗口内容逐像素带 alpha，没有不透明区域可标记 → 遮挡剔除 / 不透明优化全部失效；圆角 Clip 让内容区无法退化成简单 scissor。项目自己的工程笔记 [`VideoWindow.cs:16`](../../../../src/UiKit/Media/VideoWindow.cs) 已记录这种窗口「WPF 用软件渲染」，所以视频窗专门设成不透明。
- **这个透明是白付的**：`WindowBg` 在所有主题 / 外观包里都是不透明 6 位色——[`Theme.xaml:9`](../../../../src/Ui/Theme.xaml)、[`SettingsTheme.cs:20`](../../../../src/Ui/SettingsTheme.cs)、[`SettingsAppearanceCatalog.cs:101,114,148,161`](../../../../src/Core/SettingsAppearanceCatalog.cs)。圆角与边框完全可以交给 `WindowChrome` + DWM。
- **修复**：`AllowsTransparency=False`，背景用不透明 `WindowBg`，圆角交回 DWM（Win11 原生圆角）或 `SetWindowRgn`（Win10）。预估抹掉实测中 2–4 倍的整窗成本，滚动与悬停恢复硬件合成。
- **风险**：Win11 观感基本一致；**Win10 会变直角**（`SetWindowRgn` 可救但边缘有锯齿）；需同步去掉现在「主动禁用系统窗口框」的反向逻辑（`SettingsWindow.xaml.cs` 的 `TryDisableSystemWindowFrame`）。

### P0-02 设置窗可见时后台 UI 线程泵不降速（**批次 1 已修**）

- **证据**：`OverlayController.ShowSettings` 只做 Show / Activate / Topmost，无任何降载联动；同线程仍在跑：`GlassFeed` 取样泵 [`GlassFeed.cs:328`](../../../../src/Ui/GlassFeed.cs)（默认 10fps）、等高线 33ms [`OverlaySurface.cs:1196-1236`](../../../../src/Ui/OverlaySurface.cs)、音频可视化每帧 [`AudioVisualizerView.cs:209`](../../../../src/UiKit/Audio/AudioVisualizerView.cs)、渲染调度 120ms [`RenderScheduler.cs:81`](../../../../src/Ui/RenderScheduler.cs)。
- **放大器**：`GlassFeed` 本来有「与上一帧相同就早退」的优化，但设置窗自己一直在动（淡入 / 悬停 / 状态行淡入），画面每帧都变 → 早退失效，每 tick 走满模糊 + 写像素。
- **修复**：见 §6。降载只作用在定时器驱动路径，拖动补帧（`RequestFrame`）仍即时响应。

---

## 3. P1

### P1-01 切页 / 主题切换把 opacity 动画做在整页根节点上（已实施，见 §9）

- **证据**：[`SettingsWindow.xaml.cs:234`](../../../../src/Ui/SettingsWindow.xaml.cs) → [`SettingsMotion.cs:181-202`](../../../../src/Ui/SettingsMotion.cs)（整页淡入 + 8px 位移，180ms）；窗口开场 200ms 整窗 opacity [`SettingsWindow.xaml.cs:140-143`](../../../../src/Ui/SettingsWindow.xaml.cs) → [`SettingsMotion.cs:113-127`](../../../../src/Ui/SettingsMotion.cs)；主题切换 160ms 内容区起伏。
- **机制**：任何一个根节点的 opacity 变化都会让整窗失效，每帧重新合成整块表面——在 P0-01 的前提下这是最贵的一类动画。
- **修复**：切页只保留位移（位移仍整窗失效但无需重采样 alpha），或给页面根节点挂 `BitmapCache`；开场淡入可只做一次 120ms。

### P1-02 折叠分组用高度动画，逐帧重排整页（已实施，见 §9）

- **证据**：[`SettingsMotion.cs:308-367`](../../../../src/Ui/SettingsMotion.cs)（`AnimateSection` 对 `ContentPresenter.Height` 做 200ms 动画，`ClipToBounds=true`）；分组由 [`SettingsWindow.Sections.cs:15-80`](../../../../src/Ui/SettingsWindow.Sections.cs) 在启动时自动包裹，实测日志「设置页已生成 23 个可折叠分组」。
- **机制**：高度变化必然触发 `Measure/Arrange`，200ms 内整页重排；代码注释自己也写了「高度动画会每帧重排当前页」。实测该相位是唯一出现掉帧的相位（11/86 帧 >20ms）。
- **修复**：改用 `ScaleTransform` + 裁切（只影响渲染，不参与布局），或直接切换并用一次短淡入表达状态变化。

### P1-03 外观页是单个非虚拟化 `StackPanel`，543 个 XAML 节点（部分实施，见 §9）

- **证据**：[`SettingsWindow.xaml:581-1436`](../../../../src/Ui/SettingsWindow.xaml)（外观页：一个 `ScrollViewer` + 一个 `StackPanel`，无 `VirtualizingStackPanel`、无 `ItemsPanel`、无缓存）；内容页 [`SettingsWindow.xaml:415-570`](../../../../src/Ui/SettingsWindow.xaml) 的 `ItemsControl` 同理不虚拟化。
- **机制**：约 3000–6000 个 visual 全量常驻并在滚动时逐帧重绘；`StackPanel` 在 `ScrollViewer` 里按无限高测量，每次切页都要整树 `Measure/Arrange`。
- **修复**：给静态分组挂 `BitmapCache`（`RenderAtScale` 随 DPI），或把长页拆成多个可视分组按需实化。虚拟化对静态表单收益有限，不建议优先。

### P1-04 每次开窗 / Reload 全量重写 `Application.Resources` 并强制同步布局（已实施，见 §9）

- **证据**：`LoadUi` → `ApplySettingsAppearance()` → [`SettingsAppearanceRuntime.cs:26-64`](../../../../src/Ui/SettingsAppearanceRuntime.cs) 直接写 `Application.Current.Resources`（半径 / 宽度 / 字体 / 纹理 / 分组标题样式）；随后 `RefreshNavSelection()` 里 [`SettingsWindow.xaml.cs:190`](../../../../src/Ui/SettingsWindow.xaml.cs) `NavList.UpdateLayout()` 强制同步布局，再 `RefreshEditorThemes()`、`RebuildCardList()`。
- **机制**：全局资源字典替换 → 全 App 的 `DynamicResource` 消费者失效（设置窗 XAML 内 96 处），包括所有卡片窗口；再叠一次强制布局。日志里开窗延迟 0.16–2.60s 的波动主要来自这条路径与 P2-02。
- **修复**：按 `(外观包 id, 明暗, 预览底色)` 记忆上次已应用值，未变化时直接跳过——调用是幂等的，跳过不改变任何像素。

---

## 4. P2

| 编号 | 问题 | 证据 | 修复方向 |
| --- | --- | --- | --- |
| P2-01 | 数据源页在 UI 线程同步等 PDH 采样 `Thread.Sleep(120)` | [`PdhQuery.cs:232-260`](../../../../src/Metrics/PdhQuery.cs) ← [`SettingsDeviceCatalog.cs:38-43`](../../../../src/Ui/SettingsDeviceCatalog.cs) ← `MetricEngine.GetGpuCount` | 缓存过期后改用后台预热（开窗时若冷则先用旧值），或在启动期与拓扑变化时异步刷新实例缓存 |
| P2-02 | 外观页预览每次新建 `OverlaySurface` + 2 倍 `RenderTargetBitmap` | [`SettingsWindow.Theme.cs:381-431`](../../../../src/Ui/SettingsWindow.Theme.cs)（160ms 防抖） | 复用同一个 surface 实例，尺寸不变时复用位图；防抖窗口内合并到一帧 |
| P2-03 | 滑块每个 tick 都新建 7 个 `SolidColorBrush`，无节流 | [`SettingsWindow.Appearance.cs:594-633`](../../../../src/Ui/SettingsWindow.Appearance.cs) | 画刷按颜色值复用（`Freeze`），或整体纳入已有的 160ms 防抖 |
| P2-04 | 圆角 `RectangleGeometry` 每次尺寸变化都新建，且整块内容参与几何遮罩 | [`SettingsWindow.xaml.cs:263-285`](../../../../src/Ui/SettingsWindow.xaml.cs) | 半径 / 尺寸不变时复用几何并 `Freeze`；P0-01 修复后可直接取消该 Clip |
| P2-05 | 内容页卡片列表不虚拟化 | [`SettingsWindow.xaml:415-570`](../../../../src/Ui/SettingsWindow.xaml) | 卡片数量增加后再上 `VirtualizingStackPanel`（需同步改拖拽排序命中逻辑） |

---

## 5. P3

- `UseLayoutRounding="True"` 与 `SnapsToDevicePixels="True"` 同开（[`SettingsWindow.xaml:10`](../../../../src/Ui/SettingsWindow.xaml)，ComboBox 样式里再开一次）——成本小，但同开没有额外收益。
- 底部约 100px 的渐变 `OpacityMask` 压在滚动内容上，滚动时每帧参与重混合（`SettingsWindow.xaml` 末段）；可改成整块实心遮罩或直接画在标题栏层。

---

## 6. 批次 1 已实施：设置窗可见时给后台 UI 线程降载

### 6.1 改动

| 文件 | 改动 |
| --- | --- |
| `src/UiKit/UiLoadShed.cs`（新增） | 全局降载闸门。按**原因集合**去重（不是计数）：`IsVisibleChanged` 这类事件重复触发时重复 `Enter` 无副作用，避免「多进一次就永久回不到 0」把泵卡死在低频档。进出各记一条 INFO。 |
| `src/Ui/GlassFeed.cs:330,463` | 取样泵改走 `CaptureOnPumpTick()`：降载期间降到 2fps（`ShedIntervalMs=500`，是 `Interval()` 自己允许的最低档）。**只降定时器路径**，拖动补帧 `RequestFrame` 仍即时响应。 |
| `src/Ui/OverlayController.cs:853,890` | 创建设置窗时订阅 `IsVisibleChanged` → `SyncSettingsLoadShed()`；`Dispose` 里兜底收回原因。 |
| `tests/MirrorpondHUD.Tests/UiLoadShedTests.cs`（新增） | 5 个纯逻辑用例：重复 Enter 幂等、多原因互不干扰、未登记原因 Exit 不清场、空白原因忽略、`Current` 反映登记项。 |

### 6.2 为什么是 2fps 而不是全停

卡片可能有一部分露在设置窗边上。全停会让人看到一块**冻结的模糊**；2fps 只是「背后的画面变化时模糊跟得慢一点」，玻璃模糊本身是低频内容。同理，**没有**冻结等高线、粒子、音频可视化——它们都是可见动画，冻住会被当成新 bug。

### 6.3 验证记录

- `dotnet build -c Release`：**0 警告 0 错误**。
- `MirrorpondHUD.exe --selftest --isolated`：**失败项 0**，退出码 0（连跑 4 次；日志里 11-14 的两处 `内置主题: FAIL` 为历史记录，今日 4 次均 OK）。
- `dotnet run --project tests\TestRunner`：**passed=34 failed=0**。
- `--screenshot-settings` / `--screenshot-cards`：退出码 0，5 张设置页图与卡片图正常，无视觉回归。
- 端到端（真实进程 + 模拟 F10）：`热键触发: open-settings` → `UI 降载开始：设置窗口` → `设置窗口已打开`；退出时 `UI 降载结束：后台取样泵恢复原帧率`。

> 注：闸门日志用 INFO 而非 DEBUG，因为默认日志等级是 Info、仓库日志里 DEBUG 一条都不写，而降载属于行为变化，必须能在默认日志里看见（AGENTS §5）。

---

## 7. 未做的事与原因

| 批次 | 内容 | 为什么本批没做 |
| --- | --- | --- |
| 批次 2 | 设置窗改不透明 + DWM 圆角（P0-01） | 视觉/平台取舍需产品决定：Win10 四角会变直角 |
| ~~批次 3~~ | ~~P1-01 / P1-02 / P1-03~~ | 已于 2026-11-20 实施，见 §9（P1-03 只做了安全部分） |
| — | 冻结等高线 / 粒子 / 音频可视化 | 它们是可见动画，冻结等于引入新缺陷 |

---

## 8. 建议路线

1. **批次 1（已完成）**：降载闸门。收益：去掉后台泵与设置窗争抢 UI 线程的那一份，观感零变化。
2. **批次 2（已实施，见 §10）**：P0-01 + P1-04。预估设置窗滚动 / 切页回到硬件合成路径，实测口径下每帧 CPU 降到 1/2–1/4；`ApplySettingsAppearance` 去重可去掉开窗时的一次全局资源风暴。
3. **批次 3**：P1-01 / P1-02 / P1-03 动画与缓存改造，配合 `--perf` 复测。
4. **顺手项**：P2-01（开窗 120ms 硬阻塞）、P2-02（预览 RTB 复用）。

复测口径：本次 A/B 脚本（`%TEMP%\wpfperf\probe2.ps1`）可重复执行；改完窗口渲染路径后，建议对**真实设置窗**再跑一次同等采样。

---

## 9. P1 实施记录（2026-11-20 同日）

### 9.1 P1-01：整页 opacity 动画 → 只保留位移

| 项 | 内容 |
| --- | --- |
| 改动 | `SettingsMotion.FadeSlide` 改名 `SlideIn` 并去掉整页淡入，只保留 8px 位移；`PageMs` 180 → 130；`ThemeMs` 160 → 120（明暗切换的整页起伏） |
| 调用点 | `SettingsWindow.xaml.cs:238`（切页）、`:586`（明暗切换） |
| 为什么不挂 `BitmapCache` | 页面根节点内部包着 `ScrollViewer`，缓存后任何滚动 / 子控件失效都要重栅格化整页位图；外观页高数千 DIP，150% 下单页缓存 > 20MB |
| 观感代价 | 切页不再交叉淡化，变成「滑入」；明暗切换的起伏更短更快 |

### 9.2 P1-02：高度动画 → 布局一次 + 120ms 登场淡入

**与报告原建议不同**：报告写的是「换 `ScaleTransform` + 裁切」，实际评估后放弃——缩放会把内容纵向压扁（文字变形），只裁切又不能带动下方分组回流，两者都换不回原观感。改成「布局一次性到最终高度 + 内容 120ms 淡入上浮」，只走渲染、不参与布局。

| 项 | 内容 |
| --- | --- |
| 改动 | `AnimateSection` / `AnimateBody` 重写；新增 `Reveal`（120ms 淡入 + 6px 上浮）；删除已无引用的 `SectionMs` |
| 触发链 | `SettingsWindow.Sections.cs:92-95`（分组折叠）、`SettingsWindow.Cards.cs:583`（卡片设置体） |
| 观感代价 | 折叠不再有「收放」动画（立即折叠），展开由高度增长变为内容淡入 |
| 验证 | ① 折叠渲染截图：外观页 10 个分组全部收起、内容隐藏、无残留空档；② 折叠→展开后重新渲染，与「从未切换过」的渲染 **4 个页逐字节相同**，证明 `Reveal` 终态 `Opacity=1`、位移归零、无布局残留 |

### 9.3 P1-03：只实施安全部分，缓存 / 虚拟化明确不可行

| 项 | 内容 |
| --- | --- |
| 已实施 | 5 个设置页滚动区开 `ScrollViewer.IsDeferredScrollingEnabled="True"`：拖滚动条拇指时不再逐帧重排 / 重绘。模板内部的 ComboBox 弹层不动 |
| 未实施：分组级 `BitmapCache` | 单个分组约 1120×400 DIP，150% 下约 4MB；外观页 13 个分组 > 50MB，且子控件（滑块 / 下拉）任何变化都会重栅格化整组 —— 内存与重绘双输 |
| 未实施：虚拟化 | 外观页是 850 行静态 XAML，改成 `ItemsControl` + 数据模板等于整页重写，不属于本轮范围 |
| 真正的收益来源 | 仍是 P0-01（窗口渲染路径）。P1-03 在分层窗下只是次要项 |
| 备选 | 若要继续：把长页分组默认折叠（需产品决定），或等 P0 修完后复测再定 |

### 9.4 P1-04：外观应用去重

| 项 | 内容 |
| --- | --- |
| 改动 | `ApplySettingsAppearance` 按 `(外观包 id │ 明暗 │ 预览底色)` 记忆上次已应用值，三者相同直接返回；键只在真正写完资源后记录（`pack` 为 null 时不记，避免永久跳过） |
| 为什么安全 | 这三个输入是这套资源的全部来源（`SettingsTheme.Apply` 全仓只由 `SettingsAppearanceRuntime.Apply` 调用）；卡片编辑器配色由 `RefreshEditorThemes` 自己的签名去重 + `LoadUi` 末尾的 `RebuildCardList` 负责，不依赖这次调用 |
| 效果 | 开窗 / Reload / 切页不再重复重写 `Application.Resources`（96 处 DynamicResource 失效），也不再强制 `NavList.UpdateLayout()` |

### 9.5 顺带修复的调试工具缺陷

`Screenshots.CollapseSettingsSections` 原来走**视觉树**，而 TabControl 只实化当前页 —— 实测 `MIRRORPOND_SETTINGS_COLLAPSE=1` 时 5 个页全部报告「折叠 0 个分组」，这个开关一直无效。改为逻辑树遍历后，所有页的分组都能折起来（也是 §9.2 验证手段成立的前提）。

### 9.6 本轮门禁

| 项 | 结果 |
| --- | --- |
| `dotnet build -c Release` | 0 警告 0 错误 |
| `--selftest --isolated` | 失败项 0 |
| 单测 | passed=34 / failed=0 |
| `dotnet format --verify-no-changes` | 通过（含行尾 CRLF 校验） |
| `--screenshot-settings` / `--screenshot-cards` | 退出码 0；静态渲染与改动前**逐字节相同**（sha256 一致） |
| 折叠渲染 | 与展开态明显不同；折叠→展开后与正常渲染逐字节相同 |
| 真实进程（F10 开窗 + 点击 + 切页） | 无 ERROR / 无未处理异常 |
| 开窗延迟（F10 连按，日志时间戳） | 同进程再次 Reload：**0.10–0.15 秒**（改动前 0.98 / 2.60 秒）；首次开窗仍受启动期冷加载影响，两轮分别 0.95 / 7.44 秒 |

### 9.7 未覆盖与建议

- **未做的实测**：改动后未重新对真实设置窗做帧耗时采样（本报告的 A/B 数据是改动前基线）。建议在 P0-01 修完后统一复测，口径用 `%TEMP%\wpfperf\probe2.ps1`。
- **仍待决定**：P0-01（设置窗改不透明 + DWM 圆角，Win10 四角变直角）。P1 的收益在这条面前是次要的。

---

## 10. P0-01 实施记录（2026-11-20 同日）

### 10.1 改动

| 文件 | 改动 |
| --- | --- |
| `SettingsWindow.xaml` | `AllowsTransparency="True"` → `False`；`Background="Transparent"` → `{DynamicResource WindowBg}`（所有主题 / 外观包的 WindowBg 本来就是不透明 6 位色，见 §2 P0-01） |
| `SettingsWindow.xaml.cs` | 删除 `TryDisableSystemWindowFrame`（原来主动关 DWM 圆角 + 非客户区渲染），改为 `ApplySystemWindowFrame` / `ApplyDwmCorners`：Win11 写 `DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND`，最大化时写 `DONOTROUND` |
| 同上 | 不再关闭非客户区渲染——非分层窗需要系统阴影来界定边缘；按上次写入值去重，拖动改尺寸时不会每帧调 `dwmapi` |

保留的东西：`WindowStyle=None` + `WindowChrome` 自绘标题栏（拖拽 / 缩放 / 双击最大化不变）、`FrameContent` 的圆角裁切（内容侧观感不变）、开场 / 退场的淡入淡出（动画作用在 `WindowRoot` 内容上，不会把窗口临时切回分层窗）。

### 10.2 结构证据（真实进程）

| 检查 | 结果 |
| --- | --- |
| `GetWindowLong(GWL_EXSTYLE)` | `0x00040100`，**`WS_EX_LAYERED = False`** —— 不再是分层窗口 |
| 窗口矩形 / 客户区 | 窗口 260,28–1660,1053；客户区原点 260,28、尺寸 1400×1025，**四周内缩 0** —— `WindowChrome` 没有留下系统边框占位 |
| DPI | 120（125%），窗口 1120×820 DIP = 1400×1025 物理像素 |
| DWM 圆角调用 | `DwmSetWindowAttribute(33, ROUND)` 返回 0（成功），日志无降级记录 |
| 非客户区样式 | `WS_CAPTION` 未置位，`WS_THICKFRAME` 置位 —— 标题栏仍是自绘 |

### 10.3 观感证据

- 普通状态：四角被 DWM 裁成**系统圆角（约 8px）**，不是外观包的 `SettingsWindowRadius`（22 / 4）；右上角 −/× 完好、内容无裁切、无黑块或透明残边。
- 最大化：圆角关闭、内容铺满屏幕、底栏贴底，无缝隙（最大化窗口矩形比屏幕大 8px 属 WPF + `WindowChrome` 的既有补偿行为，屏幕外部分不可见）。
- 静态截图：`--screenshot-settings` 输出与改动前**逐字节相同**（渲染的是 `window.Content`，不受窗口透明度影响）。

### 10.4 已知代价

1. **Win10 四角变直角**：系统没有圆角属性（`DwmSetWindowAttribute` 返回非 0），代码一次性记 Info 后不再重试。
2. **外观包的 `WindowRadius` 不再决定窗口外轮廓**：DWM 只支持「圆 / 不圆」，半径固定为系统值；该令牌仍决定内层 Border 与内容裁切。
3. **出现系统阴影**：非分层窗需要它界定边缘，旧实现是主动关掉的。

### 10.5 门禁

| 项 | 结果 |
| --- | --- |
| `dotnet build -c Release` | 0 警告 0 错误 |
| `--selftest --isolated` | 失败项 0 |
| 单测 | passed=34 / failed=0 |
| `dotnet format --verify-no-changes` | 通过 |
| `--screenshot-settings` / `--screenshot-cards` | 退出码 0，输出与改动前逐字节相同 |
| 真实进程普通 / 最大化 | 圆角、阴影、标题栏按钮、内容填充均正常，日志无 ERROR |

### 10.6 未做的验证

- **真实设置窗的帧耗时未复测**：本报告的 2–4× CPU 差异来自屏外 A/B（同一内容、只切 `AllowsTransparency`），改动后没有对真实窗口重跑采样。建议下一步用同一口径（滚动 + 切页 + 展开分组）对真实设置窗采一次，确认收益落地。
- 若复测显示开场 200ms 的内容淡入仍显著，可把它也去掉（动画在 `WindowRoot` 上，属于整块内容 opacity）。
