# UiKit 控件速查表

> **动手写 UI 之前先查这张表。** 检索用 `tools\find-control.ps1 <关键词>`（类型名 / 用途 / 关键成员全文匹配，3 秒出结果），本表是它的数据源。
>
> - 程序集：`src/UiKit/**` → `MirrorpondHUD.UiKit`（只引用 Contracts，零第三方 NuGet）
> - 公开类型共 **106** 个（`src/UiKit` 的公开 `class` / `struct` / `enum` / `interface` / `record`，含 `readonly record struct`）：数量由 `tools/check-ui-catalog.ps1` 对「本表首列登记名」求差集校验，缺一个就 exit 1。
> - 表内「文件:行」由 `tools/regen-control-catalog-lines.ps1` 从源码重算（含 §4.1 的 `Theme.xaml` Style key 行）；**不要手改行号**，加 / 改类型后跑一次脚本。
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
| 表单（标题 + 控件 + 说明 + 分隔） | `CardSettingsForm` + 8 个 `Card*` 表单控件 | 手摆 `Grid` 凑对齐 |
| 模态确认 / 错误提示 | `CardModal`/`CardDialog`（叠层内）、`HudDialog`（系统级、需要 `Window`） | `MessageBox.Show` |
| Toast / 操作反馈 | `CardToast` | 自绘淡出层 |
| 列表 | `CardList`（含空态、磁贴模式）、`CardTable`（多列/排序） | `ListBox` + 手写空态 |
| 粒子 / 文字聚散 | `CardParticleText`（现成）、`ParticleField` + `ParticleTextSampler`（自定义） | 另写一套采样 |
| 卡片外壳 | `CardHeader` + `CardFooter` + `CardStatus` + `CardMeta` | 每张卡各画一套标题栏 |

## 1. 总览与状态口径

| 状态 | 含义 | 数量 |
| --- | --- | --- |
| 🟢 生产使用 | 被 9 张内置卡插件或宿主（`src/Ui`、`App`）直接引用 | 53 |
| 🟡 仅自检 | 有实现、无直接生产消费者（多数有 `*SelfTest` 覆盖） | 24 |
| 🔵 UiKit 内部 | 只被其它 UiKit 控件使用（经它们间接进入生产） | 25 |
| ⚪ 未使用 | 除自身外无消费者 | 0 |

`53 + 24 + 25 + 0 = 102`（本表控件）+ §11 的 4 个 `*SelfTest` 类 = **106 个公开类型**，与 `src/UiKit` 的公开类型声明数一致；
`tools/check-ui-catalog.ps1` 校验「公开类型 ⊆ 本表首列」，缺一个就 exit 1（基线只降不升）。

**零直接生产引用（插件 + 宿主口径）= 49**（🟡 24 + 🔵 25，口径见 §14）；🔵 经其它 UiKit 控件间接进入生产，**不等于没人用**。**🟡 和 🔵 不表示控件有问题**——它们正是「别重复造」清单的主体。

**结论列**：`优先复用` = 首选；`保留` = 场景明确、按需使用；`候选废弃` = 有更强替代或长期无消费者。

---

## 2. 布局 / 卡片 chrome

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardHeader` | `CardHeader.cs:14` | 卡片标题栏：标题 + 编号 + 徽标 + 右侧按钮区 | `Title`、`Code`、`Badge`、`Actions`、`ApplyStyle` | 🟢 | 优先复用 |
| `CardToolbar` | `CardHeader.cs:150` | 标题栏右侧按钮组 | `Add(text, click, tone, tooltip)` | 🔵 | 优先复用 |
| `CardFooter` | `CardFooter.cs:13` | 卡片脚注：左/右两段小字 | `Left`、`Right` | 🟢 | 优先复用 |
| `CardMeta` | `CardMeta.cs:13` | 系统页脚/编号的取值与开关（读 `EndfieldStyleSettings`） | `Enabled`、`Code`、`Header`、`Footer` | 🟢 | 优先复用 |
| `CardDropOverlay` | `CardDropOverlay.cs:15` | 文件拖入卡片时的高亮提示层 | `Show(count, accepted)`、`Show(text, accepted)`、`Hide` | 🟢 | 优先复用 |
| `CornerBrackets` | `CornerBrackets.cs:11` | 四角括号装饰（错误/告警/聊天角标） | `ArmLength`、`ChatStyle`、`Thickness`、`Offset`、`ApplyStyle(color)` | 🟢 | 优先复用 |
| `CutCornerBorder` | `CutCornerBorder.cs:20` | 45° 切角容器（终末地 M8） | `Background`、`BorderBrush`、`CutSize`、`Corner` | 🔵 | 优先复用 |
| `CutCorner` | `CutCornerBorder.cs:8` | 切角方位枚举 | `TopLeft`/`TopRight`/… | 🔵 | 保留 |
| `CardSegmentBar` | `CardSegmentBar.cs:11` | 28 段直角分段条（M5） | `Value`、`Segments`、`Gap`、`TrackBrush`、`FillBrush` | 🔵 | 保留（优先用 `CardProgressBar`） |

## 3. 按钮与输入

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardButton` | `CardButton.cs:35` | 主题化按钮（普通/主操作/危险，支持选中态） | 构造 `(text, tone)`、`Text`、`Tone`、`SetActive`、`ApplyStyle` | 🟢 | 优先复用 |
| `CardButtonTone` | `CardButton.cs:14` | 按钮语气枚举 | `Normal`/`Primary`/`Danger` | 🟢 | 优先复用 |
| `CardInput` | `CardInput.cs:14` | 单行/多行输入 + 占位文字 + 回车提交 + 错误态 | `Text`、`Placeholder`、`Submit`、`Submitted`、`SetError` | 🟢 | 优先复用 |
| `CardTextBox` | `CardTextBox.cs:13` | 裸主题化 `TextBox`（无占位/边框容器，给复合控件当内芯） | `ApplyStyle` | 🔵 | 复合控件内芯用；设置表单请用 `CardSettingsForm.AddText/AddPassword`（走全局 TextBox/PasswordBox Style） |
| `CardEditorNotifier` | `CardEditorNotifier.cs:13` | 设置区块的"已改动"通知器（`INotifyPropertyChanged` + 回调） | `Raise`、`MarkChanged`、`PropertyChanged` | 🟢 | 优先复用 |

