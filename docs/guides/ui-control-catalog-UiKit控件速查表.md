# UiKit 控件速查表

> **动手写 UI 之前先查这张表。** 检索用 `tools\find-control.ps1 <关键词>`（类型名 / 用途 / 关键成员全文匹配，3 秒出结果），本表是它的数据源。
>
> - 程序集：`src/UiKit/**` → `MirrorpondHUD.UiKit`（只引用 Contracts，零第三方 NuGet）
> - 快照：**2.49.1 源码**（85 个公开类型 / 45 个 `.cs` / 17,934 行）。本轮进度条形态改造（task-5）正在并行落地，`CardMeterShape`、`CardProgressBar.Shape`、`CardProgressRing.Shape`、`CardInlineRing` 已进入源码；若与任务书写的"83 个类型 / 规划中"不一致，以本表为准。
> - 本文只写"有什么、用不用、该不该复用"，**不写实现细节**。样式令牌见 `docs/design/theme-system-主题系统.md`，插件侧见 `docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md`。

## 0. 选型决策（先看这里）

```
要画一段 UI
  └─ 1. 跑 tools\find-control.ps1 <关键词>（或按类别通读本表）
        ├─ 有 → 复用它；缺的只是颜色/间距/顺序 → 用 ApplyStyle + 组合，不改控件
        ├─ 没有，但别的卡也需要同一种东西 → 2. 做成 UiKit 控件（放 src/UiKit，走 StyleSettings 令牌）
        └─ 没有，且明确只有这一处会用 → 3. 才写一次性代码
```

**第 2 步的判据**：同样的视觉/交互在仓库里出现第二次，或你需要为它处理主题、DPI、空态、键盘、命中测试中的任意一项 —— 就该做控件。一次性代码只允许"纯投影、无状态、不吃主题"的东西（例如一段固定几何的 DrawingVisual）。

**明确不要重复造的 9 类**（括号里是应当使用的类型）：

| 需求 | 用这个 | 不要 |
| --- | --- | --- |
| 进度条（连续 / 分段） | `CardProgressBar`（`CardMeterShape` 统一形态） | 自己拼 `Border` + `Width` 绑定 |
| 圆环 / 环形读数 | `CardProgressRing`（大环）、`CardInlineRing`（行内小环） | 自己算 `ArcSegment` |
| 下拉选择 | `CardSelect`（列表里）、`CardSegmentedControl`（≤4 个互斥项） | 裸 `ComboBox` |
| 表单（标题 + 控件 + 说明 + 分隔） | `CardSettingsForm` + 7 个 `Card*` 表单控件 | 手摆 `Grid` 凑对齐 |
| 模态确认 / 错误提示 | `CardModal`/`CardDialog`（叠层内）、`HudDialog`（系统级、需要 `Window`） | `MessageBox.Show` |
| Toast / 操作反馈 | `CardToast` | 自绘淡出层 |
| 列表 | `CardList`（含空态、磁贴模式）、`CardTable`（多列/排序） | `ListBox` + 手写空态 |
| 粒子 / 文字聚散 | `CardParticleText`（现成）、`ParticleField` + `ParticleTextSampler`（自定义） | 另写一套采样 |
| 卡片外壳 | `CardHeader` + `CardFooter` + `CardStatus` + `CardMeta` | 每张卡各画一套标题栏 |

## 1. 总览与状态口径

| 状态 | 含义 | 数量 |
| --- | --- | --- |
| 🟢 生产使用 | 被 9 张内置卡插件或宿主（`src/Ui`、`App`）引用 | 39 |
| 🟡 仅自检 | 有实现、有 `*SelfTest` 覆盖，但暂无生产消费者（22 个控件 + 4 个 `*SelfTest` 类） | 26 |
| 🔵 UiKit 内部 | 只被其它 UiKit 控件使用（经它们间接进入生产） | 19 |
| ⚪ 未使用 | 除自身外无消费者（本轮新增、尚未接线） | 1 |

`39 + 26 + 19 + 1 = 85`。

**零生产引用（插件 + 宿主口径）= 41**。审计报告（2.44.2）记 37 个，数据仪表落地后 `CardProgressRing` / `CardBadgeTone` 转为生产使用 → 严格 35；本轮 `CardInlineRing` 已由 Data/Account 接线 → 再减 1，`CardMeterShape` 作为内部配套枚举仍计入"仅内部"；实验性演示卡删除后 `CardTextBox` 从 🟢 回到 🔵（仍被 `CardInput` / `CardNumberInput` 使用）。**🟡 和 🔵 不表示控件有问题**——它们正是"别重复造"清单的主体。

**结论列**：`优先复用` = 首选；`保留` = 场景明确、按需使用；`候选废弃` = 有更强替代或长期无消费者。

---

