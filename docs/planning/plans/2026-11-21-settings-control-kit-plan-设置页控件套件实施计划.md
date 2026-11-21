# 设置页控件套件实施计划（方案 B · 阶段 0–1）

> **For agentic workers:** REQUIRED SUB-SKILL: Use subagent-driven-development (recommended) or executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把设置页的复选框与颜色字段收敛为唯一权威控件，建立外观包可覆盖的 `Settings*` 样式契约，并把 8 组裸颜色行 + 15 行镜像迁移到同一控件；不改变视觉与行为。

**Architecture:** 控件层只留 `CardToggle` 与 `CardColorPicker`；设置页表单增加宿主专用 `SettingsFormProfile` 保持 110px 标签/10 行距/13 字号/行内提示（提示主模式间距 10、缩进 110，例外逐行覆盖）；外观包通过部件级 `Settings*` Style key 覆盖颜色、字体、叶子模板，组合布局暂不重写。分区模块与门禁分别属于后续计划。

**Tech Stack:** .NET 8 / WPF（`net8.0-windows`）、xUnit（测试期）、PowerShell 门禁；生产代码零 NuGet，`Nullable=disable`、`ImplicitUsings=disable`。

**Spec:** `docs/planning/specs/2026-11-21-settings-control-modularization-design-设置页控件模块化设计.md`

## Global Constraints

- 只改设置页控件与外观包契约；不改 `Contracts` DTO、`PluginManifest`、`Extras` DTO、P/Invoke 布局、XAML `x:Class`/`x:Name`/事件方法名/资源键。
- 生产代码零第三方 NuGet；UI/注释/日志简体中文；新建类 file-scoped namespace、`is null`、`new()`，usings 手写。
- 视觉基线：设置页标签列 110px、行距 10、标签字号 13、行内 Hint 保留；卡片设置默认 118/8/12，不受影响。唯一预期视觉变化是颜色行新增“选择…”按钮。
- 颜色/字体/圆角一律走 `DynamicResource` 或 `Settings*` Style；模块与控件内禁止硬编码颜色。
- 每个任务完成前：`dotnet build -c Release` 0 警告 0 错误；`dotnet run --project tests/TestRunner/TestRunner.csproj -c Release` 全绿；`bin/Release/MirrorpondHUD.exe --selftest --isolated` 退出码 0；`dotnet format --verify-no-changes` 通过；`tools/check-empty-catches.ps1` 通过。
- 本计划只覆盖阶段 0–1；阶段 2（分区模块）与阶段 3（门禁收口）另立计划。执行前需用户明确批准；未获提交授权时跳过 `git commit` 步骤并记录变更。

## Review Focus

- 用户输入 `F5F5F0`/`80F5F5F0`（无 `#`）时，UI 必须归一化并回填；保存后颜色不得被 `NormalizeColorToken` 丢掉。
- 外观包 recipe 指向缺失或 TargetType 不匹配的 Style 时，必须 Warn 并保留默认，不能崩溃或把控件变透明。
- 卡片设置里的颜色字段/复选框在默认模板下不得出现视觉回归（标签宽度、色块位置、勾选框尺寸）。
- 无 `Application`/离屏截图场景下 `CardToggle` 不再有自绘模板，必须落到可解释的默认样式并 Warn。
- 旧 XAML 裸 `CheckBox` 与新 `CardToggle` 并存期间，门禁基线只降不升，且迁移页截图不出现两套勾选框。

---

### Task 1: 建立 `Settings*` 样式键契约

**Files:**
- Create: `src/UiKit/SettingsControlStyles.cs`
- Test: `tests/MirrorpondHUD.Tests/SettingsControlStyleTests.cs`

**Interfaces:**
- Produces: `public static class SettingsControlStyles`，字段 `Section/FormRow/FormLabel/FormHint/CheckBox/TextInput/Select/Number/Slider/Segmented/ColorLabel/ColorSwatch/ColorInput/ColorPickerButton/Divider/PageShell`，以及 `public static IReadOnlyList<string> All { get; }`。

