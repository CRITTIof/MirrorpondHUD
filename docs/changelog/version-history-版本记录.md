# 版本修改记录（2.45.0 → ）

> 承接 [`version-history.md`](../archive/version-history-2.4.1-2.44.2-版本记录归档.md)：那边记录到 v2.44.2（82 节，已超过 3000 行），此后不再追加，避免单文件继续膨胀。
> 统计口径与旧文档一致：`git diff --shortstat <上一版>..<本版>`，文件行的 `+ / -` 是实际增删行数；版本号唯一来源是 `Directory.Build.props` 的 `<Version>`。
> 状态：这些版本均在功能分支 `review/2.45.1-fixes` 上完成，**尚未合并 main、未打 tag、未发布 Release**。

## 0. 总览

| 版本 | 日期 | 提交 | 主题 | 改动规模 |
|---|---|---|---|---|
| v2.45.0 | 2026-11-12 | `38c07ac` `75e6ea0` | 2.44.2 审阅 P1 全量修复 + samples 排除列表 | 29 文件，+511 / −154 |
| v2.45.1 | 2026-11-12 | `82a955e`…`f7aa73a`（29 个提交，含合并） | 2.44.2 审阅 P2 87 项 + P3 62 项全量修复；构建门禁、日志异步化、插件 contractsVersion、工程改名 | 150 文件，+11,627 / −1,505 |
| v2.45.2 | 2026-11-13 | `d99dc2d` `20f7340` `6e2497a` 等 | Endfield 风格自绘对话框、行为页日志等级、粒子变化范围收窄、AGENTS 精简 | 24 文件，+1,862 / −216 |
| v2.45.3 | 2026-11-13 | `e86e446` `4f45ac0` `3e03c9d` `3d11541` 等 | 弹窗改设置窗圆角并区分内外明暗、取色器风格化、设置窗动效、粒子动态掩码、黑色 ICO 重制 | 24 文件，+2,168 / −189 |
| v2.45.4 | 2026-11-13 | `2e2a20b` `3777ba1` `1c28e5c` `80a7fe7` `40c499b` 等 | 玻璃冻结、焦点环、等高线低速卡顿、拖到底部吸回、信息卡偶发缺字 | 11 文件，+1,165 / −185 |
| v2.45.5 | 2026-11-13 | `52e209c` | 卡片折叠动效同步、信息卡省略号误判、DeepYellow 图标、底栏渐变、亮色分隔线、弹窗外描边与去符号 | 12 文件，+174 / −21 |
| v2.45.6 | 2026-11-13 | `ee51124` | 字体切换思源黑体（嵌入 Noto Sans SC）、行为页“仅桌面/置顶”显示模式 | 17 文件，+168 / −41（另新增 17.7 MB 字体） |
| v2.46.0 | 2026-11-13 | `b4f34a8` | 修复省略号误裁与仅桌面下富内容置顶；外观包（AppearancePack/Catalog/Runtime）前期脚手架 | 9 文件，+268 / −33 |
| v2.46.1 | 2026-11-13 | `4565bd5` | 设置页外观包与 recipe 层（明暗 palette、几何令牌、导航/标题/按钮配方） | 10 文件，+398 / −39 |
| v2.46.2 | 2026-11-13 | `aca4763` | 卡片轮廓三选项（切角/直角/圆角）与左侧强调条 | 9 文件，+209 / −11 |
| v2.46.3 | 2026-11-13 | `26b24c3` | 修复启动动画后信息卡宽度塌陷；溢出可见与回归断言 | 4 文件，+81 / −7 |
| v2.46.4 | 2026-11-13 | `a4efae7` | 边缘条可调/随对齐、角处理合并背景组、AI 对话滚动条与轮次角括号 | 18 文件，+306 / −123 |
| v2.46.5 | 2026-11-13 | `5997dda` | 窄方滚动条滑块等宽、角括号竖线加长 | 3 文件，+5 / −3 |
| v2.46.6 | 2026-11-13 | `c0f9672` | 歌词卡：SMTC 播放会话 + 本地 LRC/LRCLIB 回退 | 6 文件，+484 / −2（TFM 升 WinRT，产物约 +25 MB） |
| v2.46.7 | 2026-11-13 | `5248049` | 明日方舟账号状态卡：森空岛只读 binding/player info | 6 文件，+534 / −1 |
| v2.46.8 | 2026-11-13 | `e63f783` | 修复歌词时钟/解析兜底，简化两卡设置，修正窄方滚动条颜色与对齐 | 6 文件，+166 / −48 |

---

## 1. v2.45.0（P1 修复与排除列表，未合并 main）

### 背景

2.44.2 深度审阅给出 175 项问题（P1 26 / P2 87 / P3 62）。P1 集中在“失败被静默吞掉、进程可能被拖死、配置可能被覆盖”三类：
即时模式在实例已运行时静默返回 0、UI 异常 `Handled=false` 与 `Shutdown(1)` 自相矛盾、配置键大小写绕过只读保护、
`ExtrasAs` 返回副本导致插件改动不落盘、热键二次落盘制造假成功、托盘左键因常量写错永远无效、DXGI 被 OS 版本门控等。

### 改动

1. **App 生命周期**：`--selftest`/`--screenshot` 检测到已有实例直接退出 2；UI 异常改为 `Handled=true` 后 `Shutdown(1)`。
2. **配置存储**：`FindKey` 大小写不敏感（schemaversion 不再绕过只读）；只读提示改为“需重启”；自动落盘失败进 `LastLoadWarning`；`.broken-*` 只留 3 份；换行裁剪。
3. **契约健壮性**：`ExtrasAs<T>` 首次绑定即缓存并始终返回活引用；`TemplateEngine` 对齐宽度夹取 1024；`SecretStore.Protect` 失败返回 null + `LastError`；`Json` 未知键审计；`CardStateStore` 上限与保留设备名。
4. **设置/托盘/输入**：热键注册与落盘只做一次；`KeyboardHook.Dispose` 只在 Join 成功时释放；托盘 `NIN_SELECT/KEYSELECT` 常量修正并加 v3 鼠标回退；Explorer 重启后重建图标。
5. **玻璃/媒体/插件**：移除 DXGI 构建号门控（19/22 双下标 + `GetDesc` 校验）；`Frames` 加锁；30s 重试；`PrintWindow` 看门狗；`WaveOutPlayer` 读满整块；`RecycleBin` 加 `FOF_WANTNUKEWARNING`；`PdhQuery` 失败不再拖垮启动；DropStation 删除/大小移入工作线程。
6. **仓库**：`.gitignore` 更新排除列表（samples 等），源码裸 NUL 改为 `\0`。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest` 退出 0；`--selftest --isolated` 不碰用户配置。
- 该轮 26 条 P1 全部处理（20 条 `[x]`、6 条 `[~]` 需真机）。

### 风险 / 未验证

- 6 条 `[~]` 依赖真机：Win10/24H2 的 DXGI、截屏排除、挂起窗口看门狗、音频设备、网络盘回收站。
- 旧配置若处于只读状态，本轮只保证“不静默丢失”，仍需要用户重启后再编辑。

---

## 2. v2.45.1（P2/P3 全量审阅修复，未合并 main）

### 背景

P2 87 项与 P3 62 项覆盖玻璃线程、媒体状态机、文本布局、插件加载、配置语义与跨层治理。用户明确：项目仍在开发、
**以最终效果优先、不做旧版兼容垫片**。因此公共 API 直接改签名并同步所有调用点，而不是加 Obsolete 重载。

### 改动

1. **契约/核心**：`AsyncProcess` stdout 严格 UTF-8 失败回退 OEM、超时保留部分输出、Delay 可取消；自检按 30 个领域累加失败并输出 `FAIL:`；`Log` 改有界队列 + 单写线程 + 退出 `Flush(2s)`；主题 Id 改稳定文件标识并缓存；盘符统一大写/UNC 保留；损坏备份加毫秒；模板 NaN/∞ 回落 `n/a`；WelcomeText 按 text element 截断。
2. **设置/托盘**：开机自启失败透传设置窗；主题预览 160ms 防抖；判脏改副本读取 + 新 `ICardEditorPendingEdits`，放弃修改从 live 重载；热键 id 回收池、回调异常隔离；字体后台预热；CLI 逐框校验；截图参数按输出路径校验；托盘图标自有句柄、气泡失败可见。
3. **玻璃/渲染**：窗口候选快照 + pid 缓存移出 UI 线程；全黑熔断改由 GetDC/BitBlt 失败证据驱动；唤醒事件提前到互斥体之前；全局单一置顶调度；显示器设备名持久化；`GetExStyle` 改 `nint`、关键 Win32 返回值检查；复用 WriteableBitmap、隐藏停泵 + StateChanged 兜底。
4. **文本/布局**：等高线降频/复用几何、单网格上限 140、键帽区间常量同源；粒子缓冲复用与幂等 Finished；按 text element 隐藏/光标；工作区夹取与高度动画；截图原子写 + 深拷贝演示设置；排版缓存近似 LRU + 光标单独缓存。
5. **媒体**：GIF 续播/跳过原因实例化；音频退出原因上报；视频完成后状态收尾；分层窗口不透明度与 ffmpeg 合成降级；跨屏 DPI 换算；`SetSpeed` 返回 bool 并回滚显示；图片/GIF 后台解码；ffmpeg 后台查找；帧池与 WriteableBitmap 复用；CardDialog 焦点陷阱。
6. **插件**：`contractsVersion` 进 manifest 并校验；InfoText 显式 Preset；Media 设置探测去副作用；共享 `CardEditorNotifier`；中转站异步探针/链接记账/行复用与异步图标。
7. **跨层**：6 个同名 `plugin.csproj` 按程序集名重命名；`global.json` 固定 SDK 8.0.4xx；`TreatWarningsAsErrors` + `EnforceCodeStyleInBuild` + `AnalysisLevel=latest`；`publish.bat` 不再搬用户数据；`docs/review` 正文与清单入库；签名口令改环境变量；空 catch 从 141 降到 33 并加 CI 棘轮。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest` / `--selftest --isolated` 均退出 0；xUnit 12/12。
- `dotnet format --verify-no-changes`：通过；`--screenshot-cards/settings/widgets`：渲染正常。
- 清单 `docs/review/review-2.44.2-checklist.md`：P1 26/26、P2 87/87、P3 62/62（50 `[x]`、11 `[~]`、1 `[-]`）。
- 单 RID 发布实测：exe + 6 个 manifest（2.45.1）+ 用户 `settings.json` 原地保留。

### 风险 / 未验证

- `[~]` 共 42 条（P2 31 + P3 11），集中在多显示器/混合 DPI、音频热拔、视频 z-order、网络盘、锁屏熔断、托盘与字体环境，需要真机逐项确认。
- `ReadLoop`、`TryReadInto`、`ThemeFile.ApplyTo/TryParse` 仍是 `fuck-u-code` 的高复杂度热点，本轮只修分配与状态机，未做大函数拆分。

---

## 3. v2.45.2（Endfield 对话框、日志等级与粒子收窄，未合并 main）

### 背景

系统 `MessageBox` 与整体设计语言脱节；日志只能靠环境变量切 Debug，缺少运行期可调的“最小等级”；
粒子聚字在只变一两个字符时仍按整卡采样。另把 AGENTS.md 精简到可执行约束。

### 改动

1. **全部系统弹窗风格化**：新增 `UiKit.HudDialog`（宿主与插件复用），按 Endfield 规范（中性灰阶、信号黄填充 + 墨字、直角 + 右上 10px 切角、角色色方形标记、3px 竖条）替换 12 处 `MessageBox.Show`；支持 Ok / OkCancel / YesNo / YesNoCancel、Info/Warning/Error/Question、危险确认 `danger:true`、Enter/Esc/Tab 循环与 owner 居中；创建/显示失败会回退最小窗口并记录，不静默消失。浅色主题的强调条用 paper 版 `#B7A400`，避免亮黄在浅底不可见。
2. **日志最小等级**：「行为 → 日志等级」新增 Debug/Info/Warn/Error，默认 Info；`Log.SetMinLevel` 在配置加载与保存应用时同步，过滤发生在入队前；`MIRRORPONDHUD_DEBUG=1` 仍可强制 Debug。
3. **粒子变化范围收窄**：`TextCanvas` 新增只读的文本元素矩形查询（按 StringInfo 吸附，代理对/组合字符安全）；`ParticleTextLayer` 只对变化元素并集 + padding 建 RTB、PushTransform 到区域原点，像素预算仍按整卡算；`ChangedIndices` 对不等长文本先按行对齐、行内再取公共前后缀窗口，行数不同才退回整段。取不到区域、面积 ≥90%、T-7 裁剪模式等情况一律退回整卡并 Debug 记录。实测单字形变化采样像素 6355→840（13%），单行多字段变化收益较小（82–85%）。
4. **AGENTS.md 精简**：保留程序集边界、风格红线、失败可见、存储/线程/插件/主题约束与提交纪律，删除历史铺陈；新增日志等级与 `HudDialog` 约定，版本记录改指向本文。
5. 新增 `--screenshot-dialog` 自查模式，输出四种对话框变体供目检。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 退出 0；xUnit 12/12。
- 设置窗 `--screenshot-settings`：行为页“诊断 → 日志等级”渲染正常，默认“常规”。
- 日志过滤实测：临时把 `Behavior.LogLevel` 设为 `Error` 跑 `--smoke 2`，配置加载后的 INFO 全部消失，仅保留加载前的启动/插件日志；配置已恢复。
- 空 catch 棘轮修正注释误报后，真实代码计数 31，基线同步收紧。
- `--screenshot-dialog` 暗色/亮色各出图一次：直角 + 右上 10px 切角、3px 强调条、黄底墨字主按钮、
  描边次按钮、角色色标与关闭 × 均正常；浅色主题的强调条已改用 paper 版 `#B7A400`，避免亮黄在浅底不可见。
- 粒子真实冒烟（临时 TextEffect=Particle）：改动前 154×40 卡每轮固定 6355 px / 0.80 ms，改动后变化区域 840 px（13%）/ 0.54 ms；
  34 次收窄采样的整卡 alpha 墨迹包围盒全部落在区域内（0 次漏墨）；指标卡单行多字段同时变时仍为 82–85%，作为后续优化项。
- `--screenshot-cards` 确认文本/图标/键帽与 v2.45.2 版本号显示正常。

### 风险 / 未验证

- 对话框需真机确认多显示器/混合 DPI 下的居中与切角像素对齐、键盘焦点循环。
- 粒子包围盒采样在图标/键帽混排、跨行、代理对场景需真实卡片冒烟；取不到 bounds 时退回整卡，性能收益会回落。

---

## 4. v2.45.3（弹窗圆角与取色器、设置窗动效、粒子动态掩码、黑色 ICO，未合并 main）

### 背景

设置窗此前只有卡片列表的拖动 / 折叠动画，窗口开场、切页、折叠分组、左侧导航与明暗切换全是硬切，
与 [`endfield-motion.md`](../design/ui-endfield-motion-终末地动效.md) 的「短、直、不过冲」和 [`endfield.md`](../design/ui-endfield-终末地工业界面.md) §3.7 不一致。
同时，自绘弹窗还是切角风格、与设置窗 22px 圆角不统一；设置窗之外的弹窗（权限受限 / 托盘不可用 / 启动失败）应与设置窗区分、
统一明亮且不显示“！”“？”图标；取色仍调用 WinForms `ColorDialog`；粒子首播会把模板字面量和硬件图标一起卷进粒子；
黑色 ICO 在 16–48px 下发糊、边缘发灰。本轮一并处理。

### 改动

1. **新增 `src/Ui/SettingsMotion.cs`**：设置窗动效的唯一入口。时长令牌集中为常量
   （入场 200ms / 退场 120ms / 切页 180ms / 分组 200ms / 导航 140ms / 明暗 160ms / 状态行 150ms），
   缓动统一 `QuadraticEase(EaseOut)`（不过冲）；位移用的 `TranslateTransform`、窗口缩放用的 `ScaleTransform`
   按元素缓存在 `ConditionalWeakTable`，重复触发不重新分配。
2. **入场**：窗口变为可见时整窗 Opacity 0→1、Scale 0.985→1（`RenderTransformOrigin` 居中，不移动窗口位置），
   200ms；隐藏后重新 Show 同样播。缩放只作用于内容根，不影响 `UpdateFrameClip` 的圆角裁切。
3. **退场**：`OnClosing` 的隐藏分支先淡出 120ms，Completed 里再 `Hide()` + `ReleaseTransientState()`；
   动效关闭或窗口本就不可见时立即隐藏。淡出带作废令牌，淡出途中重新打开不会把新窗口藏掉；
   `CloseForReal` / `CloseForShutdown`（退出软件）不经过这条路径，完全不等待动画。
4. **切页**：`TabSelectionChanged` 对 `Tabs.SelectedContent` 淡入 180ms + 8px 水平位移归位。
   切走的页由 TabControl 模板（只呈现 `SelectedContent`）立刻摘掉，不会叠影；连点快速切换时
   后一次动画直接替换前一次时钟，最后一页为准。
5. **折叠分组**：`SettingsWindow.Sections.cs` 为每个 `Expander` 挂 `Expanded/Collapsed`，对模板部件 `Body`
   做 200ms 高度动画 + `ClipToBounds` 裁切：展开与收起都从**当前实际高度**起算（连点从半路折返），
   收起动画结束才 `ClearValue(Visibility)` 交回模板触发器真正折叠；结束时清掉本地高度，下次展开重新按内容量高度。
6. **左侧导航**：`SettingsNavItem` 模板新增 `HoverFill` 叠层，悬停 / 选中底色与 3px 指示条改为
   「不透明度 + `TranslateTransform`」140ms 过渡（指示条从 -3px 滑到 0），不再用触发器瞬间切 `Visibility`；
   只动不透明度和 Transform，不参与布局，所以文字位置不抖。正文字色 / 字重仍由触发器在选中那一刻切换
   （状态不只靠动效表达）。开场由 `NavList.Loaded` 直接落终态，不播选中动画。
7. **明暗切换**：`ToggleSettingsThemeClick` 换色后给 `FrameContent` 做 160ms 不透明度起伏（1→0.84→1）。
   只动内容不动整窗：窗口 `AllowsTransparency`，整窗变淡会直接透出桌面；底板上同时已换色，不会闪白 / 闪黑。
8. **状态行**：用 `DependencyPropertyDescriptor` 监听 `StatusText.Text`，文案更新时淡入 150ms
   （一次接管约 30 处赋值点，不必逐个改调用）。只淡入、从不淡出，失败 / 警告文案因此常显。
   描述符由窗口字段持有引用，避免弱缓存回收后失效。
9. **减少动效与截图**：`SettingsMotion.Enabled = !CardMotion.SuppressedForCapture && !ReduceMotion &&
   SystemParameters.ClientAreaAnimation`。任一开关命中就直接到终态——截图 / 自检复用卡片动效已有的
   `CardMotion.SuppressForCapture`，不新增全局开关；本窗口内勾选「减少动效」立即生效（不必等保存）。
   所有动画失败 / 被打断都靠 `FillBehavior.Stop` 与「先重置再播」回到终态，不会把窗口留在 Opacity 0 或错误高度。
10. **弹窗改设置窗圆角**：`HudDialog` 表面从「直角 + 单角切角」改为 22px 圆角 + 1px 线，内容按圆角几何裁切；
    按钮改 6px 圆角（设置窗控件同档），黄底墨字 / 透明描边 / 危险红保留；2×2 截图模式保留。
