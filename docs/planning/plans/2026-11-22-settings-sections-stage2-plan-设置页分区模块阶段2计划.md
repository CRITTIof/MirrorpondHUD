# 设置页分区模块（阶段 2）实施计划

> **For agentic workers:** 按 lane/里程碑执行；每批完成一个可运行切片再 review，不逐任务串行 review。
> 设计权威：`docs/planning/specs/2026-11-21-settings-control-modularization-design-设置页控件模块化设计.md` §5–§7。
> 方法：`docs/planning/specs/2026-11-14-parallel-review-method-design-并行审阅方法设计.md` §9。

**Goal:** 把 23 个 `SectionTitle` 分区迁成 `ISettingsSection` 模块，`SettingsPageHost` 支持混排与按需实化；先行为页试点，再数据源/热键/外观/内容。

**Architecture:** `ISettingsSection` 只依赖 `SettingsSectionContext`；`SettingsSectionHost` 负责 Expander/懒创建；`SettingsPageHost` 负责页级滚动、legacy 混排、Load/Read/Reload；`SettingsSectionCatalog` 显式注册页面与分区。模块用 `CardSettingsForm`/`Card*` 搭界面，几何用 `SettingsFormProfile.SettingsPage`。

**Tech Stack:** .NET 8 / WPF、xUnit、PowerShell 棘轮；零 NuGet。

## 里程碑

### M0 框架（1 个实现者，单写）

- 新增 `src/Ui/Settings/ISettingsSection.cs`、`SettingsSectionContext.cs`、`SettingsPageDefinition.cs`、`SettingsSectionHost.cs`、`SettingsPageHost.cs`、`SettingsSectionCatalog.cs`。
- 契约按设计 §5.1；`SettingsSectionContext` 至少包含 `Settings`、`Dark`、`Style`、`Changed`、`SetStatus`、`OnPosition`、`Devices`。
- `SettingsSectionHost : Expander`：套 `SettingsSection` 样式，首次展开创建 body，已创建才 `Reload/Commit/Validate`。
- `SettingsPageHost : UserControl`：`ScrollViewer + StackPanel`，支持 `legacyContent` 与模块分区共存；页级 `Reload/CommitPendingEdits`。
- `SettingsSectionCatalog`：显式 `SettingsPageDefinition` 列表；先注册行为页。
- 单测：目录/顺序/懒创建/未创建不提交/混排（不依赖 WPF 的部分用纯逻辑；WPF 用 STA 测试）。

### M1 行为页试点（同一实现者，M0 后）

- 新增 `src/Ui/Settings/Sections/BehaviorSections.cs`（或四个文件）：
  - `behavior.window`：显示模式、锚点/位置、固定宽度。
  - `behavior.startup`：开机自启、启动最小化、托盘。
  - `behavior.diagnostics`：日志等级。
  - `behavior.files`：配置文件路径、打开目录/日志。
- 用 `CardSettingsForm` + `SettingsPage` 档位；行内提示用 `AddRow(..., hintSpacing)` 对齐旧页。
- 删除 `SettingsWindow.xaml` 行为页原内容，改为 `ContentControl` 页宿主；删除/迁移 `LoadUi`/`ReadUiCore` 中行为页字段与 `SettingsWindow.Behavior.cs` 处理器。
- `SyncAnchor` 通过页宿主转发到 `behavior.window`；未创建时忽略。
- 验收：5 页截图（行为页与旧版逐字节一致）、build/TestRunner/selftest/format/棘轮；保存/恢复默认/Reload 不回归。

### M2 热键页

- 2 个分区：`hotkeys.global`（3 个全局热键 + 底部提示，普通 Expander）与扁平 `hotkeys.cards`（卡片动作面板，无外壳，卡片组与「全局」同级）；迁移录制/清空/卡片动作面板；保留冲突提示与 `IsValid`。
- 同一套 `ISettingsSection`；热键框校验逻辑不复制。

### M3 数据源页

- 已完成：7 个分区 `data.refresh` / `data.devices` / `data.gpu` / `data.drives` / `data.network` / `data.keyboard` / `data.nvidia`；
  `ISettingsDeviceSource` 扩成 GPU / 网卡 / 磁盘 / 采样候选统一入口，新增可选 `ISettingsSectionVisibility` 与 `ISettingsSectionHostMargin`；
  保留后台快照、冷缓存占位、失败状态行与保存保护；fix round 1（I-1）后失败保护按设备区分：GPU / 网卡保留失败落定前的值，
  磁盘只在快照不可用时恢复装载白名单，快照可用时仍按面板勾选写回。
- 先窗预热、首次展开读快照，不在展开时重新枚举。

### M4 外观页