- [ ] **Step 1: 写失败测试**

```csharp
using System.Linq;
using MirrorpondHUD.Ui.Controls;
using Xunit;

public sealed class SettingsControlStyleTests
{
    [Fact]
    public void ExpectedKeysAreStableAndUnique()
    {
        string[] expected =
        {
            "SettingsSection", "SettingsFormRow", "SettingsFormLabel", "SettingsFormHint",
            "SettingsCheckBox", "SettingsTextInput", "SettingsSelect", "SettingsNumber",
            "SettingsSlider", "SettingsSegmented", "SettingsColorLabel", "SettingsColorSwatch",
            "SettingsColorInput", "SettingsColorPickerButton", "SettingsDivider", "SettingsPageShell"
        };

        Assert.Equal(expected, SettingsControlStyles.All);
        Assert.Equal(expected.Length, expected.Distinct().Count());
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: 编译失败，`SettingsControlStyles` 不存在。

- [ ] **Step 3: 实现常量类**

```csharp
namespace MirrorpondHUD.Ui.Controls;

public static class SettingsControlStyles
{
    public const string Section = "SettingsSection";
    public const string FormRow = "SettingsFormRow";
    // ...其余常量按测试 expected 顺序
    public static IReadOnlyList<string> All { get; } = new[]
    {
        Section, FormRow, /* ... */
    };
}
```

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: `passed=N failed=0 skipped=0`，新测试 PASS。

- [ ] **Step 5: 提交**

```bash
git add src/UiKit/SettingsControlStyles.cs tests/MirrorpondHUD.Tests/SettingsControlStyleTests.cs
git commit -m "feat(settings): define settings control style key contract"
```

---

### Task 2: 颜色文本模式与提交归一化

**Files:**
- Modify: `src/UiKit/CliUi.cs`（`CardPalette.TryParseColorText` 附近）
- Test: `tests/MirrorpondHUD.Tests/ColorTextTests.cs`

**Interfaces:**
- Produces: `public enum ColorTextMode { Flexible, StrictRgb }`；`public static bool CardPalette.TryNormalizeColorText(string text, ColorTextMode mode, out string normalized)`；`TryParseColorText(string, ColorTextMode, out Color)`。
- Consumes: 现有 `CardPalette.TryParseColorText(string, out Color)`。

- [ ] **Step 1: 写失败测试**

```csharp
[Theory]
[InlineData("F5F5F0", ColorTextMode.Flexible, "#F5F5F0")]
[InlineData("f5f5f0", ColorTextMode.Flexible, "#F5F5F0")]
[InlineData("80F5F5F0", ColorTextMode.Flexible, "#80F5F5F0")]
[InlineData("F5F5F0", ColorTextMode.StrictRgb, "#F5F5F0")]
[InlineData("#80F5F5F0", ColorTextMode.StrictRgb, null)]
[InlineData("xyz", ColorTextMode.Flexible, null)]
public void NormalizesOrRejects(string input, ColorTextMode mode, string expected)
{
    bool ok = CardPalette.TryNormalizeColorText(input, mode, out string normalized);
    Assert.Equal(expected is not null, ok);
    if (ok) Assert.Equal(expected, normalized);
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: 编译失败，`ColorTextMode` 不存在。

- [ ] **Step 3: 实现**

用现有 `TryParseColorText` 解析；按模式拒绝 8 位（严格）或接受 6/8 位（灵活）；统一大写、补 `#`；解析失败返回 false。

- [ ] **Step 4: 跑测试确认通过**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add src/UiKit/CliUi.cs tests/MirrorpondHUD.Tests/ColorTextTests.cs
git commit -m "feat(settings): add color text mode and normalization"
```

---

### Task 3: `CardColorPicker` 增加取色按钮、模式、归一化与固定布局

**Files:**
- Modify: `src/UiKit/CardFormControls.cs`（`CardColorPicker` 约 568 行起；`CardSettingsForm.AddColor` 约 947 行）
- Test: `tests/MirrorpondHUD.Tests/ColorTextTests.cs`（Task 2 已覆盖解析；本任务只加视觉/构建验证）

**Interfaces:**
- Produces: `public bool AllowEmpty { get; set; }`、`public string Hint { get; set; }`、`public bool Dark { get; set; }`、`public ColorTextMode Mode { get; set; }`、`public ColorFieldLayout Layout { get; set; }`（`Adaptive` / `Fixed248`）、`public Button PickerButton { get; }`、`public string Text { get; set; }`（`Value` 兼容别名）；`CardSettingsForm.AddColorField(string label, string value, bool allowEmpty = false, ColorTextMode mode = ColorTextMode.Flexible)`。
- Consumes: `HudColorPicker.Pick(Window.GetWindow(this), current, Dark, style)`、Task 2 的归一化。

- [ ] **Step 1: 实现控件**

- `PickerButton` 文案“选择…”，点击 `HudColorPicker.Pick(...)`；返回 null（取消）不写值。
- `Text` getter/setter 走 `Value`；setter 归一化，失败标红不写设置树。
- `Layout=Fixed248` 时宽 248、色块在输入框右侧；`Adaptive` 保持现有三列。
- 保留 `ValueChanged`、`InnerTextBox`。

- [ ] **Step 2: 构建**

Run: `dotnet build -c Release`
Expected: 0 警告 0 错误。

- [ ] **Step 3: 截图验证**

Run: `bin/Release/MirrorpondHUD.exe --screenshot-settings "%TEMP%\mp-shots\plan1-color-after.png"`
Expected: 截图生成；颜色行只多“选择…”按钮。

- [ ] **Step 4: 提交**

```bash
git add src/UiKit/CardFormControls.cs
git commit -m "feat(settings): add picker and normalization to CardColorPicker"
```

---

### Task 4: `SettingsPageFormProfile` 与 `SettingsFormRow` 部件样式

**Files:**
- Create: `src/UiKit/SettingsFormProfile.cs`
- Modify: `src/UiKit/CardFormControls.cs`（`CardFormRow`、`CardSettingsForm`）
- Modify: `src/Ui/Theme.xaml`（新增 `SettingsFormRow`/`SettingsFormLabel`/`SettingsFormHint`/`SettingsDivider` 样式）
- Test: `tests/MirrorpondHUD.Tests/SettingsFormProfileTests.cs`

**Interfaces:**
- Produces: `public sealed class SettingsFormProfile`，`LabelWidth`（默认 118）、`RowSpacing`（8）、`LabelFontSize`（12）、`ShowInlineHint`（false）、`HintSpacing`（默认 3；SettingsPage 主模式 10）、`HintIndent`（默认 0；SettingsPage 110）；静态 `CardDefault`、`SettingsPage`（110/10/13/true/10/110）；`CardSettingsForm.Profile { get; set; }`；`CardSettingsForm.AddRow(string label, FrameworkElement content, string hint = null, double? hintSpacing = null)`（行级提示间距覆盖，旧页 8 等例外用它）。
- Consumes: Task 1 的 `SettingsControlStyles`、Task 3 的 `CardColorPicker`。

- [ ] **Step 1: 写失败测试**

```csharp
[Fact]
public void SettingsPageProfileMatchesVisualBaseline()
{
    var p = SettingsFormProfile.SettingsPage;
    Assert.Equal(110, p.LabelWidth);
    Assert.Equal(10, p.RowSpacing);
    Assert.Equal(13, p.LabelFontSize);
    Assert.True(p.ShowInlineHint);
    Assert.Equal(118, SettingsFormProfile.CardDefault.LabelWidth);
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: 编译失败，类型不存在。

- [ ] **Step 3: 实现**

- `CardFormRow` 标签列宽/行距/字号从 profile 取；`ShowInlineHint` 时在内容下方加 `SettingsFormHint` TextBlock，提示行左缩进取 `HintIndent`、上间距取 `hintSpacing ?? HintSpacing`；`SettingsFormRow`/`SettingsFormLabel`/`SettingsFormHint` 具名样式。
- `CardSettingsForm.Profile` 默认 `CardDefault`；`AddRow` 透传 hint 与行级 hintSpacing 覆盖。

- [ ] **Step 4: 构建与截图**

Run:
```bash
dotnet build -c Release
bin/Release/MirrorpondHUD.exe --screenshot-settings "%TEMP%\mp-shots\plan1-profile.png"
```
Expected: 外观页标签/行距/行内提示与迁移前一致；卡片设置页不变。

- [ ] **Step 5: 提交**

```bash
git add src/UiKit/SettingsFormProfile.cs src/UiKit/CardFormControls.cs src/Ui/Theme.xaml tests/MirrorpondHUD.Tests/SettingsFormProfileTests.cs
git commit -m "feat(settings): add settings-page form profile"
```

---

### Task 5: `CardToggle` 只保留一套模板

**Files:**
- Modify: `src/UiKit/CardFormControls.cs`（`CardToggle` 约 205–273 行）
- Test: `tests/MirrorpondHUD.Tests/CardToggleTests.cs`

**Interfaces:**
- 不改公开成员；删除私有 `BuildToggleTemplate`；`ApplyStyle` 只套全局 `CheckBox` 样式，取不到时 `Style=null` + `Log.Warn`。

- [ ] **Step 1: 写失败测试**

```csharp
[Fact]
public void CardToggleNoLongerOwnsASecondTemplate()
{
    var method = typeof(CardToggle).GetMethod("BuildToggleTemplate",
        BindingFlags.NonPublic | BindingFlags.Static);
    Assert.Null(method);
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: 断言失败，方法仍存在。

- [ ] **Step 3: 删除回退模板并改 `ApplyStyle`**

- 删除 `BuildToggleTemplate`。
- `Style = Application.Current?.TryFindResource(typeof(CheckBox)) as Style`；null 时 `Style=null` 并 `Log.Warn("设置页复选框全局样式缺失，使用默认样式")`（只 Warn 一次）。

- [ ] **Step 4: 跑测试 + 截图**

```bash
dotnet run --project tests/TestRunner/TestRunner.csproj -c Release
bin/Release/MirrorpondHUD.exe --screenshot-settings "%TEMP%\mp-shots\plan1-toggle.png"
```
Expected: 测试 PASS；勾选框 15×15、圆角 2，与现状一致。

- [ ] **Step 5: 提交**

```bash
git add src/UiKit/CardFormControls.cs tests/MirrorpondHUD.Tests/CardToggleTests.cs
git commit -m "refactor(settings): keep single checkbox template"
```

---

### Task 6: 删除 `SettingsColorRow`，迁移 15 行镜像与 8 组裸颜色行

**Files:**
- Delete: `src/Ui/SettingsColorRow.cs`
- Modify: `src/Ui/SettingsWindow.Load.cs`（`BuildColorMirrors` / `AddColorMirror`，约 744–826 行）
- Modify: `src/Ui/SettingsWindow.xaml.cs`（11 处颜色 `TextChanged` 订阅、`ValidateColorBox`，约 446–530 / 616 行）
- Modify: `src/Ui/SettingsWindow.Theme.cs`（`Pick*ColorClick`、`PickColor`，约 825–885 行）
- Modify: `src/Ui/SettingsWindow.xaml`（8 组颜色行：637、728、801、857、960、990、997、1016 行附近；如缺 `xmlns:ui` 映射一并补）
- Test: 截图对比（无纯逻辑测试）

**Interfaces:**
- Consumes: Task 3 的 `CardColorPicker`（含 `Text` 别名、`PickerButton`、`Layout=Fixed248`）。
- Produces: 颜色行统一为 `CardColorPicker`；宿主不再有 `SettingsColorRow`。

- [ ] **Step 1: 截迁移前基线**

```bash
bin/Release/MirrorpondHUD.exe --screenshot-settings "%TEMP%\mp-shots\plan1-colors-before.png"
```

- [ ] **Step 2: 迁移代码**

- `ColorField.Row` 类型改为 `CardColorPicker`；`AddColorMirror` 创建 `CardColorPicker(label, "")`，设 `AllowEmpty`、`Hint`、`Layout=Fixed248`、`Dark`，挂 `ValueChanged` 同步到原控件/设置树；显式设 `row.Margin = new Thickness(0,0,12,8)`，保持旧 `SettingsColorRow` 在 `WrapPanel` 里的 248px/三列几何（输入框会因“选择…”按钮收窄到约 84px，这是预期代价）。
- `SettingsColorRow` 文件删除；`SettingsWindow.xaml.cs` 的 11 处颜色 `TextChanged` 订阅改为 `ValueChanged`（或删除，控件自己标红），`ValidateColorBox(TextBox, bool)` 删除，颜色合法性统一读 `CardColorPicker.IsValid`。
- 8 组 XAML 行：`TextBox + 选择…` 替换为 `<ui:CardColorPicker x:Name="..." Layout="Fixed248" .../>`；保留原 `x:Name`（`Text` 别名保证 code-behind 兼容），删除对应 `Click` 处理器；若 `SettingsWindow.xaml` 没有 `ui` xmlns，补上。
- `SettingsWindow.Theme.cs` 的 `Pick*ColorClick` 全部删除；`PickColor` 只保留给非颜色用途（若有）。

- [ ] **Step 3: 构建 + 截图对比**

```bash
dotnet build -c Release
bin/Release/MirrorpondHUD.exe --screenshot-settings "%TEMP%\mp-shots\plan1-colors-after.png"
```
Expected: build 0/0；外观页配色方案三/四列、248px、色块在右、行外边距 12/8；除新增“选择…”按钮与输入框收窄外无布局变化。

- [ ] **Step 4: 跑三包外观矩阵**

备份 `bin/Release/settings.json`，分别把 `Behavior.SettingsAppearanceId` 设为 `endfield`/`arknights`/`wuling`，跑 `--screenshot-settings`，恢复备份。三套截图无异常。

- [ ] **Step 5: 提交**

```bash
git add -A src/Ui/SettingsColorRow.cs src/Ui/SettingsWindow.Load.cs src/Ui/SettingsWindow.xaml.cs src/Ui/SettingsWindow.Theme.cs src/Ui/SettingsWindow.xaml
git commit -m "refactor(settings): migrate color rows to CardColorPicker"
```

---

### Task 7: `SettingsAppearancePack` 部件级 recipe 与运行时

**Files:**
- Modify: `src/Core/SettingsAppearanceCatalog.cs`（`SettingsAppearancePack` 增加 recipe 字段；三包补默认）
- Modify: `src/Ui/SettingsAppearanceRuntime.cs`（逐 key 解析/校验/写入）
- Modify: `src/Ui/Theme.xaml`（新增 `SettingsCheckBox`/`SettingsTextInput`/`SettingsSelect`/`SettingsNumber`/`SettingsSlider`/`SettingsSegmented`/`SettingsColorLabel`/`SettingsColorSwatch`/`SettingsColorInput`/`SettingsColorPickerButton`/`SettingsPageShell` 样式）
- Test: `tests/MirrorpondHUD.Tests/SettingsAppearanceRecipeTests.cs`

**Interfaces:**
- Produces: `SettingsAppearancePack` 新增 `FormRowStyle`、`FormLabelStyle`、`FormHintStyle`、`CheckBoxStyle`、`TextInputStyle`、`SelectStyle`、`NumberStyle`、`SliderStyle`、`SegmentedStyle`、`ColorLabelStyle`、`ColorSwatchStyle`、`ColorInputStyle`、`ColorPickerButtonStyle`、`DividerStyle`、`PageShellStyle`（默认值 = Task 1 的 key）；`SettingsAppearanceRuntime.Apply` 对每个 key 做 `TryFindResource` + TargetType 校验，失败 `Log.Warn` 并保留默认。
- 几何边界：recipe 只换字体族/前景/背景/叶子模板；标签字号、行距、提示间距由 `SettingsFormProfile` 拥有，Task 7 不得把这些写进 Style setter（否则 local value 会压过 Profile，且与设计 §4.5 冲突）。

- [ ] **Step 1: 写失败测试**

```csharp
[Fact]
public void BuiltInPacksExposeAllRecipeKeys()
{
    foreach (var pack in SettingsAppearanceCatalog.Load())
    {
        Assert.StartsWith("Settings", pack.CheckBoxStyle);
        Assert.StartsWith("Settings", pack.ColorInputStyle);
        Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
    }
}
```

- [ ] **Step 2: 跑测试确认失败**

Run: `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`
Expected: 编译失败，字段不存在。

- [ ] **Step 3: 实现**

- Core 用字符串默认值（Core 不能引用 UiKit）。
- Runtime 逐 key：目标控件类型表（`CheckBox`/`TextBox`/`ComboBox`/`Slider`/`Button`/`Border`/`TextBlock`/`Grid`）；不匹配 Warn。
- 写入 `Settings*` 资源键；宿主模块后续通过 `DynamicResource` 引用。

- [ ] **Step 4: 测试 + 三包截图**

```bash
dotnet run --project tests/TestRunner/TestRunner.csproj -c Release
```
Expected: PASS；三包截图无异常，默认包与迁移前一致。

- [ ] **Step 5: 提交**

```bash
git add src/Core/SettingsAppearanceCatalog.cs src/Ui/SettingsAppearanceRuntime.cs src/Ui/Theme.xaml tests/MirrorpondHUD.Tests/SettingsAppearanceRecipeTests.cs
git commit -m "feat(settings): add appearance recipe for settings controls"
```

---

### Task 8: 最小门禁与文档同步

**Files:**
- Create: `tools/check-settings-controls.ps1`（只报告，不阻断）
- Create: `tools/settings-control-baseline.txt`
- Modify: `docs/guides/ui-control-catalog-UiKit控件速查表.md`（登记 `CardColorPicker`/`CardToggle`/`CardFormRow` 与 `Settings*` key）
- Modify: `AGENTS.md` §4.1（设置页新增行必须用 `CardSettingsForm`；新增控件必须登记）
- Test: 手工跑脚本 + 故意加一条裸 `CheckBox` 验证报告

**Interfaces:**
- Produces: `tools/check-settings-controls.ps1` 退出码 0=通过/1=发现超基线；`settings-control-baseline.txt` 记录 `SettingsWindow.xaml` 的裸 `CheckBox` 数、`SettingsColorRow` 引用数、颜色行 `Button Content="选择…"` 数。

- [ ] **Step 1: 写基线**

统计 Task 6 迁移后的当前值并写入基线文件（裸 `CheckBox` 31；`SettingsColorRow` 引用 0；颜色行 `Button Content="选择…"` 必须为 0，不为 0 说明 Task 6 没做完，先回退补齐）。

- [ ] **Step 2: 写脚本**

扫描 `src/Ui/SettingsWindow.xaml` 与 `src/Ui/Settings/**/*.cs`；超基线或发现 `new SettingsColorRow` 时输出文件:行并退出 1；`-ReportOnly` 只输出。

- [ ] **Step 3: 验证**

```bash
powershell -NoProfile -File tools/check-settings-controls.ps1 -ReportOnly
```
Expected: 报告当前基线；故意加一行裸 `CheckBox` 后退出 1。

- [ ] **Step 4: 文档同步**

速查表补“设置页专用控件/外观包 key”；AGENTS §4.1 补三句规则；`docs/README.md` 索引本计划与设计。

- [ ] **Step 5: 最终门禁 + 提交**

```bash
dotnet build -c Release
dotnet run --project tests/TestRunner/TestRunner.csproj -c Release
bin/Release/MirrorpondHUD.exe --selftest --isolated
dotnet format --verify-no-changes
powershell -NoProfile -File tools/check-empty-catches.ps1
git add tools/check-settings-controls.ps1 tools/settings-control-baseline.txt docs/guides/ui-control-catalog-UiKit控件速查表.md AGENTS.md docs/README.md
git commit -m "chore(settings): add control ratchet baseline and docs"
```