11. **内外弹窗分流**：`HudDialog.Show` 新增 `dark` / `showIcon`（默认外部明亮、无状态图标）。设置窗内 2 处
    （删除卡片、未保存修改）传 `dark: _settingsDark, showIcon: true`；窗外 10 处（App / Overlay / Tray / Station）
    保持默认，统一明亮风格且不画“！”“？”图标。明亮令牌用 `#F2F2EC/#FFFFFF/#151515/#626262/#E6E6E6`，
    强调条用 paper 版 `#B7A400`。
12. **取色器风格化**：新增 `UiKit.HudColorPicker`（22px 圆角、明暗两套、HSV 自绘色板 + 色相条 + Hex + RGB +
    当前/新色预览 + 6px 圆角按钮）；替换 `SettingsWindow.Theme.PickColor` 的 WinForms `ColorDialog`，6 个颜色按钮自动生效；
    非法输入红框提示且不关窗，Esc 取消 / Enter 确定；无 WinForms 依赖。
13. **粒子动态掩码**：`TemplateEngine.TryBuildDynamicMask(template, rendered)` 按 Render 同源规则解析
    `{{}}` 转义与占位符，用字面量顺序定位区分静态/动态字符；`OverlaySurface.PlayParticle` 与
    `ParticleTextLayer.ResolveChangedTargets` 都只把「动态且非图标/键帽」的字符交给粒子，首播同理；
    掩码不可用时保守退回“仅排除图标/键帽”并节流 Debug。模板字面量与 `Keycaps`/`Icons` 字形永不参与粒子。
14. **黑色 ICO 重制**：新增 `tools/make_black_ico.py`，用 Edge/Chrome 无头渲染 `MirrorpondHUDLogoBlack.svg`
    （透明底 1000×1000）→ alpha 包围盒裁剪 + 方形补齐 → 256px 母版生成 16/20/24/32/40/48/64/128/256 九档 ICO；
    同时刷新 `logo.ico`（浅色任务栏）与 `logo-black.png`，并加入 csproj Resource。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 退出 0。
- `--screenshot-settings` 默认与折叠态各出一组（5 页 × 2），与 v2.45.2 基线逐像素对比全部一致：
  - IDENTICAL  before/after.png (1120x1100)
  - IDENTICAL  before/after-tab1.png (1120x1100)
  - IDENTICAL  before/after-tab2.png (1120x1100)
  - IDENTICAL  before/after-tab3.png (1120x1100)
  - IDENTICAL  before/after-tab4.png (1120x1100)
  - IDENTICAL  before/after-collapsed.png (1120x1100)
  - IDENTICAL  before/after-collapsed-tab1.png (1120x1100)
  - IDENTICAL  before/after-collapsed-tab2.png (1120x1100)
  - IDENTICAL  before/after-collapsed-tab3.png (1120x1100)
  - IDENTICAL  before/after-collapsed-tab4.png (1120x1100)
- `dotnet format --verify-no-changes --include <6 个改动文件>`：无变更。
- 截图模式按设计只验证终态布局：所有新动效在 `CardMotion.SuppressForCapture` 下直接落终态，
  导航选中底块（0.78）与 3px 指示条位置、分组展开高度都与基线逐像素相同。
- `--screenshot-dialog` / `--dialog-light` / `--screenshot-colorpicker` / `--screenshot-settings` / `--screenshot-cards`
  全部出图并目检：22px 圆角干净、外部三格无图标且正文不偏移、设置窗格保留方形“?”、明亮纸白与暗金竖条正确、
  取色器暗/亮两套 Hex/RGB 与 HSV 游标正确；`--selftest` 两种模式退出 0、xUnit 12/12。
- 粒子真实冒烟（临时 `TextEffect=Particle`）：时钟卡首播变化 23 → 参赛 12、系统信息卡 27 → 参赛 12
  （模板字面量 + 2 个 Lucide 图标全部排除），后续 tick 5→5/2→2/1→1，无“掩码退回”日志。

### 风险 / 未验证

- 动效观感需真机目视：窗口淡入 + 0.985 缩放、连点切页、连点折叠折返、指示条滑入、明暗起伏、状态行淡入。
- 分组高度动画每帧重排当前页（外观页最长），低端机需真机确认无掉帧；若吃紧可退化为「淡入 + 位移」。
- `SystemParameters.ClientAreaAnimation` 跟随系统「显示动画」开关，需在关闭该开关的机器上确认全部停在终态。
- 多显示器 / 混合 DPI 下的窗口缩放入场未实测（缩放锚点在内容根中心，理论不受 DPI 影响）。
- 对话框/取色器需真机确认：125%/150%/175% 下 1px 线与 22px 圆角、跨屏 CenterOwner、暗窗里打开取色器的合成边缘、
  Esc/Enter/Tab 与拖动连续性；Station 危险红在明亮底的对比度。
- 粒子掩码在“模板与渲染不同源 / 字面量歧义”时按设计退回仅图标过滤；按键卡等非模板文本不在本轮冒烟范围，
  只经纯函数自检覆盖。

---

## 5. v2.45.4（玻璃冻结、焦点环、等高线卡顿、拖动吸附、信息卡缺字，未合并 main）

### 背景

用户实测报出五个问题：桌面取样毛玻璃下日志出现 `WriteableBitmap` 冻结错误、对话框主按钮焦点框不完整（暗色下不可见）、
等高线在低速率下明显卡顿、卡片拖到屏幕下部松手被吸回、信息与文本卡片偶发少字/缺行。五个都按根因修，不调表面参数。

### 改动

1. **玻璃 WritePixels 失败（日志第 18 行）**：根因是 G-17 复用 `WriteableBitmap` 后，`OverlaySurface.SetGlass`
   对 `ImageBrush` 执行 `Freeze()`；Freezable 会级联冻结作为子对象的位图，下一帧 `WritePixels` 抛
   `IsFrozen 必须为 false`，`ApplySettings` 捕获后回滚整份设置。修复：仅当图源不是 `WriteableBitmap` 时才冻结画刷。
2. **对话框焦点环**：旧环画在按钮外侧 2px，颜色按按钮填充取 `AccentInk`；暗色下外侧是深色面板，墨色环与背景同色，
   且外侧绘制可能被布局裁切。改为按钮内侧 1.5px 画 2px 环：主按钮用墨色（压在黄底上），其余用 `AccentOnSurface`
   （压在面板底色上），任何宿主都不会裁掉，明暗都有对比。
3. **等高线低速率卡顿**：根因是 T-4 先把相位量化到 2π/256，再叠 66ms 闸门；0.2x 时跨一格需约 195ms，
   即使 30fps 调用也只有约 5 次/秒重建。改为按速度自适应：出帧间隔 `clamp(33×speed, 33, 66) ms`，
   只有“跨一格时间 ≤ 出帧间隔”时才量化；单次生成 EMA 超 15ms 时退回 66ms 成本闸门（1s 防抖日志）。
   0.2x 实测 5.1→18.5–21.3 次/秒，单帧相位步长缩小约 6 倍；形变周期、几何/层级/线宽不变。
4. **拖到底部被吸回**：根因是三层叠加——松手锚点用 `Dialog.Overlay.Y - Overlay.Y`（含上次 Layout 的夹取误差）；
   松手 clamp 允许的落点（卡片底到工作区-40）与 Layout 口径（整叠底到工作区）不一致；拖动过程完全不受限，
   Layout 把整叠压回固定位置并把错误锚点落盘。修复：`CardLayoutCoordinator` 抽 `PlanStack`/`ClampCardTop`/
   `ClampCardLeft` 等纯函数，Layout、拖动中限制、松手换算共用同一口径；拖动中按目标屏实时夹取并重摆整叠，
   松手锚点 = `ClampCardTop(落点) − PlanStack.Tops[index]`，删除第二套 clamp。覆盖上下左右、多屏、DPI、右对齐、
   整叠/单卡超高；数值推演中每个落点跳动从 ±160 DIP 降到 0。
5. **信息卡偶发缺字/缺行**：两个根因：
   - 粒子隐藏集合只在 BeginPlay / 尺寸变化时更新；指标卡 120ms 原地换文本（长度/画布尺寸常不变）不会重算，
     旧 UTF-16 下标落到新文本上遮错字符；800ms 限频早退也不会清遮罩。修复：`OverlaySurface` 在不播新粒子的
     早退路径调用 `EnsureParticleMaskFresh`，`ParticleTextLayer` 每帧检查遮罩是否仍对应当前文本，失效就
     `ClearHiddenChars`（先恢复全部字符，下一轮再连同新粒子一起遮），采样失败也立即恢复。
   - `TextCanvas` 只按主屏工作区宽×0.97 计算 `_maxTextWidth`，`FixedWidth` 或实际 arrange 更窄时仍按自然宽度
     绘制、被窗口边缘硬切且无省略号；靠右锚点时布局只夹 Y 不夹 X。修复：按实际可用宽度/FixedWidth 计算裁剪宽，
     超宽走省略号，布局补横向夹取与诊断日志。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 与 `--selftest` 均退出 0；xUnit 12/12。
- `dotnet format --verify-no-changes`：通过；空 catch 棘轮通过。
- 等高线 `--perf`：0.2x 常规卡重建 18.5–21.3 次/秒（生成 0.2ms）；2.0x 9.0–10.6 次/秒（量化+66ms）；
  0.2x 大卡 20.5–21.2 次/秒（生成 5.2–6.6ms，冷帧 50.7ms 触发成本闸门后自恢复）。
- 拖动：纯函数自检覆盖底部/顶部/整叠超高/单卡超高/左右/DPI 往返/连续拖动收敛，新增「卡片布局夹取: OK」；
  数值推演 1000/700/900/600/1200 DIP 落点跳动均为 0。
- 信息卡：粒子遮罩同步与 TextCanvas 裁剪新增自检断言；真实进程冒烟受单实例/无输入注入限制，以纯逻辑断言 +
  代码路径诊断日志覆盖。
- 玻璃：DesktopFeed 切换路径已不再出现 `IsFrozen` 错误；对话框/取色器截图仍正常。

### 风险 / 未验证

- 焦点环最终观感需真机确认（截图模式无法获得真实键盘焦点）：暗/亮、125–175% DPI、Tab 循环。
- 拖动修复以纯函数 + 数值推演验证，真实鼠标连续拖动/多屏边界仍需人工拖一次；125%/175% 未逐值断言。
- 等高线 DispatcherTimer 本机实际约 19–21 tick/s，是“接近 30fps”的上限；大文本卡每次 Invalidate 仍有整卡文本重排成本（后续单独优化）。
- 信息卡的粒子/裁剪修复以静态路径与断言为主，长文本 + 粒子 + 底部夹取组合需真机复现确认。

---

## 6. v2.45.5（卡片折叠动效、信息卡省略号、DeepYellow 图标、底栏渐变、弹窗细节，未合并 main）

### 背景

设置页仍有几处手感与视觉不一致：设置分组有 200ms 高度动画，卡片设置体的折叠却是瞬间跳变；信息卡偶发把正常内容加省略号；
应用 exe 与亮色任务栏仍是旧黄色图标；设置页底部操作栏与滚动内容之间是硬切；亮色左右栏分隔线过深；
设置内弹窗和背景混在一起，且仍显示“？”“！”等状态符号。另确认设置页字体基线。

### 改动

1. **卡片折叠动效同步**：`SettingsMotion` 新增 `AnimateBody(FrameworkElement, bool)`，复用分组折叠的 200ms 高度动画、
   连点从当前高度折返、结束后清本地 Visibility 让绑定恢复 Collapsed；`SettingsWindow.Cards` 在
   `CardEditor.IsExpanded` 变化时通过 `CardBodyPanel` 名称找到卡片设置体并调用，不再瞬间显隐。
2. **信息卡省略号误判**：根因是 `TextCanvas.AvailableBlockWidth` 直接使用 `ActualWidth` 判裁剪。窗口是
   `SizeToContent`，文本变长后可能先 OnRender、后 Arrange，此时 `ActualWidth` 还是上一段文本的宽度，
   正常内容被提前加省略号。修复：新增 `_arrangedText/_arrangedWidth`，在 `ArrangeOverride` 记录；
   只有当前文本确实按这个宽度 Arrange 过，才用 ActualWidth 收紧，否则按 `LayoutWidthLimit`（固定宽度/屏宽上限）判。
3. **应用与任务栏图标**：`ApplicationIcon`、`OverlayWindow.Icon`、设置窗 Icon 统一 `MirrorpondHUDLogoDeepYellow.ico`；
   `TrayIcon` 亮色任务栏改用 DeepYellow，暗色任务栏保留白色线稿 `logo-light.ico`。
4. **底栏渐变**：右栏内容区底部加 100px 的 `WindowBg` 不透明度渐变（底部实心、向上透明），下边距 52px 对齐按钮上方；
   `IsHitTestVisible=False`，滚动内容自然淡出，不再被操作栏硬切。
5. **亮色分隔线**：新增 `Divider` 调色板键（暗 `#3A3F42` / 亮 `#E6E6DE`），左右栏 2px 分隔线改用该资源；
   `Theme.xaml` 同步注册，内置主题自检继续通过。
6. **弹窗外描边**：`HudDialogSurface.Wrap` 在 22px 表面外再套 1px 外描边 `OuterLine`（暗 `#5E5E5E` / 亮 `#C8C8C0`），
   2px 呼吸；对话框与取色器同时生效，浮在设置页/桌面上更容易区分。
7. **移除状态符号**：所有 `HudDialog` 的 `BuildBody` 固定使用 `HudDialogIcon.None`，不再绘制“？”“！”以及错误“×”方形标记；
   图标参数保留仅为调用签名兼容。
8. **设置页字体（回答）**：基线是 **Microsoft YaHei UI 13px**；版本号 `Cascadia Mono, Consolas` 10px；
   导航/按钮图标用 Lucide 字体（`Lucide.ttf`），键帽示例用 Reicon。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 退出 0；`dotnet format --verify-no-changes` 通过。
- `--screenshot-settings --settings-light` 与 `MIRRORPOND_SETTINGS_SCROLL=1`：亮色分隔线取样 `#E6E6DE`；
  内容页滚到底时卡片在按钮上方渐隐，不再硬切；卡片折叠动画代码复用分组同一实现。
- `--screenshot-dialog --dialog-light`：22px 圆角、外圈 1px 描边、无“？”/“！”符号；取色器同步。
- 用 `ExtractAssociatedIcon` 读取 `bin/Release/MirrorpondHUD.exe`：32×32 图标为 DeepYellow。
- 真实配置 `--smoke-visible` 后日志不再新增“Arrange 旧宽度”省略号裁剪（旧行是 13:21 之前的预览记录）。

### 风险 / 未验证

- 卡片折叠是 UI 动画，截图只验终态；连点折返与滚动位置手感需真机确认。
- 外描边在 125%/150% DPI 与多屏下的 1px 显示需真机确认；取色器宽高增加 4px 后仍居中。
- DeepYellow 图标在 Windows 深色任务栏的对比度依赖 `logo-light.ico` 分支，需真机看亮/暗任务栏切换。
- 信息卡省略号修复覆盖“先渲染后 Arrange”的时序；若窗口被外部真正压窄，仍会在 Arrange 后按实际宽度省略。

---

## 7. v2.45.6（思源黑体、仅桌面/置顶，未合并 main）

### 背景

微软雅黑随 Windows 分发，应用内嵌/默认使用有版权风险；字体改为思源黑体（SIL OFL 1.1，Noto Sans SC 同源字形）。
行为页原来只有“始终置顶”开关，用户需要“仅桌面”（贴在壁纸上、普通窗口下方）与“置顶”两种明确模式。

### 改动

1. **嵌入思源黑体**：`assets/fonts/NotoSansSC-VF.ttf`（17.7 MB，OFL）作为 Resource 编入；新增 `UiKit.HudFont`
   统一把逻辑名 `Noto Sans SC` / `思源黑体` / `Source Han Sans SC` 解析到 `pack://application:,,,/assets/fonts/#Noto Sans SC`，
   其它字体仍按系统字体解析，失败回退嵌入字体。
2. **默认与迁移**：`StyleSettings.FontFamily` 默认 `Noto Sans SC`；`Settings.Normalize` 把旧默认
   `Microsoft YaHei UI` / `微软雅黑` 迁移为思源黑体（用户显式选择的其它字体保留）；`Theme.xaml` 增加
   `AppFontFamily`，设置页样式、弹窗、卡片回退统一走 `HudFont`；字体下拉首项显示“思源黑体 / Noto Sans SC”。
3. **行为页显示模式**：把“始终置顶”复选框改为“显示模式”下拉，选项“仅桌面 / 置顶”，
   仍以 `Overlay.Topmost` 为单一持久化状态（置顶 = true，仅桌面 = false）；保存后 `ApplyDisplayMode` 生效。
4. **仅桌面实现**：`OverlayWindow.ApplyDisplayMode` 在 false 时 `Topmost=false` 并
   `SetWindowPos(HWND_BOTTOM, SWP_NOMOVE|NOSIZE|NOACTIVATE|NOOWNERZORDER)`；`EnsureTopmost` /
   `RefreshTopmostIfNeeded` 在仅桌面模式下直接返回，防止启动、换卡、命令结束或 2.5s 调度把窗口重新顶上去。
   失败走 `_windowPosFailure` 可见日志。
5. **设置页字体（回答）**：基线字体 `Microsoft YaHei UI` 13px 已改为嵌入 `Noto Sans SC` 13px；
   版本号仍 `Cascadia Mono, Consolas` 10px（不再回退雅黑）；图标为 Lucide，键帽为 Reicon。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 退出 0；`dotnet format --verify-no-changes` 通过。
- `--screenshot-settings` 字体明显切换为思源黑体（设置页与卡片），`--screenshot-cards` 正常。
- 临时 `Overlay.Topmost=false` 运行 `--smoke-visible`：无 `HWND_BOTTOM`/SetWindowPos 失败日志；行为页截图显示“显示模式：仅桌面”。
- 现有配置的 `Microsoft YaHei UI` 在 Normalize 后变成 Noto Sans SC。

### 风险 / 未验证

- NotoSansSC 是可变字体，WPF 只按默认/命名字重实例渲染；极粗/极细字重的视觉需真机确认。
- 字体增加 17.7 MB 安装包/内存映射；若要缩体，可在发布阶段做子集（需另加工具链）。
- “仅桌面”用 HWND_BOTTOM 实现：普通窗口会盖住它，但全屏游戏/桌面壁纸层级切换、多屏下 Z 序需真机确认；
  与 Wallpaper Engine 之类直接改 WorkerW 的软件不保证同一层。
- 切换显示模式后卡片叠层位置不变，只改 Z 序；设置页保存后立即生效，下次启动沿用。

---

## 8. v2.46.0（省略号误裁、富内容置顶、外观包前期，未合并 main）

### 背景

2.45.x 后仍有两个可见回归：信息卡正常内容偶发被省略号截断；切到“仅桌面”后媒体/富内容子窗口仍会跑到普通窗口上方。
同时按外观扩展方案先落地“外观包”骨架，为后续明日方舟 / 终末地武陵等风格减少每次改卡片的成本。

### 改动