## 2. 布局 / 卡片 chrome

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardHeader` | `CardHeader.cs:14` | 卡片标题栏：标题 + 编号 + 徽标 + 右侧按钮区 | `Title`、`Code`、`Badge`、`Actions`、`ApplyStyle` | 🟢 | 优先复用 |
| `CardToolbar` | `CardHeader.cs:145` | 标题栏右侧按钮组 | `Add(text, click, tone, tooltip)` | 🔵 | 优先复用 |
| `CardFooter` | `CardFooter.cs:13` | 卡片脚注：左/右两段小字 | `Left`、`Right` | 🟢 | 优先复用 |
| `CardMeta` | `CardMeta.cs:12` | 系统页脚/编号的取值与开关（读 `EndfieldStyleSettings`） | `Enabled`、`Code`、`Header`、`Footer` | 🟢 | 优先复用 |
| `CardDropOverlay` | `CardDropOverlay.cs:15` | 文件拖入卡片时的高亮提示层 | `Show(count, accepted)`、`Show(text, accepted)`、`Hide` | 🟢 | 优先复用 |
| `CornerBrackets` | `CornerBrackets.cs:11` | 四角括号装饰（错误/告警/聊天角标） | `ArmLength`、`ChatStyle`、`Thickness`、`Offset`、`ApplyStyle(color)` | 🟢 | 优先复用 |
| `CutCornerBorder` | `CutCornerBorder.cs:20` | 45° 切角容器（终末地 M8） | `Background`、`BorderBrush`、`CutSize`、`Corner` | 🔵 | 优先复用 |
| `CutCorner` | `CutCornerBorder.cs:8` | 切角方位枚举 | `TopLeft`/`TopRight`/… | 🔵 | 保留 |
| `CardSegmentBar` | `CardSegmentBar.cs:11` | 28 段直角分段条（M5） | `Value`、`Segments`、`Gap`、`TrackBrush`、`FillBrush` | 🔵 | 保留（优先用 `CardProgressBar`） |

## 3. 按钮与输入

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardButton` | `CardButton.cs:34` | 主题化按钮（普通/主操作/危险，支持选中态） | 构造 `(text, tone)`、`Text`、`Tone`、`SetActive`、`ApplyStyle` | 🟢 | 优先复用 |
| `CardButtonTone` | `CardButton.cs:13` | 按钮语气枚举 | `Normal`/`Primary`/`Danger` | 🟢 | 优先复用 |
| `CardInput` | `CardInput.cs:14` | 单行/多行输入 + 占位文字 + 回车提交 + 错误态 | `Text`、`Placeholder`、`Submit`、`Submitted`、`SetError` | 🟢 | 优先复用 |
| `CardTextBox` | `CardTextBox.cs:13` | 裸主题化 `TextBox`（无占位/边框容器，给复合控件当内芯） | `ApplyStyle` | 🔵 | 复合控件内芯用；设置表单请用 `CardSettingsForm.AddText/AddPassword`（走全局 TextBox/PasswordBox Style） |
| `CardEditorNotifier` | `CardEditorNotifier.cs:13` | 设置区块的"已改动"通知器（`INotifyPropertyChanged` + 回调） | `Raise`、`MarkChanged`、`PropertyChanged` | 🟢 | 优先复用 |

