using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 内置外观包的设置页层（三层 Schema §3.3，取值见 §6.4）。
///
/// 为什么单独一个文件：设置页调色板 / 几何原来硬编码在 <see cref="SettingsAppearanceCatalog"/> 里，
/// 与卡片层分属两个目录，切包时很容易只换一半。现在设置页层是 <see cref="AppearancePack.SettingsPage"/>
/// 的一部分，<see cref="SettingsAppearanceCatalog"/> 只从 <see cref="AppearanceCatalog"/> 派生，
/// 保证「外观包 → 卡片层 + 主题层 + 设置页层」是同一份数据。
///
/// 四个包都写全自己的全部字段，不做「缺省继承上一个包」：任何一项漏写都会在自检的
/// 「切包无残留」用例里暴露成上一套的颜色 / 圆角。
/// </summary>
internal static class SettingsPagePacks
{
    /// <summary>
    /// 现代包设置页：白底黑按钮（亮色）/ 黑底灰按钮（暗色），10px 圆角、224px 导航、
    /// 1px 分隔线与「·」分组标记；调色板来自设计 §6.4 的 33 键表。
    /// </summary>
    internal static SettingsAppearancePack Modern() => new()
    {
        Id = AppearanceCatalog.ModernId,
        Name = "现代",
        Description = "黑卡白字、桌面取样毛玻璃；设置页白底黑按钮 / 黑底灰按钮，1px 分隔线。",
        WindowRadius = 20,
        InnerRadius = 10,
        CardRadius = 12,
        NavWidth = 224,
        NavItemHeight = 44,
        NavItemRadius = 10,
        NavBarWidth = 3,
        DividerThickness = 1,
        ButtonRadius = 10,
        SectionMarker = "·",
        Texture = "None",
        TextureDensity = 0.5,
        Dark = Palette(
            "Accent", "#F5F5F7", "AccentSoft", "#2C2C2E", "AccentText", "#1D1D1F", "WindowBg", "#000000",
            "CardBg", "#1C1C1E", "BorderSoft", "#38383A", "Divider", "#2C2C2E", "TextPrimary", "#F5F5F7",
            "TextSecondary", "#A1A1A6", "Danger", "#FF453A", "PanelBg", "#1C1C1E", "HeaderBg", "#000000",
            "HeaderBorder", "#2C2C2E", "BadgeBg", "#2C2C2E", "HoverBg", "#2C2C2E", "PressedBg", "#3A3A3C",
            "AccentHover", "#FFFFFF", "AccentPressed", "#D1D1D6", "DisabledBg", "#1C1C1E", "DisabledText", "#636366",
            "SelectedBg", "#2C2C2E", "SelectedStrongBg", "#3A3A3C", "NavSelectedBg", "#3A3A3C",
            "NavSelectedText", "#F5F5F7", "InputBg", "#1C1C1E", "PopupBg", "#2C2C2E",
            "PreviewBg", "#1C1C1E", "PrimaryBg", "#3A3A3C", "PrimaryText", "#FFFFFF", "PrimaryBorder", "#48484A",
            "PrimaryHover", "#48484A", "PrimaryPressed", "#2C2C2E", "SliderTrack", "#38383A", "Scrollbar", "#48484A",
            "ScrollbarHot", "#8E8E93"),
        Light = Palette(
            "Accent", "#1D1D1F", "AccentSoft", "#EFEFF0", "AccentText", "#FFFFFF", "WindowBg", "#FFFFFF",
            "CardBg", "#FFFFFF", "BorderSoft", "#E5E5EA", "Divider", "#EFEFF0", "TextPrimary", "#1D1D1F",
            "TextSecondary", "#6E6E73", "Danger", "#D70015", "PanelBg", "#F5F5F7", "HeaderBg", "#FFFFFF",
            "HeaderBorder", "#E5E5EA", "BadgeBg", "#F2F2F7", "HoverBg", "#F5F5F7", "PressedBg", "#EBEBED",
            "AccentHover", "#333336", "AccentPressed", "#000000", "DisabledBg", "#F2F2F7", "DisabledText", "#AEAEB2",
            "SelectedBg", "#EFEFF0", "SelectedStrongBg", "#E5E5EA", "NavSelectedBg", "#E5E5EA",
            "NavSelectedText", "#1D1D1F", "InputBg", "#FFFFFF", "PopupBg", "#FFFFFF",
            "PreviewBg", "#F2F2F7", "PrimaryBg", "#1D1D1F", "PrimaryText", "#FFFFFF", "PrimaryBorder", "#1D1D1F",
            "PrimaryHover", "#333336", "PrimaryPressed", "#000000", "SliderTrack", "#E5E5EA", "Scrollbar", "#C7C7CC",
            "ScrollbarHot", "#8E8E93")
    };

