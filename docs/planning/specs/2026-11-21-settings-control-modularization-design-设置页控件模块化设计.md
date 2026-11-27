# 设置页控件模块化设计（方案 B）

> 状态：提案（待批准）· 2026-11-21 · 范围：设置窗的控件层、分区模块层与门禁层。
> 本轮只出设计，不实现代码；批准后另写实施计划。
> 关联：[模块化现状评审](../../research/modularity-review-模块化现状评审.md)、[UiKit 控件速查表](../../guides/ui-control-catalog-UiKit控件速查表.md)、[设置窗卡顿诊断](../../archive/reviews/2026/2026-11-21-settings-stutter-diagnosis-设置窗卡顿根因与重构方案.md)。

## 1. 问题与目标

### 1.1 现场

设置窗当前是「一个大 XAML + 按页拆分的 code-behind + 若干临时行控件」；code-behind 已拆成 11 个 partial（Appearance / Theme / Cards / Hotkeys / Behavior / Sources / Load / Save / Sections / xaml.cs），`SettingsWindow.Sections.cs` 另有运行时把 `SectionTitle` 自动包成 Expander 的 `BuildCollapsibleSections`。迁移时要决定这套自动包裹与模块分区如何共存。

- `src/Ui/SettingsWindow.xaml` **1682 行、5 个 Tab、23 个 `SectionTitle`**；外观页单页 140 个 `x:Name`。
- 复选框有两套模板：`Theme.xaml:413` 的全局隐式 `CheckBox`（15×15、圆角 2、Path 勾）与 `CardFormControls.cs:205-273` 的 `CardToggle` 自绘回退（18×18、圆角 4、`✓` 文本）。`CardToggle` 在有全局样式时会换用全局样式，但两套模板与两套尺寸语义都留在代码里。
- 颜色有三套行 UI：`HudColorPicker` 模态取色器（`HudColorPicker.cs:20-66`）、`CardColorPicker` 内联行（`CardFormControls.cs:568-672`，无取色按钮）、宿主 `SettingsColorRow` 内联行（`SettingsColorRow.cs:16`）。设置页还有 8 组裸 `TextBox + 选择…` 颜色行（`SettingsWindow.xaml:637/728/801/857/960/990/997/1016`）与 15 行“配色方案”镜像（`SettingsWindow.Load.cs:744-766`）。
- 颜色校验有两套语义：`Settings.IsHexColor` 只认严格 7 位；`CardPalette.TryParseColorText` 接受 6/8 位灵活值；`ColorPickerMath.TryParseHex` 再包一层。
- 控件检索是建议性的：`tools/find-control.ps1` 只查速查表、不阻断构建；脚本注释里的“新增公开类型必须登记”硬门禁（M1）尚未实现。

### 1.2 目标

1. **一个概念一个权威控件**：复选框、颜色字段、取色入口各只有一个实现/入口。
2. **设置页分区模块化**：每个分区是一个可注册、可加载/提交/校验的模块；新增设置项只加模块或模块内一行，不再往 1682 行 XAML 里复制。
3. **可发现、可执行**：速查表给出权威/废弃，构建门禁能拦住新造轮子；旧重复按棘轮逐步清零。
4. **不改变现有行为与视觉**（除颜色字段新增“选择…”按钮这类经过确认的预期变化），不引入 NuGet，不改 DTO/P-Invoke/XAML 契约。

### 1.3 非目标

- 不重写设置模型（`Settings` DTO、`SchemaVersion`、迁移逻辑不动）。
- 不把设置窗拆成独立程序集，不改插件 ABI。
- 不在本轮做主题系统重写、卡片插件设置契约重写。
- 不追求一次迁移完 5 个页签；按页独立上线，未迁页保持旧实现。

### 1.4 反目标

- 为了“统一”而把复杂页（外观主题预览、等高线预览）硬塞进通用表单，导致能力下降。
- 用大爆炸重构换取“XAML 变短”，但行为/视觉回归无法逐页验证。
- 只加文档/门禁而不删除现有重复实现。

## 2. 方案选择

| 方案 | 内容 | 结论 |
| --- | --- | --- |
| A. 只收敛控件 + 门禁 | 去重复、加检查脚本，不动页面结构 | 解决本轮两类控件，但 1682 行 XAML 仍是复制温床 |
| **B. 三层完整（采用）** | 控件收敛 + 分区模块 + 门禁 | 同时解决重复与页面结构，可按页渐进 |
| C. 只做注册表/检索 | 扩充速查表与登记检查 | 只能防未来，现有重复不动 |

采用 B。理由：本轮痛点是控件重复，但根因是“没有分区承载 + 没有硬门禁”；只做 A 会把问题推迟到下一次。

## 3. 总体架构

三层，逐层依赖：

```
宿主设置窗（壳）
  └─ SettingsPageHost（页容器）
       └─ SettingsSectionHost（分区，懒创建）
            └─ ISettingsSection 模块（代码搭界面）
                 └─ CardSettingsForm + CardToggle + CardColorPicker（UiKit 权威控件）
                      └─ Theme.xaml 单一模板 / HudColorPicker 单一模态
```