## 4. 表单

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardSettingsForm` | `CardFormControls.cs:1343` | 设置区块容器：行 + 说明 + 分隔线 + 一行式 Add* 工厂；`Profile` 决定整张表单的几何口径 | `Profile`、`AddRow`、`AddText`、`AddPassword`、`AddSlider`、`AddToggle`、`AddSelect`、`AddNumber`、`AddColorField`、`AddColor`、`AddSegmented`、`AddDescription`、`AddDivider` | 🟢 | **首选**（设置窗/卡片设置都走它；宿主设置页传 `SettingsFormProfile.SettingsPage`） |
| `ICardFormControl` | `CardFormControls.cs:18` | 表单控件统一契约（`ApplyStyle`） | `ApplyStyle(style, cornerRadius)` | 🔵 | 新表单控件必须实现 |
| `CardFormRow` | `CardFormControls.cs:1186` | 一行：左标题 + 右内容 + 可选行内提示；标签列宽/行距/字号/提示间距由 `Profile` 决定（不再各页手摆 `Grid`） | `Label`、`Hint`、`Profile`、`ContentElement`、`ApplyStyle` | 🔵 | 用 `CardSettingsForm.AddRow`；宿主设置页必须传 `SettingsFormProfile.SettingsPage`（110/10/13） |
| `SettingsFormProfile` | `SettingsFormProfile.cs:14` | 表单档位：标签列宽/行距/标签字号/提示间距/行内提示/宿主具名样式的唯一几何来源；属性是 `init` 的，防止共享档位被运行时改写 | `LabelWidth`、`RowSpacing`、`LabelFontSize`、`HintSpacing`、`ShowInlineHint`、`UseHostStyles`、`CardDefault`、`SettingsPage` | 🔵 | 卡片用隐式默认档位；宿主设置页显式传 `SettingsPage` |
| `CardSlider` | `CardFormControls.cs:27` | 滑杆 + 数值显示 | `Value`、`Minimum`、`Maximum`、`Step`、`ValueFormat`、`ValueChanged` | 🔵 | 优先复用 |
| `CardToggle` | `CardFormControls.cs:205` | 勾选框（继承 `CheckBox`）：只套 `Theme.xaml` 的全局 CheckBox Style（15×15、圆角 2），全局缺失时用系统默认并 `Log.Warn`，不再自绘第二套模板 | `Text`、`IsChecked`、`ApplyStyle` | 🔵 | **首选**（设置页复选框唯一路径；不要新增裸 `<CheckBox`） |
| `CardSelect` | `CardFormControls.cs:269` | 主题化下拉（标题 + `ComboBox`） | `Label`、`ItemsSource`、`SelectedItem`、`SelectionChanged`、`InnerComboBox` | 🟢 | 优先复用 |
| `CardNumberInput` | `CardFormControls.cs:445` | 数字输入，失焦/回车提交并夹紧 | `Value`、`Minimum`、`Maximum`、`ValueFormat`、`ValueChanged` | 🔵 | 优先复用 |
| `CardColorPicker` | `CardFormControls.cs:555` | 颜色行唯一实现：标签 + 色块预览 + 颜色文本 + 可选「选择…」按钮；颜色文本归一化只走 `CardPalette.TryNormalizeColorText`，UI 不再显示会被模型丢弃的合法值 | `Value`、`ValueChanged`、`Text`、`AllowEmpty`、`Hint`、`Dark`、`Mode`、`Layout`、`PickerButton`、`EmptyPreviewBrush`、`IsValid`、`InnerTextBox`、`ApplyStyle` | 🔵 | **首选**（设置页/卡片颜色行都用它；`HudColorPicker.Pick` 只能由它调用） |
| `ColorFieldLayout` | `CardFormControls.cs:539` | 颜色行两种布局：`Adaptive`（卡片三列）/ `Fixed248`（设置页 248 宽、标题列 76、取色按钮最右） | `Adaptive`、`Fixed248` | 🔵 | 设置页用 `Fixed248`；卡片默认 `Adaptive`，行宽不因设置页需求漂移 |
| `CardSegmentedControl` | `CardFormControls.cs:1061` | 分段选择（一排互斥按钮，≤4 项最佳） | `Items`、`SelectedIndex`、`SelectedItem`、`SetItems`、`Select`、`SelectionChanged` | 🔵 | 优先复用 |

### 4.1 设置页控件与 `Settings*` 样式 key

宿主设置页的控件皮肤契约（设计 §4.1–§4.5）：默认 Style 在 `src/Ui/Theme.xaml`，
`SettingsAppearanceRuntime` 按 `SettingsAppearanceCatalog` 的 recipe 字段整条替换同名 Style；
外观包只改字体、前景、背景与叶子模板，**不覆盖几何**——几何只由 `SettingsFormProfile` 决定。

| 部件 | Style key | 默认位置 | 外观包可定制¹ | 几何归属 |
| --- | --- | --- | --- | --- |
| 页容器 | `SettingsPageShell` | `Theme.xaml:693` | 背景、内边距（预留 key） | 页面留白由页面代码给 |
| 分区容器 | `SettingsSection` | `Theme.xaml:135` | 标题样式（分区宿主消费；recipe 不覆盖容器几何） | 分区间距固定 |
| 表单行 | `SettingsFormRow` | `Theme.xaml:211` | 背景、边框 | `Profile.RowSpacing` |
| 表单标签 | `SettingsFormLabel` | `Theme.xaml:216` | 字体族、前景 | `Profile.LabelWidth` / `LabelFontSize` |
| 行内提示 | `SettingsFormHint` | `Theme.xaml:225` | 字体族、颜色 | `Profile.HintIndent`；间距按 `HintSpacing` 主模式、例外逐行覆盖 |
| 复选框 | `SettingsCheckBox` | `Theme.xaml:669` | 方框模板、勾选/禁用态（`CardToggle` 消费） | 默认 15×15、圆角 2 |
| 文本输入 | `SettingsTextInput` | `Theme.xaml:671` | TextBox 模板、内边距（分区宿主助手消费） | 行内宽度由 `CardSettingsForm` 给 |
| 下拉 | `SettingsSelect` | `Theme.xaml:673` | ComboBox 模板、弹层（预留；宿主页仍用窗口级隐式样式） | 同上 |
| 数字输入 | `SettingsNumber` | `Theme.xaml:676` | 输入框模板（预留） | 同上 |
| 滑杆 | `SettingsSlider` | `Theme.xaml:678` | 轨道、Thumb、刻度（分区宿主助手消费） | 同上 |
| 分段选择 | `SettingsSegmented` | `Theme.xaml:681` | 按钮组、选中态（预留） | 同上 |
| 颜色标签 | `SettingsColorLabel` | `Theme.xaml:683` | 字体、字号、前景 | `CardColorPicker` 的 76 标题列 |
| 色块 | `SettingsColorSwatch` | `Theme.xaml:687` | 边框、圆角、尺寸 | 色块 20×20 |
| 颜色输入 | `SettingsColorInput` | `Theme.xaml:689` | TextBox 模板 | `Fixed248` 的弹性列 |
| 取色按钮 | `SettingsColorPickerButton` | `Theme.xaml:691` | 「选择…」按钮 | 只在 `Fixed248` 出现 |
| 分隔线 | `SettingsDivider` | `Theme.xaml:227` | 线宽、颜色、间距 | 行间间距由表单给 |

> ¹ 「内边距 / 字号 / 尺寸 / 线宽 / 间距」是该部件的视觉语义，不是可调几何：recipe 可以改模板与画刷，
> 但**不得写几何 setter**，几何一律以「几何归属」列与 `SettingsFormProfile` 为准（见下）。

> **阶段 2 已落地**：五页（内容 / 外观 / 数据源 / 行为 / 热键）均由 `SettingsPageHost` 承载；
> 外观 11 分区、数据源 7、行为 4、热键 2（global + 扁平 cards）全部模块化，内容页为零分区固定页壳，
> 只保留卡片列表 legacy。已迁分区用 `Card*` 表单与 `Settings*` 具名样式；宿主 ComboBox / Slider
> 仍沿用迁移前窗口级隐式样式（像素基线），`SettingsSelect` / `SettingsNumber` / `SettingsSegmented` /
> `SettingsPageShell` 仍是预留 key，新增分区不要为了“用上 key”而绕开 `CardSettingsForm`。

**几何归属**（设计 §4.4）：标签列宽、行距、标签字号、提示间距与行内提示开关只由 `SettingsFormProfile` 决定，
外观包 recipe 不得覆盖，否则切包会让 110/10/13 基线与 23 处行内说明漂移：

- `SettingsFormProfile.CardDefault`：118px 标签 / 8 行距 / 12 字号 / `HintSpacing` 3 / `HintIndent` 0 / 不显示行内提示 / `UseHostStyles=false`
  —— 9 张内置卡的设置页只看这一档，改它会漂移所有卡片；
- `SettingsFormProfile.SettingsPage`：110 / 10 / 13 / `HintSpacing` 主模式 10 / `HintIndent` 110 / 显示行内提示 / `UseHostStyles=true`
  —— `SettingsPageHost` 创建的分区显式传入；提示按主模式匹配、旧页 8 等例外逐行用
  `CardSettingsForm.AddRow(..., hintSpacing)` / `CardFormRow.HintSpacing` 覆盖；
- 颜色行用 `ColorFieldLayout.Fixed248`（宽 248、标题列 76、色块在输入框右侧、最右取色按钮），
  卡片默认 `Adaptive` 不加按钮，保持插件卡片行宽与列顺序不变。

**运行时分发**：`SettingsControlStyles.All`（`src/UiKit/SettingsControlStyles.cs:33`）是这 16 个 key 的唯一清单；
`SettingsAppearanceCatalog` 的 recipe 字段（`FormRowStyle`…`PageShellStyle`，`src/Core/SettingsAppearanceCatalog.cs:42-56`）
与上表**除 `SettingsSection` 外的 15 项**一一对应（`SettingsAppearanceRecipeTests` 反向锁住），
缺失或 `TargetType` 不符只 `Log.Warn` 并保留默认，不崩也不留半套样式。
注意 15 个 key 里只有颜色行 4 项、表单行/标签/提示/分隔线 4 项与 `SettingsCheckBox` 有消费者（9 项）；
文本输入/下拉/数字/滑杆/分段/页容器 6 项，连同不参与 recipe 的分区容器共 7 个 key 要等阶段 2 才生效，
不能按「全部已生效」宣传。
新增或改名 key 要同步五处 + 测试：`Theme.xaml`、`SettingsControlStyles`、`SettingsAppearanceCatalog`、
`SettingsAppearanceRuntime._recipeTargets` / `RecipeKeyOf`（`src/Ui/SettingsAppearanceRuntime.cs:48`、`:163`）、
本表，以及 `SettingsAppearanceRecipeTests`；runtime 映射不写 = 换包静默不生效。

> 计数口径：§1 的 85 个类型与 §13 的清单是 2.49.x 口径；设置页控件套件新增的
> `SettingsFormProfile` / `ColorFieldLayout` 先在本节登记，M1 控件目录硬门禁落地时统一重算。

## 5. 数据展示

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardBadge` | `CardDataControls.cs:48` | 小徽标（可带圆点） | `Text`、`Tone`、`Dot`、`TextChanged` | 🟡 | 优先复用 |
| `CardBadgeTone` | `CardDataControls.cs:22` | 数据控件语气色（对齐 `ThemeTokens`） | `Neutral`/`Accent`/`Success`/`Warning`/`Danger` | 🟢 | 优先复用 |
| `CardTag` | `CardDataControls.cs:119` | 可移除标签 | `Text`、`Tone`、`Removable`、`Removed` | 🟡 | 优先复用（要"点 × 删掉"就用它，别用 Badge 加按钮） |
| `CardMetricTile` | `CardDataControls.cs:215` | 指标块：标题 + 主数值 + 单位 + 趋势 + 说明 | `Title`、`Value`、`Unit`、`Delta`、`Icon`、`Tone`、`Trend`、`SetValue` | 🟡 | 优先复用（仪表盘的读数块） |
| `CardMetricTrend` | `CardDataControls.cs:33` | 趋势方向枚举 | `Flat`/`Up`/`Down` | 🟡 | 保留 |
| `CardGauge` | `CardDataControls.cs:387` | 弧形仪表（值+量程+单位） | `Value`、`Minimum`、`Maximum`、`Label`、`Unit`、`ValueFormat`、`Tone` | 🟡 | 优先复用 |
| `CardProgressBar` | `CardProgressBar.cs:95` | 进度条唯一实现：连续（3px 半圆端头）或分段（28 段） | `Value`(0–1)、`Shape`、`ForcedSegmented`、`BarThickness`、`SquareCap`、`TrackBrush`、`FillBrush`、`ApplyStyle` | 🟢 | **首选**（含形态令牌） |
| `CardMeterShape` | `CardProgressBar.cs:14` | 进度类几何形态：`Auto`/`Square`/`Round`/`Segmented` | 配合 `CardMeterShapeParser.Parse/FromStyle` | 🔵 | 新增控件统一用它 |
| `CardProgressRing` | `CardDataControls.cs:509` | 大圆环：环 + 居中数值 | `Value`、`Minimum`、`Maximum`、`Label`、`ShowValue`、`RingThickness`、`Cap`、`Shape`、`Tone` | 🟢 | 优先复用（展示型，环内要放数值） |
| `CardInlineRing` | `CardInlineRing.cs:23` | 紧凑圆环（行内）：左标签 + 中数值 + 右 34 DIP 环；`Shape` 支持 Square/Round/Segmented | `Label`、`Value`、`FractionMode`、`ValueText`、`Shape`、`RingSize`（30–44）、`RingThickness`（2–5）、`PercentFormat`、`FractionFormat` | ⚪ | 优先复用（Data/Account 已接线） |
| `CardTable` | `CardDataControls.cs:838` | 多列表格：排序/选中/空态/外部数据源 | `Columns`、`Rows`、`ItemsSource`、`SortBy`、`SelectedItem`、`ItemActivated`、`SortChanged`、`EmptyText` | 🟡 | 优先复用 |
| `CardTableColumn` | `CardDataControls.cs:777` | 列定义：表头/宽度/取值/排序键/对齐 | `Header`、`Width`、`Value`、`SortKey`、`Alignment`、`Sortable` | 🔵 | 配合 `CardTable.AddColumn` |
| `CardTableItem` | `CardDataControls.cs:802` | 最简行（按列下标放 Cells） | `Cells`、`Tag`、`Cell`、`SetCell` | 🔵 | 配合 `AddRow` |
| `CardSparkline` | `CardChartControls.cs:329` | 迷你折线（可填充、可自动量程） | `Values`、`Add`、`AddRange`、`AutoScale`、`LineThickness`、`Fill` | 🟡 | 优先复用 |
| `CardLineChart` | `CardChartControls.cs:505` | 多序列折线图 + 图例 + 轴标签 | `Series`、`AddSeries`、`Labels`、`AutoScale`、`Minimum`/`Maximum` | 🟡 | 优先复用 |
| `CardChartSeries` | `CardChartControls.cs:480` | 折线图序列 | `Name`、`Values`、`Color` | 🟡 | 保留 |
| `CardBarChart` | `CardChartControls.cs:748` | 柱状图 | 同折线图形态 | 🟡 | 保留 |
| `CardTree` | `CardTreeTimeline.cs:117` | 树形列表（展开/选中/激活） | `Roots`、`AddRoot`、`ExpandAll`、`CollapseAll`、`SelectedItem`、`SelectionChanged`、`ItemActivated` | 🟡 | 优先复用 |
| `CardTreeItem` | `CardTreeTimeline.cs:37` | 树节点 | `Text`、`Icon`、`Tooltip`、`Tag`、`IsExpanded`、`Children`、`Add` | 🟡 | 保留 |
| `CardTimeline` | `CardTreeTimeline.cs:617` | 时间线列表 | `Items`、`Count`、`EmptyText` | 🟡 | 优先复用 |
| `CardTimelineItem` | `CardTreeTimeline.cs:496` | 时间线条目 | `Time`、`Title`、`Detail`、`Icon`、`Tone`、`Tag` | 🔵 | 保留 |
| `CardTimelineTone` | `CardTreeTimeline.cs:483` | 时间线语气色 | — | 🟡 | 保留 |
| `CardStatus` | `CardStatus.cs:27` | 卡片状态行：就绪/忙碌/进度/错误 + 图标 | `SetText`、`SetBusy`、`SetProgress`、`Kind`、`ShowIcon`、`TextFont` | 🟢 | 优先复用 |
| `CardStatusKind` | `CardStatus.cs:10` | 状态类型枚举 | `Normal`/`Busy`/`Info`/`Success`/`Warning`/`Error` | 🟢 | 优先复用 |
| `CardSourceState` | `CardSourceState.cs:7` | 来源新鲜度与设置页重试路由，不持有结果 | `Begin`、`Succeed`、`Fail`、`Clear`、`CancelLoading`、`Describe`、`UpdatedUtc`、`HasResult`、`RegisterRetry`、`RequestRetry` | 🟢 | 失败保留调用方旧结果；隐藏取消加载时调用 `CancelLoading`，重试按稳定卡片 ID 路由 |
| `CardList` | `CardList.cs:20` | 列表：空态、磁贴模式、选中、激活 | `ItemsSource`、`ItemTemplate`、`SetViewMode(tiles)`、`SetEmptyText`、`ItemActivated`、`SelectionChanged`、`ScrollToEnd` | 🟢 | 优先复用 |
| `CardIcon` | `CardIcon.cs:17` | 主题化图标（Lucide，字体族随主题） | `Icon`、`Size` | 🟢 | 优先复用（不要直接 new `TextBlock` 设字体） |

