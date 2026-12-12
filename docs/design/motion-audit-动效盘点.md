# 动效盘点（C1 盘点 / C2 低风险实现 / C14 流畅度实测 / C15 开关完整性）

> 批次：J3 W1a（task-22）· 分支 `feature/ui-experience` · 版本 2.51.1
> 本文是 C1 的表格化产出、C2 的实现清单、C14 的实测记录、C15 的开关矩阵。
> 口径来源：`docs/Prompt.md` C1/C2/C14/C15、`docs/design/ui-endfield-motion-终末地动效.md`、
> `docs/planning/plans/2026-12-12-j3-motion-free-layout-plan-J3动效与自由布局实施计划.md` §4。

## 0. 结论摘要

| 项 | 结论 |
| --- | --- |
| 全仓颜色过渡 | **本次改动前为 0 处**：`rg ColorAnimation -g '*.cs' src` 只有 0 命中，`src/Ui/Theme.xaml` 同样 0。设计文档里的「200ms 快速（颜色/透明度）」令牌从未被使用过。 |
| 动效构造密度 | `BeginAnimation / DoubleAnimation / ColorAnimation / RectAnimation / Storyboard / CompositionTarget.Rendering / DispatcherTimer` 共 **187 处 / 40 个文件**；前三名 `src/Ui/SettingsMotion.cs` 31、`src/Ui/OverlayWindow.xaml.cs` 15、`src/Ui/OverlaySurface.cs` 13。 |
| 能关掉的动效 | 本轮前有 **5 处独立动效完全不受任何开关控制**（Toast 淡入淡出、忙碌转圈、粒子收尾淡出、弹窗入场、进度条数值）；本轮 5 处全部接到既有闸门，**不新增第二套开关**。 |
| 设置窗动效 | 本轮前只受「减少动效」+ 系统「显示动画」+ 截图静音控制，**没有自己的开关**（C15 缺口）；本轮新增「设置窗动效」（默认开）。 |
| C14 实测 | 设置窗 5 次真实探针：切页 88.9% 帧 > 20ms（p50 中位 86.7ms、p95 275.7ms）、换肤 2/2 帧超 20ms、**滚动 / 展开折叠 / 拖动 0–10% 掉帧**。主因是分区惰性实化与整页重新 Measure/Arrange，不是动效本身。**切页 p50 明显高于 2026-11-21 基线 33.1ms（约 2.6 倍），不能判定无回归；本次只定位未修，C14 修复目标未达成。** |

## 1. 方法与统计口径

- 检索：`rg` 全仓扫 `src/**/*.cs` 与 `src/Ui/Theme.xaml`；`tools/find-control.ps1` 对照速查表确认可复用控件。
- 盘点范围（按要求）：设置页 = 导航、分区展开、开关、下拉、颜色、数字、保存/应用、搜索、关于页跳转；卡片 = 呼出/收起、悬停、按下、数值变化、列表滚动、进度、弹窗、Toast、拖拽。
- 档位：**M1** = 高频且明显提升可理解性；**M2** = 高频但纯装饰 / 低频关键路径；**M3** = 低频装饰；**NoNeed** = 无收益或与性能 / 设计原则冲突。
- 「现状」标的是**改动前**的状态；本轮已实现的项在 §6 单列。

## 2. 设置页盘点