## 4. 表单

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardSettingsForm` | `CardFormControls.cs:1432` | 设置区块容器：行 + 说明 + 分隔线 + 一行式 Add* 工厂；`Profile` 决定整张表单的几何口径 | `Profile`、`AddRow`、`AddText`、`AddPassword`、`AddSlider`、`AddToggle`、`AddSelect`、`AddNumber`、`AddColorField`、`AddColor`、`AddSegmented`、`AddDescription`、`AddDivider` | 🟢 | **首选**（设置窗/卡片设置都走它；宿主设置页传 `SettingsFormProfile.SettingsPage`） |
| `ICardFormControl` | `CardFormControls.cs:18` | 表单控件统一契约（`ApplyStyle`） | `ApplyStyle(style, cornerRadius)` | 🔵 | 新表单控件必须实现 |
| `CardFormRow` | `CardFormControls.cs:1252` | 一行：左标题 + 右内容 + 可选行内提示；标签列宽/行距/字号/提示间距由 `Profile` 决定（不再各页手摆 `Grid`） | `Label`、`Hint`、`Profile`、`ContentElement`、`ApplyStyle` | 🔵 | 用 `CardSettingsForm.AddRow`；宿主设置页必须传 `SettingsFormProfile.SettingsPage`（110/10/13） |
| `SettingsFormProfile` | `SettingsFormProfile.cs:14` | 表单档位：标签列宽/行距/标签字号/提示间距/行内提示/宿主具名样式的唯一几何来源；属性是 `init` 的，防止共享档位被运行时改写 | `LabelWidth`、`RowSpacing`、`LabelFontSize`、`HintSpacing`、`ShowInlineHint`、`UseHostStyles`、`CardDefault`、`SettingsPage` | 🔵 | 卡片用隐式默认档位；宿主设置页显式传 `SettingsPage` |
| `CardSlider` | `CardFormControls.cs:27` | 滑杆 + 数值显示 | `Value`、`Minimum`、`Maximum`、`Step`、`ValueFormat`、`ValueChanged` | 🔵 | 优先复用 |
| `CardToggle` | `CardFormControls.cs:207` | 勾选框（继承 `CheckBox`）：只套 `Theme.xaml` 的全局 CheckBox Style（15×15、圆角 2），全局缺失时用系统默认并 `Log.Warn`，不再自绘第二套模板 | `Text`、`IsChecked`、`ApplyStyle` | 🔵 | **首选**（设置页复选框唯一路径；不要新增裸 `<CheckBox`）。XAML 里文案必须写 `Text="…"`：写 `Content="…"` 会被 BAML 静默丢弃，只剩方框（2026-12-13 实测） |
| `CardSelect` | `CardFormControls.cs:261` | 主题化下拉（标题 + `ComboBox`） | `Label`、`ItemsSource`、`SelectedItem`、`SelectionChanged`、`InnerComboBox` | 🟢 | 优先复用 |
| `CardNumberInput` | `CardFormControls.cs:460` | 数字输入，失焦/回车提交并夹紧 | `Value`、`Minimum`、`Maximum`、`ValueFormat`、`ValueChanged` | 🔵 | 优先复用 |
| `CardColorPicker` | `CardFormControls.cs:596` | 颜色行唯一实现：标签 + 色块预览 + 颜色文本 + 可选「选择…」按钮；颜色文本归一化只走 `CardPalette.TryNormalizeColorText`，UI 不再显示会被模型丢弃的合法值 | `Value`、`ValueChanged`、`Text`、`AllowEmpty`、`Hint`、`Dark`、`Mode`、`Layout`、`PickerButton`、`EmptyPreviewBrush`、`IsValid`、`InnerTextBox`、`ApplyStyle` | 🔵 | **首选**（设置页/卡片颜色行都用它；`HudColorPicker.Pick` 只能由它调用） |
| `ColorFieldLayout` | `CardFormControls.cs:580` | 颜色行两种布局：`Adaptive`（卡片三列）/ `Fixed248`（设置页 248 宽、标题列 76、取色按钮最右） | `Adaptive`、`Fixed248` | 🔵 | 设置页用 `Fixed248`；卡片默认 `Adaptive`，行宽不因设置页需求漂移 |
| `CardPathRow` | `CardPathRow.cs:27` | 路径选择行唯一实现：标题 + 可手填路径框 + 「选择…」+ 可选「默认」；文件 / 文件夹两种模式，对话框初始目录自动推导 | 构造 `(label, CardPathTarget, filter, withReset)`、`Path`、`DefaultPath`、`DialogTitle`、`Label`、`PathChanged`、`InnerTextBox`、`BrowseButton`、`ResetButton`、`ApplyStyle` | 🟡 | 优先复用（设置里的路径行别再手拼 `TextBox` + 「选择…」；选择失败只 `Log.Warn` 并保持原值） |
| `CardPathTarget` | `CardPathRow.cs:10` | 路径行目标类型：文件 / 文件夹 | `File`/`Folder` | 🔵 | 随 `CardPathRow` 使用 |
| `CardSegmentedControl` | `CardFormControls.cs:1121` | 分段选择（一排互斥按钮，≤4 项最佳） | `Items`、`SelectedIndex`、`SelectedItem`、`SetItems`、`Select`、`SelectionChanged` | 🔵 | 优先复用 |
| `SettingsControlStyles` | `SettingsControlStyles.cs:14` | 设置页 16 个 `Settings*` 样式 key 的编译期常量 + 有序唯一清单（外观包 recipe 的唯一 key 来源） | `Section`、`FormRow`、`FormLabel`、`FormHint`、`CheckBox`、`TextInput`、`Select`、`Number`、`Slider`、`Segmented`、`ColorLabel`、`ColorSwatch`、`ColorInput`、`ColorPickerButton`、`Divider`、`PageShell`、`All` | 🟢 | 新增 / 改名 key 走 §4.1 的五处同步，不要在别处写字符串字面量 |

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

> **阶段 2 已落地**：七页（内容 / 外观 / 动效 / 数据源 / 行为 / 热键 / 关于）均由 `SettingsPageHost` 承载；
> 外观 11 分区、动效 1、数据源 7、行为 4、热键 2（global + 扁平 cards）、关于 1（`about.info`）全部模块化，
> 内容页为零分区固定页壳，只保留卡片列表 legacy；J2 C12 起「关于」是独立顶层页，不再挂在行为页末尾。
> 已迁分区用 `Card*` 表单与 `Settings*` 具名样式；宿主 ComboBox / Slider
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

**运行时分发**：`SettingsControlStyles.All`（`src/UiKit/SettingsControlStyles.cs:34`）是这 16 个 key 的唯一清单；
`SettingsAppearanceCatalog` 的 recipe 字段（`FormRowStyle`…`PageShellStyle`，`src/Core/SettingsAppearanceCatalog.cs:51-65`）
与上表**除 `SettingsSection` 外的 15 项**一一对应（`SettingsAppearanceRecipeTests` 反向锁住），
缺失或 `TargetType` 不符只 `Log.Warn` 并保留默认，不崩也不留半套样式。
注意 15 个 key 里只有颜色行 4 项、表单行/标签/提示/分隔线 4 项与 `SettingsCheckBox` 有消费者（9 项）；
文本输入/下拉/数字/滑杆/分段/页容器 6 项，连同不参与 recipe 的分区容器共 7 个 key 要等阶段 2 才生效，
不能按「全部已生效」宣传。
新增或改名 key 要同步五处 + 测试：`Theme.xaml`、`SettingsControlStyles`、`SettingsAppearanceCatalog`、
`SettingsAppearanceRuntime._recipeTargets` / `RecipeKeyOf`（`src/Ui/SettingsAppearanceRuntime.cs:48`、`:163`）、
本表，以及 `SettingsAppearanceRecipeTests`；runtime 映射不写 = 换包静默不生效。

> 计数口径随源码变动；新增设置字段类型（如 `SettingsFormProfile` / `ColorFieldLayout`）先在本节登记，再按 §14 维护。

**两个不新增控件的分区约定**（J2 C12/C13，`src/Ui/Settings/Sections/AboutSection.cs`、`AppearancePaletteSection.cs`）：

- **关于页（独立顶层页，`about.info`）刻意不用 `CardFormRow`**：全局设置搜索（`src/Ui/SettingsWindow.Results.cs:84`）只索引
  `Descendants(tab).OfType<CardFormRow>()` 与「Grid 第 0 列 TextBlock + 同行只读 TextBox」两类节点；关于页用
  `StackPanel` 自摆信息行与 DockPanel 地址行，两类都不命中，于是自带搜索（`SettingsSearch.Matches` 过滤本页条目）之外
  不会被全局搜索捞出来。改这里时若换回 `CardSettingsForm`，关于页内容会立刻进入全局搜索索引——属行为回退；
  `SettingsWindow.ExperienceProbe.ProbeAboutIsolation` 有运行时断言守着（含「到关于查看」真实切页 + 预填搜索）。
- **配色方案的分组标题不新增样式 key**：组标题复用宿主 `SectionTitle` 资源（`src/Ui/Theme.xaml:81`），
  局部 `Margin` 清零，不登记进 `SettingsControlStyles.All`、不进外观包 recipe；标题行的「到关于查看」是普通
  `Button` + `SettingsSectionContext.OpenAboutTopic`（宿主切页，关于页定位），「跳到说明」只展开本页说明块；
  15 行颜色仍是同一批 `CardColorPicker`（`SettingsColorRegistry` 创建一次），分组只改摆放，
  不新增重复颜色控件、不改读写委托。

## 5. 数据展示

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardBadge` | `CardDataControls.cs:48` | 小徽标（可带圆点） | `Text`、`Tone`、`Dot`、`TextChanged` | 🟡 | 优先复用 |
| `CardBadgeTone` | `CardDataControls.cs:22` | 数据控件语气色（对齐 `ThemeTokens`） | `Neutral`/`Accent`/`Success`/`Warning`/`Danger` | 🟢 | 优先复用 |
| `CardTag` | `CardDataControls.cs:120` | 可移除标签 | `Text`、`Tone`、`Removable`、`Removed` | 🟡 | 优先复用（要"点 × 删掉"就用它，别用 Badge 加按钮） |
| `CardMetricTile` | `CardDataControls.cs:221` | 指标块：标题 + 主数值 + 单位 + 趋势 + 说明 | `Title`、`Value`、`Unit`、`Delta`、`Icon`、`Tone`、`Trend`、`SetValue` | 🟡 | 优先复用（仪表盘的读数块） |
| `CardMetricTrend` | `CardDataControls.cs:33` | 趋势方向枚举 | `Flat`/`Up`/`Down` | 🟡 | 保留 |
| `CardGauge` | `CardDataControls.cs:407` | 弧形仪表（值+量程+单位） | `Value`、`Minimum`、`Maximum`、`Label`、`Unit`、`ValueFormat`、`Tone` | 🟡 | 优先复用 |
| `CardProgressBar` | `CardProgressBar.cs:73` | 进度条唯一实现：连续（3px 半圆端头）或分段（28 段） | `Value`(0–1)、`Shape`、`ForcedSegmented`、`BarThickness`、`SquareCap`、`TrackBrush`、`FillBrush`、`ApplyStyle` | 🟢 | **首选**（含形态令牌） |
| `CardMeterShape` | `CardProgressBar.cs:14` | 进度类几何形态：`Auto`/`Square`/`Round`/`Segmented` | 配合 `CardMeterShapeParser.Parse/FromStyle` | 🔵 | 新增控件统一用它 |
| `CardProgressRing` | `CardDataControls.cs:535` | 大圆环：环 + 居中数值 | `Value`、`Minimum`、`Maximum`、`Label`、`ShowValue`、`RingThickness`、`Cap`、`Shape`、`Tone` | 🟢 | 优先复用（展示型，环内要放数值） |
| `CardInlineRing` | `CardInlineRing.cs:23` | 紧凑圆环（行内）：左标签 + 中数值 + 右 34 DIP 环；`Shape` 支持 Square/Round/Segmented | `Label`、`Value`、`FractionMode`、`ValueText`、`Shape`、`RingSize`（30–44）、`RingThickness`（2–5）、`PercentFormat`、`FractionFormat` | 🟢 已使用（2） | 优先复用（Data/Account 已接线） |
| `CardTable` | `CardDataControls.cs:936` | 多列表格：排序/选中/空态/外部数据源 | `Columns`、`Rows`、`ItemsSource`、`SortBy`、`SelectedItem`、`ItemActivated`、`SortChanged`、`EmptyText` | 🟡 | 优先复用 |
| `CardTableColumn` | `CardDataControls.cs:875` | 列定义：表头/宽度/取值/排序键/对齐 | `Header`、`Width`、`Value`、`SortKey`、`Alignment`、`Sortable` | 🔵 | 配合 `CardTable.AddColumn` |
| `CardTableItem` | `CardDataControls.cs:900` | 最简行（按列下标放 Cells） | `Cells`、`Tag`、`Cell`、`SetCell` | 🔵 | 配合 `AddRow` |
| `CardSparkline` | `CardChartControls.cs:324` | 迷你折线（可填充、可自动量程） | `Values`、`Add`、`AddRange`、`AutoScale`、`LineThickness`、`Fill` | 🟡 | 优先复用 |
| `CardLineChart` | `CardChartControls.cs:500` | 多序列折线图 + 图例 + 轴标签 | `Series`、`AddSeries`、`Labels`、`AutoScale`、`Minimum`/`Maximum` | 🟡 | 优先复用 |
| `CardChartSeries` | `CardChartControls.cs:475` | 折线图序列 | `Name`、`Values`、`Color` | 🟡 | 保留 |
| `CardBarChart` | `CardChartControls.cs:743` | 柱状图 | 同折线图形态 | 🟡 | 保留 |
| `CardTree` | `CardTreeTimeline.cs:117` | 树形列表（展开/选中/激活） | `Roots`、`AddRoot`、`ExpandAll`、`CollapseAll`、`SelectedItem`、`SelectionChanged`、`ItemActivated` | 🟡 | 优先复用 |
| `CardTreeItem` | `CardTreeTimeline.cs:37` | 树节点 | `Text`、`Icon`、`Tooltip`、`Tag`、`IsExpanded`、`Children`、`Add` | 🟡 | 保留 |
| `CardTimeline` | `CardTreeTimeline.cs:602` | 时间线列表 | `Items`、`Count`、`EmptyText` | 🟡 | 优先复用 |
| `CardTimelineItem` | `CardTreeTimeline.cs:496` | 时间线条目 | `Time`、`Title`、`Detail`、`Icon`、`Tone`、`Tag` | 🔵 | 保留 |
| `CardTimelineTone` | `CardTreeTimeline.cs:483` | 时间线语气色 | — | 🟡 | 保留 |
| `CardStatus` | `CardStatus.cs:28` | 卡片状态行：就绪/忙碌/进度/错误 + 图标 | `SetText`、`SetBusy`、`SetProgress`、`Kind`、`ShowIcon`、`TextFont` | 🟢 | 优先复用 |
| `CardStatusKind` | `CardStatus.cs:10` | 状态类型枚举 | `Normal`/`Busy`/`Info`/`Success`/`Warning`/`Error` | 🟢 | 优先复用 |
| `CardSourceState` | `CardSourceState.cs:7` | 来源新鲜度与设置页重试路由，不持有结果 | `Begin`、`Succeed`、`Fail`、`Clear`、`CancelLoading`、`Describe`、`UpdatedUtc`、`HasResult`、`RegisterRetry`、`RequestRetry` | 🟢 | 失败保留调用方旧结果；隐藏取消加载时调用 `CancelLoading`，重试按稳定卡片 ID 路由 |
| `CardList` | `CardList.cs:20` | 列表：空态、磁贴模式、选中、激活 | `ItemsSource`、`ItemTemplate`、`SetViewMode(tiles)`、`SetEmptyText`、`ItemActivated`、`SelectionChanged`、`ScrollToEnd` | 🟢 | 优先复用 |
| `CardIcon` | `CardIcon.cs:17` | 主题化图标（Lucide，字体族随主题） | `Icon`、`Size` | 🟢 | 优先复用（不要直接 new `TextBlock` 设字体） |