## 6. 浮层 / 对话框

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardModal` | `CardOverlayControls.cs:59` | 叠层内模态基类：遮罩 + 居中面板 + 焦点 + 关闭出口 | `Show(host)`、`Close`、`IsOpen`、`Body`、`CloseOnBackdropClick`、`Closed`、`ApplyStyle` | 🟡 | 需要叠层模态时继承它 |
| `CardDialog` | `CardOverlayControls.cs:305` | 叠层内确认框：标题/正文/按钮组合/异步结果 | `ShowAsync(host)`、`Title`、`Message`、`Buttons`、`OkText`、`CancelText`、`DialogResult`、`CloseWith` | 🟡 | 优先复用 |
| `CardDialogButtons` | `CardOverlayControls.cs:38` | 按钮组合枚举 | `Ok`/`OkCancel`/`YesNo` | 🟡 | 保留 |
| `CardPopover` | `CardOverlayControls.cs:503` | 锚定浮层（`Popup` 封装，带主题容器） | `Content`、`ShowAt(target, placement)`、`Close`、`ApplyStyle` | 🟡 | 优先复用 |
| `CardTooltip` | `CardOverlayControls.cs:632` | 悬停提示（可延迟、可挂/摘） | `Attach`、`Detach`、`Text`、`DelayMs`、`Dispose` | 🟡 | 优先复用 |
| `CardContextMenu` | `CardOverlayControls.cs:752` | 右键菜单：条目/分隔/分组标题/危险项/快捷键 | `Add`、`AddSeparator`、`AddHeader`、`ShowAt`、`ApplyStyle` | 🟡 | 优先复用 |
| `CardToast` | `CardOverlayControls.cs:1015` | 自动消失的浮层提示（4 种语气） | `Text`、`Tone`、`Closed`、Dismiss | 🟡 | 优先复用 |
| `CardToastTone` | `CardOverlayControls.cs:29` | Toast 语气 | `Info`/`Success`/`Warning`/`Danger` | 🟡 | 保留 |
| `HudDialog` | `HudDialog.cs:67` | **系统级**对话框（8 DIP 圆角；有可见 owner 时读取主题，无 owner 时白底黑色主按钮） | `Show`、`ShowConfirm`、`ShowError`、`ShowWarning`、`DefaultWidth` | 🟢 | 优先复用（替代 `MessageBox`） |
| `HudDialogButtons` / `HudDialogResult` | `HudDialog.cs:14/36` | 系统对话框的按钮/结果枚举 | — | 🟢 | 保留 |
| `HudDialogIcon` | `HudDialog.cs:23` | 对话框图标枚举 | — | 🟡 | **预留：当前不生效**（`HudDialog` 传参恒为 `None`，`showIcon` 只透传不读取；删除属插件 ABI 变更，需先 `[Obsolete]`） |
| `HudColorPicker` | `HudColorPicker.cs:20` | 系统级取色对话框 | `Pick(owner, current, dark, style)` | 🟢 | 优先复用 |

> 弹窗外框统一 8 DIP 圆角，不随卡片半径放大。`HudColorPicker` 与 `HudDialog` 共用表面和主题解析；设置窗登记 `HudDialogStyleProvider`，打开时现取设置页令牌，优先于缓存的卡片主题。

> 选 `CardDialog` 还是 `HudDialog`：**叠层卡片内部**用 `CardDialog`（不抢窗口、跟随叠层鼠标穿透策略）；**设置窗 / 启动 / 全局确认**用 `HudDialog`（`AGENTS §10` 要求不得 `MessageBox.Show`）。

## 7. 粒子 / 文本

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardParticleText` | `CardParticleText.cs:27` | 文字聚散动效控件（骨架变化才重播） | `Play(text, color)`、`Reset`、`Stop`、`IsPlaying`、`ParticleSize`、`ParticleCount`、`Speed`、`Settled` | 🟢 | 优先复用（要"现成动效"就用它） |
| `ParticlePlayResult` | `CardParticleText.cs:13` | 播放结果枚举 | `Started`/`Skipped`/… | 🟢 | 保留 |
| `ParticleField` | `ParticleField.cs:19` | 粒子池：目标点分配/步进/绘制（自绘用） | `Prime`、`SetTargets`、`Step`、`Render`、`Reset` | 🔵 | 只在下层自定义时用 |
| `ParticleTextSampler` | `ParticleTextSampler.cs:18` | 字形采样：把文本采成点集 | `TrySample`、`FormattingMode`、`Reset` | 🔵 | 同上 |
| `CardTextStyle` | `CardTextStyle.cs:15` | 文本样式套用：描边 / 富文本 / 元素字体 | `ApplyOutline`、`ApplyRichText`、`ApplyToElement` | 🟢 | 优先复用 |
| `CardFormat` | `CardFormat.cs:16` | 数值/时间格式化唯一入口 | `Number`、`Clock`、`IsFinite`、`DefaultNumber` | 🟢 | **优先复用**（不要各写 `ToString("0.##")`） |