约束：
- 模块只依赖宿主提供的 `SettingsSectionContext` 与 UiKit 控件，不直接摸 `SettingsWindow`。
- 控件的视觉模板只来自 `Theme.xaml`（颜色/尺寸令牌）与 UiKit 的单一模板；模块禁止自绘第二套。
- 门禁是第三层，不是可选项；没有门禁的模块化会在半年内重新退化。

## 4. 控件层设计

### 4.1 复选框：一个模板、两种使用方式

决定：**`Theme.xaml` 的全局隐式 `CheckBox` 样式是唯一模板**；`CardToggle` 不再自绘模板，只负责字体/前景/风格的轻量适配。

- 删除 `CardToggle.BuildToggleTemplate` 与 18px 回退分支。
- `CardToggle.ApplyStyle`：设置字体/前景后，`Style = Application.Current.TryFindResource(typeof(CheckBox)) as Style`；取不到时记录 `Log.Warn` 并保持默认样式，绝不回退到第二套自绘模板。
- 新代码（模块）统一用 `CardToggle`；旧 XAML 的裸 `CheckBox` 通过门禁基线暂时允许，随页面迁移逐步减少，迁移完成后清零。
- `Theme.xaml` 的 `CheckBox` 样式加注释：它是设置页/卡片设置共用的唯一复选框模板，禁止在别处复制 `ControlTemplate`。

验收：全仓库只有 `Theme.xaml` 定义 `ControlTemplate TargetType="CheckBox"`；`CardToggle` 无自绘模板；有/无宿主资源时行为可解释（有资源=主题样式，无资源=默认样式+Warn）。

### 4.2 颜色字段：一个内联控件、一个取色模态

决定：**扩展 `CardColorPicker` 为唯一内联颜色字段**，删除宿主 `SettingsColorRow`；`HudColorPicker` 仍是唯一取色模态。

`CardColorPicker` 新增/明确：

- `AllowEmpty`：允许空值（“空 = 跟随强调色”等语义），空值不标红。
- `Hint`：说明文案；默认走 ToolTip，设置页表单档位（§4.4）可在行内渲染提示，避免 23 处说明退化成悬浮提示。
- `Dark`：取色模态的明暗（宿主设置窗注入；插件卡片默认 false）。
- `PickerButton`（或 `ShowPicker`）：行尾“选择…”按钮；点击调用 `HudColorPicker.Pick(Window.GetWindow(this), Value, Dark, _style)`。
- `Mode`：`Flexible`（6/8 位，默认）或 `StrictRgb`（严格 7 位）；校验统一走 `CardPalette.TryParseColorText(text, mode, out color)` 的新重载。
- `Layout`：`Adaptive`（默认，卡片设置，保持旧三列且不显示取色按钮）或 `Fixed248`（宿主配色矩阵：固定 248px、色块在输入框右侧、带“选择…”按钮）；只影响宿主调用，不改卡片默认视觉。插件卡片是否也显示取色按钮留后续评估。
- `IsValid`、`ValueChanged`、`InnerTextBox` 保留。

迁移：
- 删除 `src/Ui/SettingsColorRow.cs`。
- `BuildColorMirrors` 的 15 行改为 `CardColorPicker`；原 8 组裸 `TextBox + 选择…` 改为 `CardColorPicker`，并删除各自的 `Pick*Click` 处理器与 `PickColor` 包装（或只保留一个宿主级工厂）。
- `SettingsWindow.xaml` 中颜色行只剩一个控件；颜色镜像的同步逻辑收敛到宿主一个 helper，不再每种颜色写事件。
- `CardSettingsForm.AddColor` 返回 `CardColorPicker`，增加 `AddColorField(label, value, allowEmpty, mode)`；卡片设置与宿主设置共用同一控件。

校验语义：
- `CardPalette.TryParseColorText` 是 UI 层唯一颜色文本解析器，新增 `ColorTextMode` 明确“严格 7 位/灵活 6 或 8 位”。
- 提交归一化：输入期允许用户省略 `#`、大小写、6 位；`ValueChanged` / `CommitPendingEdits` 时统一归一化为 `#RRGGBB` 或 `#AARRGGBB` 再回填并写入设置树，保证 UI 接受的值与模型严格口径一致（严格模式拒绝 8 位）。模型 `NormalizeColorToken` 仍是最后兜底，但 UI 不再把“会被模型丢弃的值”显示为合法。
- `Settings.IsHexColor` 只保留给模型归一化（严格 7 位字段），并加注释说明它不是 UI 校验入口；UI 不再直接调它。
- `ColorPickerMath.TryParseHex` 继续委托 `CardPalette`，不新增语义。

验收：
- 全仓库只有 `CardColorPicker` 构造颜色行；`SettingsColorRow` 不存在；`HudColorPicker.Pick` 的调用点只有 `CardColorPicker` 与截图面板（后者用 `CreatePanel`，不是 `Pick`）。
- 严格/灵活字段的允许值有清单；非法值标红不写设置树；空值语义按字段配置。