## 6. 浮层 / 对话框

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardModal` | `CardOverlayControls.cs:59` | 叠层内模态基类：遮罩 + 居中面板 + 焦点 + 关闭出口 | `Show(host)`、`Close`、`IsOpen`、`Body`、`CloseOnBackdropClick`、`Closed`、`ApplyStyle` | 🟡 | 需要叠层模态时继承它 |
| `CardDialog` | `CardOverlayControls.cs:303` | 叠层内确认框：标题/正文/按钮组合/异步结果 | `ShowAsync(host)`、`Title`、`Message`、`Buttons`、`OkText`、`CancelText`、`DialogResult`、`CloseWith` | 🟡 | 优先复用 |
| `CardDialogButtons` | `CardOverlayControls.cs:38` | 按钮组合枚举 | `Ok`/`OkCancel`/`YesNo` | 🟡 | 保留 |
| `CardPopover` | `CardOverlayControls.cs:501` | 锚定浮层（`Popup` 封装，带主题容器） | `Content`、`ShowAt(target, placement)`、`Close`、`ApplyStyle` | 🟡 | 优先复用 |
| `CardTooltip` | `CardOverlayControls.cs:648` | 悬停提示（可延迟、可挂/摘） | `Attach`、`Detach`、`Text`、`DelayMs`、`Dispose` | 🟡 | 优先复用 |
| `CardContextMenu` | `CardOverlayControls.cs:768` | 右键菜单：条目/分隔/分组标题/危险项/快捷键 | `Add`、`AddSeparator`、`AddHeader`、`ShowAt`、`ApplyStyle` | 🟡 | 优先复用 |
| `CardToast` | `CardOverlayControls.cs:1031` | 自动消失的浮层提示（4 种语气） | `Text`、`Tone`、`Closed`、Dismiss | 🟡 | 优先复用 |
| `CardToastTone` | `CardOverlayControls.cs:29` | Toast 语气 | `Info`/`Success`/`Warning`/`Danger` | 🟡 | 保留 |
| `HudDialog` | `HudDialog.cs:59` | **系统级**对话框（8 DIP 圆角；有可见 owner 时读取主题，无 owner 时白底黑色主按钮） | `Show`、`ShowConfirm`、`ShowError`、`ShowWarning`、`DefaultWidth` | 🟢 | 优先复用（替代 `MessageBox`） |
| `HudDialogButtons` | `HudDialog.cs:15` | 系统对话框的按钮组合枚举 | `Ok`/`OkCancel`/`YesNo`/`YesNoCancel` | 🟢 | 保留 |
| `HudDialogResult` | `HudDialog.cs:37` | 系统对话框的返回值枚举，与 `MessageBoxResult` 一一对应 | `None`（还没有结果）/`Ok`/`Yes`/`No`/`Cancel` | 🟢 | 保留 |
| `HudDialogIcon` | `HudDialog.cs:24` | 对话框图标枚举 | — | 🟡 | **预留：当前不生效**（`HudDialog` 传参恒为 `None`，`showIcon` 只透传不读取；删除属插件 ABI 变更，需先 `[Obsolete]`） |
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
| `MediaSettings` | `Media/MediaSettings.cs:10` | 媒体参数 DTO（路径/适配/尺寸/循环/静音/速度/解码器） | `Path`、`Fit`、`Loop`、`Autoplay`、`Muted`、`Speed`、`Decoder`、`Normalize`、`Clone` | 🟢 | 保留（JSON DTO，字段勿改形状） |
| `GifAnimator` | `Media/GifAnimator.cs:19` | GIF 逐帧播放（帧解码 + 定时器） | `TryCreate`、`TryLoad`、`Play`、`Stop`、`FrameCount`、`CanvasSize` | 🔵 | 由 `CardMediaView` 内部使用 |
| `Decoders` | `Media/Decoders.cs:42` | 外部解码器探测（ffmpeg 等）与缓存 | `Detect`、`DetectAsync`、`Cached`、`WarmUp`、`HasResult`、`IsDetecting` | 🟢 | 优先复用 |
| `DecoderInfo` | `Media/Decoders.cs:12` | 解码器描述 | `Kind`、`Path`、`Version`、`Frames`、`Label` | 🟢 | 保留 |

### 8.1 音频可视化（`src/UiKit/Audio/`）

整条栈由音频卡（`src/Plugins/AudioVisualizer`）独占：采集服务在采集线程跑，UI 线程只读不可变快照。
**没有真实信号时只显示状态文字，绝不画假频谱**；只有显式 `Source=Demo` 才画演示信号并标注「演示信号 · 非系统音频」。

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `AudioCaptureService` | `Audio/AudioCaptureService.cs:79` | WASAPI 回环采集：设备协商、退避重建、发布不可变快照 | `Latest`、`Status`、`Configure`、`Start`、`Stop`、`Dispose` | 🔵 | 由 `AudioVisualizerView` 独占；卡片里不要再起第二份采集 |
| `AudioCaptureState` | `Audio/AudioCaptureService.cs:10` | 采集状态：Stopped / Starting / WaitingForAudio / Running / Recovering / NoDevice / DeviceBusy / UnsupportedFormat / AccessDenied / Failed | — | 🔵 | 界面只按状态决定显示什么，不去猜「有没有数据」 |
| `AudioCaptureStatus` | `Audio/AudioCaptureService.cs:35` | 不可变状态快照：状态 + 文案 + HRESULT + 静音 + 重试次数 | `State`、`Message`、`HResult`、`Muted`、`Attempts`、`IsStreaming`、`IsFailure` | 🔵 | 采集线程发布、UI 线程只读，跨线程不需要锁 |
| `AudioFormatInfo` | `Audio/AudioFormatConverter.cs:10` | 解析后的 WASAPI 设备格式（容器位深 / 有效位深 / 声道 / 采样率） | `FormatTag`、`Channels`、`SampleRate`、`BitsPerSample`、`ValidBits` | 🟢 | 别假设固定 16 位双声道：回环可能是 float32 / PCM24 / EXTENSIBLE |
| `AudioFormatConverter` | `Audio/AudioFormatConverter.cs:132` | 设备格式 → float 单声道 | `TryRead`、`Read`、`ConvertPacket`、`FillSilence`、`Describe` | 🟢 | 自己换算会漏掉 `WAVE_FORMAT_EXTENSIBLE` 的有效位深 |
| `AudioFrameSnapshot` | `Audio/SpectrumAnalyzer.cs:10` | 一帧已归一化的可视化数据（不可变） | `Bands`、`Peaks`、`Wave`、`Rms`、`Sequence`、`TimestampSeconds`、`HasSignal` | 🟢 | `HasSignal=false` 表示静音 / 等待音频，此时不要画频谱 |
| `SpectrumAnalyzer` | `Audio/SpectrumAnalyzer.cs:43` | 手写频谱：Hann 窗 + radix-2 FFT + 对数频段 + 攻击/释放平滑 + 峰值保持 | `Configure`、`Push`、`Analyze(nowSeconds)`、`Latest` | 🟢 | 纯托管、无静态状态、时间由调用方传入，自检可用确定性时间戳 |
| `AudioVisualizerSettings` | `Audio/AudioVisualizerSettings.cs:12` | 音频卡的精简设置（存 `CardSettings.Extras["audio"]`） | `Mode`、`Source`、`BarCount`、`Gap`、`MinFreq`、`MaxFreq`、`Sensitivity`、`Smoothing` | 🟢 | JSON DTO：字段形状勿改，新增字段走 `Normalize` |
| `AudioVisualizerView` | `Audio/AudioVisualizerView.cs:21` | 柱状 / 波形 / 环形三种模式的可视化视图（30fps，随 `UiLoadShed` 降频） | `SetSettings`、`ApplyStyle`、`Resume`、`Suspend`、`Dispose`、`StatusText`、`FrameSequence` | 🟢 | 音频卡**必须**用它；颜色只走 `ThemeResolver` 与 `StyleSettings.Foreground` |
## 9. 主题 / 字体 / 图标

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CardPalette` | `CliUi.cs:34` | 颜色/画刷/字体/圆角的唯一解析入口（含冻结画刷） | `TryColor`、`WithAlpha`、`Brush`、`ResolveFont`、`Corner` | 🟢 | **优先复用**（不要自己 `new SolidColorBrush`） |
| `HudFont` | `HudFont.cs:15` | 内嵌字体族解析（默认 Noto Sans SC） | `Default`、`Resolve`、`DefaultName`、`DisplayName` | 🟢 | 优先复用 |
| `EndfieldVisuals` | `EndfieldVisuals.cs:13` | 卡片细节开关读取（阴影/选中条/按钮/分段/页脚…） | `Shadow`、`SelectionBar`、`Buttons`、`SegmentProgress`、`Meta`、`CornerBrackets`、`CutCorners`、`FooterText` | 🟢 | 优先复用（别直接读 `Style.Endfield`） |
| `HudMenuStyle` | `HudMenuStyle.cs:16` | 原生 `ContextMenu` 主题化（系统右键菜单） | `Apply(menu, dark)` | 🟢 | 优先复用 |
| `ColorTextMode` | `CliUi.cs:20` | 颜色文本输入的两种语义：`Flexible`（6 / 8 位都收）/ `StrictRgb`（只收 6 位，8 位带 alpha 判非法） | `Flexible`、`StrictRgb` | 🟢 | 与 `CardPalette.TryNormalizeColorText` 配套；只在颜色行内部使用 |
| `HudTypography` | `HudTypography.cs:23` | 中西混排：拉丁词斜体、中文 / 数字 / 标点直立；显式启用，不批量改写 | `Apply`、`MixedTextProperty`（XAML 附加属性） | 🟢 | 不要用正则改写 `TextBlock.Text`：设值会重建内容并清掉绑定 |