1. **省略号误裁根因修复**：`TextCanvas.AvailableBlockWidth` 旧实现会拿 `ActualWidth` 收紧。
   窗口是 `SizeToContent`，文本变长时可能先 OnRender、后 Arrange，`ActualWidth` 还是上一条文本的宽度
   （日志里甚至出现隐藏布局的 `Arrange 1`），正常内容被提前加省略号。
   现改为**只看显式约束**（`FixedWidth` / 工作区上限）：无显式限制时不裁剪，有显式限制才按上限省略；
   删除 `_arrangedText/_arrangedWidth` 旧兜底与临时诊断日志。
2. **仅桌面下富内容置顶**：媒体视频子窗口在 owner 不置顶且没有非置顶锚点时会退回 `HWND_TOP`，
   把它抬到所有普通窗口上方。改为保持 owner 关系并返回，不再强行改 Z 序；`OverlayWindow.ApplyDisplayMode`
   在仅桌面成功后触发 `RaisedTopmost`，让富内容按“卡片不置顶”口径重新摆位。
3. **外观包前期脚手架**：
   - 新增 `AppearancePack`（id/名称/描述/主题 id/chrome 开关）与 `AppearanceCatalog`（内置包目录）、
     `AppearanceRuntime.TryApply`（克隆设置上先套主题文档，再落 chrome 与身份）。
   - `StyleSettings.AppearanceId` 持久化；设置页“外观”新增“外观包”下拉，内置“终末地·墨 / 终末地·纸”，
     选择后套用令牌与 chrome；手动改任一外观字段自动回到“自定义”。
   - 后续新增风格只需登记包（主题文档 + chrome），卡片渲染代码不变；导入 `.mppack`、settings.xaml 配方
     与外部包校验留到下一阶段。
4. **版本**：`2.46.0`。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 退出 0；`dotnet format --verify-no-changes` 通过。
- 真实 `--smoke-visible` 不再新增“超过可用宽”日志；信息卡/指标卡在用户配置下正常显示。
- 临时 `Overlay.Topmost=false` 的仅桌面路径无 `HWND_BOTTOM`/`SetWindowPos` 失败；视频子窗口回退逻辑改为不抢普通窗口层级。
- 外观页截图显示“外观包”下拉与“终末地·墨 / 纸”两项；切换后 `AppearanceId` 写入设置副本，保存生效。

### 风险 / 未验证

- 省略号修复后，若窗口确实被外部压窄且没有显式 FixedWidth，文字可能溢出窗口而不是显示“…”；
  这是用“不误裁”换“极端情况下可能溢出”，需真机确认卡片窗口能按内容增长。
- 富内容 z 序修复只覆盖视频子窗口；DropStation 拖拽浮层、系统弹窗等其它顶层窗口未纳入。
- 外观包目前是代码登记的内置目录，尚不支持外部 `.mppack`、settings.xaml 配方与卡片按 Kind 的 chrome 配方；
  这些是下一阶段工作。

---

## 9. v2.46.1（设置页外观包 + recipe 层，未合并 main）

### 背景

卡片已有“外观包”，但设置页仍是固定的 Endfield 调色板与 22px 圆角：`SettingsTheme` 写死一套 palette，
`SettingsWindow.xaml` 的窗口圆角、220px 导航、导航模板、分组标题和按钮模板都是硬编码。本轮把设置页外观
做成独立包，并落一个可替换的 recipe 层，默认 Endfield 观感不变。

### 改动

1. **设置页外观包模型**：`SettingsAppearancePack`（id/名称/字体/窗口与卡片圆角/导航宽/导航项高与圆角/
   竖条宽/分隔线/按钮圆角/recipe 键/dark+light 颜色覆盖）。
   `SettingsAppearanceCatalog` 内置两套：
   - `endfield`：现有 22px 圆角、220px 导航、信号黄基线；
   - `arknights`：4px 硬边、210px 窄导航、琥珀强调、方形选中块与粗分组标题。
2. **调色板运行时**：`SettingsTheme.Apply` 增加包的颜色覆盖；只覆盖包声明的键，其余回退 Endfield 基线，
   非法颜色 Warn 后回退。`Behavior.SettingsAppearanceId` 持久化，默认 `endfield`。
3. **几何令牌化**：`Theme.xaml` 新增 `SettingsWindowRadius / InnerRadius / CardRadius /
   NavItemRadius / PrimaryButtonRadius / NavWidth / NavItemHeight / NavBarWidth / DividerThickness /
   DividerMargin`，`SettingsWindow.xaml` 改用 `DynamicResource`；`SettingsAppearanceRuntime` 在切换时写入资源。
   首次实现踩过 `ColumnDefinition.Width` 需要 `GridLength` 而非 double 的坑，已用 `GridLength` 资源修正。
4. **recipe 层**：
   - `SettingsNavItemArknights`：硬边导航模板，保留 `Fill / Bar / HoverFill` 名称，SettingsMotion 过渡仍可用；
   - `SectionTitleArknights`：粗体、琥珀、方形标题配方；
   - `PrimaryButton` 的圆角改由 `SettingsPrimaryButtonRadius` 控制（Arknights=0）；
   - 切回 Endfield 时导航样式落回窗口默认 `SettingsNavItem`，不会残留上一个模板。
5. **UI 与切换**：外观页新增“设置页外观”下拉；选择后立即改资源并标记待保存，明暗切换按当前包的
   dark/light palette 重新应用；`AppFontFamily` 同步当前包字体。
6. **默认观感**：Endfield 包的令牌与默认值完全等于原 22px/220px/3px 基线，默认启动不发生布局变化。

### 验证

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated` 退出 0；`dotnet format --verify-no-changes` 通过。
- 默认 Endfield：`--screenshot-settings` 正常，尺寸/圆角/导航与 2.46.0 一致。
- Arknights：临时把 `Behavior.SettingsAppearanceId=arknights` 后截图，确认 4px 窗口硬边、210px 导航、
  琥珀强调、方形选中块、粗分组标题、0px 主按钮圆角全部生效；切回 Endfield 不残留 Arknights 导航模板。
- 运行时验证曾因主输出被用户实例锁定，使用独立 `bin/Check` 输出 + 临时互斥体后缀完成，验证后已还原测试 hook 并清理输出。

### 风险 / 未验证

- 当前只有 `endfield` / `arknights` 两套；recipe 只覆盖导航项、分组标题、按钮圆角、卡片/窗口半径，
  还没有把每个控件都配方化。
- 外部 `.mppack` / 用户 `settings.xaml` 未接入（出于 XAML 代码执行安全考虑，建议只允许数据 + recipe id）。
- 设置页与卡片外观仍是两个独立选择（`Behavior.SettingsAppearanceId` / `Style.AppearanceId`），
  可能出现“设置页是明日方舟、卡片是终末地”的组合；后续可用一个外层“主题组合”约束。
- 真机需看 125%/150%/175% DPI 下 4px 硬边、1px 分隔线和导航宽度。

---

## 10. v2.46.2（卡片轮廓三选项 + 强调条，未合并 main）

### 背景

用户提供了三张深度终末地卡片构想（切角、直角、圆角）。三套设计共享底板 / 纹理 / 内容，差异集中在
**外轮廓、1px 描边、左侧信号黄强调条**；因此不复制三套卡片布局，而是把差异抽成两个选项。

### 改动

1. **CardShape 三选项**：`EndfieldStyleSettings.CardShape`（默认 `RoundAngle`，保持旧观感）：
   - `CutAngle`：右上 / 右下 45° 切角，切角 = `clamp(卡高 7%, 8, 28)`；
   - `RightAngle`：四角方正；
   - `RoundAngle`：沿用 `Overlay.CornerRadius` 全圆角。
   `Settings.NormalizeCardShape` 兼容 cut/right/round 与中文值，未知值回退圆角。
2. **统一轮廓裁切 + 描边**：`OverlaySurface` 不再让各层各画圆角，改由 `_root.Clip` 按 `CardShapeGeometry.Build`
   裁切；新增 `CardFrame` 画 1px 轮廓（内缩 0.5px，避免半像素被裁）。默认“圆角 + 无强调条”隐藏描边，
   保持旧观感；切角/直角或开启强调条时才显示。
3. **左侧强调条**：`EndfieldStyleSettings.AccentBar`，3px 信号黄竖条，放在纹理之上、文字之下，随轮廓裁切。
4. **设置入口**：外观 → 终末地视觉新增“卡片轮廓（切角/直角/圆角）”下拉与“左侧强调条”复选框；
   `LoadEndfieldUi/ReadEndfieldUi` 持久化；卡片外观包 `AppearanceRuntime` 复制新字段，避免套包时丢配置。
5. **自检**：`Settings.NormalizeCardShape` 三值 + 未知值回退断言并入配置域。

### 验证

- `--screenshot-cards` 分别以 CutAngle / RightAngle / RoundAngle + AccentBar=true 出图：
  切角卡右上/右下斜边、直角卡方正、圆角卡沿用圆角；左侧黄条、1px 轮廓、纹理和内容裁切均正常。
- 默认 RoundAngle + AccentBar=false：不新增描边，卡片观感与 2.46.1 一致。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；`dotnet format` 通过。
- 三张 SVG 仅作设计参照，未提交（保持未跟踪）。

### 风险 / 未验证

- 本轮只实现三套设计的**轮廓/描边/强调条**；设计稿中的标题排版、纹理浓度、媒体四角记号等仍由现有
  卡片/主题令牌控制，未逐像素复刻。
- 切角卡片的 1px 轮廓与阴影在 125%/150%/175% DPI 下需真机确认；切角处鼠标命中仍是矩形（视觉裁切不影响 hit test）。
- 强调条默认关闭；要匹配设计稿需在设置中开启，三套设计也可分别搭配。

---

## 11. v2.46.3（信息卡宽度塌陷，未合并 main）

### 背景

启动动画结束后，首张信息卡（系统信息）只剩一条 29 DIP 宽的细缝：每行只看得见第一个图标，
其余内容被卡片轮廓硬切；日志里没有任何裁剪告警，像是"卡片自己长不大"。

### 根因

`OverlayIntro.Finish()` 用 `SetLayoutText(null)` 把布局文本设回"跟随显示内容"，
但 `OverlaySurface.SetLayoutText` 把它送进 `NormalizeNewlines`，null 被规范化成空串；
空串不是 null，`TextCanvas.MeasureOverride` 的 `_layoutText ?? _text` 一直取空串：

- 测量按空文本算 → 宽 1 DIP，窗口（SizeToContent）只有 `1 + 左右内边距 27.6 ≈ 29` DIP；
- 高度仍由 `CountLines(_text)` 保持 2 行，所以**只有宽度塌了**，肉眼像"细条卡"；
- `OnRender` 照旧画完整文本，超出的部分被 `_root.Clip` 硬切；
- 2.46.0 起 `AvailableBlockWidth` 只看显式约束（固定宽度 / 工作区上限），两者都远大于文本，
  于是 `clipped=false`：不画省略号、不写日志，缺陷一直静默。

"只增不减"的 `_stableWidth` 救不回来（测出来永远是 1），`ResetStableSize` 也不清布局文本，
所以整场会话都停在 29 DIP；只有被启动动画选中的那张卡（`FirstLiveCard`）会坏，
时钟 / 按键卡因此看起来正常。

### 改动

1. **根因修复**：`OverlaySurface.SetLayoutText` 把 null 与空串统一还原成 null（跟随显示内容）；
   `TextCanvas.MeasureOverride` 用 `string.IsNullOrEmpty(_layoutText) ? _text : _layoutText` 兜底。
2. **溢出可见**（AGENTS §5）：`TextCanvas.DrawContent` 把窗口实际宽度（`RenderSize.Width`）也算进
   可用宽度，真溢出时按省略号裁剪并写 30s 节流的 `Log.Warn`。为避免 2.46.0 修过的
   "SizeToContent 先渲染、后布局"误裁，新增 `OverflowsWindow` 与"同一组尺寸连续两帧才算落定"判定：
   落定前既不裁也不报。
3. **回归断言**：自检文本布局域新增"布局文本回落"（Surface 级、真实字体路径，
   `SetLayoutText(null)` 后 `LayoutText` 必须为 null；空布局文本不得让 `DesiredSize` 塌陷）。
   另在本地单测（`tests/` 不入库）补 `TextCanvasLayoutTests`：宽度不塌陷、null 回落、
   `OverflowsWindow` 边界（未布局 / 亚像素容差 / 窗口更宽）。

### 验证

- `dotnet build -c Release` 0 警告 0 错误；`dotnet format --verify-no-changes` 无差异；
- `--selftest --isolated` 退出码 0，`文本布局: OK（… 布局文本回落）`；
- 本地单测 19 项全通过；
- 端到端：启动后系统信息卡窗口 **29×59 → 279×59**，图标 / 数值 / 单位完整显示，右边缘与其它卡对齐。

### 风险 / 未验证

- 窗口宽度这一档依赖"连续两帧同尺寸"才裁；静态内容只渲染一帧时不会补画省略号
  （下一次布局变化即触发），因此该路径只保证日志可见，不保证第一帧就画省略号。
- 未在 125%/150%/175% DPI 下复测省略号宽度；裁剪判定全部用 DIP，理论不受缩放影响。

---

## 12. v2.46.4（边缘条/角处理/滚动条/轮次角括号，未合并 main）

### 背景

三套卡片设计落地后，边缘条仍是固定 3px、固定左侧、固定强调色，且圆角/切角会切到边缘条一侧；
卡片轮廓设置也与原版圆角滑块重复。用户要求：边缘条粗细/颜色可调、随对齐换边、有边缘条的一侧保持直角；
删除独立轮廓项，改为“背景”组的“角处理（圆角/切角）+ 原圆角滑块”；并把 AI 对话卡片设计稿里的
窄方滚动条与“区分每轮对话”的长横短竖角括号做成所有卡片共用的选项。

### 改动

1. **边缘条移入 Style/背景组**：`Style.EdgeBar / EdgeBarWidth(1–10) / EdgeBarColor`；
   删除 `EndfieldStyleSettings.CardShape/AccentBar` 与对应 UI。
2. **跟随对齐换边**：`OverlaySurface` 按 `_resolvedCardAlign`（Auto 按屏幕位置）决定左/右；
   卡片右对齐时边缘条在右，其余在左；`SetResolvedCardAlignment` 变化时同步换边并重算裁切。
3. **边缘侧直角**：`CardShapeGeometry.Build` 接收 `edgeBar/barRight`：
   圆角时边缘侧半径强制 0；切角时只切非边缘侧，边缘侧保持直角。1px 轮廓 `CardFrame` 同步。
4. **角处理**：`Style.CornerStyle`（Round/Cut），设置页“背景”组新增“角处理”下拉；
   大小继续用原 `Overlay.CornerRadius` 滑块；删除“卡片轮廓”独立项。
5. **AI 对话滚动条**：解析设计稿的 5.8px 方头、#808080 轨道 / #666 滑块；实现 `CliScrollBars.Mode="Chat"`：
   6px 方头、无内缩、右侧中性灰轨道，滑块仍用主题色；全局应用，所有卡片 ScrollViewer 同步。
6. **角括号**：
   - `CornerBrackets.ChatStyle`：长横 26 / 短竖 9，替代默认 13/13 等臂；状态与媒体角括号同步；
   - `CliEntryPanel.OnRender`：每轮 AI 对话/命令记录面板绘制同样的长横短竖括号，区分轮次。
7. **设置入口**：背景组含“角处理”、边缘条开关/粗细/颜色；终末地视觉含“滚动条/角括号”两套下拉。
8. **自检**：角处理归一化断言更新为 Round/Cut；滚动条/角括号枚举归一化。

### 验证

- 右对齐 + 切角 + 6px 橙色边缘条：截图确认边缘条在右、右侧直角、左侧切角；
  左对齐 + 5px 强调色边缘条：边缘条在左、左侧直角、右侧切角。
- `MIRRORPOND_CLI_DEMO=1` 截图：CMD / AI 对话内部滚动条变为 6px 方条；每轮记录出现长横短竖角括号。
- 默认 Round + EdgeBar=false：无新增轮廓，观感与 2.46.3 一致。
- `dotnet build -c Release` 0/0；`--selftest --isolated` 0；`dotnet format` 通过。

### 风险 / 未验证

- 设计稿的滚动条轨道 #808080 / 滑块 #666 被换算成主题色 + 中性灰轨道，未逐像素复刻；
  角括号 112/28 的长短比例压缩为 26/9，按卡片尺寸近似。
- `CliScrollBars.Mode` 是全局单值；不同卡片若想各自不同滚动条，需要下一步改成按样式实例。
- 每轮角括号在 `CliEntryPanel` 的渲染层绘制，滚动时随面板滚动；与设计稿的四角外扩位置略有差异。
- 切角处鼠标命中仍是矩形；125%/150%/175% DPI 的外廓与 1px 线需真机确认。

---

## 13. v2.46.6（歌词卡，未合并 main）

### 背景

按 [`lyrics-research.md`](../research/lyrics-research-歌词获取方案.md) 落地首版歌词卡：SMTC 识别播放会话、外推播放时钟，
本地 LRC 优先、LRCLIB 回退；在线音源专用接口与逐字加密格式不做内置。

### 改动

1. **TFM 升到 `net8.0-windows10.0.19041.0`**：使用 SDK 自带 WinRT 投影访问
   `Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager`，仍无 NuGet 依赖；
   代价是产物增加 `Microsoft.Windows.SDK.NET.dll` / `WinRT.Runtime.dll`（约 25 MB）。
2. **播放时钟**：`GetTimelineProperties().Position` 是约 6 秒一跳的快照；卡片在 Playing 时用
   `Position + (now - LastUpdatedTime)` 外推，暂停时用快照，避免歌词卡在两次快照间停顿。
3. **歌词来源**：`Auto` 先读设置的本地 `.lrc`，否则请求 LRCLIB `/api/get`；`Local` / `Lrclib` 可强制。
   LRC 解析兼容一行多时间戳、10ms/1ms、乱序、`[offset:]`，增强 LRC 的逐字标签降级为整行。
4. **卡片 UI**：曲名/艺人、当前行、下一行、进度与时间、状态行；SMTC/LRCLIB 失败进状态行与日志，
   不抛到卡片。设置区块提供来源、LRC 路径、偏移。
5. **插件工程**：`src/Plugins/Lyrics`，manifest `builtin.lyrics`，宿主以普通运行时插件加载；
   新增 `Icons.Play` 入口与 `builtin.lyrics` 的 BundledCardPluginFile。

### 验证

- `dotnet build -c Release` 0/0；`--selftest --isolated` 0；8 个插件加载成功（含 lyrics）。
- LRC 解析自检（多时间戳/排序）通过；无播放会话时截图显示“未检测到正在播放”，不崩溃。
- 未在真实播放器播放中验证歌词跟随（本机截图时无 SMTC 会话）。

### 风险 / 未验证

- TFM 升到 Windows 10 19041 后，旧系统不再受支持；WinRT 投影使安装包明显变大。
- LRCLIB 限流/版权与歌词数据许可需用户自行判断；默认不接入网易云/QQ 等逆向接口。
- 本地 LRC 目前需要手动指定路径，未按媒体文件名自动匹配；逐字歌词只做行级降级。
- SMTC 的 Position 外推在不同播放器上可能有偏差，需要真机长时间听歌校准。

---

## 14. v2.46.7（明日方舟账号状态卡，未合并 main）

### 背景

按 [`arknights-account-data-research.md`](../research/arknights-account-明日方舟账号数据.md) 做方舟账号状态卡：
只读、用户自带森空岛凭据、不实现签到/战斗/抽卡等写接口。

### 改动

1. **SklandClient**：`cred + salt` → V2 签名请求 `/api/v1/game/player/binding` 自动找 UID；
   V1 签名请求 `/api/v1/game/player/info?uid=`，只发 GET。
2. **卡片 UI**：昵称、等级、UID、理智与回满时间、干员数、六星数；每 5 分钟刷新；
   未配置/网络失败/业务错误都进状态行与日志。
3. **设置区块**：cred、salt、UID 与“自动获取 UID”；凭据写入 `CardSettings.Extras["account"]`。
4. **插件工程**：`src/Plugins/Account`，manifest `builtin.account`，宿主打包与插件加载同歌词卡。
5. **自检**：`AccountSnapshot.Parse` 用内置玩家快照断言昵称/等级/干员数/六星数；不触网。

### 验证

- `dotnet build -c Release` 0/0；`--selftest --isolated` 0；8 个插件全部加载。
- 未配置凭据时账号卡截图正常（等待森空岛数据），不崩溃。
- **未用真实账号验证** binding/player.info 的签名、UA、dId/vName 与字段结构；接口可能随版本漂移。

### 风险 / 未验证

- 凭据目前明文存在 `settings.json`（符合“本地只读工具”的方向，但没有 DPAPI/钥匙串加密）；
  共享配置文件会泄露 cred/salt。
- 只实现 binding + player/info；没有扫码登录、cred refresh、抽卡归档/出率统计。
- 森空岛签名/UA 是公开资料实现，存在风控与接口变更风险；不做任何写操作或托管服务。
- 自动 UID 是递归找第一个 `uid`，可能命中账号 UID 而非角色 UID；建议用户手动确认。

---

## 15. v2.46.8（歌词时钟/设置易用性/滚动条修正，未合并 main）

### 背景

用户实测网易云循环播放《I Really Want to Stay at Your House》：歌词永远停在最后一句、时间错误；
部分歌曲无法解析；两卡设置对普通玩家不够易懂；窄方条滚动条的轨道/滑块颜色反了，滑块偏在左侧。

### 根因

- 网易云 SMTC 的时间轴全部报 0：`Position/StartTime/EndTime/MinSeekTime` 为 0，
  `LastUpdatedTime=1601-01-01`，`PlaybackStatus=Playing`。
  旧逻辑只排除 `DateTimeOffset.MinValue`，于是把 1601 年当合法锚点，外推出
  **13,439,050,847 秒**，行索引必然落在最后一句，时间显示也随之错误。
- 窄方条模板的轨道使用深色、滑块使用主题亮色，且轨道右对齐、Thumb 默认靠左，导致颜色反、位置偏。

### 改动

1. **时间轴有效性判定**：`Position>0 || EndTime>StartTime || LastUpdatedTime.Year>=2000` 才算有效；
   网易云这类全 0 会话改走“播放状态 + 本地经过时间”的兜底时钟。
2. **兜底时钟**：首次见 Playing 从 0 开始累计，暂停冻结，恢复继续，切歌重置；
   `duration` 取 LRCLIB `duration`，本地 LRC 取最后一行 +4 秒；时间显示不再固定 0:00 / 0:00。
3. **歌词解析兜底**：LRCLIB `syncedLyrics` 为空时用 `plainLyrics` 按每行 4 秒估算，
   状态行明确标注“无时间轴 · 按 4 秒估算”；增强 LRC 逐字标签继续降级为行级。
4. **设置易用性**：
   - 歌词：来源改为“自动（推荐）/只用本地/只从网络”，本地歌词、时间偏移带玩家可读提示；
   - 账号：说明“只读、不是手机号密码、只存本机”，字段改为“登录凭据/凭据密钥/角色 UID”，
     增加“自动识别/测试连接”，提示如何取凭据。
5. **窄方滚动条**：轨道改用较亮的 `ScrollbarHot`，滑块用较暗的 `Scrollbar`；轨道与 Thumb 都
   6px 居中，滑块不再偏左。

### 验证

- 真实网易云会话：修复前 position=13,439,050,847、index=53；修复后兜底 position=3.1、index=0，
  即约 3 秒落在第一句（`[00:01.46]`），不再永远最后一句。
- `--screenshot-cards`：窄方条为浅色轨道 + 深色滑块，滑块与轨道同宽居中；每轮角括号竖线更长。
- `dotnet build -c Release` 0/0；`--selftest --isolated` 0；8 个插件加载。
- 账号卡测试连接/自动识别已接入，但无真实凭据，未验证森空岛返回。

### 风险 / 未验证

- 兜底时钟从“卡片开始观察”计 0；中途打开卡片或用户拖动进度条后无法知道真实位置，会从当前观察点继续。
- 用户切歌/暂停/恢复能重置或冻结，但无法感知 seek；需要后续寻找播放器可用的位置补偿接口。
- 账号凭据仍明文存 `settings.json`；森空岛签名/UA 未真实账号验证。

---

## 16. v2.47.0（歌词粒子聚字 / 进度条模块化与颜色，未合并 main）

### 背景

- 歌词卡换行只有纯文字切换，信息 / 文本卡已有的「粒子聚字」在歌词里完全缺失。
- 媒体卡与中转站的进度条走 `CardStatus`（内含分段条与 3px 连续条两套），歌词卡却自己拼了一条
  3px `Border`：不响应「分段进度」开关、没有颜色令牌，改一次外观要改两处代码。
- 歌词时长用 `TimeSpan.ToString("m\\:ss")`，超过一小时的歌会丢掉小时位（显示 0:xx）；
  媒体卡另有一份支持小时的 `Clock()`，两套口径不一致。

### 改动

1. **共用进度条 `CardProgressBar`（UiKit）**：分段的直角块与 3px 连续条收进同一个控件，
   提供 `Value` / `ApplyStyle` / `TrackBrush` / `FillBrush`；`CardStatus` 与歌词卡都改用它，
   中转站经 `CardStatus` 自动受益。
2. **进度条颜色进设置**：新增 `Style.Progress` 与 `ThemeTokens.Progress / ProgressExplicit`。
   外观页「装饰 → 进度条颜色」可填 `#RRGGBB` / `#AARRGGBB`，留空 = 跟随强调色；
   显式指定后成功 / 错误状态也使用该色（旧行为是成功绿 / 失败红）。