### 4.3 表单构造

- 模块内一律用 `CardSettingsForm` 的 `AddRow/AddText/AddPassword/AddToggle/AddSelect/AddNumber/AddColor/Segmented/Description/Divider` 搭行。
- `CardSettingsForm` 增加 `AddColorField`（见上）；`AddToggle` 继续返回 `CardToggle`。
- 模块禁止直接 `new CheckBox/ComboBox/Slider`；确有特殊控件时用 `// allow-settings-control: 原因` 注释，并登记到门禁例外表。
- 复杂分区（主题预览、等高线预览）允许自定义 `FrameworkElement`，但外层仍走 `CardSettingsForm` 的行，且颜色/复选框仍用权威控件。

### 4.4 设置页表单档位（视觉一致性）

`CardSettingsForm` / `CardFormRow` 当前是卡片设置口径：标签列 118px、行距 8、标签字号 12、没有行内提示位。设置页现状是标签列 110px、行距 10、标签字号 13、23 处行内说明。为了迁移后外观页像素级一致，增加一个**宿主专用档位**：

- `SettingsFormProfile`：标签列宽 110、行距 10、标签字号 13、`HintSpacing` 主模式 10、`HintIndent` 110（提示对齐内容列）、支持行内 Hint 行；卡片默认 `HintSpacing` 3、`HintIndent` 0；
  旧页的说明间距并不全是 10（还有 8 与少数自定义值），需要行级例外时用 `CardSettingsForm.AddRow(..., hintSpacing)` / `CardFormRow.HintSpacing` 逐行覆盖；
- 仅 `SettingsPageHost` 创建的模块设置该档位；`CardSettingsForm` 默认仍是卡片口径，9 张内置卡设置页不变；
- 颜色行用 §4.2 的 `Fixed248` 布局，保持现有配色矩阵三/四列与色块位置。

这是阶段 1 的额外工作（约 1–2 天），换取“外观页截图逐字节一致、23 处说明保持行内”。如果不接受这个成本，备选是允许重建基线（见 §10.1）。

### 4.5 外观包与控件皮肤契约

现状：
- `SettingsAppearancePack` 是设置页专属外观包，已有 33 键明暗 palette、窗口/导航/按钮圆角、`SectionMarker`、`Texture`，以及 `NavItemStyle` / `SectionTitleStyle` 两个 recipe 键。
- `SettingsAppearanceRuntime` 只按 key 替换 `Theme.xaml` 中**已存在**的 Style，外部包不能注入 XAML；缺失/类型不符会回退默认。
- `.mptheme` 只描述卡片外观；设置页外观是独立内置包，由 `AppearancePack.SettingsAppearanceId` 联动。两者是两套目录，不能混用。
- 结论：模块化控件若自绘、硬编码颜色或没有稳定的 Style key，外观包就改不动它；因此“控件皮肤契约”必须和控件收敛一起设计。

契约：

1. **每个设置控件/部件有稳定 Style key，默认样式在 `Theme.xaml`**：

| 控件/部件 | Style key | 外观包可定制 |
| --- | --- | --- |
| 分区容器 | `SettingsSection`（已有） | Expander 模板、Header、Body |
| 表单行 | `SettingsFormRow` | 背景/边框；行距由 §4.4 Profile 决定 |
| 表单标签 | `SettingsFormLabel` | 字体族、前景；字号由 §4.4 Profile 决定 |
| 行内提示 | `SettingsFormHint` | 字体族、颜色；字号走该 Style（12px 基线），间距由 `HintSpacing` 主模式 + 行级覆盖决定，缩进由 `HintIndent` 决定 |
| 复选框 | `SettingsCheckBox` | 方框模板、勾选态、禁用态 |
| 文本输入 | `SettingsTextInput` | TextBox 模板、内边距 |
| 下拉 | `SettingsSelect` | ComboBox 模板、弹层 |
| 数字输入 | `SettingsNumber` | 输入 + 步进按钮 |
| 滑杆 | `SettingsSlider` | 轨道、Thumb、刻度 |
| 分段选择 | `SettingsSegmented` | 按钮组、选中态 |
| 颜色标签 | `SettingsColorLabel` | 字体、字号、前景 |
| 色块 | `SettingsColorSwatch` | 预览块边框/圆角/尺寸 |
| 颜色输入 | `SettingsColorInput` | TextBox 模板 |
| 取色按钮 | `SettingsColorPickerButton` | “选择…”按钮 |
| 分隔线 | `SettingsDivider` | 线宽/颜色/间距 |
| 页容器 | `SettingsPageShell` | 页面背景、内边距 |

几何归属：标签列宽、行距、标签字号、提示间距与缩进由 `SettingsFormProfile` 决定；提示按主模式匹配、例外逐行覆盖（`CardFormRow.HintSpacing`）；
外观包 recipe 只改字体族、前景、背景与叶子模板，**不覆盖几何**。这样 110/10/13 基线与 23 处行内提示不会因切换外观包漂移；若将来确需按包改几何，必须新增显式 Profile 令牌，而不是依赖 Style setter。

