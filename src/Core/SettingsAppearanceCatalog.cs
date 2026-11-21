using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 2.46.1：设置页外观包（Settings Appearance）。
///
/// 与卡片外观包分开：设置页有自己的明暗两套调色板、几何令牌和组件 recipe。
/// 当前 recipe 只覆盖导航项 / 分组标题 / 主按钮圆角，后续可继续加 key，不改设置窗结构。
/// palette 用“覆盖默认 Endfield 调色板的键值”表示，缺省键自动回退，避免每套风格抄 30 个颜色。
/// </summary>
public sealed class SettingsAppearancePack
{
    public string Id = "";
    public string Name = "";
    public string Description = "";
    public string FontFamily = "Noto Sans SC";

    public double WindowRadius = 22;
    public double InnerRadius = 7;
    public double CardRadius = 8;
    public double NavWidth = 220;
    public double NavItemHeight = 46;
    public double NavItemRadius = 7;
    public double NavBarWidth = 3;
    public double DividerThickness = 2;
    public double ButtonRadius = 4;

    /// <summary>导航项 / 分组标题的 recipe 资源键；内置包对应 Theme.xaml 中的 Style。</summary>
    public string NavItemStyle = "SettingsNavItem";
    public string SectionTitleStyle = "SectionTitle";

    // 2.51.0 Task 7：设置页部件级 recipe。默认值就是 Theme.xaml 的 Settings* 默认样式键，
    // 运行时逐 key 解析并写回同名资源；外观包改成别的已存在 Style 就能整体替换该部件。
    // 这里刻意用字符串字面量：Core 不能引用 UiKit（SettingsControlStyles 在 UiKit），
    // 名字对齐由 tests/MirrorpondHUD.Tests/SettingsAppearanceRecipeTests.cs 反向锁住。
    //
    // 几何边界：recipe 只换字体族 / 前景 / 背景 / 叶子模板。标签字号、行距、提示间距由
    // SettingsFormProfile 拥有，这些 Style 里不得写 FontSize / Margin / Padding 之类几何，
    // 否则 Style setter 会变成比 Profile 更高优先级的压制值。
    public string FormRowStyle = "SettingsFormRow";
    public string FormLabelStyle = "SettingsFormLabel";
    public string FormHintStyle = "SettingsFormHint";
    public string CheckBoxStyle = "SettingsCheckBox";
    public string TextInputStyle = "SettingsTextInput";
    public string SelectStyle = "SettingsSelect";
    public string NumberStyle = "SettingsNumber";
    public string SliderStyle = "SettingsSlider";
    public string SegmentedStyle = "SettingsSegmented";
    public string ColorLabelStyle = "SettingsColorLabel";
    public string ColorSwatchStyle = "SettingsColorSwatch";
    public string ColorInputStyle = "SettingsColorInput";
    public string ColorPickerButtonStyle = "SettingsColorPickerButton";
    public string DividerStyle = "SettingsDivider";
    public string PageShellStyle = "SettingsPageShell";

    /// <summary>分组标题前缀（DynamicResource SettingsSectionMarker）；默认 //，硬边风格可用 ◢。</summary>
    public string SectionMarker = "//";

    /// <summary>
    /// 设置窗背景纹理（None / Grid / Hatch / Halftone / Wuling）。
    /// 由 SettingsAppearanceRuntime 调 OverlaySurface.BuildDecorationBrush 生成 SettingsTextureBrush，
    /// 颜色取当前包 BorderSoft，低透明度，不压正文。
    /// </summary>
    public string Texture = "None";

    /// <summary>纹理密度 0–2（0.5 = 默认间距），与卡片 DecorationDensity 语义一致。</summary>
    public double TextureDensity = 0.5;

    public Dictionary<string, string> Dark = new();
    public Dictionary<string, string> Light = new();
}

/// <summary>
/// 内置设置页外观目录。默认 Endfield 使用现有 SettingsTheme 调色板与 22px 圆角；
/// Arknights 使用硬边、信号青强调与更窄的导航，Wuling 使用暖墨 / 宣纸 / 朱砂的硬边纸片；
/// 每套还带分组标题前缀（SectionMarker）与背景纹理（Texture / TextureDensity），
/// 用来证明 recipe 层可替换，而不是只能换色。
/// </summary>
public static class SettingsAppearanceCatalog
{
    static List<SettingsAppearancePack> _cache;

