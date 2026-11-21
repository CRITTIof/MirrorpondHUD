using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 2.46.1：把设置页外观包落到 WPF 资源。
///
/// 只改 Application.Resources 里的令牌/样式，不重建设置窗：
/// · 颜色交给 <see cref="SettingsTheme"/>（保留画刷引用，DynamicResource 立即刷新）；
/// · 几何/字体写资源（窗口圆角、导航宽、卡片圆角、按钮圆角）；
/// · recipe 只替换 Theme.xaml 中已存在的 Style，外部包不能注入 XAML。
///
/// 批次 B（P1-03）：整套资源改成**差异应用**。这里写的是 Application.Resources，
/// 设置窗 XAML 内有 101 处 DynamicResource 依赖它——每多写一个没变的键，就等于让
/// 对应控件重新解析一遍资源并重排。因此：
/// · 调色板只在（明暗, 外观包）变化时整体重写，只改预览底色时只写 PreviewBg 一个键；
/// · 几何 / 字体 / 纹理 / 分组标题样式逐键比较，值没变就不写；
/// · 纹理画刷按（图案, 颜色, 密度）缓存，不再每次重建 DrawingBrush。
/// </summary>
internal static class SettingsAppearanceRuntime
{
    /// <summary>
    /// 2.49.9：首次覆盖前缓存 Theme.xaml 的默认分组标题样式。
    /// 不能切回时再用 TryFindResource("SectionTitle") 取名——那时它已经被上一个包替换，
    /// 查到的还是硬边样式，导致 arknights → endfield 后分组标题不恢复。
    /// </summary>
    static Style _defaultSectionTitle;

    /// <summary>上一次写进调色板的输入（明暗 | 外观包 id）。相同就不再重写 35 个颜色键。</summary>
    static string _paletteKey;

    /// <summary>设置页纹理画刷的缓存键（图案 | 颜色 | 密度）：相同就复用同一个 DrawingBrush。</summary>
    static string _textureKey;
    static DrawingBrush _textureBrush;

    public static void Apply(SettingsAppearancePack pack, bool dark, string previewBg)
    {
        if (pack is null) return;

        ResourceDictionary resources = Application.Current?.Resources;
        if (resources is null) return;

        // 调色板：明暗或外观包换了才需要整体重写（SettingsTheme 会原地改画刷颜色，
        // StaticResource 消费者也会跟着变）。只改预览底色时只写 PreviewBg 一个键。
        string paletteKey = (dark ? "1" : "0") + "|" + pack.Id;
        if (!string.Equals(paletteKey, _paletteKey, StringComparison.Ordinal))
        {
            SettingsTheme.Apply(dark, previewBg, dark ? pack.Dark : pack.Light);
            _paletteKey = paletteKey;
        }
        else
        {
            WritePreviewBg(resources, previewBg);
        }

        WriteIfChanged(resources, "SettingsWindowRadius", new CornerRadius(pack.WindowRadius));
        WriteIfChanged(resources, "SettingsInnerRadius", new CornerRadius(pack.InnerRadius));
        WriteIfChanged(resources, "SettingsCardRadius", new CornerRadius(pack.CardRadius));
        WriteIfChanged(resources, "SettingsNavItemRadius", new CornerRadius(pack.NavItemRadius));
        WriteIfChanged(resources, "SettingsPrimaryButtonRadius", new CornerRadius(pack.ButtonRadius));
        WriteIfChanged(resources, "SettingsNavWidth", new GridLength(pack.NavWidth));
        WriteIfChanged(resources, "SettingsNavItemHeight", pack.NavItemHeight);
        WriteIfChanged(resources, "SettingsNavBarWidth", pack.NavBarWidth);
        WriteIfChanged(resources, "SettingsDividerThickness", pack.DividerThickness);
        WriteIfChanged(resources, "SettingsDividerMargin", new Thickness(pack.NavWidth, 64, 0, 64));
        WriteIfChanged(resources, "AppFontFamily", HudFont.Resolve(pack.FontFamily));

        // P9：分组标题前缀 + 设置窗背景纹理。纹理颜色取当前包 BorderSoft（已经过 SettingsTheme
        // 按明暗/包覆写），再压到 30% 低透明度（外层纹理层还有 0.55 自身不透明度）；None 用透明画刷占位。
        WriteIfChanged(resources, "SettingsSectionMarker",
            string.IsNullOrEmpty(pack.SectionMarker) ? "//" : pack.SectionMarker);

        Color textureInk = resources["BorderSoft"] is SolidColorBrush borderBrush ? borderBrush.Color : Colors.Gray;
        string decoration = Settings.NormalizeDecoration(pack.Texture ?? "None");
        string textureKey = decoration + "|" + textureInk.ToString() + "|"
                            + pack.TextureDensity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        if (!string.Equals(textureKey, _textureKey, StringComparison.Ordinal))
        {
            _textureBrush = OverlaySurface.BuildDecorationBrush(decoration, Fade(textureInk, 0.30), pack.TextureDensity);
            _textureKey = textureKey;
        }
        WriteIfChanged(resources, "SettingsTextureBrush",
            _textureBrush is null ? Brushes.Transparent : (Brush)_textureBrush);

        // recipe：分组标题样式按包替换；DynamicResource SectionTitle 的消费者会立即刷新。
        // 包的 SectionTitleStyle 可能指向默认键（endfield）；此时必须恢复缓存的默认样式，
        // 不能再从 Application.Resources 按同名键取（那已经被上一个包覆盖）。
        _defaultSectionTitle ??= resources["SectionTitle"] as Style;
        Style section = string.Equals(pack.SectionTitleStyle, "SectionTitle", StringComparison.Ordinal)
            ? _defaultSectionTitle
            : Application.Current.TryFindResource(pack.SectionTitleStyle) as Style;
        if (section is not null && !ReferenceEquals(resources["SectionTitle"], section))
            resources["SectionTitle"] = section;
    }