2. **两层策略，避免为不存在的需求重写布局**：
   - **叶子控件/可模板化控件**：`CheckBox`、`Expander`、`Button`、`TextBox`、`ComboBox`、`Slider` 本身有模板，外观包按上表 key 替换 Style/`ControlTemplate`；这是主要定制面。
   - **组合控件**：`CardFormRow`、`CardColorPicker` 保持现有 Grid 布局，但每个可见部件用上表的具名 Style（标签/提示/色块/输入/按钮）；外观包可改颜色、字体、边框、圆角、叶子模板，布局由 §4.4 Profile 的几何令牌控制。结构级变化（标签在上、色块在左）**不在 B 范围**，只有出现真实需求时再把组合控件升级为 `Control` 模板（阶段 4 预留 `PART_*` 命名）。
   - `CardToggle` 继承 `CheckBox`，宿主套 `SettingsCheckBox`，插件卡片继续用全局隐式样式。
   - `CardSettingsForm` 仍是容器，只管行顺序；单行由 `SettingsFormRow` 控制。
   - `CardSegmentedControl` 的子按钮走 `SettingsSegmented`/`CardButton`；主题预览、等高线预览是例外：只暴露 `ApplyStyle` + DynamicResource，外观包不改结构，文档标注为“不可模板化例外”。

3. **运行时分发**：
   - `SettingsAppearancePack` 增加 recipe 字段（默认值即上表 key）：`FormRowStyle`、`FormLabelStyle`、`FormHintStyle`、`CheckBoxStyle`、`TextInputStyle`、`SelectStyle`、`NumberStyle`、`SliderStyle`、`SegmentedStyle`、`ColorFieldStyle`、`ColorSwatchStyle`、`ColorPickerButtonStyle`、`DividerStyle`、`PageShellStyle`。
   - `SettingsAppearanceRuntime.Apply` 逐个解析：`Application.Current.TryFindResource(key)` → 校验 `TargetType` 与目标控件兼容 → 写入宿主模块使用的 `Settings*` 资源键；缺失/类型不符只 `Log.Warn` 并保留默认，不崩。
   - 优先级：包 recipe > 默认 `Settings*` Style > 隐式样式。宿主模块只引用 `Settings*` key；插件卡片继续用隐式样式，避免两套视觉互相污染。
   - 几何默认值仍由 §4.4 的 `SettingsPageFormProfile` 提供；外观包可通过 `SettingsFormRow` 模板或新增 `LabelWidth/RowSpacing` 令牌覆盖，但默认必须与迁移前一致。

4. **外观包作者面**：
   - 阶段 B 先扩展**内置** `SettingsAppearanceCatalog` 的 recipe 字段（endfield / arknights / wuling 三包都能覆盖新控件），不改 `.mptheme` schema。
   - 第三方 `.mptheme` 内嵌 `settingsAppearance`（palette + geometry + recipe + texture）作为**阶段 4 可选扩展**：需要 schema 版本与运行时注册表，避免把卡片包和设置包混成一个文件。B 不实现，但契约字段按可序列化形状设计，后续无需重写控件。
   - 外观包不得注入 XAML/代码；只能引用已存在的 key，防止主题包变成代码执行入口。

5. **验证**：
   - `SettingsAppearanceContractTests`：每个 `Settings*` key 存在、`TargetType` 正确；内置三包逐 key 解析成功；缺失 key 产生 Warn 且不崩。
   - 截图矩阵：`endfield` / `arknights` / `wuling` × 迁移页，迁移前后对比；模板化控件默认模板必须与迁移前视觉一致。
   - 门禁：`check-settings-controls.ps1` 增加“模块内不得出现本地 `SolidColorBrush`/硬编码颜色”的扫描；新增 `Settings*` Style key 必须登记速查表。

## 5. 分区模块层设计

### 5.1 契约草案

```csharp
// src/Ui/Settings/ISettingsSection.cs（宿主内部，不进 Contracts，不动插件 ABI）
public interface ISettingsSection
{
    string Id { get; }          // "appearance.theme" / "data.devices"
    string Title { get; }       // 分区标题
    int Order { get; }          // 同页排序

    // 首次展开时才调用；返回分区主体（通常由 CardSettingsForm 构建）。
    FrameworkElement CreateView(SettingsSectionContext context);

    // 设置被外部替换（导入主题/恢复默认/Reload）时刷新已创建视图。
    void Reload(Settings settings);

    // 保存前的最终提交（文本框失焦/回车等延迟提交），与 ICardEditorCommit 同语义。
    void CommitPendingEdits();

    // 返回 null = 通过；否则给用户看的错误说明。
    string Validate(Settings settings);
}

public sealed class SettingsSectionContext
{
    public Settings Settings { get; init; }      // 当前工作副本，模块直接写回
    public bool Dark { get; init; }              // 设置窗明暗
    public StyleSettings Style { get; init; }    // 当前外观令牌
    public Action Changed { get; init; }         // 标脏 + 刷新预览/主题名
    public Action<string> SetStatus { get; init; } // 状态行
    public Func<string, string> PickColor { get; init; } // 统一取色入口（CardColorPicker 默认实现）
    public ISettingsDeviceSource Devices { get; init; }  // 设备快照；窗口打开时预热
}

public sealed class SettingsPageDefinition
{
    public string Title { get; }
    public string IconGlyph { get; }
    public IReadOnlyList<Func<SettingsSectionContext, ISettingsSection>> Sections { get; }
}
```

