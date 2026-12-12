using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗口的明暗调色板。主题资源都是可变 SolidColorBrush；切换时只改颜色，
/// 已经套用 StaticResource 的控件会立即跟着变，不需要重建窗口。
/// </summary>
internal static class SettingsTheme
{
    static readonly Dictionary<string, (Color Dark, Color Light)> Palette = new()
    {
        ["Accent"] = (Rgb(0xF5, 0xF5, 0xF7), Rgb(0x1D, 0x1D, 0x1F)),
        ["AccentSoft"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xEF, 0xEF, 0xF0)),
        ["AccentText"] = (Rgb(0x1D, 0x1D, 0x1F), Rgb(0xFF, 0xFF, 0xFF)),
        ["WindowBg"] = (Rgb(0x00, 0x00, 0x00), Rgb(0xFF, 0xFF, 0xFF)),
        ["CardBg"] = (Rgb(0x1C, 0x1C, 0x1E), Rgb(0xFF, 0xFF, 0xFF)),
        ["BorderSoft"] = (Rgb(0x38, 0x38, 0x3A), Rgb(0xE5, 0xE5, 0xEA)),
        ["Divider"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xEF, 0xEF, 0xF0)),
        ["TextPrimary"] = (Rgb(0xF5, 0xF5, 0xF7), Rgb(0x1D, 0x1D, 0x1F)),
        ["TextSecondary"] = (Rgb(0xA1, 0xA1, 0xA6), Rgb(0x6E, 0x6E, 0x73)),
        ["Danger"] = (Rgb(0xFF, 0x45, 0x3A), Rgb(0xD7, 0x00, 0x15)),
        ["PanelBg"] = (Rgb(0x1C, 0x1C, 0x1E), Rgb(0xF5, 0xF5, 0xF7)),
        ["HeaderBg"] = (Rgb(0x00, 0x00, 0x00), Rgb(0xFF, 0xFF, 0xFF)),
        ["HeaderBorder"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xE5, 0xE5, 0xEA)),
        ["BadgeBg"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xF2, 0xF2, 0xF7)),
        ["HoverBg"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xF5, 0xF5, 0xF7)),
        ["PressedBg"] = (Rgb(0x3A, 0x3A, 0x3C), Rgb(0xEB, 0xEB, 0xED)),
        ["AccentHover"] = (Rgb(0xFF, 0xFF, 0xFF), Rgb(0x33, 0x33, 0x36)),
        ["AccentPressed"] = (Rgb(0xD1, 0xD1, 0xD6), Rgb(0x00, 0x00, 0x00)),
        ["DisabledBg"] = (Rgb(0x1C, 0x1C, 0x1E), Rgb(0xF2, 0xF2, 0xF7)),
        ["DisabledText"] = (Rgb(0x63, 0x63, 0x66), Rgb(0xAE, 0xAE, 0xB2)),
        ["SelectedBg"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xEF, 0xEF, 0xF0)),
        ["SelectedStrongBg"] = (Rgb(0x3A, 0x3A, 0x3C), Rgb(0xE5, 0xE5, 0xEA)),
        ["NavSelectedBg"] = (Rgb(0x3A, 0x3A, 0x3C), Rgb(0xE5, 0xE5, 0xEA)),
        ["NavSelectedText"] = (Rgb(0xF5, 0xF5, 0xF7), Rgb(0x1D, 0x1D, 0x1F)),
        ["InputBg"] = (Rgb(0x1C, 0x1C, 0x1E), Rgb(0xFF, 0xFF, 0xFF)),
        ["PopupBg"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0xFF, 0xFF, 0xFF)),
        ["PreviewBg"] = (Rgb(0x1C, 0x1C, 0x1E), Rgb(0xF2, 0xF2, 0xF7)),
        ["PrimaryBg"] = (Rgb(0x3A, 0x3A, 0x3C), Rgb(0x1D, 0x1D, 0x1F)),
        ["PrimaryText"] = (Rgb(0xFF, 0xFF, 0xFF), Rgb(0xFF, 0xFF, 0xFF)),
        ["PrimaryBorder"] = (Rgb(0x48, 0x48, 0x4A), Rgb(0x1D, 0x1D, 0x1F)),
        ["PrimaryHover"] = (Rgb(0x48, 0x48, 0x4A), Rgb(0x33, 0x33, 0x36)),
        ["PrimaryPressed"] = (Rgb(0x2C, 0x2C, 0x2E), Rgb(0x00, 0x00, 0x00)),
        ["SliderTrack"] = (Rgb(0x38, 0x38, 0x3A), Rgb(0xE5, 0xE5, 0xEA)),
        ["Scrollbar"] = (Rgb(0x48, 0x48, 0x4A), Rgb(0xC7, 0xC7, 0xCC)),
        ["ScrollbarHot"] = (Rgb(0x8E, 0x8E, 0x93), Rgb(0x8E, 0x8E, 0x93))
    };

    /// <summary>X-10：调色板键集合；自检用它断言 Theme.xaml 没有漏键。</summary>
    internal static IEnumerable<string> PaletteKeys => Palette.Keys;

    public static bool IsDark(string value) =>
        string.Equals(Settings.NormalizeSettingsTheme(value), "Dark", StringComparison.OrdinalIgnoreCase);

    public static void Apply(bool dark, string previewBg = null,
                             IReadOnlyDictionary<string, string> overrides = null)
    {
        ResourceDictionary resources = Application.Current?.Resources;
        if (resources is null) return;

        foreach (KeyValuePair<string, (Color Dark, Color Light)> pair in Palette)
        {
            Color color = dark ? pair.Value.Dark : pair.Value.Light;
            // 2.46.1：设置页外观包只覆盖自己声明的键，其余回退 Endfield 基线。
            if (overrides is not null && overrides.TryGetValue(pair.Key, out string text) && !string.IsNullOrWhiteSpace(text))
            {
                if (TryColor(text, out var custom)) color = custom;
                else Log.Warn($"设置页外观颜色非法 {pair.Key}={text}，已回退基线");
            }
            // X-10：优先改已有画刷的 Color —— StaticResource 与 DynamicResource 消费者都会刷新。
            // 只有资源缺失或画刷被冻结时才替换实例。
            if (resources[pair.Key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else
                resources[pair.Key] = new SolidColorBrush(color);
        }

        // 主题缩略图衬底允许用户单独调；非法值已在 Settings.Normalize 兜底，
        // 这里再判一次是为了兼容设置窗打开期间的半成品输入。
        if (!string.IsNullOrWhiteSpace(previewBg) && Settings.IsHexColor(previewBg))
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(previewBg.Trim());
                resources["PreviewBg"] = new SolidColorBrush(color);
            }
            catch (Exception ex)
            {
                Log.Warn($"设置窗预览底色解析失败（{previewBg}）: {ex.Message}");
            }
        }
    }

    static bool TryColor(string text, out Color color)
    {
        color = default;
        try
        {
            color = (Color)ColorConverter.ConvertFromString(text.Trim());
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