> 粒子聚字只校验目标中心位于字形填充内，运动轨迹允许经过文字外；不要给粒子层添加整字形的 `Clip` 或 `OpacityMask`。

## 8. 媒体

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardMediaView` | `Media/CardMediaView.cs:27` | 媒体卡整块视图：图片/GIF/视频 + 播放控制 + 元信息 | `Bind(MediaSettings)`、`Play`、`Pause`、`HandleHotkey`、`ShowPoster`、`ApplyStyle`、`WithStyle`、`WithCornerRadius`、`SetMeta`、`IsVideoPath`、`LayoutChanged` | 🟢 | 媒体卡**必须**用它 |
| `MediaSettings` | `Media/MediaSettings.cs:9` | 媒体参数 DTO（路径/适配/尺寸/循环/静音/速度/解码器） | `Path`、`Fit`、`Loop`、`Autoplay`、`Muted`、`Speed`、`Decoder`、`Normalize`、`Clone` | 🟢 | 保留（JSON DTO，字段勿改形状） |
| `GifAnimator` | `Media/GifAnimator.cs:19` | GIF 逐帧播放（帧解码 + 定时器） | `TryCreate`、`TryLoad`、`Play`、`Stop`、`FrameCount`、`CanvasSize` | 🔵 | 由 `CardMediaView` 内部使用 |
| `Decoders` | `Media/Decoders.cs:42` | 外部解码器探测（ffmpeg 等）与缓存 | `Detect`、`DetectAsync`、`Cached`、`WarmUp`、`HasResult`、`IsDetecting` | 🟢 | 优先复用 |
| `DecoderInfo` | `Media/Decoders.cs:12` | 解码器描述 | `Kind`、`Path`、`Version`、`Frames`、`Label` | 🟢 | 保留 |

## 9. 主题 / 字体 / 图标

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardPalette` | `CliUi.cs:18` | 颜色/画刷/字体/圆角的唯一解析入口（含冻结画刷） | `TryColor`、`WithAlpha`、`Brush`、`ResolveFont`、`Corner` | 🟢 | **优先复用**（不要自己 `new SolidColorBrush`） |
| `HudFont` | `HudFont.cs:15` | 内嵌字体族解析（默认 Noto Sans SC） | `Default`、`Resolve`、`DefaultName`、`DisplayName` | 🟢 | 优先复用 |
| `EndfieldVisuals` | `EndfieldVisuals.cs:13` | 终末地视觉开关读取（阴影/选中条/按钮/分段/页脚…） | `Shadow`、`SelectionBar`、`Buttons`、`SegmentProgress`、`Meta`、`CornerBrackets`、`CutCorners`、`FooterText` | 🟢 | 优先复用（别直接读 `Style.Endfield`） |
| `HudMenuStyle` | `HudMenuStyle.cs:16` | 原生 `ContextMenu` 主题化（系统右键菜单） | `Apply(menu, dark)` | 🟢 | 优先复用 |
| `CardIcon` | `CardIcon.cs:17` | 图标控件（见 §5） | — | 🟢 | — |