说明：
- `CommitPendingEdits` 复用现有 `ICardEditorCommit` 的语义；如命名想统一，可让 `ISettingsSection` 继承 `ICardEditorCommit`，但类型仍放宿主层。
- `CreateView` 接收 `context`，模块把控件改动直接写回 `context.Settings` 并调 `context.Changed()`；不再依赖宿主 `ReadUi` 逐控件读取。
- `Reload` 只在视图已创建时调用；未创建的分区在首次创建时从当前 `_working` 读取，所以“没打开过的分区”不会丢设置。
- `ISettingsDeviceSource` 只暴露 `BeginEnumeration()`、当前 GPU/网卡/磁盘/显示器快照与 `Failed`；宿主在 `ShowSettings` 时预热，模块首次展开直接用当前快照，失败走状态行/占位，不阻塞创建；不在每次展开时重新枚举。

### 5.2 宿主与懒创建

- `SettingsSectionHost : Expander`：套用现有 `SettingsSection` 样式，`Header = section.Title`；首次 `Expanded` 时调用 `CreateView`，之后复用。
- `SettingsPageHost : UserControl`：`ScrollViewer + StackPanel`；按 `SettingsPageDefinition.Sections` 顺序创建 `SettingsSectionHost`。
- `SettingsWindow.xaml` 保留导航/标题/状态行；每个 `TabItem` 的内容改为 `<ContentControl x:Name="...PageHost" />` 或由代码注入 `SettingsPageHost`。
- 迁移期混排：`SettingsPageHost` 支持 `legacyContent`（旧 XAML 片段）与模块分区共存；模块按 Order 插入，`BuildCollapsibleSections` 只处理 legacy 子树。每迁一个分区，删除对应 XAML 段落并下调门禁基线，避免整页一次切换。
- 外观页（M4）是自下而上迁移：`Order` 接在 legacy 之后的模型正好够用，所以不先改造按 `Order` 插进 legacy 中间。页 XAML 暂不换成 `ContentControl`，窗口在创建页宿主时从外观 `TabItem` 的 `ScrollViewer` 提取内层 `StackPanel`（先从父级摘下、页边距清零），作为 `legacyContent` 传进去，再把 `TabItem.Content` 换成页宿主。`BuildCollapsibleSections` 在提取之前已把 legacy 的 `SectionTitle` 组包成 Expander，页宿主 `EnsureLegacyWrapped` 对同一棵子树是 0 命中，不会二次包裹；等 11 个分区全部迁完，再把 XAML 的页内容换成 `ContentControl`。M4b 起提取逻辑抽成 `SettingsWindow.TryExtractLegacyTabContent(TabItem, out StackPanel)`（只摘子树 / 清零边距，结构不符返回 false 且不动原树），由 STA 测试直接锁住成功 / 失败形状；已迁分区按 `Order` 接在 legacy 之后，保持迁移前的页面顺序。
- 内容页（M5 外壳）是零分区页，页宿主用固定模式：卡片列表自带固定工具栏与内层 `CardScroll`，
  页壳不能再套 `ScrollViewer + StackPanel`（竖直 StackPanel 以无限高度测量子元素，卡片 Grid 的
  星号行会退化成 Auto，整张列表一次性展开、工具栏跟着页滚动）。窗口仍按 legacy 形状从
  `ContentControl` 里提取内层 `StackPanel`（`TryExtractLegacyTabContent` 穿透外层容器），再把
  唯一内容根 Grid 交给固定页壳；卡片列表 XAML / `CardEditor` / `Cards.cs` 不动，不套分区契约。
- 懒创建与保存：
  - 已创建分区：保存前 `CommitPendingEdits()`，校验 `Validate(_working)`。
  - 未创建分区：用户没编辑过，`_working` 保持 Load 时的值；保存时跳过，不存在“读不到控件”的问题。
  - 导入主题/恢复默认/Reload：对已创建分区调 `Reload(_working)`；未创建分区在创建时自然读取新值。
- 设备失败保存保护按设备分开（阶段 2 M3 修复 I-1）：`ISettingsDeviceSource.Failed` 是“本轮有设备
  枚举失败”的全局位，但磁盘快照另有可用性。只有磁盘快照不可用（冷缓存 / 磁盘枚举失败）时保存才恢复
  装载白名单；GPU / 网卡失败但磁盘快照可用时，磁盘仍按面板勾选写回（全选 = 空列表，旧 `ReadUi` 也
  只看磁盘面板）。GPU / 网卡在失败轮保留“失败落定前”的值（装载时即失败则就是装载值），失败落定后
  不再接受新的控件选择。状态行只在磁盘确实被回滚时才提磁盘，默认文案仍只提 GPU / 网卡。