    /// <summary>
    /// 终末地包设置页：沿用 2.52 之前的 22px 圆角 / 信号黄 / 3px 竖条。
    /// 调色板从 <c>SettingsTheme</c> 的旧基线搬到这里，因为基线已换成现代包——
    /// 不搬的话切到终末地包会得到「现代配色 + 终末地几何」的混合体。
    /// </summary>
    internal static SettingsAppearancePack Endfield() => new()
    {
        Id = "endfield",
        Name = "终末地",
        Description = "22px 圆角、信号黄、3px 竖条的现有基线。",
        WindowRadius = 22,
        InnerRadius = 7,
        CardRadius = 8,
        NavWidth = 220,
        NavItemHeight = 46,
        NavItemRadius = 7,
        NavBarWidth = 3,
        DividerThickness = 2,
        ButtonRadius = 4,
        SectionMarker = "//",
        Texture = "None",
        TextureDensity = 0.5,
        Dark = Palette(
            "Accent", "#F2E900", "AccentSoft", "#26260E", "AccentText", "#111111", "WindowBg", "#0A0C0D",
            "CardBg", "#111416", "BorderSoft", "#2A2F32", "Divider", "#3A3F42", "TextPrimary", "#F2F2ED",
            "TextSecondary", "#9AA0A4", "Danger", "#FF6B5E", "PanelBg", "#171B1D", "HeaderBg", "#15191B",
            "HeaderBorder", "#262C2F", "BadgeBg", "#202629", "HoverBg", "#1E2427", "PressedBg", "#262D31",
            "AccentHover", "#FFF34D", "AccentPressed", "#D9D000", "DisabledBg", "#15181A", "DisabledText", "#5E666B",
            "SelectedBg", "#22260F", "SelectedStrongBg", "#2E3313", "NavSelectedBg", "#F2E900",
            "NavSelectedText", "#111111", "InputBg", "#0E1113", "PopupBg", "#121517",
            "PreviewBg", "#0B1020", "PrimaryBg", "#F2E900", "PrimaryText", "#111111", "PrimaryBorder", "#F2E900",
            "PrimaryHover", "#FFF34D", "PrimaryPressed", "#D9D000", "SliderTrack", "#2A2F32", "Scrollbar", "#3A4145",
            "ScrollbarHot", "#5A646A"),
        Light = Palette(
            "Accent", "#B7A400", "AccentSoft", "#F4F1C7", "AccentText", "#111111", "WindowBg", "#F2F2EC",
            "CardBg", "#FFFFFF", "BorderSoft", "#D8D8D0", "Divider", "#E6E6DE", "TextPrimary", "#151515",
            "TextSecondary", "#64645C", "Danger", "#B83A2E", "PanelBg", "#F6F6F0", "HeaderBg", "#F8F8F2",
            "HeaderBorder", "#E5E5DC", "BadgeBg", "#ECEFE5", "HoverBg", "#EEEFE7", "PressedBg", "#E2E4DA",
            "AccentHover", "#C9B600", "AccentPressed", "#9E8D00", "DisabledBg", "#EDEDE6", "DisabledText", "#9A9A90",
            "SelectedBg", "#F5F2C8", "SelectedStrongBg", "#EBE6A8", "NavSelectedBg", "#B7A400",
            "NavSelectedText", "#111111", "InputBg", "#FFFFFF", "PopupBg", "#FFFFFF",
            "PreviewBg", "#0B1020", "PrimaryBg", "#F2E900", "PrimaryText", "#111111", "PrimaryBorder", "#D9D000",
            "PrimaryHover", "#FFF34D", "PrimaryPressed", "#D9D000", "SliderTrack", "#D8D8D0", "Scrollbar", "#C9C9C0",
            "ScrollbarHot", "#9C9C91")
    };