| # | 位置 | 现状（改动前） | 问题 | 档位 | 成本 | 已有开关 |
| --- | --- | --- | --- | --- | --- | --- |
| S1 | `src/Ui/SettingsMotion.cs:292` `NavSelected` | 导航选中 140ms（Fill 0→0.78、竖条 X −3→0） | 无 | M1 | 已实现 | 减少动效 |
| S2 | `src/Ui/SettingsMotion.cs:320` `NavHover` | 悬停只换叠层透明度（140ms） | 无 | — | 已实现 | 减少动效 |
| S3 | `src/Ui/SettingsWindow.xaml.cs:291` `SlideIn` | 切页 4px / 60ms 位移 | 首次切页仍要整页重新 Measure/Arrange（C14 主因） | M1 | 已实现 | 减少动效 |
| S4 | `src/Ui/Settings/SettingsSectionHost.cs:74` `AnimateSectionBody` → `src/Ui/SettingsMotion.cs:250` `AnimateSection` | 分区展开 120ms 淡入 + 6px 上浮 | 收起是硬切（不对称，但收起速度不会压帧） | M1 | 已实现 | 减少动效 |
| S5 | `src/UiKit/CardFormControls.cs:207` `CardToggle` | 勾选瞬时（套宿主 `SettingsControlStyles.CheckBox`） | 高频操作零反馈 | M2 | 中：控件不自绘、模板在 `src/Ui/Theme.xaml`（本轮写域外） | 无（主题样式） |
| S6 | `src/UiKit/CardFormControls.cs:257` `CardSelect` | 下拉展开/关闭瞬时（模板 378–399） | 弹层「啪」地出现 | M2 | 中：模板触发器改动画，影响面大于设置页 | 无 |
| S7 | `src/UiKit/CardFormControls.cs:456` `CardNumberInput` | 步进瞬时 | 数字跳变，缺少「变了一点」的提示 | M3 | 低 | 无 |
| S8 | `src/UiKit/CardFormControls.cs:577` `CardColorPicker` | 取色与色块切换瞬时 | 装饰性 | M3 | 中 | 无 |
| S9 | `src/Ui/SettingsWindow.xaml` 底栏按钮 | 保存并应用 / 撤销 / 恢复为宿主 `Button` + 主题样式，悬停瞬时 | 主操作零反馈 | M2 | 中：样式在 `src/Ui/Theme.xaml`（写域外） | 无（主题样式） |
| S10 | `src/Ui/SettingsMotion.cs:410` `FadeStatusIn` | 状态行 150ms 淡入 | 无 | M1 | 已实现 | 减少动效 |
| S11 | `src/Ui/SettingsWindow.xaml.cs:688` `PlayThemeDip` | 换肤时 120ms 内容 1→0.84→1 | 换肤本身 222–406ms（C14），动效不是主因 | M2 | 已实现 | 减少动效 |
| S12 | `src/Ui/SettingsWindow.xaml.cs:830` `TryFadeWindowOut` | 关窗 120ms 淡出；开窗硬落（P2-02 删过整窗淡入） | 无 | M1 | 已实现 | 减少动效 |
| S13 | `src/Ui/SettingsWindow.Results.cs:106` `PopulateSearchResults` | 搜索结果直接重建列表，无定位提示 | 搜索后「眼前一换」，不知道定位到哪 | M2 | 中：需要和滚动定位一起设计 | 无 |
| S14 | 关于页链接 / 项目主页跳转 | 直接 `Process.Start` | 外部动作，不需要动效 | NoNeed | — | — |

## 3. 卡片盘点