- 脏标记：模块改动统一走 `context.Changed()`，宿主沿用现有 `MarkDirty`/`UiChanged`；不在模块里各自维护第二套 dirty。
- 主题切换：`SettingsAppearanceRuntime` 重写资源后，宿主对已创建分区调 `ApplyStyle`（或让控件走 DynamicResource；优先后者，减少模块接口）。

### 5.3 页面与分区清单

| 页 | 分区（`SectionTitle`） | 迁移批次 |
| --- | --- | --- |
| 内容 | 卡片列表（`CardEditor`，已是模块化） | 最后（只换外壳，不套分区契约） |
| 外观 | 主题、配色方案、卡片、文字、CLI 交互面板、背景、装饰、等高线、动效、终末地视觉、高级 | 第三批（140 个 `x:Name`，11 个模块；按分区混排迁移） |
| 数据源 | 刷新、设备数据、GPU 选择、磁盘分区、网卡、键盘输入、NVIDIA 显卡 | 第二批（20 个 `x:Name`，7 个模块；依赖 `ISettingsDeviceSource`） |
| 行为 | 窗口、启动、诊断、文件 | 第一批试点（11 个 `x:Name`，4 个模块） |
| 热键 | 全局 | 第一批试点（7 个 `x:Name`，1 个模块） |

命名：`appearance.theme` / `appearance.palette` / `data.refresh` / `behavior.window` / `hotkeys.global` 等；模块类放 `src/Ui/Settings/Sections/`，注册表 `SettingsSectionCatalog` 显式列出 `SettingsPageDefinition`，不靠反射。

### 5.4 code-behind 与 `x:Name` 迁移

- 迁移一页/一个分区时，把该页的 `LoadUi/ReadUi` 分支、事件处理器、颜色镜像逻辑搬进对应模块；模块自己持有命名控件，不再需要 `x:Name` 暴露给 `SettingsWindow`。
- `SettingsWindow.Load.cs` 只保留：克隆/加载入口、跨页共享状态（`_working`、`_settingsDark`、`_suppress`）、设备快照预热；逐页字段读写随页面迁出。
- 迁移顺序按“低风险 → 高风险”：行为/热键 → 数据源（等 `ISettingsDeviceSource` 就绪）→ 外观（按分区混排）→ 内容外壳。每迁一个分区删除对应 XAML 段落，旧代码不保留双份。

## 6. 门禁层设计

### 6.1 控件棘轮（防止新增重复）

`tools/check-settings-controls.ps1`：

- 扫描 `src/Ui/SettingsWindow.xaml` 与 `src/Ui/Settings/**/*.cs`。
- 规则：
  1. `SettingsWindow.xaml` 的裸 `<CheckBox` 数量不得高于基线；迁移一个分区后基线下调。
  2. 禁止 `new SettingsColorRow`（类型删除）。
  3. 禁止 `HudColorPicker.Pick` 出现在 `CardColorPicker.cs` 之外（截图 `CreatePanel` 例外）。
  4. 禁止在模块中 `new CheckBox(` / `new ComboBox(` / `new Slider(`；使用 `Card*`；特殊控件用 `allow-settings-control` 注释并登记例外。
  5. 禁止新增 `ControlTemplate TargetType="CheckBox"`（只允许 Theme.xaml）。
- 基线文件 `tools/settings-control-baseline.txt`，只降不升，与空 catch 棘轮同模式；脚本退出码非 0 即失败。

### 6.2 控件目录硬门禁（M1）

`tools/check-control-catalog.ps1`：

- 反射 `bin/Release/MirrorpondHUD.UiKit.dll` 的公开类型；解析 `docs/guides/ui-control-catalog-UiKit控件速查表.md` 的类型表。
- 每个公开类型必须有一行；每行必须对应真实类型；新增列 `权威` / `已废弃` / `替代`。
- 缺失、重复、废弃仍被生产引用 → 失败；`find-control.ps1` 同步输出“权威/已废弃”，并提示替代控件。
- 该脚本补上 `find-control.ps1:14` 承诺但尚未实现的 M1 门禁。

### 6.3 接入与文档

- `build.bat` / `publish.bat` 在 `dotnet build` 后调用两个脚本；`TestRunner` 增加一个治理测试，读取仓库文件复核棘轮（保证 `dotnet run tests` 也能拦住）。
- AGENTS §4.1 改写：新增控件前必须查速查表；设置页新增行必须用 `CardSettingsForm`；新增公开 UiKit 类型必须登记；新增分区必须注册到 `SettingsSectionCatalog`。
- `docs/guides/ui-control-catalog-UiKit控件速查表.md` 增加“设置页专用控件”与“权威/废弃”说明；`docs/README.md` 同步索引。
- 每次迁移一个分区，基线下降并把该分区从例外清单移除；迁移完成的判据是“门禁不再需要该分区例外”。

## 7. 迁移计划