> 图标码位来自 Contracts 的 `Icons` / `LucideIcons`；**不要**硬编码 `\uXXXX`。

## 10. Shell / CLI / 服务

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CliEntryPanel` | `CliUi.cs:198` | CLI 面板里的一条记录（命令行 / 一轮问答） | `Alpha`、`AddText`、`AddMarkdown`、状态方法 | 🟢 | 优先复用（命令行/对话卡） |
| `MarkdownView` | `MarkdownView.cs:17` | 原生只读 Markdown 文档，支持选择、代码复制和主题更新 | `Text`、`ApplyStyle`、继承的 `Document` / `Selection`、`StyleSettings.Markdown` | 🟢 | AI 回复用 `CliEntryPanel.AddMarkdown`；正文、H1–H6 与代码独立排版，更新保留文档与选区；命令输出用 `AddText`；不加载 HTML 与远程图片 |
| `CliPanelView` | `CliUi.cs:502` | CLI 面板基类（输入区、记录列表、滚动与平滑光标） | 子类化使用；`ICliFocusTarget` | 🟢 | 优先复用 |
| `ICliFocusTarget` | `CliUi.cs:80` | 面板获取/交还键盘焦点的契约 | `FocusInput` 等 | 🟢 | 契约，勿改形状 |
| `CliScrollBars` | `CliUi.cs:97` | CLI 滚动条样式工厂（含 `Mode` 全局态） | `For(thumb, hot)`、`Apply(host, thumb, hot)`、`Mode` | 🟢 | 优先复用 |

## 11. 自检（不是产品控件，勿在卡片里调用）

| 类型 | 文件:行 | 覆盖 |
| --- | --- | --- |
| `CardDataSelfTest` | `CardDataSelfTest.cs:13` | Badge/Tag/MetricTile/Gauge/ProgressRing/Table |
| `CardChartSelfTest` | `CardChartSelfTest.cs:19` | Sparkline/Line/Bar + 缩放与轴 |
| `CardOverlaySelfTest` | `CardOverlaySelfTest.cs:26` | Modal/Dialog/Popover/Tooltip/ContextMenu/Toast |
| `CardIconSelfTest` | `CardIconSelfTest.cs:16` | Lucide 码位/查询/`CardIcon` 渲染 |

由宿主 `--selftest` 调用；新增控件应补一条自检，命名沿用 `Card<域>SelfTest`。

## 12. 本轮新增 / 形态令牌（已落地，非规划）

| 项 | 位置 | 说明 |
| --- | --- | --- |
| `CardMeterShape` | `CardProgressBar.cs:14` | `Auto`/`Square`/`Round`/`Segmented`；`Auto` 回落到全局令牌，再回落到旧观感 |
| `CardProgressBar.Shape` | `CardProgressBar.cs:160` | 显式指定优先；`ForcedSegmented`、`SquareCap` 保留旧调用方式 |
| `CardProgressRing.Shape` | `CardDataControls.cs:569` | 圆环同形态；`Cap` 仍可单独覆盖线帽 |
| `CardInlineRing` | `CardInlineRing.cs:23` | 紧凑圆环，34 DIP 默认，单行布局，不画环内数值；分段数在 34 DIP 下自适应为约 19 段 |
| `StyleSettings.ProgressShape` | `src/Contracts/Core/Settings.cs:679` | 全局令牌（字符串，走 `NormalizeShape`） |

**维护提醒**：`CardMeterShapeParser.FromStyle` 用反射按字段名读 `ProgressShape`/`RingShape`，字段改名会静默回落 `Auto`。改这两个令牌名时同步改解析器（`CardProgressBar.cs:33-83`）。

## 13. 未使用 / 仅自检清单（最该被"复用"的一批）

**⚪ 完全未使用（0）**：`CardInlineRing` 已由 Data 仪表 / Account 账号卡接线，不再列入。

**🟡 仅自检（22 个控件 + 4 个 `*SelfTest`）**：`CardBadge`、`CardTag`、`CardMetricTile`、`CardMetricTrend`、`CardGauge`、`CardTable`、`CardSparkline`、`CardLineChart`、`CardChartSeries`、`CardBarChart`、`CardTree`、`CardTreeItem`、`CardTimeline`、`CardTimelineTone`、`CardModal`、`CardDialog`、`CardDialogButtons`、`CardPopover`、`CardTooltip`、`CardContextMenu`、`CardToast`、`CardToastTone`。

**🔵 仅内部（19）**：`CardToolbar`、`CardFormRow`、`CardSlider`、`CardToggle`、`CardNumberInput`、`CardColorPicker`、`CardSegmentedControl`、`ICardFormControl`、`CardSegmentBar`、`CutCornerBorder`、`CutCorner`、`CardMeterShape`、`CardTableColumn`、`CardTableItem`、`CardTimelineItem`、`ParticleField`、`ParticleTextSampler`、`GifAnimator`、`CardTextBox`。

> **给插件作者**：🟡 这 27 个不是"废弃草稿"，是**已实现、已自检、还没有人用**的成熟控件。账号卡（Account）、数据仪表（Data）、歌词卡（Lyrics）这类新卡在写"读数/进度/列表/提示"之前，先在这里找一遍。

## 14. 维护约定

1. 新增公开控件 → 补本表一行（类别、文件:行、关键成员、状态）+ 补对应 `*SelfTest` 断言。
2. 控件改名/移文件 → 同步本表与 `docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md`（插件可见的形状变化要评估 `apiVersion`/`contractsVersion`）。
3. 状态列由"引用事实"决定，不靠感觉：统计口径为 `src/Plugins/**` + 宿主（`src/Ui`、`App`、`SelfTest.cs`）的词边界引用；UiKit 内部互引记为 🔵。
4. 一个控件被第二张卡复用时，把它从 🟡 改成 🟢 并去掉这里的"仅自检"名字。
5. 本表是 `tools\find-control.ps1` 的数据源：首列必须是反引号包裹的类型名，六列主表按「类型｜文件:行｜用途｜关键成员｜状态｜结论」排。改列序、去掉反引号或把类型名换成中文，检索会静默失效——改表结构后跑一次 `find-control.ps1 进度` 自检。

### 设置宿主共享下拉与滚动样式

`Theme.xaml` 的 `DropdownSurface` / `DropdownRow` 统一普通下拉及结果页恢复按钮的间距与悬停反馈；全局搜索改在右侧页区承载，直接复用原 `CardFormRow` 和热键输入框，不复制一套表单。`SettingsPageScroll` 统一普通设置页、搜索/修改结果页及卡片列表的视口渐变。渐变几何归滚动模板，滚动条单独一列并位于其上层；尾部可滚动留白归 `SettingsPageHost`、结果容器和卡片列表。均为宿主样式，不新增 UiKit 公开类型或插件 ABI。