| # | 位置 | 现状（改动前） | 问题 | 档位 | 成本 | 已有开关 |
| --- | --- | --- | --- | --- | --- | --- |
| C1 | `src/Ui/OverlayWindow.xaml.cs:590`–`752` | 整体显隐 160/160ms、偏移 8px | 进出对称；设计 §15.2 #1 建议 120/80，改默认时序要设计签 | M2 | 低（但属行为变更） | 整体动效 / 减少动效 / 动效档位 |
| C2 | `src/Ui/OverlayWindow.xaml.cs:676` | 边缘条擦除 280ms | 无 | — | 已实现 | 外观·背景 `EdgeBarWipe` |
| C3 | `src/Ui/CardMotion.cs:105` | 滑入方向 None/Left/Right/Follow + 档位时长 | 无 | — | 已实现 | 卡片滑入方向 |
| C4 | `src/UiKit/CardButton.cs` `OnRender` | 悬停/按下**瞬时**换底形颜色 | 按钮是最高频的可点元素，零过渡读起来像「没反应」 | **M1** | 低 | 减少动效 / 档位（本轮接上） |
| C5 | `src/UiKit/CardProgressBar.cs:140` `Value` | 进度直接跳变（分段与连续两种形态同时跳） | 数值变化没有因果感 | **M1** | 低 | 减少动效 / 档位（本轮接上） |
| C6 | `src/UiKit/HudDialog.cs` | 弹窗**硬弹**（0 处动画） | 系统级确认/错误弹窗毫无出现感 | **M1** | 低 | 减少动效 / 档位（本轮接上） |
| C7 | `src/UiKit/CardOverlayControls.cs:623` / `:1200` | Toast 淡入 120ms、淡出 160ms，**不受任何开关控制** | ① 关不掉（C15 缺口）② 出比入长，违反「退场更快」 | M2 | 低（时序）/ 低（开关） | 本轮补齐开关；**时序未动**，见 §7 |
| C8 | `src/UiKit/CardStatus.cs:89` | 忙碌盲文点阵 90ms 转圈，关不掉 | 关不掉的持续动效 + 11Hz UI 定时器；设计 §15.2 #3 已批评盲文点阵 | M2 | 低（开关）/ 高（换不确定进度块，M3） | 本轮补齐开关 |
| C9 | `src/UiKit/CardParticleText.cs:182` | 粒子聚字收尾淡出，关不掉 | 同上 | M2 | 低 | 本轮补齐开关 |
| C10 | `src/Ui/SettingsWindow.Cards.cs:408` / `:581` | 拖动让位（源卡 110ms 淡出 + 140ms 收高、其它卡 Y 让位） | 无 | M1 | 已实现 | 减少动效 / 档位 |
| C11 | `src/UiKit/CardList.cs:189` `ScrollToEnd` | 列表新增项无淡入、滚动无平滑 | 列表刷新「整块换掉」 | M2 | 高：`ItemsControl` 不虚拟化，加动画会放大首帧成本 | 无 |
| C12 | `src/UiKit/CardDataControls.cs:282` `CardMetricTile.Value` | 数值字符串直接替换 | 大数字跳变 | M3 | 中（要解析数值并做插值，和 `DataGaugeView` 的过渡重复） | 数据卡片数值平滑过渡（插件侧） |
| C13 | `src/Plugins/Data/DataGaugeView.cs:462` | 仪表数值 220ms 平滑，走档位/减少动效/降载三闸门 | 无（成为其它动效的样板） | — | 已实现 | 数据过渡时长 + 减少动效 + 档位 |
| C14 | `src/UiKit/CardSegmentBar.cs:64` / `CardInlineRing` | 瞬时 | 仪表盘的次级读数，装饰性 | M3 | 低 | 无 |
| C15 | `src/UiKit/CardChartControls.cs`（51 处 `OnRender`） | 纯静态绘制，无逐帧动画 | 无（刻意不做，性能） | NoNeed | — | — |
| C16 | `src/UiKit/GifAnimator.cs` / `CardMediaView.cs` | 帧计时器按帧延时播放 | 属内容而非 UI 动效 | NoNeed | — | 媒体本身 |

## 4. C15 开关矩阵（动效 → 开关）

闸门定义：**P** = `Style.MotionProfile`（`src/Contracts/Core/Settings.cs:1142`，Off 一票否决）、**R** = `Behavior.ReduceMotion`（`:1306`）、**S** = 截图静音（`CardMotion.SuppressForCapture`，仅 `--selftest` / `--screenshot*` 使用）。