> `CardIcon` 归 §5（图标控件），此处不再重复登记——同一类型两行会让总数与检索结果各偏一。

> 图标码位来自 Contracts 的 `Icons` / `LucideIcons`；**不要**硬编码 `\uXXXX`。

## 10. Shell / CLI / 服务

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `CliEntryPanel` | `CliUi.cs:325` | CLI 面板里的一条记录（命令行 / 一轮问答） | `Alpha`、`AddText`、`AddMarkdown`、状态方法 | 🟢 | 优先复用（命令行/对话卡） |
| `MarkdownView` | `MarkdownView.cs:17` | 原生只读 Markdown 文档，支持选择、代码复制和主题更新 | `Text`、`ApplyStyle`、继承的 `Document` / `Selection`、`StyleSettings.Markdown` | 🟢 | AI 回复用 `CliEntryPanel.AddMarkdown`；正文、H1–H6 与代码独立排版，更新保留文档与选区；命令输出用 `AddText`；不加载 HTML 与远程图片 |
| `CliPanelView` | `CliUi.cs:512` | CLI 面板基类（输入区、记录列表、滚动与平滑光标） | 子类化使用；`ICliFocusTarget` | 🟢 | 优先复用 |
| `ICliFocusTarget` | `CliUi.cs:207` | 面板获取/交还键盘焦点的契约 | `FocusInput` 等 | 🟢 | 契约，勿改形状 |
| `CliScrollBars` | `CliUi.cs:224` | CLI 滚动条样式工厂（含 `Mode` 全局态） | `For(thumb, hot)`、`Apply(host, thumb, hot)`、`Mode` | 🟢 | 优先复用 |