- 11 个分区；按 `appearance.theme/palette/cards/text/cli/background/decoration/contour/motion/endfield/advanced` 拆；复杂预览保留自定义控件。
- 每迁一个分区跑 endfield/arknights/wuling 三包截图；`SettingsColorPicker` 行保持 Fixed248。
- **已完成 M4a（自下而上起点）**：注册 `appearance` 页与 `appearance.advanced`（高级 / Order 100）。
  外观页仍是大段 legacy XAML，窗口在创建页宿主时从外观 TabItem 的 `ScrollViewer` 提取内层 `StackPanel`、
  清零页边距后作为 `legacyContent` 交给 `SettingsPageHost`；`BuildCollapsibleSections` 先包裹，页宿主
  `EnsureLegacyWrapped` 对已包裹子树 0 命中。玻璃五个字段全部移入模块（走 `AppearanceChanged`），
  窗口删除玻璃 Load/Read、事件与 `UpdateGlassUiState`；`UpdateContextUiState` 改为按设置树重算圆角行，
  由新增的 `context.RefreshContextUiState` 触发。剩余 10 个分区继续按自下而上顺序迁移。
- **已完成 M4b**：`appearance.motion`（动效 / 60）与 `appearance.endfield`（终末地视觉 / 70）接在 legacy 之后、
  `appearance.advanced`（100）之前；两个分区只走 `AppearanceChanged`，窗口删除对应 Load/Read、事件订阅与
  `SettingsWindow.Endfield.cs` / `SettingsWindow.Behavior.cs`，`UpdateContextUiState` 只保留圆角 / 描边 / 背景图；
  外观 XAML 删除「动效」「终末地视觉」两段（裸 CheckBox 20→7）；M4a 的 legacy 提取抽成
  `SettingsWindow.TryExtractLegacyTabContent(TabItem, out StackPanel)` 并用 STA 测试锁住成功 / 失败形状。
  剩余 8 个分区（等高线 → 装饰 → 背景 → CLI → 文字 → 卡片 → 配色 → 主题）继续按自下而上顺序迁移。
- **已完成 M4c**：`appearance.background`（背景 / 30）、`appearance.decoration`（装饰 / 40）与
  `appearance.contour`（等高线 / 50）接在 legacy 之后、动效（60）之前；背景图选择走
  `context.PickImageFile` 宿主回调，颜色框通过 `context.RegisterColorSource` 与「配色方案」镜像行
  双向同步；旧 `UpdateDecorationUiState` 拆成装饰分区密度行显隐 + 等高线分区可见性（`VisibilityHub`），
  等高线用 `ISettingsSectionHostMargin(0,-12,0,24)` 补回迁移前嵌套组间距；窗口删除对应 Load/Read、
  事件与 `PushAppearanceControls` 逐控件回填，外观 XAML 删除三段（裸 CheckBox 7→4）。
  剩余 5 个分区（CLI → 文字 → 卡片 → 配色 → 主题）继续按自下而上顺序迁移。
- **已完成 M4c 修复 round 1**：数字框拆交互 / 保存两条提交路径（交互 `notify=true` + 回车收焦点、
  保存前 `notify=false`，补 `GotFocus` 全选），10 个已迁数字框逐个加测试；`SettingsPageHost` 把分区
  展开态登记进 `context.ExpansionHub`，等高线恢复「折叠装饰连带收起」的嵌套组语义；`UpdateAppearance`
  转发已创建分区的 `RefreshAppearance`，`PickImageFile` 失败写状态行，配色镜像双向同步补窗口接线测试。
- **已完成 M4d**：`appearance.cards`（卡片 / 12）、`appearance.text`（文字 / 15）与
  `appearance.cli`（CLI 交互面板 / 20）接在 legacy「主题 / 配色方案」之后、「背景」（30）之前；
  字体表后台枚举 / 缓存 / 筛选视图整体从窗口迁进文字分区（`WarmFontCache` 挂模块），
  卡片对齐、文字令牌与描边选项、CLI 四个尺寸框全部走 `AppearanceChanged`；CLI 数字框保留
  回车 / 失焦提交、非法标红、超范围钳制与「单条高度 ≤ 面板最大高度」；文字 / 描边颜色登记到
  配色镜像。窗口删除三段 XAML（裸 CheckBox 4→1）、Load/Read、事件、`BindNumberBoxes` /
  `BindCliBoxes` / 字体表与筛选、`UpdateContextUiState` 与 `PushAppearanceControls` 逐控件回填；
  `SyncPreviewStyle` 删除（模块事件即写树，预览直接读树），新增 `context.RefreshPreview`
  让字体表后台回填后补一帧缩略图；新增 `ISettingsSectionTransientState` 与
  `ISettingsSectionPendingEdits` 两个可选契约。剩余 2 个分区（配色 → 主题）继续迁移。