3. **歌词粒子聚字**：新增 UiKit `CardParticleText`，沿用信息卡粒子层的观感参数
   （方块粒子、alpha 232、指数逼近无惯性、30fps 收敛即停）。歌词卡在**当前歌词**换行时，
   粒子从上一句的字形位置收拢到新句字形，收敛后瞬时切回普通文字；标题、时间、进度不参与。
4. **歌词卡设置新增「换行时粒子聚字」**（默认开，独立于全局「文字动效」）；
   开启「减少动效」时不播放；前奏占位符不参与，换歌清空粒子池（新歌第一句静态，与宿主首池一致）。
5. **时长读数统一 `CardFormat.Clock`**：媒体卡与歌词卡共用，超过一小时保留小时位。

### 验证

- 粒子探针（临时工程）：首帧粒子位于上一句「I Really Want to Stay at Your House」字形，
  第二帧向新句「下一句歌词粒子聚字」收拢，约 1.5 秒内 `Settled` 并停止；采样目标点图与文字轮廓一致。
- `--screenshot-cards`：歌词卡已显示 28 段直角进度条（原先固定 3px 连续条）。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；8 个插件加载。
- 纯逻辑测试 26/26（进程内 TestRunner；新增时长格式、进度条颜色归一化与令牌解析断言）。

### 风险 / 未验证

- 聚字每行约 0.2 秒，粒子数量取 `TextParticleCount`（上限 1600）；极长歌词行的采样点会更多，但按面积降采样。
- 粒子层不做逐字符遮罩：动画期间整行隐藏，收敛后恢复，因此不会出现“半行缺字”，但换行瞬间文字会整体让位给粒子。
- `Style.Progress` 暂未写入 `.mptheme`（与 `EdgeBarColor` 同属设置级颜色），导入 / 导出主题不携带该色。
- 本机截图时无 SMTC 播放会话，歌词卡真实换行效果依赖粒子探针与真机播放验证。

---

## 17. v2.48.0（歌词第二批 / 粒子就近聚集与拆模块 / 森空岛扫码登录）

### 背景

- 歌词粒子聚字在换句时复用上一句的粒子位置：短句换行会先散成上一整行再飞回来，用户要求“就近聚集”。
- `docs/lyrics-card-review.md` 第二批：P0-3 取词阻塞时钟、P0-5 SMTC 无退避、P0-6 LRCLIB 状态码、P0-7 本地 LRC 不支持 GBK。
- 账号卡要求用户从浏览器请求头里找 `cred` / `salt`，对普通玩家不可行。

### 改动

1. **粒子就近聚集**：换句时每个粒子在**自己的目标字形附近**随机生成（半径随字号 6–34 DIP），再向目标收拢；
   不再复用上一句位置。首池仍然直接落位、不做位移动画。
2. **粒子拆模块**：`ParticleField`（位置 / 收敛 / 绘制）、`ParticleTextSampler`（文字采样 / 位图缓存）、
   `CardParticleText`（视图与可见性）三层；宿主信息卡以后可复用同一套运动场。
3. **P0-3 取词不阻塞**：`Tick` 只做时钟与渲染，取词改为独立任务，代次号校验晚归结果；
   换歌立即清空旧行，不再等待 HTTP。
4. **P0-5 SMTC 退避**：失败用 `LogThrottle`（30s）记录“失败 / 恢复”；重试间隔 2s→5s→10s；
   单次属性 / 时间轴读取失败不再清空 `SessionManager`。
5. **P0-6 LRCLIB 状态码**：404 → “无歌词”（Info，不重试）；429 → 读 `Retry-After` 退避；
   5xx / 网络异常 → 5s→15s→60s 重试，最多 3 次。
6. **P0-7 本地 LRC 编码**：新增 `LrcFile`，先看 BOM，再严格 UTF-8，失败回退 GB18030（`MultiByteToWideChar(936)`，零依赖）。
7. **森空岛扫码登录**：账号卡设置新增「扫码登录」。零依赖二维码（固定 Version 4 / ECC L / mask 0）显示官方
   `hypergryph://scan_login` 链接，轮询确认后走
   `token_by_scan_code → oauth2 grant → generate_cred_by_code`，自动把 `cred` 与 `token`（即 salt）回填到卡片设置。
8. **附带修复**：标题改为每 tick 按当前会话重设，播放器恢复后不再停在「歌词 · 无播放会话」。

### 验证

- 二维码矩阵与 Python `qrcode`（version=4、ECC L、mask 0）逐位一致；`gen_scan/login` 实测返回 scanId/scanUrl；
  未扫码时 `scan_status` 返回 100；`generate_cred_by_code` 传无效 code 返回 `10002 鹰角授权Code无效`
  （证明网页端对该接口免签名）。
- 粒子探针：长句之后接「短句」，首帧粒子只出现在短句字形附近，不再铺满整行。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；纯逻辑测试 26/26；格式检查通过。

### 风险 / 未验证

- 扫码登录**未用真实账号完成端到端**（需要手机扫码）；`token_by_scan_code` / grant 字段按公开实现与网页脚本，
  服务端改版需要跟进。
- 二维码固定 v4-L，内容必须 1–78 字节；当前 `scanUrl` 约 63 字节。若官方把 scanUrl 加长会抛错并提示。
- 凭据仍明文存 `settings.json`；扫码只是省去“找请求头”，没有改变存储方式。
- SMTC 兜底时钟仍无法感知 seek；本轮只修第二批，P0-8/9/10 与 P1 未做。

## 18. 并行审阅方法与 tests 入库（2026-11-14）

### 改动

1. **tests 入库**：`tests/` 移出 `.gitignore`，8 个源码 `.cs` + 2 个 csproj + README 入库；`TestRunner` 先验 26/26 通过（`0580a9f`）。
2. **并行审阅工作法**：`docs/superpowers/specs/2026-11-14-parallel-review-method-design.md` + 实施计划 + `AGENTS.md` §13 引用；三道收口（写域/审阅/串行门禁）与 finding 结果信封（`673d461`）。
3. **并行审阅报告**：3 个只读 Worker + 交叉复核 + 误报率抽样，产出 `docs/review/2026-11-14-parallel-review.md`，0 P0 / 0 P1 / 8 P2 / 12 P3（`59fdefa`）。

### 验证

- `dotnet run --project tests\TestRunner\TestRunner.csproj -c Release` = 26/26，退出 0。
- 必查清单 7 项全覆盖；空 catch 棘轮实跑 31/31 通过；`catch { return X; }` 实测 36 处未进门禁（P2 W2-01/W2-03）。

### 风险 / 未验证

- 报告为静态审阅，未 build、未跑 `--selftest`/`--smoke`。
- `tests/` 入库带来测试期 xunit 依赖（生产仍零 NuGet）。

---

## 18. v2.48.1（账号 401 / 卡片独立版本 / 歌词第三批 / 粒子审阅修复 / 文档整理，未推送）

### 账号卡 401

- 根因：`/api/v1/game/player/info` 已要求 **V2 签名**，旧实现仍用 V1 `MD5(path+query+ts+salt)`，稳定返回 HTTP 401 / `code 10000`。
- 修复：binding 与 player/info 统一 V2；GET 带参时签名 body 使用**去掉前导 `?` 的 query**（`uid=...`）。
  用真实凭据复测：binding 正常，player/info `code=0`。

### 卡片独立版本

- 每张卡的 `manifest.version` 从 `1.0.0` 开始独立维护，不再跟随宿主版本。
- 新增 `manifest.appVersion`：本次构建匹配的宿主版本，由 `tools/write-manifests.ps1` 从 `$(Version)` 写入。
- 加载器读取并在启动日志输出 `卡片版本 / appVersion`；CI 校验卡片版本为 `x.y.z` 且 `appVersion` 等于宿主版本。
- 自检从“manifest.version == 宿主”改为同一规则，并覆盖 8 张内置卡。

### 歌词第三批（docs/review/lyrics-card-review.md）

- P0-8：`NeedsMouseInput=false`，纯展示卡不再挡住桌面点击。
- P0-9：接入 `CardMeta` 面包屑与系统页脚（新增 `SetMeta` / `UpdateContent`）。
- P0-10：底栏改为 `Auto + *` 两列，长时间 / 错误文案不再压到时间上。
- P1-5：无时间轴歌词默认**静态显示**，按 4 秒假同步改为卡片内显式开关。

### 粒子聚字审阅修复（docs/review/2026-11-14-lyrics-particle.md）

- P0-1：采样位图 `Render` 前 `Clear()`，`Reset()` 同时清采样器；连续换句不再混入历史歌词重影
  （探针实测幽灵点从 28–47% 降到 0）。
- P1-1：`FormattedText` 跟随卡片的 `TextFormattingMode.Display`，收敛后文字不再横向跳 3.6 DIP（残余 0.4 DIP 为取整）。
- P2-1：覆盖 `OnVisibilityChanged`，隐藏时停 SMTC 定时器与粒子；await 后复检 `_disposed` / `IsVisible`。
- P2-2：采样位图缓存键加入 DPI scale，跨 DPI 不再复用旧位图。
- P2-3：候选点 List 复用，普通行分配从 ~70KB 降到 ~5KB。

### 文档与仓库整理

- `docs/` 按 `guides / research / review / history / assets` 归档，新增 `docs/README.md` 索引；
  插件指南移入 `docs/guides/`，Markdown 链接批量修正。
- 根目录移除一次性审阅截图与 `samples/` 示例工程（本地保留，已忽略）。
- README 精简到一页内，只保留功能、下载、快捷键、配置、编译、限制与文档入口。
- v2.48.0 Release 补英文说明（发布说明双语）。

### 验证

- `dotnet build -c Release` 0/0；`--selftest --isolated` 0；真实凭据 binding/player.info 均成功。
- 粒子探针：6 句连续采样幽灵点 0；格式化模式差异 -0.4 DIP；普通行分配 ~5KB。

---

## 19. v2.48.2（歌词空白热修 / 剩余评审项 / 边缘条擦入 / Apache 2.0，未推送）

### 歌词卡空白（热修）

- 根因：P0-10 把底栏改成两列时，`_time` / `_status` 在列定义前后各被加入同一个 `Grid` 一次，
  WPF 抛“指定的 Visual 已经是另一个 Visual 的子级”，`CreateContent` 整体失败，卡片只剩底板与边缘条。
- 修复：删除列定义前的旧 `Children.Add`；`--screenshot-cards` 已恢复标题 / 当前行 / 进度 / 页脚。
- 教训：富内容视图构造失败会被宿主兜成空卡，日志里只有一条 Warn；改布局时要看实际截图。

### 剩余歌词评审项

- P1-1：LRCLIB 精确 `/api/get` 404 时退回 `/api/search`，先取带时间轴的条目，再退纯文本 / 纯音乐。
- P1-6：外推时钟改用 `Stopwatch` 单调推进；SMTC 报告位置变化才重置锚点，NTP / 睡眠唤醒不再甩飞。
- P1-9：识别 LRCLIB `instrumental`，显示“♪ 纯音乐”，不落到“暂无歌词”。
- P2-2：`Validate` 检查本地 LRC 是否存在、扩展名与偏移范围。
- P2-3：自检补 offset 方向、CRLF、冒号时间戳、增强标签、无时间轴 warning、GBK。
- P2-4：UA 版本从程序集读取，不再写死 2.46.6。
- 仍未做：P1-2 磁盘缓存、P1-3 翻译、P1-4 逐字、P1-7 自适应 timeline、P1-8 SMTC 事件、P2-7 就地换肤。

### 边缘条擦入出场（可选）

- 新增 `Style.EdgeBarWipe`：外观 → 卡片 → 边缘条下的“擦入出场”，仅在边缘条开启时可用。
- 参考 `samples/EndfieldCardStackWeb` 的 wipe：从边缘条一侧用`RectangleGeometry.Clip` 把内容擦出来，
  280ms ease-out，不缩放、不淡入；不做严格多卡错峰，按实际单卡尺寸退化。
- 截图 / 自检 / 减少动效 / Off 档仍然一票否决；`Surface.ActualWidth` 未布局时回退普通淡入。

### 许可证：MIT → Apache 2.0

- 评估：项目无 GPL/AGPL 依赖；Lucide 为 ISC、ReiconFont / Noto Sans SC 为 SIL OFL 1.1，均可与 Apache 2.0 共存分发。
- 修改：`LICENSE` 换成 Apache 2.0 全文，新增 `NOTICE`（版权 + 第三方字体归属），
  README 徽章 / 许可证段与 `THIRD-PARTY-NOTICES.md` 同步；各文件不强制加头部声明。
- 影响：Apache 2.0 含显式专利授权与商标限制；再分发需保留 `LICENSE` / `NOTICE` 与第三方许可证。

### 版本

- 宿主 2.48.2；歌词卡与账号卡各升 **1.0.1**（独立卡片版本），`appVersion=2.48.2`。

### 验证

- `dotnet build -c Release` 0/0；`--selftest --isolated` 0；纯逻辑测试 26/26；`dotnet format` 通过；空 catch 棘轮通过。
- 歌词卡截图恢复内容；日志显示卡片 `1.0.1（app=2.48.2）`。