    /// <summary>
    /// 只改 alpha、保留色相：设置页纹样用 BorderSoft 的颜色，靠透明度压在正文之下。
    /// </summary>
    static Color Fade(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Max(0.0, Math.Min(1.0, alpha)) * 255), color.R, color.G, color.B);

    /// <summary>导航项不是全局样式（ListBox 显式指定），窗口拿到样式后自己赋给 NavList。</summary>
    public static Style ResolveNavItemStyle(SettingsAppearancePack pack)
    {
        if (pack is null) return null;
        return Application.Current?.TryFindResource(pack.NavItemStyle) as Style;
    }

    /// <summary>
    /// 只写变化项：值相等时连资源字典都不碰。
    ///
    /// 这里刻意不维护「上次写了什么」的镜像表：直接读资源字典的当前值比较，
    /// 才不会因为外部（截图模式 / 自检 / 其它窗口）改过资源而与镜像失配。
    /// </summary>
    static void WriteIfChanged<T>(ResourceDictionary resources, string key, T value)
    {
        if (resources[key] is T current && EqualityComparer<T>.Default.Equals(current, value)) return;
        resources[key] = value;
    }

    /// <summary>
    /// 只改预览底色的快捷路径。
    ///
    /// 明暗与外观包都没变时，唯一变的就是这一个键；走完整的 <see cref="SettingsTheme.Apply"/>
    /// 会把 35 个颜色键全部重写一遍（每写一次都让 DynamicResource 消费者失效）。
    /// </summary>
    static void WritePreviewBg(ResourceDictionary resources, string previewBg)
    {
        if (string.IsNullOrWhiteSpace(previewBg) || !Settings.IsHexColor(previewBg)) return;

        try
        {
            var color = (Color)ColorConverter.ConvertFromString(previewBg.Trim());
            if (resources["PreviewBg"] is SolidColorBrush brush && !brush.IsFrozen && brush.Color == color) return;
            resources["PreviewBg"] = new SolidColorBrush(color);
        }
        catch (Exception ex)
        {
            Log.Warn($"设置窗预览底色解析失败（{previewBg}）: {ex.Message}");
        }
    }
}