| 动效 | 用户开关（设置项） | 字段 | 额外闸门 | 开关缺失（改动前） |
| --- | --- | --- | --- | --- |
| 卡片显隐整体动效 | 显示和隐藏全部时播放整体动效 | `Behavior.OverallMotion`（`:1323`） | P / R / S | 无 |
| 卡片滑入方向 | 卡片滑入方向 | `Behavior.CardSlide`（`:1329`） | P / R / S | 无 |
| 卡片滑入时长 / 让位时长 | 动效档位 | `Style.MotionProfile` | R / S | 无 |
| 边缘条擦除 | 外观·背景「边缘条擦除」 | `Style.EdgeBarWipe`（`:1023`） | P / R / S | 无 |
| 循环效果（呼吸/扫描线/脉冲/等高线） | 循环效果 | `Style.LoopEffect`（`:1166`） | P / R / S | 无 |
| 粒子文字 | 文字动效 = 粒子聚字 | `Style.TextEffect`（`:1148`） | P / R / S | 无 |
| 启动打字动画 | 启动时播放打字动画 | `Behavior.IntroEnabled`（`:1304`） | P / R / S | 无 |
| 光标闪烁 | 光标闪烁 | `Behavior.CursorBlink`（`:1346`） | R / S（`CliCaretLayer.MotionAllowed`） | 无 |
| 数据卡片数值平滑 | 数据卡片数值平滑过渡 + 数据过渡时长 | `Behavior.DataMeterMotion`（`:1316`）/ `DataMeterDurationMs`（`:1317`） | P / R / S / 降载 | 无 |
| 设置窗导航、切页、分区展开、状态行、换肤、关窗淡出 | **设置窗动效（本轮新增，默认开）** | `Behavior.SettingsPageMotion`（`:1313`） | P / R / S / 系统「显示动画」 | **有缺口 → 已补** |
| 卡片按钮悬停/按下换色 | 无独立项；随「动效档位 / 减少动效」 | — | P / R / S | 本轮接入统一闸门 |
| 进度条数值过渡 | 无独立项；随「动效档位 / 减少动效」 | — | P / R / S / 不可见或未加载直接落值 | 本轮接入统一闸门 |
| 系统弹窗入场 | 无独立项；随「动效档位 / 减少动效」 | — | P / R / S | 本轮接入统一闸门 |
| 卡片 Toast 淡入淡出 | 无独立项；随「动效档位 / 减少动效」 | — | P / R / S | 本轮接入统一闸门 |
| 忙碌转圈 | 无独立项；随「动效档位 / 减少动效」 | — | P / R / S（关掉后保留静态记号与文字） | 本轮接入统一闸门 |
| 粒子聚字收尾淡出 | 无独立项；随「动效档位 / 减少动效」 | — | P / R / S | 本轮接入统一闸门 |
| 图片帧 / 视频播放 | 不适用（内容） | — | — | NoNeed |

实现口径：闸门只有一个来源 `CardMotion.Enabled`。UiKit 不能引用宿主，所以沿用既有范式
（`CliCaretLayer.MotionAllowed`）：`src/Ui/CardMotion.cs:168-171` 把 `UiKitMotion.Allowed = () => Enabled`
注入 UiKit。**没有新增第二套开关，也没有绕过档位/减少动效。**

口径取舍：按钮换色、进度条过渡、弹窗入场、Toast、忙碌转圈、粒子收尾属于控件级微动效，不单独立项，统一并入「动效档位 / 减少动效」总闸；要全部关闭把档位设为「无」或打开「减少动效」即可。C15 的“能关”由这条总闸保证，不新增逐控件开关（否则设置页会膨胀出十几个同义项）。

## 5. C14 流畅度实测

工具：`bin/Release/MirrorpondHUD.exe --perf-settings <txt>`（`src/Ui/PerformanceProbe.cs` 的 SettingsProbe）。
口径（探针自带）：一帧 = 动作起点 → Dispatcher(Render) 队列排空（含布局与 UI 线程渲染准备），> 20ms 记一次掉帧。
脚本固定：切 8 页（每页折叠/展开一组）→ 外观页滚 30 步 → 明暗换肤往返 2 帧 → 拖动 3 根滑块 36 帧。
机器：ENDMINSTARTOR，8 逻辑处理器，X64，.NET 8.0.32，窗口 1120×820 DIP，离屏 `Left/Top = −20000`。

