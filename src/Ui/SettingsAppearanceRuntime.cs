using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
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

    /// <summary>
    /// Task 7：recipe 解析状态（默认样式基线 + 告警去重）。
    ///
    /// 为什么必须跨 Apply 保留：切到 arknights 后 resources["SettingsCheckBox"] 已经被换成包 recipe，
    /// 切回 endfield 时再按同名键查只会拿到上一套皮肤（与 _defaultSectionTitle 同一个陷阱）。
    /// 生产用静态单例；测试每次新建，独立 ResourceDictionary 不会被上一个用例的缓存污染。
    /// </summary>
    static readonly RecipeState _recipeState = new(key => Application.Current?.TryFindResource(key) as Style);

    /// <summary>
    /// Task 7：recipe 目标键 → 该部件要求的控件类型。目标键固定为宿主模块消费的 Settings* 键，
    /// 顺序与 <see cref="SettingsControlStyles.All"/> 去掉 SettingsSection 后一致；测试可只传其中一个键。
    /// </summary>
    static readonly IReadOnlyDictionary<string, Type> _recipeTargets = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        [SettingsControlStyles.FormRow] = typeof(Grid),
        [SettingsControlStyles.FormLabel] = typeof(TextBlock),
        [SettingsControlStyles.FormHint] = typeof(TextBlock),
        [SettingsControlStyles.CheckBox] = typeof(CheckBox),
        [SettingsControlStyles.TextInput] = typeof(TextBox),
        [SettingsControlStyles.Select] = typeof(ComboBox),
        [SettingsControlStyles.Number] = typeof(TextBox),
        [SettingsControlStyles.Slider] = typeof(Slider),
        [SettingsControlStyles.Segmented] = typeof(Button),
        [SettingsControlStyles.ColorLabel] = typeof(TextBlock),
        [SettingsControlStyles.ColorSwatch] = typeof(Border),
        [SettingsControlStyles.ColorInput] = typeof(TextBox),
        [SettingsControlStyles.ColorPickerButton] = typeof(Button),
        [SettingsControlStyles.Divider] = typeof(Border),
        [SettingsControlStyles.PageShell] = typeof(Border),
    };

    /// <summary>
    /// 生产 recipe 路由表（整分支评审 T7 测试缝）：键集必须等于
    /// <see cref="SettingsControlStyles.All"/> 去掉 <c>SettingsSection</c>，且每个键都能经
    /// <c>RecipeKeyOf</c> 映射到包里的对应字段。暴露为只读视图供测试锁住，运行时不允许改。
    /// </summary>
    internal static IReadOnlyDictionary<string, Type> RecipeTargets => _recipeTargets;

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

        // Task 7：逐个部件解析包 recipe。目标键固定为宿主模块消费的 Settings* 键，
        // 包只能引用 Theme.xaml（或其它已加载资源字典）里已存在的 Style，不能注入 XAML。
        ApplyRecipe(resources, pack, _recipeTargets, _recipeState);
    }

    /// <summary>
    /// Task 7：把 targets 里的部件 recipe 逐个落成 Settings* 资源。
    ///
    /// internal 测试缝：生产传 <see cref="_recipeTargets"/> + <see cref="_recipeState"/>；
    /// 测试传独立目标表 / <see cref="RecipeState"/>，就能在不碰 Application 资源的前提下覆盖
    /// 「自定义 key」「TargetType 不符」「A 包自定义 → B 包默认」三条回退分支。
    /// 目标类型用于校验包指向的 Style 是否真的能套在该部件上，避免
    /// “把 TextBlock 样式塞给 CheckBox”这种运行时静默丢样式。
    /// </summary>
    internal static void ApplyRecipe(
        ResourceDictionary resources,
        SettingsAppearancePack pack,
        IReadOnlyDictionary<string, Type> targets,
        RecipeState state)
    {
        if (resources is null || pack is null || targets is null || state is null) return;

        foreach (KeyValuePair<string, Type> target in targets)
            ApplyRecipeStyle(resources, target.Key, RecipeKeyOf(pack, target.Key), target.Value, state);
    }

    /// <summary>
    /// 目标资源键 → 包里的 recipe 字段。常量来自 <see cref="SettingsControlStyles"/>，与目标表同源；
    /// 未知键按自身处理（等价于不覆盖），不会把资源写坏。
    /// </summary>
    static string RecipeKeyOf(SettingsAppearancePack pack, string targetKey) => targetKey switch
    {
        SettingsControlStyles.FormRow => pack.FormRowStyle,
        SettingsControlStyles.FormLabel => pack.FormLabelStyle,
        SettingsControlStyles.FormHint => pack.FormHintStyle,
        SettingsControlStyles.CheckBox => pack.CheckBoxStyle,
        SettingsControlStyles.TextInput => pack.TextInputStyle,
        SettingsControlStyles.Select => pack.SelectStyle,
        SettingsControlStyles.Number => pack.NumberStyle,
        SettingsControlStyles.Slider => pack.SliderStyle,
        SettingsControlStyles.Segmented => pack.SegmentedStyle,
        SettingsControlStyles.ColorLabel => pack.ColorLabelStyle,
        SettingsControlStyles.ColorSwatch => pack.ColorSwatchStyle,
        SettingsControlStyles.ColorInput => pack.ColorInputStyle,
        SettingsControlStyles.ColorPickerButton => pack.ColorPickerButtonStyle,
        SettingsControlStyles.Divider => pack.DividerStyle,
        SettingsControlStyles.PageShell => pack.PageShellStyle,
        _ => targetKey,
    };

    /// <summary>
    /// 解析单个部件的 recipe：
    /// 1. 空字符串或默认键 → 用首次覆盖前缓存的默认 Style（切包时恢复基线）；
    /// 2. 其它键 → TryFindResource 取 Style，并校验 TargetType 与目标控件兼容；
    /// 3. 缺失 / 类型不符 → Log.Warn 一次并回退默认，绝不把未解析的 DynamicResource 留给控件
    ///    （WPF 里未解析的动态 Style 会压制隐式样式，控件会退回系统模板）。
    /// </summary>
    static void ApplyRecipeStyle(
        ResourceDictionary resources,
        string targetKey,
        string recipeKey,
        Type targetType,
        RecipeState state)
    {
        Style fallback = DefaultRecipeStyle(resources, targetKey, state);
        string key = string.IsNullOrWhiteSpace(recipeKey) ? targetKey : recipeKey.Trim();

        Style style;
        if (string.Equals(key, targetKey, StringComparison.Ordinal))
        {
            style = fallback;
        }
        else
        {
            style = state.Resolve?.Invoke(key);
            if (style is null)
            {
                WarnRecipeOnce(state, key, targetKey, "指向缺失样式");
                style = fallback;
            }
            else if (style.TargetType is not null && !targetType.IsAssignableFrom(style.TargetType))
            {
                WarnRecipeOnce(state, key, targetKey,
                    $"的 TargetType {style.TargetType.Name} 与目标控件 {targetType.Name} 不符");
                style = fallback;
            }
        }

        // 默认样式本身也缺失：删掉目标键让隐式样式托底，不要把上一个包的自定义样式留在资源里。
        if (style is null)
        {
            if (resources.Contains(targetKey)) resources.Remove(targetKey);
            return;
        }

        if (resources.Contains(targetKey) && ReferenceEquals(resources[targetKey], style)) return;
        resources[targetKey] = style;
    }

    /// <summary>取（并缓存）目标键在 Theme.xaml 里的默认 Style；缺失时只 Warn 一次且不缓存，允许后续重试。</summary>
    static Style DefaultRecipeStyle(ResourceDictionary resources, string key, RecipeState state)
    {
        if (state.DefaultStyles.TryGetValue(key, out Style cached)) return cached;

        Style style = resources.Contains(key) ? resources[key] as Style : null;
        if (style is null)
        {
            if (state.WarnedMissingDefaults.Add(key))
                Log.Warn($"设置页默认样式 {key} 不存在，外观包 recipe 无法覆盖该部件");
            return null;
        }

        state.DefaultStyles[key] = style;
        return style;
    }

    /// <summary>同一条 recipe 错误只记一次；换包或改配置后错误消失不需清理，重新命中也不会重复刷日志。</summary>
    static void WarnRecipeOnce(RecipeState state, string recipeKey, string targetKey, string reason)
    {
        if (!state.WarnedKeys.Add(recipeKey + "|" + targetKey)) return;
        Log.Warn($"设置页外观包 recipe {recipeKey} {reason}，保留 {targetKey} 的默认样式");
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

/// <summary>
/// Task 7：recipe 解析状态。默认样式基线缓存 / 告警去重原来散在静态字段里，收进对象后：
/// · 生产仍用一个静态单例，跨 Apply 保留基线（A 包自定义 → B 包默认要靠它恢复）；
/// · 测试每个用例新建一份，独立 ResourceDictionary 里的 styleA 不会被上一个用例缓存成“默认”，
///   三条回退分支才能各自独立、可重复地跑（P1 评审 I-1）。
/// </summary>
internal sealed class RecipeState
{
    /// <summary>目标键 → 首次覆盖前缓存的默认 Style；缺键不缓存，允许资源就绪后重试。</summary>
    internal readonly Dictionary<string, Style> DefaultStyles = new(StringComparer.Ordinal);

    /// <summary>默认样式缺失的告警去重；每个键只 Warn 一次。</summary>
    internal readonly HashSet<string> WarnedMissingDefaults = new(StringComparer.Ordinal);

    /// <summary>recipe 解析失败的告警去重键（样式键 | 目标键），同一错误不重复刷屏。</summary>
    internal readonly HashSet<string> WarnedKeys = new(StringComparer.Ordinal);

    /// <summary>按 recipe 键查 Style：生产读 Application 资源，测试注入独立字典。</summary>
    internal readonly Func<string, Style> Resolve;

    internal RecipeState(Func<string, Style> resolve) => Resolve = resolve;
}