### 10.1 全局 UI 帧预算闸门（`UiLoadShed`）

设置窗 / 命令行 / 弹窗占用 UI 线程时，所有每帧消费者（玻璃取样泵、音频可视化、粒子层、等高线、渲染调度）按同一口径降载。
按「原因集合」登记而不是计数：`IsVisibleChanged` 这类事件可能重复触发，计数一旦多加一次就再也回不到 0；
遮挡矩形也按原因登记，原因退出时一起丢弃，不会留下「幽灵遮挡」。

| 类型 | 文件:行 | 用途 | 关键成员 | 状态 | 结论 |
| --- | --- | --- | --- | --- | --- |
| `UiLoadShed` | `UiLoadShed.cs:70` | 全局帧预算闸门：前台原因集合 + 遮挡矩形 → 三档降载 | `Enter`、`Exit`、`SetOccluder`、`ClearOccluder`、`Active`、`LevelFor` | 🟢 | 每帧消费者**必须**先问它；`Enter` / `Exit` 只在 UI 线程调用 |
| `UiLoadShedLevel` | `UiLoadShed.cs:15` | 降载档位：`None` 全速 / `Foreground` 降频 / `Occluded` 允许整帧跳过 | `None`、`Foreground`、`Occluded` | 🟢 | 三档而非两档：露在外面的卡不能冻结（会被当成新 bug），被盖住的可以一格不画 |
| `ScreenRect` | `UiLoadShed.cs:35` | 物理像素屏幕矩形（左上右下），判定「卡片是否被前台窗口完全盖住」 | `Width`、`Height`、`IsEmpty`、`Contains(other)` | 🟢 | 不用 `System.Windows.Rect`：`Rect.Empty` 是无穷大，边界语义会判错；坐标统一物理像素，避免多屏 DPI 错位 |
## 11. 自检（不是产品控件，勿在卡片里调用）