    public static List<SettingsAppearancePack> Load()
    {
        List<SettingsAppearancePack> cached = _cache;
        if (cached is not null) return new List<SettingsAppearancePack>(cached);

        var list = new List<SettingsAppearancePack>
        {
            new()
            {
                Id = "endfield",
                Name = "终末地",
                Description = "22px 圆角、信号黄、3px 竖条的现有基线。",
                SectionMarker = "//",
                Texture = "None",
                TextureDensity = 0.5,
            },
            new()
            {
                Id = "arknights",
                Name = "明日方舟 · 硬边",
                Description = "硬边窗口、信号青强调、窄导航与方形分组标记。",
                WindowRadius = 4,
                InnerRadius = 2,
                CardRadius = 2,
                NavWidth = 210,
                NavItemHeight = 44,
                NavItemRadius = 0,
                NavBarWidth = 4,
                DividerThickness = 1,
                ButtonRadius = 0,
                NavItemStyle = "SettingsNavItemArknights",
                SectionTitleStyle = "SectionTitleArknights",
                // 侧边栏选中态：强调色填充 + 左侧 3px 指示条；颜色保持 2.49.7 信号青，不改主题色。
                SectionMarker = "\u25E2",
                Texture = "Hatch",
                TextureDensity = 0.35,
                // 强调色使用文档信号青：暗色 #0098DC（arknights.md §3.1 游戏 selected_back），
                // 浅色压暗到 #0077B6 保证白底对比。琥珀在文档里是「次强调 / 提示」，不是主强调。
                Dark = Palette(
                    "Accent", "#0098DC", "AccentSoft", "#122E3D", "AccentText", "#0B0B0C",
                    "WindowBg", "#0F0F10", "CardBg", "#181818", "BorderSoft", "#2F3133",
                    "Divider", "#3A3D40", "TextPrimary", "#F0F0F0", "TextSecondary", "#8D8D8D",
                    "Danger", "#C82A36", "PanelBg", "#1A1B1C", "HeaderBg", "#181818",
                    "HeaderBorder", "#2E3134", "BadgeBg", "#232425", "HoverBg", "#232425",
                    "PressedBg", "#2B2C2E", "AccentHover", "#22BBFF", "AccentPressed", "#0077B0",
                    "DisabledBg", "#151516", "DisabledText", "#66686A",
                    "SelectedBg", "#102531", "SelectedStrongBg", "#163646",
                    "InputBg", "#101012", "PopupBg", "#17181A", "PreviewBg", "#0F0F10",
                    "PrimaryBg", "#0098DC", "PrimaryText", "#0B0B0C", "PrimaryBorder", "#0098DC",
                    "PrimaryHover", "#22BBFF", "PrimaryPressed", "#0077B0",
                    "SliderTrack", "#33363A", "Scrollbar", "#3A3D40", "ScrollbarHot", "#606468"),
                Light = Palette(
                    "Accent", "#0077B6", "AccentSoft", "#DCEFF8", "AccentText", "#FFFFFF",
                    "WindowBg", "#F5F5F5", "CardBg", "#FFFFFF", "BorderSoft", "#D9DBDC",
                    "Divider", "#E4E5E6", "TextPrimary", "#1D1F20", "TextSecondary", "#454647",
                    "Danger", "#C8102E", "PanelBg", "#F0F1F2", "HeaderBg", "#FAFAFA",
                    "HeaderBorder", "#E0E1E2", "BadgeBg", "#ECEDEE", "HoverBg", "#EEEFEF",
                    "PressedBg", "#E2E3E4", "AccentHover", "#0086CC", "AccentPressed", "#00618F",
                    "DisabledBg", "#EDEEEE", "DisabledText", "#9A9C9E",
                    "SelectedBg", "#DCEFF8", "SelectedStrongBg", "#C4E4F4",
                    "InputBg", "#FFFFFF", "PopupBg", "#FFFFFF", "PreviewBg", "#F5F5F5",
                    "PrimaryBg", "#0077B6", "PrimaryText", "#FFFFFF", "PrimaryBorder", "#00618F",
                    "PrimaryHover", "#0086CC", "PrimaryPressed", "#00618F",
                    "SliderTrack", "#D9DBDC", "Scrollbar", "#C9CBCD", "ScrollbarHot", "#9CA0A3")
            },
            new()
            {
                Id = "wuling",
                Name = "武陵",
                Description = "暖墨、宣纸、朱砂与息壤绿；硬边纸片与铜金次级。",
                WindowRadius = 4,
                InnerRadius = 3,
                CardRadius = 4,
                NavWidth = 210,
                NavItemHeight = 46,
                NavItemRadius = 3,
                NavBarWidth = 3,
                DividerThickness = 1,
                ButtonRadius = 3,
                // 选中态仍是 2.49.7 的息壤绿 + 纸白；只补 marker / 砖纹，不改主题色。
                SectionMarker = "\u4E28",
                Texture = "WulingBrick",
                TextureDensity = 0.6,
                // 令牌来自 endfield-wuling.md §5.2：暖墨 #141210 / 宣纸 #E9E6DE / 朱砂 / 息壤绿 / 铜金；
                // 不用终末地的 22px 圆角，改成 4px 硬边纸片（文档「圆角矩形 8–12px」只约束卡片）。
                Dark = Palette(
                    "Accent", "#9DBF7A", "AccentSoft", "#26301F", "AccentText", "#141210",
                    "WindowBg", "#141210", "CardBg", "#1F1B17", "BorderSoft", "#3A3027",
                    "Divider", "#3F342A", "TextPrimary", "#E9E6DE", "TextSecondary", "#B5AA99",
                    "Danger", "#C96352", "PanelBg", "#24201B", "HeaderBg", "#181412",
                    "HeaderBorder", "#33291F", "BadgeBg", "#29231C", "HoverBg", "#24201B",
                    "PressedBg", "#2C261F", "AccentHover", "#AFCB8F", "AccentPressed", "#7FA35F",
                    "DisabledBg", "#1A1713", "DisabledText", "#6E665A",
                    "SelectedBg", "#2A3223", "SelectedStrongBg", "#36422B",
                    "InputBg", "#12100E", "PopupBg", "#1B1713", "PreviewBg", "#171513",
                    "PrimaryBg", "#9DBF7A", "PrimaryText", "#141210", "PrimaryBorder", "#9DBF7A",
                    "PrimaryHover", "#AFCB8F", "PrimaryPressed", "#7FA35F",
                    "SliderTrack", "#3A3027", "Scrollbar", "#4A3F33", "ScrollbarHot", "#6B5B47"),
                Light = Palette(
                    "Accent", "#4F6B3E", "AccentSoft", "#E4EBDD", "AccentText", "#F7F3EA",
                    "WindowBg", "#EFE9DD", "CardBg", "#F7F3EA", "BorderSoft", "#D5CBB9",
                    "Divider", "#E3DACB", "TextPrimary", "#1E1B17", "TextSecondary", "#6E665A",
                    "Danger", "#9E2B25", "PanelBg", "#F3ECE0", "HeaderBg", "#F5F0E5",
                    "HeaderBorder", "#DED4C3", "BadgeBg", "#E9E1D2", "HoverBg", "#EAE2D4",
                    "PressedBg", "#DED4C3", "AccentHover", "#5E7A4A", "AccentPressed", "#3F5732",
                    "DisabledBg", "#E7DFD1", "DisabledText", "#9C9486",
                    "SelectedBg", "#E4EBDD", "SelectedStrongBg", "#D5E0C9",
                    "InputBg", "#FBF8F1", "PopupBg", "#FCF9F2", "PreviewBg", "#EFE9DD",
                    "PrimaryBg", "#4F6B3E", "PrimaryText", "#F7F3EA", "PrimaryBorder", "#3F5732",
                    "PrimaryHover", "#5E7A4A", "PrimaryPressed", "#3F5732",
                    "SliderTrack", "#D5CBB9", "Scrollbar", "#C9BDA8", "ScrollbarHot", "#A8997F")
            }
        };

        _cache = list;
        return new List<SettingsAppearancePack>(list);
    }

    public static SettingsAppearancePack Find(string id)
    {
        List<SettingsAppearancePack> packs = Load();
        foreach (SettingsAppearancePack pack in packs)
            if (string.Equals(pack.Id, id, StringComparison.OrdinalIgnoreCase)) return pack;
        return packs[0];
    }

    /// <summary>按「键, 值, 键, 值…」构造调色板；键忽略大小写，与 SettingsTheme 的查找方式一致。</summary>
    static Dictionary<string, string> Palette(params string[] pairs)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i + 1 < pairs.Length; i += 2) map[pairs[i]] = pairs[i + 1];
        return map;
    }
}