| 采样 | 全部 p95 / >20ms | 切页 p50 / p95 / >20ms | 滚动 p95 | 展开折叠 p95 | 换肤 p50 | 拖动 p95 |
| --- | --- | --- | --- | --- | --- | --- |
| 基线（2026-11-21 报告 §11） | 62.1ms / 7·82 | 33.1 / 248.8ms / 5·6（83.3%） | 0.7ms | 15.3ms | 188.4ms | 2.7ms |
| 本次 #1 | 93.7ms / 10·87 | 86.7 / 268.4ms / 8·9 | 1.6ms | 13.8ms | 253.5ms | 2.0ms |
| 本次 #2 | 135.0ms / 11·87 | 100.4 / 421.2ms / 8·9 | 4.8ms | 20.4ms（1 次） | 406.4ms | 3.8ms |
| 本次 #3 | 128.7ms / 10·87 | 92.1 / 440.8ms / 8·9 | 0.6ms | 14.7ms | 244.0ms | 3.1ms |
| 本次 #4（含全部改动） | 84.4ms / 10·87 | 63.5 / 275.7ms / 8·9 | 0.6ms | 10.7ms | 222.1ms | 0.7ms |
| 本次 #5（含全部改动） | 76.8ms / 10·87 | 69.5 / 238.1ms / 8·9 | 0.5ms | 10.2ms | 185.2ms | 0.6ms |
| **本次 5 次中位数** | **93.7ms / 10·87** | **86.7 / 275.7ms / 8·9** | **0.6ms** | **13.8ms** | **244.0ms** | **2.0ms** |

读数与结论（5 次重复取中位数，避免单次抖动下结论）：

1. **动效不是掉帧主因**：走 `SettingsMotion` 的「展开/折叠」（120ms 透明 + 6px 位移）四次里三次 0 掉帧、单次最差 20.4ms；滚动（无动效）和拖动（无动效）四次全部 0 掉帧。真正超 20ms 的集中在「切页」与「换肤」。
2. **切页 5 次全部 8/9 帧 > 20ms（88.9%），中位 p50 86.7ms、p95 275.7ms**：这是整页重新 Measure/Arrange + 分区惰性实化（`SettingsSectionHost.EnsureBody`）的成本，与 2026-11-21 报告 §7.2 / §11 的结论一致（本次改动没有触碰页面结构与实化时机）。但**切页 p50 从基线 33.1ms 升到 86.7ms（约 2.6 倍），p95 276–441ms 与基线 248.8ms 同量级；中位变慢不能用“单次抖动”解释，且本次没有改页面结构，不能排除探针环境差异——只能判“未证明无回归”，不能判“无回归”**。**C14 要求的“修复不流畅”未达成**，整页重构仍是遗留大头，需单独立项。
3. **换肤 185–406ms / 2 帧（中位 244ms）**：`PlayThemeDip` 只有 120ms，且换肤本身要重跑资源应用；探针只采 2 帧，波动大，不能单点判定回归。要下结论需按报告 §11 补采更多帧。
4. **本次新增的动效没有被探针覆盖**（弹窗、按钮、进度条在设置窗探针路径里不出现）。它们的共同成本特征：只动 `Opacity` / `RenderTransform` / 自绘画刷颜色，**不参与布局**；同类路径的实测参照是上面「展开/折叠」的 6px 位移 + 透明（0 掉帧）。这一条是设计推断，不是实测——**遗留风险 R3**。

## 6. C2 本轮已实现（M1 / 低风险 M2）