### 阶段 0：决策与基线（0.5 天）

- 输出决策表：每个控件概念的权威实现、废弃实现、允许例外。
- 建立 `settings-control-baseline.txt` 与两个门禁脚本骨架（只报告、不阻断）。
- 确认颜色字段“选择…”按钮、复选框全局模板两个视觉决策。
- 交付：决策表 + 基线；不改生产代码。

### 阶段 1：控件收敛（3–5 天）

- `CardToggle` 删除自绘模板，统一走全局 `CheckBox` 样式；宿主模块套 `SettingsCheckBox`。
- `CardColorPicker` 增加取色按钮/`AllowEmpty`/`Hint`/`Dark`/`Mode`/`Layout`；删除 `SettingsColorRow`；迁移 8 组裸行 + 15 行镜像。
- 增加 §4.4 的 `SettingsPageFormProfile`（宿主专用：110px 标签、10 行距、13 字号、行内 Hint）；卡片设置默认口径不变。
- 定义 §4.5 的部件级 `Settings*` Style key；`CardFormRow`/`CardColorPicker` 保持现有 Grid 布局但逐部件套 key；`SettingsAppearancePack` 增加 recipe 字段，内置三包补默认/覆盖值。
- 统一 `CardPalette.TryParseColorText` 的 `ColorTextMode` 与提交归一化；`Settings.IsHexColor` 退为模型层。
- 验收：构建 0/0、TestRunner、`--selftest --isolated`、`dotnet format`；截图逐页对比，确认只有颜色行新增按钮这一预期差异，23 处说明仍是行内文字；`endfield/arknights/wuling` 三包外观矩阵通过。

### 阶段 2：分区模块（7–9 天，按分区独立上线）

1. **行为 + 热键试点**（4 + 1 分区、18 个 `x:Name`）：`ISettingsSection` + `SettingsPageHost` + `SettingsSectionCatalog` 落地；先验证混排（旧 XAML + 模块分区）、懒创建、保存/Reload、`Settings*` Style 应用；行为页的窗口/启动/诊断/文件与热键全局行逐个迁。
2. **数据源**（7 分区、20 个 `x:Name`）：加入 `ISettingsDeviceSource`；设备快照/失败状态/保存保护不变
   （失败保护按设备区分：磁盘快照可用时不因 GPU / 网卡失败回滚，仅快照不可用时保留白名单，见 §5.2；
   GPU / 网卡保留失败落定前的值）；验证“打开时预热、首次展开直接用快照”的失败可见性与首帧延迟。
3. **外观**（11 分区、140 个 `x:Name`）：主题（含预览）、配色方案、卡片、文字、CLI、背景、装饰、等高线、动效、终末地、高级；按分区混排迁移，复杂预览保留自定义控件，颜色统一 `CardColorPicker`；每迁一个分区跑三套外观包截图。
4. **内容页外壳**：`CardEditor` 列表已经是模块化，只把页壳换成 `SettingsPageHost`；不强行套分区契约。

每个分区上线判据：该分区 `SectionTitle` 从 XAML 消失、对应 `x:Name` 清零、三套外观包截图与旧页一致（除已确认的颜色按钮）、`ReadUi` 不再引用该分区字段、模块无本地画刷/硬编码颜色。整页判据只在全部 23 个分区迁完后成立，不要求整页一次切换。

### 阶段 3：门禁收口（1–2 天）

- 两个脚本转为阻断；基线清零；`SettingsWindow.xaml` 目标 < 400 行（内容页列表保留时），内容页外壳迁完后目标 < 300 行（导航/标题/状态/页宿主）。
- `find-control` 输出权威/废弃；速查表补“设置页控件”与 `Settings*` Style key 表；AGENTS/README 同步。
- 加 `SettingsAppearanceContractTests`（key 存在/类型/三包解析/缺失 key Warn）与“故意新增裸 CheckBox”的失败测试，证明门禁不是摆设。

## 8. 验收标准

1. 复选框：全仓库只有一套 `CheckBox` 模板（`Theme.xaml`）；`CardToggle` 无自绘模板；新增裸 `CheckBox` 被门禁拦截。
2. 颜色：只有 `CardColorPicker` 构造颜色行；`SettingsColorRow` 删除；`HudColorPicker.Pick` 只在 `CardColorPicker` 中调用；严格/灵活语义有明确 API；提交前归一化，UI 不再显示“会被模型丢弃”的合法值。
3. 分区：每个迁移分区由 `SettingsPageHost` + 注册表驱动，允许与旧 XAML 混排；新增分区只加模块 + 注册一行；整页一次切换不是前置条件。
4. 行为：迁移前后截图逐页对比（除颜色按钮）；23 处说明保持行内文字；配色矩阵保持 248px/三或四列几何；保存/恢复默认/导入主题/Reload 四条路径不回归；未打开的分区不丢设置。
5. 性能：每个分区迁移后跑 `--perf-settings`，记录构造/Show/切页 p50/p95；页面懒创建后不劣于当前基线。
6. 门禁：两个脚本在 `build.bat`/`publish.bat`/`TestRunner` 中可复现失败与通过；速查表与代码一致。
7. 外观包：`SettingsAppearancePack` recipe 覆盖 §4.5 的 `Settings*` key；`endfield/arknights/wuling` 三包在迁移页截图中通过；缺失/类型错误 key 只 Warn 不崩；模块内无本地画刷/硬编码颜色。
8. 扩展：`.mptheme` 内嵌 `settingsAppearance` 留作阶段 4（B 不实现），但 §4.5 的 recipe 字段与可序列化形状已为其留好接口。