| 类型 | 文件:行 | 覆盖 |
| --- | --- | --- |
| `CardDataSelfTest` | `CardDataSelfTest.cs:14` | Badge/Tag/MetricTile/Gauge/ProgressRing/Table |
| `CardChartSelfTest` | `CardChartSelfTest.cs:19` | Sparkline/Line/Bar + 缩放与轴 |
| `CardOverlaySelfTest` | `CardOverlaySelfTest.cs:26` | Modal/Dialog/Popover/Tooltip/ContextMenu/Toast |
| `CardIconSelfTest` | `CardIconSelfTest.cs:16` | Lucide 码位/查询/`CardIcon` 渲染 |

由宿主 `--selftest` 调用；新增控件应补一条自检，命名沿用 `Card<域>SelfTest`。

## 12. 形态令牌

| 项 | 位置 | 说明 |
| --- | --- | --- |
| `CardMeterShape` | `CardProgressBar.cs:14` | `Auto`/`Square`/`Round`/`Segmented`；`Auto` 回落到全局令牌，再回落到旧观感 |
| `CardProgressBar.Shape` | `CardProgressBar.cs:73` | 显式指定优先；`ForcedSegmented`、`SquareCap` 保留旧调用方式 |
| `CardProgressRing.Shape` | `CardDataControls.cs:535` | 圆环同形态；`Cap` 仍可单独覆盖线帽 |
| `CardInlineRing` | `CardInlineRing.cs:23` | 紧凑圆环，34 DIP 默认，单行布局，不画环内数值；分段数在 34 DIP 下自适应为约 19 段 |
| `StyleSettings.ProgressShape` | `src/Contracts/Core/Settings.cs:679` | 全局令牌（字符串，走 `NormalizeShape`） |

