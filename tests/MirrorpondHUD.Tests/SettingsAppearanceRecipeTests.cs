using System;
using System.Linq;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// Task 7：外观包 recipe 是设置页控件的覆盖契约。
///
/// 内置三包必须把 Task 1 的 <see cref="SettingsControlStyles"/> 键完整填进 recipe，
/// 否则运行时只能盖住一部分控件，换包时其余控件会静默留在上一套皮肤。
/// Core 不能引用 UiKit，所以这里的字面量由测试反向对齐常量表；任何一侧改名都会先在这里失败。
/// </summary>
public sealed class SettingsAppearanceRecipeTests
{
    [Fact]
    public void BuiltInPacksExposeAllRecipeKeys()
    {
        foreach (SettingsAppearancePack pack in SettingsAppearanceCatalog.Load())
        {
            Assert.StartsWith("Settings", pack.FormRowStyle);
            Assert.StartsWith("Settings", pack.FormLabelStyle);
            Assert.StartsWith("Settings", pack.FormHintStyle);
            Assert.StartsWith("Settings", pack.CheckBoxStyle);
            Assert.StartsWith("Settings", pack.TextInputStyle);
            Assert.StartsWith("Settings", pack.SelectStyle);
            Assert.StartsWith("Settings", pack.NumberStyle);
            Assert.StartsWith("Settings", pack.SliderStyle);
            Assert.StartsWith("Settings", pack.SegmentedStyle);
            Assert.StartsWith("Settings", pack.ColorLabelStyle);
            Assert.StartsWith("Settings", pack.ColorSwatchStyle);
            Assert.StartsWith("Settings", pack.ColorInputStyle);
            Assert.StartsWith("Settings", pack.ColorPickerButtonStyle);
            Assert.StartsWith("Settings", pack.DividerStyle);
            Assert.StartsWith("Settings", pack.PageShellStyle);
            Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
        }
    }

    [Fact]
    public void DefaultPackUsesContractKeysExactly()
    {
        SettingsAppearancePack pack = SettingsAppearanceCatalog.Find("endfield");

        Assert.Equal(SettingsControlStyles.FormRow, pack.FormRowStyle);
        Assert.Equal(SettingsControlStyles.FormLabel, pack.FormLabelStyle);
        Assert.Equal(SettingsControlStyles.FormHint, pack.FormHintStyle);
        Assert.Equal(SettingsControlStyles.CheckBox, pack.CheckBoxStyle);
        Assert.Equal(SettingsControlStyles.TextInput, pack.TextInputStyle);
        Assert.Equal(SettingsControlStyles.Select, pack.SelectStyle);
        Assert.Equal(SettingsControlStyles.Number, pack.NumberStyle);
        Assert.Equal(SettingsControlStyles.Slider, pack.SliderStyle);
        Assert.Equal(SettingsControlStyles.Segmented, pack.SegmentedStyle);
        Assert.Equal(SettingsControlStyles.ColorLabel, pack.ColorLabelStyle);
        Assert.Equal(SettingsControlStyles.ColorSwatch, pack.ColorSwatchStyle);
        Assert.Equal(SettingsControlStyles.ColorInput, pack.ColorInputStyle);
        Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
        Assert.Equal(SettingsControlStyles.Divider, pack.DividerStyle);
        Assert.Equal(SettingsControlStyles.PageShell, pack.PageShellStyle);
    }

    [Fact]
    public void EndfieldRecipeCoversEveryNonSectionContractKey()
    {
        SettingsAppearancePack pack = SettingsAppearanceCatalog.Find("endfield");
        string[] recipe =
        {
            pack.FormRowStyle, pack.FormLabelStyle, pack.FormHintStyle, pack.CheckBoxStyle,
            pack.TextInputStyle, pack.SelectStyle, pack.NumberStyle, pack.SliderStyle,
            pack.SegmentedStyle, pack.ColorLabelStyle, pack.ColorSwatchStyle, pack.ColorInputStyle,
            pack.ColorPickerButtonStyle, pack.DividerStyle, pack.PageShellStyle
        };

        // 分区容器（SettingsSection）不在这张 recipe 表里：它由既有 SectionTitleStyle 管标题，
        // Expander 容器本身留给后续分区模块；其余 15 个键必须一一覆盖，不能重复或漏项。
        string[] expected = SettingsControlStyles.All
            .Where(key => !string.Equals(key, SettingsControlStyles.Section, StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(expected.Length, recipe.Length);
        Assert.Equal(recipe.Length, recipe.Distinct(StringComparer.Ordinal).Count());
        Assert.All(recipe, key => Assert.Contains(key, expected));
    }

    [Fact]
    public void NewPackStartsWithContractDefaults()
    {
        // 字段初始值就是契约键：内置包不写 recipe 时也天然覆盖默认样式，
        // 不会因为忘记在 Catalog 里补一行而留下空字符串（运行时只会 Warn 并保留默认）。
        var pack = new SettingsAppearancePack();

        Assert.Equal(SettingsControlStyles.FormRow, pack.FormRowStyle);
        Assert.Equal(SettingsControlStyles.FormLabel, pack.FormLabelStyle);
        Assert.Equal(SettingsControlStyles.FormHint, pack.FormHintStyle);
        Assert.Equal(SettingsControlStyles.CheckBox, pack.CheckBoxStyle);
        Assert.Equal(SettingsControlStyles.TextInput, pack.TextInputStyle);
        Assert.Equal(SettingsControlStyles.Select, pack.SelectStyle);
        Assert.Equal(SettingsControlStyles.Number, pack.NumberStyle);
        Assert.Equal(SettingsControlStyles.Slider, pack.SliderStyle);
        Assert.Equal(SettingsControlStyles.Segmented, pack.SegmentedStyle);
        Assert.Equal(SettingsControlStyles.ColorLabel, pack.ColorLabelStyle);
        Assert.Equal(SettingsControlStyles.ColorSwatch, pack.ColorSwatchStyle);
        Assert.Equal(SettingsControlStyles.ColorInput, pack.ColorInputStyle);
        Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
        Assert.Equal(SettingsControlStyles.Divider, pack.DividerStyle);
        Assert.Equal(SettingsControlStyles.PageShell, pack.PageShellStyle);
    }
}