---

## 20. v2.49.0（歌词粒子连续聚字 / 信息卡刷新冻结 / 终末地账号块，未推送）

### 歌词粒子：上一句化成粒子，就近聚成下一句

- 旧实现每次换句都在**新目标字形附近**重新随机撒点：上一句瞬间消失，下一句先散开再收拢，
  粒子分布与上一句无关。`ParticleField.ScatterAround` 是根因。
- 新实现：换句只改目标点，粒子保留上一句收敛后的位置；`SetTargets(nearest:true)` 把粒子槽位与
  目标点各自按 x 排序后顺序配对（参考 `samples/ParticleToText` 打开「就近」后的近似最近邻），
  每颗粒子飞最短路径。换句瞬间粒子正好覆盖上一句笔画，随后整片收拢成下一句。
- 长句换短句时不立刻裁掉尾部粒子：粒子数取 `max(旧粒子数, 新目标数)`，多出的粒子重复落点，
  收敛后随文字隐藏；短句换长句时新粒子贴着上一句已有粒子补出，不从 `(0,0)` 凭空冒出。
- 首池仍直接落位、不播位移动画；换歌 `Reset()` 清空粒子池与采样缓存。

### 信息卡：粒子播放期间冻结数据

- 高性能指标卡 120ms 刷新一次；旧路径在粒子半路直接改 `TextCanvas`，普通文字与粒子同框重叠，
  旧遮罩下标还会落到新文本上造成缺字。
- `OverlaySurface.SetText` 现在在 `ParticleTextLayer.IsPlaying` 且非光标输入时只记录最新文本，
  不改画布；粒子 `Finished` 后一次性应用最新帧，再按需起下一轮。中间帧没有保留价值。
- 光标输入 / 打字动画不冻结；卡片隐藏、切换卡片类型、关闭粒子时清空挂起文本，避免隐藏卡空转。

### 账号卡：六星修正 + 终末地

- 六星为 0 的根因：真实 `player/info` 的 `data.chars[].rarity` 恒为 0；真实稀有度在
  `data.charInfoMap[charId].rarity`，且是 **0 基**（0=1 星，5=6 星）。现只统计 `chars[]` 中出现的
  `charId`，该账号实测 133 干员 / 15 六星。缺 `charInfoMap` 时保留干员数，六星显示「—」并写日志。
- 方舟昵称改读 `data.status.name`（真实值 `芮星阑#0822`），大字显示 `Dr.芮星阑#0822`；
  不再读不存在的 `nickName` 并回落「博士」。
- 终末地读取：`binding` 的 `data.list[]` 按 `appCode` 分组；`userId` 取
  `/api/v1/user/teenager` 的 `data.teenager.userId`；再请求
  `/api/v1/game/endfield/card/detail?roleId&serverId&userId`，带 `sk-game-role: 3_{roleId}_{serverId}`。
  调研文档里的 `/web/v1` 已过时（实测 403/10001）。大字显示 `Endmin.` + `base.name`。
- UI 改为上下两块：方舟（理智 / 干员 / 六星）、终末地（Lv / 世界等级 / 干员 / 武器 / 密档 / 服务器）；
  两块独立 try，底部状态行汇总各自失败原因。外层显示名同步改为「森空岛 · 账号状态」。凭据仍只存本地，所有接口只读。
- salt 过期时所有接口会一起 401/10000；`SklandClient` 用长期 cred 调 `/api/v1/auth/refresh`
  换新 salt 并重试一次，成功后将新 salt 写回设置，不再逼用户重新扫码。

### 版本与验证

- 宿主 **2.49.0**；歌词卡、账号卡独立版本各升 **1.1.0**，`appVersion=2.49.0`；其余卡保持 1.0.0。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；纯逻辑测试 29/29
  （新增 3 条粒子连续性回归）；`dotnet format --verify-no-changes` 通过。
- 真实终末地接口实测：`base.name=芮星阑`、Lv.57、世界等级 7、27 干员 / 50 武器 / 203 密档；
  方舟 `charInfoMap` 统计 15 个六星。
- 账号卡真实凭据在 14:20 成功、14:40 复测 401/10000；`/api/v1/auth/refresh` 用当前 cred 能换到新 salt，
  证明是 salt 过期而不是签名/字段回归。C# 探针随后跑通全链路：`saltRefreshed=True`，
  `Dr.芮星阑#0822 / 133 干员 / 15 六星`，`Endmin.芮星阑 / Lv.57 / 世界等级 7 / 27 干员 / 50 武器`。

---

## 21. v2.49.1（歌词繁转简 / 粒子淡出 / 账号单游戏动态 / 数据仪表卡，未推送）

### 歌词繁转简

- 根因：LRCLIB 的《虚拟》`/api/get` 与 14 条 `/api/search` 结果全部是繁体（`載著我飛呀飛呀飛`），
  不是歌词卡自己转错。软件 UI 为简体，显示繁体形成割裂。
- 修复：新增 `ChineseText.ToSimplified`，调用 .NET 自带 `Microsoft.VisualBasic.Strings.StrConv`
  做繁转简，零第三方依赖；只用于 LRCLIB 的 synced / plain 行，本地 LRC 保持原样。
  转换失败保留原文并记 Debug；`RunSelfTest` 断言 `載著我飛…` → `载着我飞…`。

### 粒子淡出

- 歌词卡 `CardParticleText` 与信息卡 `ParticleTextLayer` 收敛后不再瞬间切回文字：
  先触发 `Settled` / `Finished` 显示普通文字，粒子在 160ms 内淡出；新一轮播放 / 取消会立即取消淡出并复位透明度。
- 信息卡仍保留 2.49.0 的“播放期间冻结数据”，淡出阶段继续挂起最新帧，结束后再应用。

### 账号卡：单游戏 + 动态数据

- `AccountExtras.Game`（arknights / endfield），设置页顶部「显示游戏」下拉；只建当前游戏块，
  未选中的游戏完全不请求。旧配置缺省即方舟，无迁移。
- 方舟动态：理智 `status.ap.current/max` + 回满时间、每日/每周 `routine`、剿灭 `campaign.reward`、
  公招 `recruit`（按 `finishTs` 与当前时间判定进行中）、干员/六星作次要小字。
- 终末地动态：理智 `dungeon`（字符串数字容错）、每日 `dailyMission`、每周 `weeklyMission`、
  通行证 `bpSystem`、蚀像寻遗 `seekSuspicion`、地区数 `domain`；Lv/世界等级/服务器为小字。
- 进度条统一复用 `CardProgressBar`；缺 total 时显示当前值、条为 0；394/354 这类超上限值保留真实读数、条夹满。
- salt 自动 refresh 保留，仍只读、无签到/写接口。

### 数据仪表卡（更多显示方式）

- 新增 `builtin.data`「数据仪表」富内容卡（`src/Plugins/Data/`），把 `assets/IconDesign.svg` 的四种显示方式落地：
  直角环形 / 圆角环形（`CardProgressRing.Cap = Flat/Round`）、
  直角进度条 / 圆角进度条（`CardProgressBar.ForcedSegmented=false` + `BarThickness` + `SquareCap`）。
- 环形显示 CPU / 内存 / GPU，进度条显示 CPU / 内存 / GPU / 磁盘；预热帧与 GPU 不可用显示「—」。
  250ms 读取宿主快照，`Loaded/Unloaded/IsVisibleChanged/OnVisibilityChanged` 控制启停。
- `CardProgressRing` 新增 `Cap`（默认 Round，旧观感不变）；`CardProgressBar` 新增
  `ForcedSegmented` / `BarThickness` / `SquareCap`，默认路径行为不变。
- Contracts 新增可选 `ICardMetricsHost`（`Snapshot`）；`CardHost` 实现，截图 / 设置预览拿不到时回落
  `CardRenderContext.Snapshot`，不破坏旧插件。
- 不把 InfoText 改成富内容：会同时废掉粒子聚字、启动打字与模板占位符。数据仪表作为独立可添加卡承载图表。
- 内置卡从 8 张变 9 张；README、插件指南、cards-architecture 已同步。

### 模块化控件审计（只读，不修改）

- UiKit 公开类型 83 个：37 个零生产引用（仅自检 / samples）、4 个 `*SelfTest` 入口、42 个有生产或间接使用。
- 零引用集中在 5 个大文件 + `CardIcon`：`CardOverlayControls` 1291 行、`CardDataControls` 1275、
  `CardChartControls` 1006、`CardFormControls` 877、`CardTreeTimeline` 886、`CardIcon` 68；加自检共 6,204 行。
- 四指标落点：圆角环 / 圆角条可直接复用；直角环补 `Cap`；直角条补 `SquareCap` + 厚度；
  `CardGauge` 是 240° 弧，不能当整圆环。
- 候选废弃（未执行）：CardFormControls 全套、CardChartControls 三件套、CardTree/CardTimeline、CardTable、
  CardModal/CardDialog/CardPopover/CardTooltip/CardContextMenu、CardIcon；保留待接线：CardToast、
  CardBadge/CardTag/CardMetricTile、CardGauge/CardProgressRing。所有删除动作需先同步插件指南并评估插件 ABI。

### 版本与验证

- 宿主 **2.49.1**；账号卡、歌词卡独立版本各 **1.2.0**，数据仪表 **1.0.0**，`appVersion=2.49.1`。
- `dotnet build -c Release` 0 警告 0 错误（9 张卡 manifest）；`--selftest --isolated` 退出 0；
  纯逻辑测试 29/29；格式 / 空 catch 门禁通过。
- 数据仪表四模式离屏渲染验收（`.tmp/shots/data-modes.png`）；歌词繁转简用《虚拟》原句断言。
- 公招 `finishTs` 仍按秒级时间戳比较；若接口改毫秒会误判进行中，已在代码注释中标注为已知边界。

---

## 22. v2.49.2（控件复用表 / 三种形态 / 低调圆环 / 账号 6 游戏，未推送）

### 控件速查表与复用规则

- 新增 `docs/guides/ui-control-catalog.md`（219 行）：选型决策链 + 9 类“不要重复造” +
  按类别列 85 个公开类型（文件:行 / 用途 / 关键成员 / 状态 / 结论）+ 未使用清单。
- `AGENTS.md` §4.1 引用该表，明确：先查表 → 有可复用控件就复用 → 没有则评估做成 UiKit 控件 →
  最后才写一次性代码；进度条/圆环/下拉/表单/对话框/Toast/列表/粒子层列为典型重复造轮子重灾区。
- 审计口径更新：85 个公开类型，44 个被生产或自检引用，41 个暂无插件/宿主消费者
  （其中 18 个已被 UiKit 内部复用、22 个仅自检、1 个未接线）；`CardInlineRing`/`CardMeterShape` 为本轮新增。

### 三种进度条 / 三种圆环 / 低调圆环

- `CardMeterShape { Auto, Square, Round, Segmented }`：
  - `CardProgressBar.Shape`：Square 实心直角、Round 实心圆角、Segmented 28 段；Auto 保持旧
    `EndfieldVisuals.SegmentProgress` 行为。旧 `ForcedSegmented`/`BarThickness`/`SquareCap` 保留。
  - `CardProgressRing.Shape`：Square/Round 覆盖线帽，Segmented 为 28 段直角环（轨道也分段，2px 缝隙）；
    Auto 沿用 `Cap` 旧观感。
- 新增 `CardInlineRing`（低调圆环）：左项目、中间百分数/分数、右侧 34 DIP 小环；`FractionMode`、
  `ValueText`、`Shape`、`RingSize`、`RingThickness`、`ApplyStyle`。修了 `CardProgressRing` 对显式
  34 DIP 仍按最小 56 测量导致小环被裁成一段的问题：显式宽高优先，自动尺寸才保底 56。
- `CardSelect` 弹层自绘：保留 `PopupAnimation=Fade`；选中 = accent 20% 底 + accent 文字，
  悬停 = 前景 8% 底，去掉系统蓝色高亮；弹层加 padding 与自动竖滚。Account/Data 的原生 ComboBox 已换掉。
- 全局设置：`StyleSettings.ProgressShape` / `RingShape`（Auto/Square/Round/Segmented，默认 Auto）；
  设置窗“外观 → 卡片”新增两个下拉，主题 `appearance.shape.progressShape/ringShape` 可选同步。

### 数据仪表 7 模式 + 数据项

- RingSquare/RingRound/RingSegmented/BarSquare/BarRound/BarSegmented/CompactRing。
- `DataExtras.Items`：CPU/内存/GPU/磁盘多选；未选不建控件、不取值；全不选回退全部。
- CompactRing 用 `CardInlineRing`：CPU/GPU/磁盘百分数，内存用“已用/总量 GB”分数；GPU 不可用/预热显示「—」。
- 环 1–2 项 100 DIP、3 项 92、4 项 78；分段环在 4 项 78 DIP 下仍可读（截图确认）。

### 账号卡：6 游戏 + 数据项 + 低调圆环

- 游戏：明日方舟 / 终末地 / 鸣潮 / 原神 / 崩坏：星穹铁道 / 绝区零；原生 ComboBox 改 `CardSelect`。
- 数据项：`AccountExtras.Items` 逗号键，设置页按游戏生成复选组；全不选写 `-` 哨兵，
  `AccountRows.Filter` 全不匹配时回落全部，避免空卡。
- 数据样式：低调圆环 / 进度条；低调圆环用 `CardInlineRing`，左标签、右侧小环、分数 `181 / 199`。
- 鸣潮（`Providers/KuroProvider.cs`）：库街区 `baseData`（token + source + devCode，POST 只读查询），
  data 兼容字符串包裹 JSON，业务码 200/0，空数据判失败；字段：结晶波片/结晶单质/周本/活跃/角色/成就。
- 米哈游（`Providers/MiHoYoProvider.cs`）：
  - 原神 `dailyNote`（Cookie，无 DS）+ `index`（DS2）→ 树脂/每日委托/回满/昵称等级/角色数；
  - 星铁/绝区零 `note`（Cookie，无 DS）→ 文档未列字段名，只按 `current_X`/`max_X` 配对并标注“字段未核实”，
    不硬编码猜测字段；配不到直接失败可见。
  - DS2 salt 按文档 4x，`x-rpc-app_version` 可配置（默认 2.56.1）；salt 轮换/签名失败会进状态行。
- 风险：鸣潮未接 `widget/getData`（type/sizeType 未核实）；米哈游便笺字段/DS2 未用真实凭据实测；
  Items 跨游戏共享单串，切回原游戏不会恢复旧勾选。

### 版本与验证

- 宿主 **2.49.2**；账号卡 **1.3.0**，数据仪表 **1.1.0**，歌词卡 1.2.0，`appVersion=2.49.2`。
- `dotnet build -c Release` 0 警告 0 错误（9 张卡 manifest）；`--selftest --isolated` 退出 0；
  纯逻辑测试 29/29；格式 / 空 catch 门禁通过。
- 账号方舟真实截图：动态数据与 `CardInlineRing` 小环完整贴右；其余 5 个游戏只做离线样例自检，
  未用真实凭据实测。数据仪表 7 模式离屏截图（`.tmp/shots/data-modes.png`）。
- 设置页新增的全局形态下拉由 XAML/加载逻辑与自检覆盖，未单独截外观页。

---

## 23. v2.49.3（设置下拉/配色方案/紧凑圆环/两级显示/终末地主题，未推送）

### 设置外观收口

- 设置页下拉统一为窗口级隐式 `ComboBox`/`ComboBoxItem` 模板：不透明 `PopupBg`、`Fade`、圆角 6、
  强调色选中、无系统蓝；`CardSelect` 弹层保留 `PopupAnimation="Fade"`，把半透明 `Panel`
  按 source-over 合成到不透明 `StyleSettings.Background`，不再透出卡片/桌面。
- 外观 → 主题下方新增「配色方案」组（说明“颜色设置可在此统一修改”），复制 15 项颜色：
  文字 / 背景 / 强调 / 危险 / 成功 / 警告 / 进度条 / 弱化 / 边框 / 面板 / 滚动条 / 滚动条悬停 /
  描边 / 边缘条 / 预览底色。原位置控件全部保留；有原控件的颜色双向同步，保存只读原控件，
  不会出现“后读新组覆盖原控件”。
- 新增 `src/Ui/SettingsColorRow.cs`（行视图，不持配置）；`BuildColorMirrors` 统一映射，避免 15 份事件代码。

### 紧凑圆环与两级显示

- “低调圆环”全量改名为“紧凑圆环”，插件指南/控件表/README 同步。
- `CardInlineRing` 数值列上限按字号放宽到 150–180，`12.6/31.9 GB` 不再截断；34 DIP、线宽 3 时
  分段环从固定 28 段改为按周长自适应为 19 段（节距 4.1 / 段长 2.5 / 间隙 1.6），28 段保留给 ≥45 DIP 大环；
  修了 `CardProgressRing` 最小 64 导致 34 DIP 显式尺寸被裁切，以及分段几何缓存不含中心的问题。
- 数据仪表/账号卡显示设置改为两级：进度条 / 圆环 / 紧凑圆环 × 直角 / 圆角 / 分段，共 9 种组合。
  `DataExtras` 新增 `DisplayKind/DisplayShape`，旧 7 值 `Mode` 迁移并回写；`AccountExtras` 新增
  `DisplayKind/DisplayShape`，旧 `MeterStyle` 迁移（字段默认值必须为空串，否则旧配置会跳过迁移）。
  显式形态优先于全局 `ProgressShape/RingShape`。

### 账号凭据安全（P0）

- `Cred` / `Salt` / `KuroToken` / `MiCookie` 改为 `SecretStore`（DPAPI）保护串，落盘前缀 `dpapi:`；
  旧明文在 `InitializeCard` 首次迁移，失败则清空、只记字段名并写 `SecretError`，禁止明文发请求。
- 新增 `Providers/AccountSecrets.cs` 统一 Protect/Migrate/ResolveSecret；森空岛/鸣潮/米哈游 provider
  统一解密后调用，日志与状态行不拼接凭据内容；设置框不回显保护串，失焦才加密保存。

### 主题收敛

- 删除 `docs/themes/endfield-ink.mptheme`、`endfield-paper.mptheme` 与外观包「终末地 · 墨 / 纸」；
  用当前 `settings.json` 的真实 `ThemeFile.Export` 生成唯一 `docs/themes/endfield.mptheme`（暖黑 / 纸白 / 信号黄）。
- `AppearanceCatalog` 只保留 `endfield` 包（chrome 七项全开），新增 `DefaultId/NormalizeId`：旧 id 归一，
  空串保留自定义；`StyleSettings.AppearanceId` 默认改 `endfield`；`SelfTest` 主题数 5→4 并断言旧 id 不再出现。
- `docs/theme-system.md` 同步内置主题/外观包列表与迁移说明。

### 版本与验证

- 宿主 **2.49.3**；账号卡 **1.4.0**，数据仪表 **1.2.0**，`appVersion=2.49.3`。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；纯逻辑测试 29/29；
  `dotnet format --verify-no-changes` 通过；空 catch 棘轮 31/31 通过。
- 截图：设置页配色方案（暗色，`.tmp/screens/settings-colors-dark-tab1-bottom.png`）；
  数据仪表紧凑圆环（`.tmp/screens/cards-compact.png`）。34 DIP 分段环与长分数已目检。