**维护提醒**：`CardMeterShapeParser.FromStyle` 用反射按字段名读 `ProgressShape`/`RingShape`，字段改名会静默回落 `Auto`。改这两个令牌名时同步改解析器（`CardProgressBar.cs:33-83`）。

## 13. 未使用 / 仅自检清单（最该被"复用"的一批）

**⚪ 完全未使用（0）**：当前无此类控件（`CardInlineRing` 已被 Data / Account 两张卡使用，2026-12-13 起记为 🟢）。

**🟡 仅自检 / 无生产消费者（24）**：`CardBadge`、`CardTag`、`CardMetricTile`、`CardMetricTrend`、`CardGauge`、`CardTable`、`CardSparkline`、`CardLineChart`、`CardChartSeries`、`CardBarChart`、`CardTree`、`CardTreeItem`、`CardTimeline`、`CardTimelineTone`、`CardModal`、`CardDialog`、`CardDialogButtons`、`CardPopover`、`CardTooltip`、`CardContextMenu`、`CardToast`、`CardToastTone`、`CardPathRow`、`HudDialogIcon`（预留，见 §6）。

**🔵 仅内部（25）**：`CardToolbar`、`CardFormRow`、`SettingsFormProfile`、`CardSlider`、`CardToggle`、`CardNumberInput`、`CardColorPicker`、`ColorFieldLayout`、`CardSegmentedControl`、`ICardFormControl`、`CardSegmentBar`、`CutCornerBorder`、`CutCorner`、`CardMeterShape`、`CardTableColumn`、`CardTableItem`、`CardTimelineItem`、`ParticleField`、`ParticleTextSampler`、`GifAnimator`、`CardTextBox`、`CardPathTarget`、`AudioCaptureService`、`AudioCaptureState`、`AudioCaptureStatus`。

