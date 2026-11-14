using System;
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
/// </summary>
internal static class SettingsAppearanceRuntime
{
    /// <summary>
    /// 2.49.9：首次覆盖前缓存 Theme.xaml 的默认分组标题样式。
    /// 不能切回时再用 TryFindResource("SectionTitle") 取名——那时它已经被上一个包替换，
    /// 查到的还是硬边样式，导致 arknights → endfield 后分组标题不恢复。
    /// </summary>
    static Style _defaultSectionTitle;

    public static void Apply(SettingsAppearancePack pack, bool dark, string previewBg)
    {
        if (pack is null) return;

        SettingsTheme.Apply(dark, previewBg, dark ? pack.Dark : pack.Light);

        ResourceDictionary resources = Application.Current?.Resources;
        if (resources is null) return;

        resources["SettingsWindowRadius"] = new CornerRadius(pack.WindowRadius);
        resources["SettingsInnerRadius"] = new CornerRadius(pack.InnerRadius);
        resources["SettingsCardRadius"] = new CornerRadius(pack.CardRadius);
        resources["SettingsNavItemRadius"] = new CornerRadius(pack.NavItemRadius);
        resources["SettingsPrimaryButtonRadius"] = new CornerRadius(pack.ButtonRadius);
        resources["SettingsNavWidth"] = new GridLength(pack.NavWidth);
        resources["SettingsNavItemHeight"] = pack.NavItemHeight;
        resources["SettingsNavBarWidth"] = pack.NavBarWidth;
        resources["SettingsDividerThickness"] = pack.DividerThickness;
        resources["SettingsDividerMargin"] = new Thickness(pack.NavWidth, 64, 0, 64);
        resources["AppFontFamily"] = HudFont.Resolve(pack.FontFamily);

        // P9：分组标题前缀 + 设置窗背景纹理。纹理颜色取当前包 BorderSoft（已经过 SettingsTheme
        // 按明暗/包覆写），再压到 30% 低透明度（外层纹理层还有 0.55 自身不透明度）；None 用透明画刷占位。
        resources["SettingsSectionMarker"] = string.IsNullOrEmpty(pack.SectionMarker) ? "//" : pack.SectionMarker;
        Color textureInk = resources["BorderSoft"] is SolidColorBrush borderBrush ? borderBrush.Color : Colors.Gray;
        DrawingBrush texture = OverlaySurface.BuildDecorationBrush(
            Settings.NormalizeDecoration(pack.Texture ?? "None"),
            Fade(textureInk, 0.30),
            pack.TextureDensity);
        resources["SettingsTextureBrush"] = texture is null ? Brushes.Transparent : texture;

        // recipe：分组标题样式按包替换；DynamicResource SectionTitle 的消费者会立即刷新。
        // 包的 SectionTitleStyle 可能指向默认键（endfield）；此时必须恢复缓存的默认样式，
        // 不能再从 Application.Resources 按同名键取（那已经被上一个包覆盖）。
        _defaultSectionTitle ??= resources["SectionTitle"] as Style;
        Style section = string.Equals(pack.SectionTitleStyle, "SectionTitle", StringComparison.Ordinal)
            ? _defaultSectionTitle
            : Application.Current.TryFindResource(pack.SectionTitleStyle) as Style;
        if (section is not null) resources["SectionTitle"] = section;
    }

    /// <summary>只改 alpha、保留色相：设置页纹样用 BorderSoft 的颜色，靠透明度压在正文之下。</summary>
    static Color Fade(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Max(0.0, Math.Min(1.0, alpha)) * 255), color.R, color.G, color.B);

    /// <summary>导航项不是全局样式（ListBox 显式指定），窗口拿到样式后自己赋给 NavList。</summary>
    public static Style ResolveNavItemStyle(SettingsAppearancePack pack)
    {
        if (pack is null) return null;
        return Application.Current?.TryFindResource(pack.NavItemStyle) as Style;
    }
}