    /// <summary>明日方舟 · 硬边：硬边窗口、信号青强调、窄导航与方形分组标记（2.49.7 原样）。</summary>
    internal static SettingsAppearancePack Arknights() => new()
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
        SectionMarker = "\u25E2",
        Texture = "Hatch",
        TextureDensity = 0.35,
        // 强调色使用文档信号青：暗色 #0098DC（arknights.md §3.1 游戏 selected_back），
        // 浅色压暗到 #0077B6 保证白底对比。琥珀在文档里是「次强调 / 提示」，不是主强调。
        Dark = Palette(
            "Accent", "#0098DC", "AccentSoft", "#122E3D", "AccentText", "#0B0B0C", "WindowBg", "#0F0F10",
            "CardBg", "#181818", "BorderSoft", "#2F3133", "Divider", "#3A3D40", "TextPrimary", "#F0F0F0",
            "TextSecondary", "#8D8D8D", "Danger", "#C82A36", "PanelBg", "#1A1B1C", "HeaderBg", "#181818",
            "HeaderBorder", "#2E3134", "BadgeBg", "#232425", "HoverBg", "#232425", "PressedBg", "#2B2C2E",
            "AccentHover", "#22BBFF", "AccentPressed", "#0077B0", "DisabledBg", "#151516", "DisabledText", "#66686A",
            "SelectedBg", "#102531", "SelectedStrongBg", "#163646", "NavSelectedBg", "#0098DC",
            "NavSelectedText", "#0B0B0C", "InputBg", "#101012", "PopupBg", "#17181A",
            "PreviewBg", "#0F0F10", "PrimaryBg", "#0098DC", "PrimaryText", "#0B0B0C", "PrimaryBorder", "#0098DC",
            "PrimaryHover", "#22BBFF", "PrimaryPressed", "#0077B0", "SliderTrack", "#33363A", "Scrollbar", "#3A3D40",
            "ScrollbarHot", "#606468"),
        Light = Palette(
            "Accent", "#0077B6", "AccentSoft", "#DCEFF8", "AccentText", "#FFFFFF", "WindowBg", "#F5F5F5",
            "CardBg", "#FFFFFF", "BorderSoft", "#D9DBDC", "Divider", "#E4E5E6", "TextPrimary", "#1D1F20",
            "TextSecondary", "#454647", "Danger", "#C8102E", "PanelBg", "#F0F1F2", "HeaderBg", "#FAFAFA",
            "HeaderBorder", "#E0E1E2", "BadgeBg", "#ECEDEE", "HoverBg", "#EEEFEF", "PressedBg", "#E2E3E4",
            "AccentHover", "#0086CC", "AccentPressed", "#00618F", "DisabledBg", "#EDEEEE", "DisabledText", "#9A9C9E",
            "SelectedBg", "#DCEFF8", "SelectedStrongBg", "#C4E4F4", "NavSelectedBg", "#0077B6",
            "NavSelectedText", "#FFFFFF", "InputBg", "#FFFFFF", "PopupBg", "#FFFFFF",
            "PreviewBg", "#F5F5F5", "PrimaryBg", "#0077B6", "PrimaryText", "#FFFFFF", "PrimaryBorder", "#00618F",
            "PrimaryHover", "#0086CC", "PrimaryPressed", "#00618F", "SliderTrack", "#D9DBDC", "Scrollbar", "#C9CBCD",
            "ScrollbarHot", "#9CA0A3")
    };

    /// <summary>武陵：暖墨、宣纸、朱砂与息壤绿；硬边纸片与铜金次级（2.49.7 原样）。</summary>
    internal static SettingsAppearancePack Wuling() => new()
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
        SectionMarker = "\u4E28",
        Texture = "WulingBrick",
        TextureDensity = 0.6,
        // 令牌来自 endfield-wuling.md §5.2：暖墨 #141210 / 宣纸 #E9E6DE / 朱砂 / 息壤绿 / 铜金；
        // 不用终末地的 22px 圆角，改成 4px 硬边纸片（文档「圆角矩形 8–12px」只约束卡片）。
        Dark = Palette(
            "Accent", "#9DBF7A", "AccentSoft", "#26301F", "AccentText", "#141210", "WindowBg", "#141210",
            "CardBg", "#1F1B17", "BorderSoft", "#3A3027", "Divider", "#3F342A", "TextPrimary", "#E9E6DE",
            "TextSecondary", "#B5AA99", "Danger", "#C96352", "PanelBg", "#24201B", "HeaderBg", "#181412",
            "HeaderBorder", "#33291F", "BadgeBg", "#29231C", "HoverBg", "#24201B", "PressedBg", "#2C261F",
            "AccentHover", "#AFCB8F", "AccentPressed", "#7FA35F", "DisabledBg", "#1A1713", "DisabledText", "#6E665A",
            "SelectedBg", "#2A3223", "SelectedStrongBg", "#36422B", "NavSelectedBg", "#9DBF7A",
            "NavSelectedText", "#141210", "InputBg", "#12100E", "PopupBg", "#1B1713",
            "PreviewBg", "#171513", "PrimaryBg", "#9DBF7A", "PrimaryText", "#141210", "PrimaryBorder", "#9DBF7A",
            "PrimaryHover", "#AFCB8F", "PrimaryPressed", "#7FA35F", "SliderTrack", "#3A3027", "Scrollbar", "#4A3F33",
            "ScrollbarHot", "#6B5B47"),
        Light = Palette(
            "Accent", "#4F6B3E", "AccentSoft", "#E4EBDD", "AccentText", "#F7F3EA", "WindowBg", "#EFE9DD",
            "CardBg", "#F7F3EA", "BorderSoft", "#D5CBB9", "Divider", "#E3DACB", "TextPrimary", "#1E1B17",
            "TextSecondary", "#6E665A", "Danger", "#9E2B25", "PanelBg", "#F3ECE0", "HeaderBg", "#F5F0E5",
            "HeaderBorder", "#DED4C3", "BadgeBg", "#E9E1D2", "HoverBg", "#EAE2D4", "PressedBg", "#DED4C3",
            "AccentHover", "#5E7A4A", "AccentPressed", "#3F5732", "DisabledBg", "#E7DFD1", "DisabledText", "#9C9486",
            "SelectedBg", "#E4EBDD", "SelectedStrongBg", "#D5E0C9", "NavSelectedBg", "#4F6B3E",
            "NavSelectedText", "#F7F3EA", "InputBg", "#FBF8F1", "PopupBg", "#FCF9F2",
            "PreviewBg", "#EFE9DD", "PrimaryBg", "#4F6B3E", "PrimaryText", "#F7F3EA", "PrimaryBorder", "#3F5732",
            "PrimaryHover", "#5E7A4A", "PrimaryPressed", "#3F5732", "SliderTrack", "#D5CBB9", "Scrollbar", "#C9BDA8",
            "ScrollbarHot", "#A8997F")
    };

    /// <summary>按「键, 值, 键, 值…」构造调色板；键忽略大小写，与 SettingsTheme 的查找方式一致。</summary>
    static Dictionary<string, string> Palette(params string[] pairs)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i + 1 < pairs.Length; i += 2) map[pairs[i]] = pairs[i + 1];
        return map;
    }
}