## 9. 风险与缓解

| 风险 | 缓解 |
| --- | --- |
| `x:Name`/code-behind 按分区迁移出错 | 按分区迁移；旧 XAML 保留到该分区截图/交互通过；每分区独立提交，可单独回滚 |
| 混排期两套折叠逻辑（`BuildCollapsibleSections` + `SettingsSectionHost`）冲突 | `SettingsPageHost` 只对 `legacyContent` 子树调自动包裹；模块分区自己就是 Expander；加混排截图用例 |
| 无宿主资源时复选框模板缺失 | 全局样式是唯一来源；缺失时 Warn + 默认样式，不再回退第二套模板 |
| 取色器明暗/owner 在插件卡片中不适用 | `CardColorPicker.Dark` 默认 false；无 `Window` 时按钮禁用并留日志；宿主设置窗注入 Dark |
| 未创建分区保存丢设置 | 只有已创建分区提交；未创建分区保持 Load 值；加“打开→保存→重开”回归用例 |
| 门禁误报/迁移期无法通过 | 棘轮基线 + 例外注释；先报告后阻断；迁移一个分区降一格 |
| 外观页范围过大 | 先做行为/热键、数据源，外观最后；外观按分区混排，可再拆主题/动效子批 |
| 颜色按钮改变卡片设置视觉 | 作为预期变更单独截图确认；必要时 `ShowPicker` 仅宿主开启，插件后续再开 |
| `SettingsPageFormProfile` 扩大 UiKit 公共面 | 只作为宿主档位，卡片设置默认行为不变；登记速查表并加“卡片设置不回归”截图 |
| 设备快照预热与懒创建时序 | 宿主 `ShowSettings` 预热；模块首次展开读当前快照；失败走状态行/占位；不在展开时重新枚举 |
| 颜色归一化与模型严格口径不一致 | UI 提交前归一化并回填；严格/灵活字段清单 + “输入→保存→重开”用例；模型 `NormalizeColorToken` 兜底 |
| 模板化 `CardFormRow`/`CardColorPicker` 破坏卡片设置视觉 | 不重写布局；只给部件套具名 Style；卡片设置默认模板与迁移前一致，纳入截图矩阵 |
| 外观包 recipe key 缺失/类型错误 | `SettingsAppearanceRuntime` 逐 key 校验 TargetType，缺失只 Warn 保留默认；内置三包做 contract test |
| `.mptheme` 内嵌设置页外观导致范围蔓延 | B 只扩展内置 `SettingsAppearanceCatalog`；`.mptheme` 的 `settingsAppearance` 留阶段 4，需独立 schema 与注册表 |
| 组合控件部件样式遗漏，外观包只能覆盖一部分 | 阶段 1 先列出“部件 → Style key”表；contract test 逐 key 检查存在性；迁移页三包截图 |

## 10. 已定决策

- **视觉一致性：接受严格一致。** 采用 §4.4 的 `SettingsPageFormProfile`（110px 标签列、10 行距、13 字号、23 处行内说明保留），迁移后外观页截图逐字节一致；9 张内置卡设置页不受影响。
- 复选框采用 15×15 全局样式；`CardToggle` 不再自绘。
- 颜色字段统一为 `CardColorPicker`；提交前归一化，严格/灵活模式按字段配置。
- 配色方案迁移期保留“统一配色 + 原位置颜色行”两个编辑面，共用 `CardColorPicker`；是否合并另行 UX 评审。
- 宿主设置页显示“选择…”按钮；插件卡片暂时保持旧三列无按钮，是否统一留后续评估（避免改变 9 张内置卡设置页视觉）。
- 大多数分区用 `CardSettingsForm` 代码搭界面；主题/等高线预览保留自定义控件。
- 按分区懒创建；未创建分区不提交。
- 外观包先扩展内置 `SettingsAppearanceCatalog` 的 §4.5 部件级 recipe；组合控件保持现有布局，结构级模板（标签在上/色块在左）留阶段 4，不在 B 范围。
- `.mptheme` 内嵌 `settingsAppearance` 留阶段 4，不在 B 范围。

设计已按上述决策收口；下一步写实施计划（仍不实现）。

## 11. 本轮不做

- 不写任何生产代码、不删现有 XAML、不改设置模型。
- 不做 5 页一次性迁移；不在本轮合并配色方案镜像。
- 不新增 NuGet、不改插件 ABI、不改 P/Invoke 与 XAML 命名契约。
- 不提交 git；批准后先写实施计划，再按阶段落地。