- 已知边界：旧配置 `AppearanceId=endfield-ink/paper` 在设置页显示“自定义（当前外观）”，
  需重新选择“终末地”才收敛；账号 DPAPI 失败会清空旧凭据、需重填；紧凑圆环 34 DIP 采用 19 段
  而非固定 28 段，换取可辨认的段间隙。

---

## 24. v2.49.4（歌词卡 B 站字幕/BGM 与播放暂停，未推送）

### B 站接入

- 新增 `src/Plugins/Lyrics/BilibiliClient.cs`：`view?bvid=` → aid/cid/pages/时长/subtitle.list；
  `player/v2` → `need_login_subtitle` / `subtitles[]` / `bgm_info.music_title`；多 P 按分 P 标题与时长选 cid。
  不实现 WBI 签名，HTTP 412 / code -403 映射为“B 站暂时拒绝了请求，稍后重试”。
- 字幕：有 SESSDATA 且 `subtitle_url` 非空时，带 Referer + 同一 Cookie 下载 JSON，`body[{from,to,content}]`
  转 `LyricLine`；未登录时用 `subtitle.list` 与 `need_login_subtitle` 给出准确降级文案，不伪造字幕。
- 匿名 BGM：`bgm_info.music_title` 清洗《》后走 LRCLIB `/api/get`，404 再走 `/api/search`；这是无登录时
  比口播字幕更贴“歌词”的主路径。
- 设置新增手动 BV 号/完整链接、自动标题匹配（默认关，30s 限流 + 32 条 LRU）、可选 SESSDATA
  （仅存 `SecretStore` DPAPI 串，明文丢弃）、播放/暂停按钮。
- SMTC 标题变化 1.2s 防抖，手动 BV 优先；时长首次变化 / 换片补一次解析；失败原因进状态行，不静默。
- 播放/暂停只在设置里提供：`NeedsMouseInput` 保持 false，避免为单个按钮让整张歌词卡挡住桌面点击；
  控制前读 `PlaybackInfo.Controls`，不支持则置灰并显示原因；不做 B 站无语义的上/下一首。
- 自检（内嵌 JSON，不联网）：BV/URL/非法 BV、view 多 P、need_login、无字幕、字幕→LyricLine、
  ketang 过滤、时长硬门槛、标题清洗、-404/-412 映射、自动匹配 LRU 上限。

### 版本与验证

- 宿主 **2.49.4**；歌词卡 **1.3.0**，`appVersion=2.49.4`。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；纯逻辑测试 29/29；
  `dotnet format --verify-no-changes` 通过。
- 未验证：真实 SESSDATA 字幕下载（无登录态）、SMTC 实际标题匹配、搜索 412、b23 短链跳转；
  代码路径按调研文档实现，失败会显示真实原因。

---

## 25. v2.49.5（音频可视化卡：WASAPI 回环 + FFT + 三模式，未推送）

### 新增卡片

- UiKit 新增 `src/UiKit/Audio/`：`WasapiInterop`（`[ComImport]` 接口/结构体，全部 internal）、
  `AudioFormatConverter`、`SpectrumAnalyzer`、`AudioVisualizerSettings`、`AudioCaptureService`、
  `AudioVisualizerView`；插件 `src/Plugins/AudioVisualizer/` 提供卡片与设置页。
- 真实系统音频：render 端点 + 共享模式 + `LOOPBACK|EVENTCALLBACK`；专用 STA 线程创建/使用/释放 COM；
  100ms 超时轮询 + 静音注入，1.5s 无数据转“等待音频播放…”；静音、独占、无设备、格式不支持、
  热插拔/默认设备切换均有独立状态与日志；不静默退回 Demo。
- 三种模式：柱状（48 柱、峰值帽、镜像、圆角）、波形（中线/镜像副线）、环形（固定 8°/s）。
- 精简设置 11 字段：Mode / Source / BarCount / Gap / MinFreq / MaxFreq / Sensitivity / Smoothing /
  Mirror / PeakCaps / Round；布局、背景、透明度、彩虹、旋转、填充等示例字段不复制。
- 首帧修复：离屏截图不触发 `Loaded`/`CompositionTarget.Rendering`，`OnRender` 现在自给首帧
  （Demo 立即合成、System 读服务快照或显示状态），显式 320×120 尺寸，状态带不压柱子。
- `AudioVisualizerView` 颜色全部走 `ThemeResolver`/`StyleSettings`，无硬编码色值；卡片保持
  `NeedsMouseInput=false`，不挡桌面。

### 验证

- `dotnet build -c Release` 0 警告 0 错误（10 张卡 manifest）；`--selftest --isolated` 退出 0；
  纯逻辑测试 29/29；格式 / 空 catch 门禁通过。
- `--screenshot-cards`：Demo 图有柱状/峰值帽/“演示信号 · 非系统音频”；System 图居中“等待系统音频…”，
  无假频谱（`docs/review/.work/audio-demo.png` / `audio-system.png`）。
- 真实回环：临时单卡 + 播放 440Hz 正弦，桌面截图显示 48 柱频谱；已恢复用户 `settings.json`。
- 未验证：独占/热插拔/默认设备切换真机、不同采样格式设备、系统静音对回环的影响；
  这些边界均有可见状态，不声称已全部实测。

### 版本

- 宿主 **2.49.5**；音频可视化卡 **1.0.0**，`appVersion=2.49.5`；`contractsVersion=2.49.5`。

---

## 26. v2.49.6（账号凭据剪贴板/cURL 导入与库洛角色列表，未推送）

### 便捷导入

- 新增 `Providers/AccountImportParser.cs`（纯函数）：识别 cURL（cmd `^` 续行 / bash `\` 续行 / `$'...'` 引号）、
  `Cookie:` 头、裸 Cookie 串、JSON 片段、`token:`/`Authorization: Bearer` 头。
- 米哈游 Cookie 映射 `ltuid_v2` / `ltoken_v2` / `cookie_token` / `account_id` 等，保留原始 cookie；
  库洛 token 做形状校验，避免把 cookie 段误当 token；森空岛 cred/salt 兼容 JSON/query/头。
- `KuroProvider.FindRolesAsync`：`POST /user/role/findRoleList`（`gameId:3`）只读获取
  roleId/roleName/serverId/serverName/gameLevel；单角色自动填，多角色在设置页列出让用户选，
  空列表/失败可见；所有敏感写入仍走 `AccountSecrets.ProtectPlain`。
- 设置页顶部新增「从剪贴板导入凭据」与状态行；导入只做解析 + 库洛角色列表，不触发游戏数据请求。
- 自检（离线）：5 类输入形态、续行/引号、Cookie 映射、JSON 字段、DPAPI 保护与解回、加密失败不写明文、
  roleList 单/多/空/坏 JSON。

### 版本与验证

- 宿主 **2.49.6**；账号卡 **1.5.0**，`appVersion=2.49.6`。
- Account 项目单编 0 警告 0 错误；全量 build / `--selftest --isolated` 在主题扩展同时落盘后仍为 0/0 与退出 0。
- 未验证：`findRoleList` 未用真实 token 联调；cURL `$'...'` 只展开 `\'`/`\\`；多角色页内列表未做滚动。

---

## 27. v2.49.7（罗德岛/武陵主题与设置页外观扩展，未推送）

### 新主题

- `docs/themes/arknights.mptheme`（「明日方舟 · 罗德岛」）：钢板黑 `#181818`@0.92、灰白 `#F0F0F0`、
  信号青 `#18D1FF`、危险 `#C82A36`、成功 `#2FAC78`、警告 `#FFB340`、弱化 `#8D8D8D`、
  边框 `#2F3133`、面板 `#E61A1B1C`；直角、Segmented/Square、Hatch 0.4、等宽读数、Cut 动效、无阴影。
  来源 `docs/UI/arknights.md` §3.4/§3.5/§9.2（HUD 令牌映射）。
- `docs/themes/wuling.mptheme`（「武陵」）：暖墨 `#171513`@0.86、宣纸 `#EDE6D8`、息壤绿 `#9DBF7A`、
  朱砂 `#C96352`、铜金 `#D2A75A`、圆角 12、无投影、Current 动效。
  来源 `docs/UI/endfield-wuling.md` §5.2 对比度校正令牌；原始未校正色板用于设置页窗口底/字色。
- 「终末地」仍是唯一终末地卡片主题；武陵按区域风格独立命名，不做墨/纸二分。

### 外观包与设置页

- `AppearanceCatalog` 新增 `arknights`（CutCorners、SelectionBar、Meta；无 Buttons/SegmentProgress/CornerBrackets/Shadow）
  与 `wuling`（CutCorners/CornerBrackets/SelectionBar/Buttons/SegmentProgress/Meta；无 Shadow）；默认仍 `endfield`。
- `SettingsAppearanceCatalog`：arknights 设置页强调色由琥珀改为信号青（暗 `#0098DC` / 浅 `#0077B6`），
  Danger 同步；新增 wuling 设置页外观（暖墨/宣纸/朱砂/息壤绿/铜金，4px 硬边，明暗各 33 键 palette）。
- `SelfTest`：内置主题 4→6，断言 arknights/wuling 可解析、名称正确、3 个卡片包、3 个设置页包、
  旧 `endfield-ink/paper` 不出现。
- `docs/theme-system.md` 更新内置主题/卡片外观包/设置页外观包清单。

### 版本与验证

- 宿主 **2.49.7**；全量 build 0 警告 0 错误；`--selftest --isolated` 退出 0。
- 主题 round-trip/parse/import 通过；设置页外观下拉应出现「终末地 / 明日方舟 · 硬边 / 武陵」。
- 风险：arknights 卡片强调色采用文档 §9.2 HUD 青 `#18D1FF`，与设置页 `#0098DC` 有轻微差异；
  warning 只能取一个槽位，选 `#FFB340`；设置页 recipe 切回终末地可能保留分组标题样式的既有瑕疵未修。

---

## 28. v2.49.8（删除实验性按钮演示卡，10→9，未推送）

### 清理

- 删除 `src/Plugins/Buttons/**`（ButtonsCard / csproj / manifest）；宿主 csproj 去掉 ProjectReference 与
  BundledCardPluginFile，构建生成 **9 张卡**。
- `SelfTest` 插件/卡片计数同步为 9；`README.md` 改“九张卡片”，删除“按钮演示”行与顶部卡片列表项。
- `docs/cards-architecture.md`、`runtime-card-extensions.md`、`dll-card-plugin-guide.md`、
  `ui-control-catalog.md`、`theme-motion.md` 清掉把 Buttons 当内置卡的说明；
  保留 UiKit `CardButton` / `CardTextBox` 控件文档（控件本身不删）。
- `OverlayController` 注释从“按钮演示”改为实际需要鼠标的 AI 对话/输入类卡片。

### 验证

- `dotnet build -c Release` 0 警告 0 错误（9 张卡 manifest）；`--selftest --isolated` 退出 0；
  纯逻辑测试 29/29；`grep builtin.buttons` / “按钮演示”无残留。
- 版本 2.49.8；音频卡仍是 1.0.0，账号 1.5.0，歌词 1.3.0，数据 1.2.0。

---

## 29. v2.49.9（修复设置页外观 recipe 切回不恢复，未推送）

- 根因：`SettingsAppearanceRuntime.Apply` 把全局 `SectionTitle` 替换成 `SectionTitleArknights` 后，
  切回 `endfield` 时按 `"SectionTitle"` 再查，查到的已经是被覆盖的硬边样式。
- 修复：首次覆盖前缓存 Theme.xaml 默认 `SectionTitle`；包指向默认键时恢复缓存样式，
  不再从已被覆盖的 Application.Resources 同名键取。
- 这补齐了“设置界面换外观”未完成的一部分：终末地 ↔ 明日方舟硬边 ↔ 武陵之间切换，
  分组标题不会残留上一套 recipe。
- 版本 2.49.9；build 0/0、selftest 0、format 通过。

---

## 30. v2.49.10（2026-11-14 深度代码审阅修复：P0×1 / P1×3 + 51 项，未推送）

### 来源

- 审阅：`docs/review/2026-11-14-deep-code-audit.md`（98 条：P0×1 / P1×3 / P2×39 / P3×55，
  6 个只读切片 + 6 份交叉复核，取证明细见同目录 `...-appendix.md`）。
- 本轮只修**有把握**的 58 条（6 个写者隔离工作树并行 + Lead 串行集成）。跨写域、序列化 DTO、
  XAML 资源键、插件 ABI、结构性重构（玻璃取样单泵化等）按类别留待后续。

### P0

- **W6-01**：歌词卡可把 B 站登录态（SESSDATA）发往任意主机。旧实现用整串 `IndexOf("b23.tv")`
  判定短链、把整段用户输入当 URL，而三处 `AddCookie` 共用的附加函数没有任何 host 校验——
  粘贴 `https://b23.tv.evil.tld/x`（子域伪装）或 `https://evil.tld/?u=b23.tv` 即可外泄凭据。
  现在：判定改用 `Uri.Host`，`AddCookie` 内统一白名单（`b23.tv` / `*.bilibili.com` / `*.hdslb.com`，
  后缀带前导点防 `evilbilibili.com`），302 落点二次校验，拒绝附加时留 `Log.Warn`；
  界面层三处复制也收敛到同一判定。

### P1

- **W2-01**：配置「损坏 + 备份失败」只跳过自动落盘、没置 `LastLoadReadOnly`，用户点一次保存就用
  默认设置覆盖掉损坏现场。两条失败路径都置只读，保存闸门与设置窗据此拒绝。
- **W2-02**：主题五个 `Range` 比 `Settings.Normalize` 窄（`contourLevels` 4–30 vs 3–48 等），
  导出自己的主题再导入被自家解析器拒绝；对齐区间并补 Normalize 上限的边界值往返断言。
- **W2-05**：自检只断言 5 个内置 Kind 却打印「9 个齐全」，4 张内置卡挂掉仍退出 0；补齐 9 个单源清单。

### 其余（按程序集）

- 插件卡：W6-08 常量名/文案、W6-11 命令卡工作目录降级可见、W6-12 歌词卡 200ms 同值短路。
- 契约与核心：W2-04 主题 `progress` 令牌、W2-10 目录可写探测收敛（`DirectoryProbe`，不进插件 ABI）、
  W2-11 等级映射合并、W2-15/16/17/18 死代码与注释。
- 指标：W2-03 `PDH_NO_DATA` 常量错（两分支语义互换）、W2-06 分区表 5s 缓存、W2-07 实例枚举缓存
  （去掉设置页 120ms UI 阻塞）、W2-08 超时分支走节流、W2-09 删 `Keycaps.IsKeycap`。
- 运行时：W1-02 主卡片字体走 `HudFont.Resolve`、W3-05 兼容玻璃复用 `WriteableBitmap`/`ImageBrush`、
  W3-06 描边几何与 Pen 缓存、W3-07 删空方法全链路、W3-10 注释体 catch 记日志、W3-11 在途帧矩形校验、
  W3-12 `SetLastError`、W3-13 截图 DPI 口径、W3-14 `BoxBlur` 复用 scratch、W3-15 起点表提到循环外。
- 设置窗：W4-01 八个滑块区间、W4-02 `Justify`、W4-03 圆角令牌（外观包 4px 硬边生效）、
  W4-04 提示不再被清空、W4-05 字体兜底、W4-10 导航色令牌、W4-11 热键文案、W4-12 摘除实现合并、
  W4-15/16/17/18/20/22。
- UiKit：W5-01 四角括号复用 `CornerBrackets`、W5-02 颜色/画刷工厂收敛到 `CardPalette`
  （删除零引用的公共 `WithAlpha`）、W5-04 `ToStretch`、W5-05 状态色统一走令牌、
  W5-06 颜色解析可省 `#`、W5-07 兜底前景常量、W5-10 `SetBusy(true)` 真能转圈、
  W5-11 Popover 落位、W5-12 令牌缓存、W5-13 图表画刷缓存、W5-14 空 catch 带日志。
- 工具链：**W6-02** `write-manifests.ps1` 注入 `contractsVersion`（9 份源 manifest 删掉手写值，
  构建成为唯一来源；修前每次启动刷 9 条「针对较旧 Contracts 编译」误报，日志累计 433 条）；
  空 catch 棘轮补「注释体 catch」统计（此前这类写法完全隐身），基线 31 → 27。

### 验证

- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；
  纯逻辑测试 29/29；`dotnet format --verify-no-changes` 通过；空 catch 棘轮 27（基线 27）。
- 截图自查：`--screenshot-cards` 5 张卡渲染正常（内嵌字体生效）；`--screenshot-settings`
  endfield 外观 4px 硬边生效（修前被写死 22 覆盖）。

### 遗留（本批未修，已记录）

- W6-01 的 302 是「先发后判」：首跳 Cookie 发给的是合法的 `b23.tv`，落点不合规会放弃解析并留痕；
  要「中途绝不带 Cookie」需 `AllowAutoRedirect=false` 手写跳转，属行为变更。
- 分享文案夹带链接（`【标题】https://b23.tv/x`）由「抛异常」变成「解析失败提示」，更安全但可用性
  回退；恢复需加 URL token 提取（新功能）。
- `HudDialog` 的 `icon`/`showIcon` 死参数未删（插件 ABI，需先 `[Obsolete]`）；
  `ThemeResolver` 默认前景与 `#E6EDF3` 未合并（跨 Contracts）；宿主第三份 `ParseStretch` 未动。
- 插件程序集无新增单测：`tests` 只 `ProjectReference` 宿主，补断言需下沉 Contracts（ABI 变更）。

---

## 30. v2.50.0（设置页一致性、外观包/纹理、账号文案与 2.50 收口，未推送）

### 设置页一致性

- 新增 `src/Ui/SettingsEditorTheme.cs`：从设置页当前 palette 生成 `StyleSettings`，`CardEditor` 用
  “深拷贝 Settings + 只替换 Style/CornerRadius + Cards 指回 live 树”注入；卡片设置区块不再复用卡片
  主题的暖黑/白字，浅色设置页的标签/说明恢复深色。`UpdateEditorStyle` 对 `ICardFormControl` 重 ApplyStyle，
  非表单编辑器整表重建（配色签名去重）。
- `CardToggle` 优先使用应用级全局 `CheckBox` Style，统一为 15px 方框/强调填充；移除卡片自绘复选框的
  第二套观感。`CardSettingsForm` 新增 `AddText`/`AddPassword`；歌词卡设置改为 `CardSettingsForm` +
  全局 TextBox/PasswordBox，SESSDATA 不再是直角自绘密码框。
- `Theme.xaml` 新增全局 `PasswordBox` 圆角 6 Style（焦点强调色/禁用态/Selection/Caret），
  TextBox/CheckBox/PasswordBox 三条链路统一。
- 设置标题栏 Logo 改为黑色 PNG 的 alpha 遮罩 + `Accent` 填充，随主题/外观包自由换色，和标题文字一致；
  设置窗/Overlay/托盘/`ApplicationIcon` 的外部可见图标统一黑色。
- 设置分组标题 `//` 改为 `{DynamicResource SettingsSectionMarker}`，由外观包给 marker
  （终末地 `//`、方舟 `◢`、武陵 `丨`）。
- 新增设置页纹理层 Rectangle（`SettingsTextureBrush`，不挡文字/不吃鼠标），外观包可声明
  `Texture/TextureDensity`。
- 侧边栏选中态恢复到参考图：主题色 Accent 填充 + 行内左侧 3px/4px 强调条；方舟导航条从窗口最左
  移回行内 14px；切换外观包后 `SettingsMotion.ResetNavCache()` 清理模板部件缓存并重放选中态。