- **已完成 M4e（外观页收尾）**：`appearance.theme`（主题 / 10）与 `appearance.palette`（配色方案 / 11）
  迁成模块，Order 统一为 theme 10 / palette 11 / cards 12 / text 15 / cli 20 / background 30 /
  decoration 40 / contour 50 / motion 60 / endfield 70 / advanced 90，页宿主按下发顺序创建。
  主题分区整体接管列表（主题 / 卡片外观包 / 设置页外观包）、主题套用、预览底色、导入 / 导出 /
  还原默认与右侧缩略预览（OverlaySurface / 双 RTB / 签名 / 防抖缓存全部迁入）；文件对话框走
  `context.PickThemeImportFile` / `PickThemeExportFile`，无宿主回调时按钮禁用 + 可见提示。
  配色方案分区用新增 `SettingsColorRegistry`（挂 `context.Colors`）建 15 行
  `CardColorPicker`（Fixed248），与原位置颜色框双向同步；无原控件的行直接读写 Style。
  窗口删除 `BuildThemeList` / `BuildColorMirrors` / `PushAppearanceControls` / `RenderThemePreview` /
  `SyncPreviewStyle` 残留及全部外观 XAML，TabItem 只留 `AppearancePageContent`，
  `TryExtractLegacyTabContent` 与外观 legacy 提取删除；窗口只保留对话框、设置页资源防抖与
  外观落树后的宿主收口。**外观页 11/11 分区迁完，无 legacy。**
- **前置（阶段 2 fix round 1 记录）**：当前 `SettingsPageHost` 的混排模型是「legacy 全部在前、模块按 `Order` 接在其后」，不支持按 `Order` 插进 legacy 中间。外观页要按分区顺序从上到下混排迁移，M4 开工前必须先支持 legacy 段按 `Order` 插入，或改为自下而上迁移；不要靠重排 `Order` / 整体重写 XAML 绕过。M4a 采用后者。

### M5 内容页外壳

- 卡片列表保持 `CardEditor`；只把页壳换成 `SettingsPageHost`，不强行套分区契约。
- **已完成 M5**：目录注册零分区页 `content`（Title 内容 / IconGlyph 与 XAML 内容页 Tag 同源 /
  Sections 空，目录顺序第一）；`SettingsWindow.xaml` 内容 TabItem 外壳换成 `ContentPageContent`，
  卡片列表 / `CardEditor` / `Cards.cs` 逻辑不动。内容页页壳用 `SettingsPageHost` 固定模式：
  不套页级 `ScrollViewer + StackPanel`（竖直 StackPanel 的无限高度会把卡片 Grid 星号行压成 Auto），
  窗口用 `TryExtractLegacyTabContent`（穿透外层 `ContentControl`）取出 legacy 内层 StackPanel，
  再把唯一内容根 Grid 交给固定页壳；失败保留原页并记 Error，`_working is null` 给可见占位。
  `MigratedPages` 与 LoadUi / 保存后刷新 / 外观刷新 / 保存校验遍历顺序为内容 → 外观 → 数据源 →
  行为 → 热键（零分区无副作用）。验收：5 页截图与改动前逐字节一致，内容页滚动 / 搜索 / 添加 /
  删除 / 布局工具栏行为不变。

### M6 门禁/文档/AOCI

- **已完成（2026-11-28）**：全量门禁 build 0/0、TestRunner 162/162、`--selftest --isolated` 0、
  5 页截图、format、空 catch、控件棘轮通过；整分支 final review 的 2 条 Important（页遍历/目录顺序、
  docs/README 索引）已修复并复审通过。
- `SettingsWindow.xaml` 当前 662 行，其中约 246 行为计划明确保留的内容页卡片列表；阶段 2 不再承诺
  <400 行，目标改为“除内容页卡片列表外无设置页 legacy”。裸 CheckBox 仅剩内容页卡片模板 1 处，
  基线保持 1，待内容列表后续迁移再降。
- 更新速查表/AGENTS/changelog；阶段 2 计划进 docs/README；AOCI 维护因本会话 `aoci_*` 工具不可用，
  未执行、索引保持未同步，需后续有工具的会话补。

## 验收（每个里程碑）

- build 0/0；TestRunner 全绿；`--selftest --isolated` 0；`--screenshot-settings` 对应页与旧版逐字节一致（除已确认差异）；format/空 catch/棘轮通过。
- 未创建分区不丢设置；保存/恢复默认/导入主题/Reload 四条路径回归。
- 新增文件只落在 `src/Ui/Settings/**` 与必要的 `SettingsWindow.*`/XAML；不改 DTO/P-Invoke。

## 非目标

- 不重写外观页复杂预览控件；不合并配色方案两个编辑面；不扩 `.mptheme` settingsAppearance。