> **给插件作者**：🟡 这批不是"废弃草稿"，是**已实现、已自检、还没有人用**的成熟控件。账号卡（Account）、数据仪表（Data）、歌词卡（Lyrics）这类新卡在写"读数/进度/列表/提示"之前，先在这里找一遍。

## 14. 维护约定

1. 新增公开控件 → 补本表一行（类别、文件:行、关键成员、状态）+ 补对应 `*SelfTest` 断言。
2. 控件改名/移文件 → 同步本表与 `docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md`（插件可见的形状变化要评估 `apiVersion`/`contractsVersion`）。
3. 状态列由"引用事实"决定，不靠感觉：统计口径为 `src/Plugins/**` + 宿主（`src/Ui`、`App`、`SelfTest.cs`）的词边界引用；UiKit 内部互引记为 🔵。
4. 一个控件被第二张卡复用时，把它从 🟡 改成 🟢 并去掉这里的"仅自检"名字。
5. 本表是 `tools\find-control.ps1` 的数据源：首列必须是反引号包裹的类型名，六列主表按「类型｜文件:行｜用途｜关键成员｜状态｜结论」排。改列序、去掉反引号或把类型名换成中文，检索会静默失效——改表结构后跑一次 `find-control.ps1 进度` 自检。
6. 新增公开类型后跑 `tools/check-ui-catalog.ps1`（公开类型 ⊆ 本表首列，基线只降不升）与 `tools/regen-control-catalog-lines.ps1`（重算行列号）；两条脚本都在 `tools/`，CI 与本地都要过。

### 设置宿主共享下拉与滚动样式

`Theme.xaml` 的 `DropdownSurface` / `DropdownRow` 统一普通下拉及结果页恢复按钮的间距与悬停反馈；全局搜索改在右侧页区承载，直接复用原 `CardFormRow` 和热键输入框，不复制一套表单。`SettingsPageScroll` 统一普通设置页、搜索/修改结果页及卡片列表的视口渐变。渐变几何归滚动模板，滚动条单独一列并位于其上层；尾部可滚动留白归 `SettingsPageHost`、结果容器和卡片列表。均为宿主样式，不新增 UiKit 公开类型或插件 ABI。
