using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 设置页控件的样式键契约。
///
/// 为什么集中在这里：设置页视觉由宿主资源与外观包共同提供，两侧若各自写字符串，
/// 改名时只能靠人眼对齐，错了也只在运行时静默丢样式。把 ResourceKey 收成常量后，
/// 编译期就能挡住拼写错误；<see cref="All"/> 再给外观包一份有序、唯一的清单，
/// 后续「样式是否齐全」的校验只依赖这一处，不再各抄一份字面量。
/// </summary>
public static class SettingsControlStyles
{
    public const string Section = "SettingsSection";
    public const string FormRow = "SettingsFormRow";
    public const string FormLabel = "SettingsFormLabel";
    public const string FormHint = "SettingsFormHint";
    public const string CheckBox = "SettingsCheckBox";
    public const string TextInput = "SettingsTextInput";
    public const string Select = "SettingsSelect";
    public const string Number = "SettingsNumber";
    public const string Slider = "SettingsSlider";
    public const string Segmented = "SettingsSegmented";
    public const string ColorLabel = "SettingsColorLabel";
    public const string ColorSwatch = "SettingsColorSwatch";
    public const string ColorInput = "SettingsColorInput";
    public const string ColorPickerButton = "SettingsColorPickerButton";
    public const string Divider = "SettingsDivider";
    public const string PageShell = "SettingsPageShell";

    /// <summary>全部样式键，顺序与设置页视觉基线一致；外观包按此清单逐项覆盖。只读，防止调用方原地改清单。</summary>
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
    {
        Section,
        FormRow,
        FormLabel,
        FormHint,
        CheckBox,
        TextInput,
        Select,
        Number,
        Slider,
        Segmented,
        ColorLabel,
        ColorSwatch,
        ColorInput,
        ColorPickerButton,
        Divider,
        PageShell,
    });
}