### 外观包 / 纹理

- `AppearancePack` 新增 `SettingsAppearanceId`，三包分别指向 endfield/arknights/wuling；
  `AppearanceRuntime.TryApply` 同步写 `Behavior.SettingsAppearanceId`，选卡片外观包即同步设置页外观。
- `SettingsAppearancePack` 新增 `SectionMarker`/`Texture`/`TextureDensity`；
  arknights 用 Hatch、wuling 用 Wuling 纸纹；endfield 保持无纹理。
- `Settings.NormalizeDecoration` 增加 `Wuling`（别名 `paper`）；`OverlaySurface.BuildDecorationBrush`
  新增武陵纸纹（宣纸纤维 + 淡墨短笔触，低对比）；`wuling.mptheme` 装饰切到 `Wuling`。
- 保留信号青方舟 palette 与息壤绿武陵 palette；只说选中态的几何/强调修复，不改主题色。

### 账号卡

- `DisplayName`/`summary`/页脚/manifest/README 从“森空岛 · 账号状态”改为“游戏账号状态”，
  森空岛只作为方舟/终末地的具体链路名出现在高级说明。
- 设置页按普通玩家重排：选游戏 → 扫码或从剪贴板导入 → 只读显示；方舟突出扫码，
  鸣潮突出库街区网页复制 + 自动查角色，米哈游突出米游社 Cookie + UID/区服；
  `cred/salt/token` 等术语下沉到“高级”字段。
- DPAPI、导入解析、库洛角色列表、只读约束、数据项/显示模型保持不变。

### 版本与验证

- 宿主 **2.50.0**；账号卡 **1.6.0**，歌词卡 **1.4.0**，数据仪表 1.2.0，音频可视化 1.0.0。
- `dotnet build -c Release` 0 警告 0 错误（9 张卡）；`--selftest --isolated` 退出 0；纯逻辑测试 29/29；
  `dotnet format --verify-no-changes` 通过；空 catch 棘轮 31/31。
- 截图：浅色 Data 卡设置（标签深色、方框复选框、圆角下拉）；
  方舟/武陵浅色设置页（信号青/息壤绿选中条在行内、marker 与纸纹可见）；歌词浅色设置（圆角输入/密码/统一复选框）。
- 已知边界：非 `ICardFormControl` 的自绘编辑器（Chat/Command/DropStation）在切明暗/外观包时走整表重建，
  可能丢焦点/滚动位置；黑色外部图标在深色任务栏对比度偏低（按“统一黑色”要求）。

---

## 31. v2.51.0（武陵砖纹、布局快照、账号快捷绑定，未推送）

### 武陵纹理

- `Wuling` 纸纹改为固定种子的随机纤维/细点：96px tile、20–30 个元素，位置/方向/长度/alpha 扰动，
  跨边界环绕复制；不再是一组固定横线。
- 新增 `WulingBrick`：参考 `assets/武陵砖纹理.svg`，4×4 格 ×30px（120px tile），普通方块与
  **只含一个内凹圆角角**的方块随机混合；内凹角映射为格点并强制两两 8 邻域不相邻，冲突换角/换盐重采样；
  低 alpha 填充 + 细描边。
- `wuling.mptheme` 与设置页 wuling 纹理切到 `WulingBrick`；`Wuling` 纸纹保留为可选；
  `Settings.NormalizeDecoration` 支持 `WulingBrick`/`brick`/`wuling-brick`。主题色未改。

### 卡片布局保存

- 新增 `src/Core/CardLayoutStore.cs`：与 settings.json 同目录的 `layouts.json`，`AtomicFile` 原子写 + `.bak`，
  1MB 上限、损坏回退、最多 12 份。
- 快照只存 `Id/Kind/Resident/Hotkey/Spacing`，**不存 Content/Extras/凭据**；恢复按 Id 重排现有卡片、
  应用布局字段、缺失 Id 忽略、布局外卡片保留、绝不增删，也不覆盖内容/凭据。
- 内容页工具栏新增 `布局` 下拉 + 保存/恢复/删除；无布局时禁用恢复/删除；失败/缺失数量进状态行。
- SelfTest 增加 Capture/Apply 纯逻辑断言（不含内容/凭据、缺失 Id、不增删、字段应用）。

### 账号快捷绑定

- 新增 `BrowserLoginHelper`：鸣潮打开库街区，米哈游三作打开米游社；方舟/终末地无网页登录不显示按钮。
- 打开登录页后启动 120s 剪贴板监听：识别到当前平台凭据且字段为空时自动加密导入；已有凭据只提示手动替换，
  不静默覆盖；设置页 Unloaded/手动导入会停表，剪贴板忙/无权有日志；文案明确“不读取浏览器 Cookie 数据库”。
- 调研 `docs/research/browser-account-binding.md`：本机 Edge 运行期 Cookie 文件不可读、ABE 已启用、
  库街区 token 不走 Cookie；CDP/扩展/注入/书签脚本均不推荐或需额外用户操作，保持“打开登录页 + 复制”路径。

### 版本与验证

- 宿主 **2.51.0**；账号卡 **1.7.0**，歌词 1.4.0，数据 1.2.0，音频 1.0.0。
- `dotnet build -c Release` 0 警告 0 错误（9 张卡）；`--selftest --isolated` 退出 0；纯逻辑测试 29/29；
  `dotnet format --verify-no-changes` 通过；空 catch 棘轮 27/27。
- 截图：设置页武陵砖纹（可见但不压字）、卡片砖纹（普通/单角内凹混合）、内容页布局工具栏、
  浅色设置页卡片编辑器；账号浏览器官网按钮沿用同一设置页控件。
- 未真机验证：点击默认浏览器打开、真实剪贴板登录流程、布局保存文件在只读目录的 UI 文案；
  代码路径与失败分支已就绪。

---

## 32. v2.51.1（设置页控件套件、滚动条跟手与实时预览，未推送）

### 设置页控件套件

- 控件收敛：新增 `SettingsControlStyles` 16 个稳定 key；`CardPalette` 增加 `ColorTextMode` 与提交归一化。
- 颜色：`CardColorPicker` 统一颜色行（`Fixed248`、取色按钮、严格/灵活模式、`EmptyPreviewBrush`、`CommitPendingEdits`）；
  删除宿主 `SettingsColorRow`，15 行镜像 + 8 组裸颜色行迁移；成功/警告/进度“空 = 派生”预览恢复。
- 表单/复选框：`SettingsFormProfile`（卡片 118/8/12/3；设置页 110/10/13/10）+ `HintIndent`/逐行 `hintSpacing`；
  `CardFormRow` 部件样式；`CardToggle` 删除 18px 自绘回退，优先 `SettingsCheckBox`，缺省退全局隐式 `CheckBox` 样式。
- 外观包：`SettingsAppearancePack` 15 键 recipe 与 Runtime 解析/默认缓存/回退；`Theme.xaml` 新增 11 个默认样式。
  当前 9 个 key 有真实消费者；文本输入/下拉/数字/滑杆/分段/页容器/分区容器 7 个 key 要等阶段 2 分区模块才生效。
- 门禁：`tools/check-settings-controls.ps1` 棘轮（`-ReportOnly` / `-SelfTest`），基线裸 `<CheckBox` 31、其余 0；
  速查表、AGENTS §4.1、设计/计划同步。

### 滚动条跟手

- 设置页 5 个 `ScrollViewer` 的 `IsDeferredScrollingEnabled` 由 `True` 改为 `False`：
  拖动右侧滚动条时 ScrollBar 值实时更新，内容随拖动滚动，不再出现“拖动时滑块/内容停在原位、松手才跳”的延迟。

### 设置页分区模块（阶段 2）

- M0/M1 + fix round 1：`SettingsSectionCatalog` / `SettingsPageHost` / `SettingsSectionHost` 落地并迁完行为页 4 分区；修复行为字段改动误清 `Style.ThemeName` / `Style.AppearanceId`、外观刷新整页 `Reload` 覆盖未提交输入、保存前分区 `Validate` 未接线。
- M2 + fix round 1：热键页拆 `hotkeys.global`（全局热键 + 底部提示）与扁平 `hotkeys.cards`（卡片动作），卡片组恢复为「全局」同级节点，折叠全局不再连带隐藏；保存前分区校验遍历所有已迁页宿主。
- M3 + fix round 1：数据源页拆 7 个分区（`data.refresh` / `data.devices` / `data.gpu` / `data.drives` / `data.network` / `data.keyboard` / `data.nvidia`）；
  新增可选 `ISettingsSectionVisibility`（GPU/磁盘/网卡随设备开关整段显隐）与 `ISettingsSectionHostMargin`（复刻旧页嵌套组间距）；
  设备后台快照 / 冷缓存占位 / 失败保存保护保留；修复 I-1：设备枚举失败时磁盘被一并回滚，改为只有磁盘快照不可用才保留白名单，
  快照可用时按面板勾选写回（旧 `ReadUi` 语义），状态行仅磁盘确实回滚时才提磁盘；GPU / 网卡保护值改取失败落定前的值，
  失败前已改的选择不再被无条件回滚；`SettingsWindow.Sources.cs` 缩减为开始枚举、延后回填与失败状态行。
- M4a：外观页自下而上迁移起点——注册 `appearance` 页与 `appearance.advanced`（高级 / Order 100）；
  外观页仍是大段 legacy XAML，窗口从外观 TabItem 的 `ScrollViewer` 提取内层 `StackPanel`、清零页边距后作为
  `legacyContent` 交给 `SettingsPageHost`（先由 `BuildCollapsibleSections` 包裹，页宿主 `EnsureLegacyWrapped` 0 命中）；
  毛玻璃开关 / 玻璃实现 / 模糊强度 / 刷新帧率 / 取图方式改写 `Style.Acrylic` / `GlassMode` / `GlassSource` / `BlurRadius` / `BlurFps`，
  走 `context.AppearanceChanged`；`UpdateContextUiState` 不再摸玻璃控件，改为按设置树重算「系统亚克力 → 圆角行灰掉」，
  由新增的 `context.RefreshContextUiState` 触发；窗口删除全部玻璃字段 Load/Read、事件与 `UpdateGlassUiState`。
- M4b：外观页新增 `appearance.motion`（动效 / Order 60）与 `appearance.endfield`（终末地视觉 / Order 70），
  接在 legacy 之后、「高级」之前；动效分区的启动动画 / 减少动效 / 整体动效 / 滑入方向 / 粒子参数 / 动效档位 /
  循环效果（时长 / 幅度 / 脉冲 / 扫描线 / 等高线速度）直接写回 `Style.*` 与 `Behavior.*`，终末地分区写回
  `Style.Endfield` 与 `Style.ScrollbarStyle` / `Style.BracketStyle`，两者只走 `AppearanceChanged`；
  旧 `UpdateContextUiState` / `UpdateTextEffectUiState` / `UpdateLoopUiState` / `UpdateEndfieldUiState` 的显隐与
  启用关系随分区合并，窗口删除对应 Load/Read、事件订阅、`SettingsWindow.Endfield.cs` 与 `SettingsWindow.Behavior.cs`；
  外观 XAML 删除「动效」「终末地视觉」两段（裸 CheckBox 20→7）。M4a 的 legacy 子树提取抽成可直测的
  `SettingsWindow.TryExtractLegacyTabContent(TabItem, out StackPanel)`（摘下 + 页边距清零，失败不动原树）。
- M4b 修复 round 1：欢迎语 / 速度写回改走 `context.Changed` 只标脏，不再清 `Style.ThemeName` / `Style.AppearanceId`
  （旧页这两个输入框没有事件订阅，只在保存 `ReadUi` 时读取）；经旧 `SettingsWindow.xaml.cs` 逐条核对，
  启动动画 / 减少动效 / 整体动效 / 滑入方向 / 光标样式 / 光标闪烁与全部动效 `Style.*` 仍走 `AppearanceChanged`；
  脉冲 / 扫描线粗细行补 `IsEnabled` 跟随循环可用性；数字框提交逻辑抽 `ApplyNumberText` 公共方法。
- M4c：外观页新增 `appearance.background`（背景 / 30）、`appearance.decoration`（装饰 / 40）与
  `appearance.contour`（等高线 / 50）。背景分区接管背景色 / 不透明度 / 图片路径与选择清除 / 拉伸 /
  图片不透明度 / 角处理（系统亚克力灰掉 + 提示）/ 进度条与圆环形状 / 边缘条 / 投影；装饰分区接管
  成功 / 警告 / 进度条颜色、纹样与密度；等高线分区接管级数 / 均衡 / 起伏 / 平滑 / 最小闭合环。
  三个分区只写当前工作副本并走 `AppearanceChanged`，数字框提交不标脏；旧 `UpdateDecorationUiState`
  拆成装饰分区的密度行显隐与等高线分区的 `ISettingsSectionVisibility`，由 `VisibilityHub` 联动；
  等高线迁移前嵌在「装饰」组里，用 `ISettingsSectionHostMargin(0,-12,0,24)` 补回嵌套组间距。
  窗口删除对应 Load/Read、事件、`PickBackgroundImageClick` / `ClearBackgroundImageClick`、
  `UpdateDecorationUiState` 与 `PushAppearanceControls` 逐控件回填；新增 `context.RegisterColorSource`
  让分区里的原位置取色器与「配色方案」镜像行双向同步，`context.PickImageFile` 把文件对话框留在宿主。
  外观 XAML 删除「背景」「装饰」「等高线」三段（裸 CheckBox 7→4）。
- M4c 修复 round 1：
  - I-1 数字框提交语义：`AppearanceNumberRow` 拆成 `CommitInteractive`（回车 / 失焦 → 解析、钳制、
    `notify=true`；回车后 `Keyboard.ClearFocus()`）与 `CommitPendingEdits`（保存前 → `notify=false`），
    并补回旧 `BindNumberBox` 的 `GotFocus` 全选；背景 4 / 装饰 1 / 等高线 5 共 10 个数字框逐个锁定
    「交互提交会标脏、保存前提交不标脏」。
  - I-2 等高线折叠语义：`SettingsPageHost` 把普通分区的展开态登记进新增的
    `SettingsSectionContext.ExpansionHub`（共享上下文下按分区 Id 登记，避免四个页宿主互相覆盖），
    `AppearanceContourSection.IsVisible` 同时要求「装饰」分区展开且纹样 = Contour；折叠装饰时等高线
    整段收起、展开恢复，`-12` 上边距只在装饰展开时参与布局（折叠时整段 Collapsed，不留空隙）。
  - Minor：`SettingsPageHost.UpdateAppearance` 转发已创建分区的 `RefreshAppearance`（切明暗后取色器
    皮肤立即更新）；`PickImageFile` 失败写状态行；`AppearanceNumberRow.SetValue` 显示滑块钳制后的值、
    `Attach` 参数异常各自报名字；边缘条两列 Grid 补 `allow-settings-control` 说明；
    `RegisterColorSource` 双向同步 / 设置树写回补窗口接线测试。
- M4d：外观页新增 `appearance.cards`（卡片 / 12）、`appearance.text`（文字 / 15）与
  `appearance.cli`（CLI 交互面板 / 20），接在 legacy「主题 / 配色方案」之后、「背景」之前。
  卡片分区写 `Style.CardAlign`；文字分区接管字体下拉 + 筛选（字体表后台枚举 / 缓存 / 筛选视图从窗口
  整体迁出，`WarmFontCache` 挂到模块）、字号 / 加粗 / 等宽读数 / 文字颜色 / 图标字号 / 对齐 /
  内边距 / 行高 / 描边开关 + 颜色 + 粗细；CLI 分区接管面板最大宽高 / 小面板最大高 / 最多记录，
  数字框保持「回车 / 失焦提交」，非法输入标红 + ToolTip、超范围钳制、单条高度不超过面板最大高度。
  三个分区只写当前工作副本并走 `AppearanceChanged`；文字 / 描边颜色通过 `RegisterColorSource`
  与「配色方案」镜像双向同步。窗口删除三段 XAML（裸 CheckBox 4→1）、对应 Load/Read、事件、
  `BindNumberBoxes` / `BindCliBoxes` / 字体表与筛选、`UpdateContextUiState` 与
  `PushAppearanceControls` 逐控件回填；`SyncPreviewStyle` 删除（模块事件即写树，预览直接读设置树），
  新增 `context.RefreshPreview` 让字体表后台回填后补一帧缩略图（旧实现由下拉选中同步副作用触发）。
  新增可选 `ISettingsSectionTransientState`（窗口隐藏释放字体视图）与 `ISettingsSectionPendingEdits`
  （CLI 未提交输入计入判脏），由 `SettingsPageHost` 统一转发。
- M4e：外观页最后两个分区 `appearance.theme`（主题 / 10）与 `appearance.palette`（配色方案 / 11）
  迁成模块，**外观页 11/11 迁完、无 legacy**。统一顺序为 theme 10 / palette 11 / cards 12 /
  text 15 / cli 20 / background 30 / decoration 40 / contour 50 / motion 60 / endfield 70 /
  advanced 90，页宿主按下发顺序创建。
  主题分区整体接管设置页外观 / 卡片外观包 / 内置主题三套列表与套用、预览底色、导入 / 导出 /
  还原默认，以及右侧缩略预览（OverlaySurface + 双 RenderTargetBitmap + 签名 + 160ms 防抖 +
  隐藏释放全部迁入）；文件对话框走 `context.PickThemeImportFile` / `PickThemeExportFile`，
  无头 / 无宿主时按钮禁用并给可见原因；导入仍是后台读取 + UI 线程按「设置副本未被换过」套用。
  新增 `SettingsColorRegistry`（`context.Colors`）：配色方案分区建 15 行 Fixed248
  `CardColorPicker`（文字 / 背景 / 强调 / 危险 / 成功 / 警告 / 进度 / 弱化 / 边框 / 面板 /
  滚动条 / 滚动条悬停 / 描边 / 边缘条 / 预览底色），与原位置取色器双向同步，无原控件的行
  直接读写 Style；预览底色写 `Behavior.SettingsPreviewBg` 并走 250ms 资源防抖。
  窗口删除 `BuildThemeList` / `BuildColorMirrors` / `AddColorMirror` / `PushAppearanceControls` /
  `RenderThemePreview` / `SyncPreviewStyle` 残留、`SettingsWindow.Theme.cs` 与外观页全部 XAML，
  外观 TabItem 只留 `AppearancePageContent`；`TryExtractLegacyTabContent` 与外观 legacy 提取删除。
  窗口只保留文件对话框、设置页资源 / 预览底色防抖，以及外观落树后的宿主收口
  （资源 → 已创建分区 → 派生色板 → 边框裁切 → 编辑器配色）。
- M4e 修复 round 1：配色方案分区实现 `ISettingsColorRows`，判脏经 `SettingsPageHost.ReadColorRows`
  把 15 行里未提交的原文读进探测副本（有原控件的行仍以原控件为准，与迁移前 `ReadColorFields` 一致）；
  补一条「合法 / 非法 / 空值 + 不回收有原控件行」的页宿主转发断言。Minor：删除分区未使用的
  `IsLoaded` 状态；修正 palette 注释「前 8 行」错误（实际 8 行有原控件，但不在前 8 行）；主题预览缓存
  的隐藏释放统一走 `ReleaseThemePreviewCache`，主题分区不再实现 `ISettingsSectionTransientState`，
  避免同一份缓存被两条路径重复释放；`SettingsWindow.Appearance.cs` 注释「判脏」改「UiChanged」。