| 项 | 文件 | 做法 | 类别 |
| --- | --- | --- | --- |
| 共享闸门 | `src/UiKit/UiKitMotion.cs`（新增，internal） | `Allowed` 由宿主注入；`FastMs=140` / `MeterMs=200` / `RevealMs=120` / `RevealOffset=6`；统一 `CubicEase EaseOut`（已 Freeze） | 适配层，不改既有结构 |
| 按钮悬停/按下 | `src/UiKit/CardButton.cs` | 新增活画刷 `_liveFill`，`OnRender` 画它；`SyncFill` 从当前色到目标色 140ms \`ColorAnimation\`，动效被否时直接落色 | M1 |
| 进度条数值 | `src/UiKit/CardProgressBar.cs` | 新增可动画 DP `DisplayValue`（分段/连续两条形态共用），200ms 过渡；未加载 / 不可见 / 宽度 0 时直接落值 | M1 |
| 弹窗入场 | `src/UiKit/HudDialog.cs` | `HudDialogWindow.Loaded` 里给面板做 120ms 透明 + 6px 上浮；退场保持瞬时（关窗要快） | M1 |
| 设置窗动效开关 | `src/Contracts/Core/Settings.cs:1313`、`src/Ui/CardMotion.cs`、`src/Ui/SettingsMotion.cs`、`src/Ui/Settings/Sections/AppearanceMotionSection.cs` | 新字段默认 `true`；纯判定 `CardMotion.ResolveSettingsPageMotion`（开关 + 减少动效 + 档位 + 截图）；设置页控件在「减少动效」下面一行 | C15 |
| 四处缺开关的动效 | `CardOverlayControls.cs`、`CardStatus.cs`、`CardParticleText.cs` | 接入 `UiKitMotion.Play`：关掉时 Toast 直接出现/移除、忙碌保留静态记号、粒子直接收尾 | C15 |
| 口径断言 | `src/SelfTest.cs`（C15 段）、`tests/MirrorpondHUD.Tests/SettingsMotionSwitchTests.cs`（新增 3 例） | 纯函数四类否决逐项验；落盘默认 true、往返保留 false、老配置缺字段回落 true | 回归 |

关于键盘按下的已知限制：`CardButton` 的 Space 键按下改的是 `IsPressed`，但没有对应回调，
所以键盘按下不会换色（鼠标按下会）。已在 `CardButton.SyncFill` 注释写明；要修得挂
`IsPressedChanged` 或用 `IsKeyboardFocused` 代替，属后续小修（R4）。

## 7. 本轮刻意未做

| 项 | 原因 |
| --- | --- |
| 卡片显隐改 120/80 不对称（设计 §15.2 #1） | 属既有动画时序默认值变更，计划 §6 明确「不改既有动画时序默认值」，需要设计签一次 |
| Toast 出 160ms → 入 120ms 修正 | 同上；本轮只补开关，时序原样保留 |
| 设置页开关 / 下拉 / 数字 / 底栏按钮换色 | 控件模板与样式在 `src/Ui/Theme.xaml`、`src/UiKit/CardFormControls.cs` 的模板触发器里；`Theme.xaml` 不在本任务写域，硬抢会把并行任务的公共文件改乱 → 见 R1 |
| 忙碌盲文点阵换「不确定进度块」 | 设计 §15.3 #4 的视觉重设计，M3，需量视觉稿 |
| 列表增删项淡入 / 平滑滚动 | `ItemsControl` 不虚拟化，加动画会放大首帧成本（见 2026-11-21 报告 P1-04），必须先做虚拟化 |
| 切页 / 换肤的整页重构 | 属卡顿报告 §7.2 批次 C「5 页拆 UserControl / 页面懒构造」，不在动效批次范围 |

## 8. 遗留风险

- **R1 写域断裂**：设置页控件（开关/下拉/数字/底栏按钮）的瞬时换色位于 `src/Ui/Theme.xaml` 与
  `CardFormControls` 的模板触发器，不在本任务写域。矩阵里这三行仍是「瞬时」，要补齐需要一次
  专门的样式批次（样式动画会波及所有使用这些 key 的窗口与对话框）。
- **R2 探针覆盖不足**：`--perf-settings` 只采样切页/滚动/展开/换肤/拖动，弹窗入场、按钮换色、
  进度条过渡、占位符淡入都不在其路径内；本轮对它们的结论是「只动透明/变换/画刷，不参与布局」+
  同类路径实测，而不是这四项的实测帧时间。
- **R3 定时器语义**：`CardStatus` 在「不允许动效」时不启表，但若用户在卡片已忙碌期间把动效关掉，
  表现在下一个 Tick（≤90ms）才停，期间画面静止在上一帧；这是有意的「最多错一帧」取舍。
- **R4 键盘按下**：见 §6 末段的 `CardButton` 空格键限制。
- **R5 新字段未进文档索引**：`docs/README.md` 是公共文件，本任务未改；
  `AppearanceMotionSection` 的新行也没有进 `docs/design/settings-page-design-language-*`（用户未提交改动），
  两处由 Lead 收口。