- M5：内容页只换页壳，**卡片列表 / `CardEditor` / `Cards.cs` 逻辑不动、不新增分区**。
  `SettingsSectionCatalog` 注册零分区页 `content`（Title 内容、图标 `\uE0FF` 与 XAML 内容页
  `TabItem.Tag` 同源、Sections 空），目录顺序内容页第一；`SettingsWindow.xaml` 内容 TabItem
  外壳换成 `ContentPageContent`，卡片列表 XAML 原样保留。
  新增 `SettingsPageHost` 固定页壳（零分区专用）：不套页级 `ScrollViewer + StackPanel`，
  否则竖直 StackPanel 以无限高度测量，卡片 Grid 的星号行会退化成 Auto——整张列表一次性展开、
  内层 `CardScroll` 失去滚动、工具栏跟着页滚走。窗口用 `TryExtractLegacyTabContent`（M4b 抽出的
  提取逻辑，M5 起穿透外层 `ContentControl`）取内层 StackPanel，再把唯一内容根 Grid 交给固定页壳；
  结构不符记 Error 并保留原页；`_working is null` 时给可见占位。
  `MigratedPages` 顺序固定为内容 → 外观 → 数据源 → 行为 → 热键，LoadUi / 保存后刷新 /
  外观刷新 / 保存校验的页宿主遍历都包含零分区的 `_contentPage`（无副作用）。
  验收：5 页设置页截图与改动前逐字节一致；内容页滚动 / 搜索 / 添加 / 删除 / 布局工具栏行为不变。
- M6 收口：整分支 final review（aa4ac77..450046a）无 Critical；修复 2 条 Important：
  ① 页宿主创建 / LoadUi / 保存后 Reload / 外观刷新 / 目录 `Pages` 统一为标签页顺序
  「内容 → 外观 → 数据源 → 行为 → 热键」，并补 catalog 全序断言；② 阶段 2 计划加入
  `docs/README.md`「计划与规格」。顺手删除 XAML 已无引用的 `xmlns:ui`、把外观页注释从
  6/6 改为 5/6。复核通过后，阶段 2 以 18 个提交收口（`SettingsWindow.xaml` 662 行，
  内容页卡片列表保留；裸 CheckBox 仅剩卡片模板 1 处）。AOCI 因本会话无 `aoci_*` 工具未维护，
  `.aoci/` 与 `aoci*.txt` 仍待有工具的会话同步。

### 实时预览与恢复语义（2.51.1 增量）

- 预览后端：`SettingsApplier` 拆出 `ApplyCore(settings, persist)`；`Apply` 仍是完整应用，
  新增 `ApplyPreview` 只做 Normalize / SyncCards（含卡片内容与顺序）/ 引擎 / 可见性 / 立即重绘，
  不 SaveSettings、不 RebuildHotkeys、不 ApplyAutoStart、不提前结束启动动画；失败回滚与正式应用同路径。
  `OverlayController.ApplyPreview` 在应用后重算设置窗遮挡。
- 设置窗：构造参数末尾新增可选 `Func<Settings,bool> onPreview`，旧截图 / 性能探针调用点不变。
  新增 `SettingsWindow.Preview.cs`：180ms `DispatcherTimer` 防抖，`MarkDirty` / `UiChanged` 后启动；
  加载失败 / 无工作副本 / 控件回填中不启动。Tick 走 `ReadUi → TryClone → onPreview`，防重入，
  失败只进日志与状态行，不弹窗、不阻断开 / 保存。保存成功后停表并刷新 live / baseline；
  关闭放弃先停表、把 `_liveSettings` 推回叠层，再 Reload；真正关闭软件只停表不回滚。
- 按钮：底栏「恢复默认」改为「恢复」（`RestoreClick`），Reload 上次保存并应用的状态、回滚预览、
  清脏标记并显示「已恢复到上次保存并应用的状态」。原完整默认逻辑移到 `ResetAllDefaults()`，
  经 `SettingsSectionContext.ResetDefaults` 接到外观 · 主题分区新增的「恢复默认设置…」按钮；
  同排原「还原默认」改名「仅还原外观」并保留原行为。新按钮另起一行，避免四按钮把左列挤出预览缩略图。
- 验证：TestRunner 169/169（新增 ApplyPreview 不落盘 / 不注册热键 / 不改自启 / 卡片内容与顺序 /
  回滚 / 窗口计时器 / 放弃 / 恢复 / 外观默认按钮）；`--selftest --isolated` 退出 0；`dotnet format`
  通过；空 catch 27/27；控件棘轮 1/0/0；设置页 5 页截图正常（`.superpowers/live-preview/`）。
- 真实窗口探针（真实 `OverlayController` + `SettingsWindow`，临时配置目录）通过：改外观 / 卡片内容 /
  顺序后叠层设置树、卡片 Dialog、整叠物理顺序都变；放弃后回到打开前 live；保存后磁盘外观 / 顺序 /
  名称可再读；底部恢复按钮把叠层推回上次保存并清除星号；关闭放弃回滚并清除星号。

### 版本与验证

- 宿主 **2.51.1**；账号卡 1.7.0，歌词 1.4.0，数据 1.2.0，音频 1.0.0。
- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；TestRunner 162/162
  （M4e + 修复为 153，M5 新增 9：目录零分区 / 固定页壳 / 提取穿透 / 页首 legacy / 页宿主顺序）；
  `dotnet format --verify-no-changes` 通过；空 catch 27/27；控件棘轮 1/0/0（内容页卡片编辑器模板
  的裸 CheckBox 未随本轮迁移）。
- 截图：设置页 5 页 exit 0，M4c 后外观页与迁移前逐字节一致（默认 / 七种装饰纹样 / 等高线参数变化 /
  背景图选项展开 / 系统亚克力角处理灰掉 / 终末地·明日方舟·五菱三套外观包，13 种状态 × 页顶 / 滚到底 /
  1200 / 1600 / 2000 中段共 65 张）；M4c 修复再补「装饰折叠 + 纹样 = Contour」5 张，
  共 70 张逐字节一致（折叠态与迁移前嵌套 Expander 的连带收起行为对齐）。
- M4d 截图：9 种状态（默认 / 字体 / 字号 / 描边 / 对齐 / CLI / 三套外观包）× 页顶 / 1200 / 1600 / 2000
  中段 / 滚到底共 45 张外观页截图逐字节一致；五页全量 225 张同样一致。
- M4e 截图：6 种状态（浅色终末地 / 暗色终末地 / 明日方舟 / 武陵 / 纸白主题 + 自定义配色 /
  配色方案全量自定义）× 五页 × 页顶 / 1200 / 1600 / 2000 中段 / 滚到底共 150 张逐字节一致
  （中段用临时 `MIRRORPOND_SETTINGS_SCROLL_MID` 钩子，验收后删除，`git diff src/Ui/Screenshots.cs` 为空）；
  删除钩子并重新构建后，再拍 60 张页顶 / 页底同样逐字节一致。
- M5 截图：`--screenshot-settings` 五页（内容 / 外观 / 数据源 / 行为 / 热键）改动前后各一张，
  共 5 张逐字节一致；内容页含卡片列表与布局工具栏，验证固定页壳没有引入页级滚动或页边距位移。
- 未真机验证：阶段 2 未做真实鼠标/键盘 GUI 点击验收（录制热键、拖拽滚动条、内容页新增/删除/布局、
  主题导入导出对话框）；截图与 selftest 已覆盖渲染与立即模式，建议有交互桌面时补一次手工冒烟。

### 2.51.1 实时预览关键修复（2026-11-28，C1 / I1 / I2 / I3）

- `SettingsApplier` 区分运行树与 `_persistedSettings`：预览只替换运行树，正式应用才推进持久树；
  `SaveSettings` 始终写持久树，仅合并锚点、显示器身份、锁定，防止 F8 / 拖动 / 卡片旁路保存把外观、数据源、卡片内容与顺序草稿写盘。
- 托盘自启基于持久树切换，自启注册表参数也只读持久树，避免使用预览中的自启 / 最小化草稿。
- `ShowSettings` 与窗口的可选 getter 统一读取当前持久树；恢复 / 放弃不再依赖打开时的旧引用。
  宿主返回 false 与抛异常均显示失败，保留 dirty；恢复失败不 Reload、不清脏，关闭放弃失败不隐藏窗口。
- 不改 XAML、布局或设置页交互布局。其他 Minor 不在本次范围；真实鼠标 / 托盘交互仍需人工冒烟。
- 新增聚焦回归：预览期间运行期保存仅写正式树并合并 runtime 字段、正式保存推进草稿、getter 替换旧引用、
  恢复 / 放弃的 false / exception 均保留 dirty 与状态且停表。TestRunner **172/172**；Release 构建 **0 警告 / 0 错误**；
  `--selftest --isolated` 退出 **0**；`dotnet format --verify-no-changes` 通过。
### Apple 连续曲率圆角（2026-11-28）

- 外观页「角处理」新增「Apple 圆角」选项，配置值为 `Style.CornerStyle = Apple`，旧值保持原有圆角 / 切角行为。
- 卡片外轮廓、内容裁剪和描边共用连续曲率几何；投影继续沿用现有 DropShadowEffect，避免阴影边界与卡片形状脱节。

### 系统主题图标与独立动效页（2026-11-28）

- 任务栏及托盘读取 Windows `SystemUsesLightTheme`：系统浅色使用黑色品牌图标，深色使用白色品牌图标；监听系统主题通知实时刷新，Explorer 重建后仍按系统主题恢复托盘。
- 设置侧栏新增独立「动效」页，原外观动效分区整体迁入；接通保存、恢复、判脏、延迟输入提交与主题应用回填。
- 数据卡片进度条、大圆环、紧凑圆环支持平滑数值过渡，默认 220ms，可关闭或调整为 80–1000ms。首次真实采样和不可用占位直接显示；新采样从当前显示值接续，隐藏/卸载/遮挡终止动画，前台降帧。
- `Behavior.DataMeterMotion` 与 `DataMeterDurationMs` 为新增公开字段，不改变既有 DTO 字段、插件接口或 apiVersion；行为更新通过现有 `UpdateContent` 契约传入复用视图。
- 验证：Release 构建 0 警告 / 0 错误；隔离 selftest 退出 0；设置六页及卡片截图成功，动效侧栏与参数已核对；format 与两项棘轮通过。TestRunner 187 通过 / 1 失败，唯一失败为改动前已存在的 AppleGeometryUsesContinuousCurvature；未实测 Windows 明暗切换。


## 2026-11-28 · 弹窗圆角与主题边界

- 共用确认框、取色器及卡片浮层统一 8 DIP 外框圆角；设置窗确认框读取当前明暗与外观包令牌，按钮文字按对比度选择。
- 外部弹窗固定白底黑字、黑色主按钮，移除主题强调条，主题与 dark 参数不再影响无可见宿主的提示；保留现有按钮结果、Esc 和无状态符号行为。
- Release 构建 0 警告 0 错误，隔离自检退出 0，明暗对话框与取色器截图均成功并目检；格式检查通过。新增 4 项回归通过，全套复跑 191 通过、1 失败，失败仍为此前已有的 `AppleGeometryUsesContinuousCurvature`；首次全套另出现预览缓存测试偶发失败，复跑通过。


## 2026-11-28 · Apple 圆角几何测试误判修复

- 根因：WPF 将 Apple 轮廓的连续采样线合并为一个 `PolyLineSegment`；原测试比较 `Segments.Count`（Apple 1、普通圆角 8），误把段对象数量当成几何曲率。
- 改为验证实际轮廓：8、24、80 DIP 三档半径，检查闭合、中心填充、四角超椭圆内外点，以及短边半径夹取。保留原有几何实现，不通过增加无意义的段对象迎合断言。
- 临时模拟 Apple 错用普通圆角，三个半径用例均失败；恢复后全套测试 194 通过、0 失败。Release 构建 0 警告 0 错误，隔离自检退出 0，格式检查通过。

## 2026-11-29 · 弹窗主题、粒子字形边界与 CLI 光标（P2 UI-29）

- 设置窗登记当前主题提供者，确认框、取色器及扫码登录每次打开时现取明暗和外观包令牌，避免插件或颜色行缓存旧卡片配色；无可见宿主的共用弹窗继续使用中性白底黑按钮。
- 粒子采样只读取文字填充，排除描边、文字透明度和启动光标；修正粗采样像素中心偏移。共用控件按真实字形裁剪，宿主按同源字形遮罩限制移动及淡出过程，粒子不再进入字腔与文字外部。
- CLI 输入行增加约 90ms 缓出的视觉光标，打字和退格从当前显示位置接续移动；输入法组合期间恢复原生光标，导航及跨行直接定位，遵循减少动效和截图抑制。卸载解绑并停表。
- 实际窗口探针发现并修复光标重绘触发 LayoutUpdated 的刷新循环，新增有超时保护的调度回归。
- 验证：TestRunner 199 通过、0 失败；Release 构建 0 警告 0 错误；隔离自检退出 0；实际光标探针五项通过；明暗对话框、取色器与共享控件截图成功并目检。未做真实输入法候选窗交互验收；独立审阅记录见评审索引。

## 2026-11-29 · 中文输入选项、粒子目标与前台快捷键（P2 UI-30）

- 命令行新增「禁用中文输入法」选项，默认关闭，允许中文路径和参数；同步插件配置克隆与序列化，输入法处理的确认和翻页按键不触发提交或历史召回。
- 修正上一轮对粒子需求的理解：只要求目标中心严格位于真实字形填充内，运动途中可经过字形外；移除移动和淡出阶段的字形裁剪，保留纯填充采样，并增加几何校验与局部采样偏移回归。
- 设置窗口及其拥有的弹窗位于前台时暂停所有快捷键并释放系统组合键，支持普通编辑与热键录制；失焦或隐藏后恢复。暂停期间改键仍验证冲突并保留旧键，恢复失败记录日志并提示重试。
- 修复独立审阅发现的开关浅色主题覆盖及暂停改键丢失旧绑定问题，覆盖新组合键及共享组合键冲突。验证：TestRunner 208 通过、0 失败；Release 构建 0 警告 0 错误；隔离自检退出 0；首次实际窗口六项探针通过，后续复跑未能取得前台焦点，两个前台断言未通过，详见审阅记录。输入法开关明暗截图已目检；真实中文候选窗未做人工交互验收。

## 2026-11-29 · 设置体验与 AI Markdown（P2 UX-31）

- 设置新增全局搜索定位、修改数量与行标记、恢复单项/分区到上次保存、有界撤销重做；卡片删除排序可撤销，输入框保留文字撤销。支持 Ctrl+S、Ctrl+F、Tab 可见焦点及 Esc 收起搜索，热键录制优先。
- 快捷键就地显示可用、共享与系统占用，说明设置前台暂停；账号、歌词及指标补充新鲜度、旧结果和失败重试。动效页新增按草稿实时演示与重播，遵循减少动效和停止生命周期。
- 新增临时桌面布局编辑：边框/手柄移动整叠、工作区参考线和吸附；确认保存、取消回滚并恢复穿透。其它保存路径先取消未确认布局，避免临时位置落盘。
- AI 回答以零生产依赖的原生 WPF 文档显示标题、粗斜体、列表、引用、表格、代码与链接，支持选择、代码复制和主题更新；普通命令输出保持原文。支持常用 Markdown，不执行 HTML 或远程图片，不宣称完整 CommonMark。
- 审阅修复草稿新分支、未失焦恢复、模板内搜索/重绑、布局右对齐缓存、残留热键注销、歌词取消加载及畸形 Markdown 性能问题。验证：Release 0 警告 0 错误，235 项测试通过，隔离自检退出 0，格式检查及两项棘轮通过；明暗设置与 Markdown 截图成功并目检。
- 未人工验证混合 DPI 拖动、真实账号服务与 AI 联网响应；相关状态/文档/布局逻辑已自动回归。详见体验与 Markdown 审阅记录。

## 2026-11-29 · 位置编辑交接与 Markdown 排版（P2 UX-32）

- 修复设置窗隐藏后残留预览取消布局事务的交接问题；先打开工具窗再隐藏设置，失败保留重试入口，用户确认、取消或关闭后返回设置。横纵各五条对齐线共用绘制/吸附坐标，整叠边缘与中心均可吸附。
- 搜索与添加卡片移到底部，添加后定位到内容页；编辑入口改为内容页右上方的“编辑位置”；修改标记改为文字前圆点。搜索与普通下拉共用外壳、选项样式，局部恢复菜单复用现有菜单主题。
- 外观新增 Markdown 独立分区：正文、H1–H6、代码分别设置字体、字号、加粗和行高；同步主题导入导出，换肤保留文档/选区。共享数字行拒绝 NaN/Infinity，避免非法输入抛异常。
- 页级渐变移入滚动模板，滚动条在上层独立列；增加尾部留白，使最低设置可滚出渐变区。控件复用与模块化结论见本轮审阅记录。
- 验证：Release 0 警告 0 错误，244 项测试通过，隔离自检退出 0；真实窗口探针覆盖交接与底部留白，明暗设置页/Markdown 截图已目检，格式及两项棘轮通过。混合 DPI 跨屏拖动未人工验收。

## 2026-11-29 · 侧栏搜索与页内修改列表（P2 UX-33）

- 全局搜索移到左侧 Logo 下方、导航上方；匹配设置在右侧直接显示原编辑控件，并高亮模糊匹配文字。卡片名称结果保留打开卡片设置入口。
- 「修改」成为与其它页面同样式的导航项，附未保存数量；右侧按设置行归组展示修改，支持继续编辑和逐项恢复。条件隐藏或失效的行仍提供修改标题与恢复入口。
- 添加卡片与编辑位置移到布局设置下方同排；撤销、重做移到底部，与恢复、保存并应用同排，移除底栏关闭按钮。状态提示自动换行，底栏独占高度。
- 抽出同源搜索匹配与控件迁移逻辑；保留原绑定、数据上下文、父级条件显隐和禁用状态，换树、换肤、保存、导航与释放前归还原位置，输入期间避免重挂导致丢失焦点。
- 独立审阅发现的条件显隐与 Esc 退出焦点问题已修复并复核。验证：Release 0 警告 0 错误，247 项测试通过，隔离自检退出 0；明暗设置及最小窗口的内容、搜索、修改页截图已目检；格式检查和两项棘轮通过。未使用桌面输入自动操作，真实输入法候选窗未人工验收。

## 2026-11-29 · 启动修改与外观包折叠（P2 UX-34）

- 修复行为页将 DPI 小数坐标按整数回填，首次预览产生横纵位置两项未保存修改的问题；回填采用无损数值格式，真实手工修改照常记录。
- 外观包一次切换的真实字段差异默认折叠，支持展开、单项恢复及整组恢复；其它修改单列。分组归属随草稿历史保存，手改脱组、撤销及重做一致。
- 整理原有 Win10 窗口圆角区域回退、设置页设计语言文档和卡片/图标/等高线设计素材；代理备份及第三方网页快照留在本地并忽略，不随项目提交。
- 验证：Release 0 警告 0 错误，249 项测试通过，隔离自检退出 0，明暗最小窗口折叠/展开截图、格式检查及两项棘轮通过。独立审阅发现的分组历史问题已修复并复核；Win10 区域回退未在 Win10 真机验收。
