using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 2.46.1：设置页外观包（Settings Appearance，三层 Schema 的 §3.3 设置页层）。
///
/// 与卡片外观包分开：设置页有自己的明暗两套调色板、几何令牌和组件 recipe。
/// 当前 recipe 只覆盖导航项 / 分组标题 / 主按钮圆角，后续可继续加 key，不改设置窗结构。
///
/// 2.52：这一层的数据不再是仓库里的第二个目录，而是 <see cref="AppearancePack.SettingsPage"/>——
/// <see cref="SettingsAppearanceCatalog"/> 只从 <see cref="AppearanceCatalog"/> 派生（单一数据源）。
/// 调色板仍是「字典覆盖」，缺省键回退 SettingsTheme 基线（现在基线 = 现代包）；
/// 内置四包都写全 33 键，残留问题由自检的「切包无残留」用例兜住。
/// </summary>
public sealed class SettingsAppearancePack
{
    public string Id = "";
    public string Name = "";
    public string Description = "";

    /// <summary>
    /// 设置页正文 / 控件字体族。默认 = 2.52 的全局字体 Maple Mono NF CN（C7）；
    /// 与 Theme.xaml 的 AppFontFamily 默认值一致，避免「设置窗是 Noto、卡片是 Maple」的双轨。
    /// </summary>
    public string FontFamily = "Maple Mono NF CN";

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

    /// <summary>分组标题前缀（DynamicResource SettingsSectionMarker）；现代包为「·」。</summary>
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
/// 设置页外观目录：**只从 <see cref="AppearanceCatalog"/> 派生**，不再自己登记一套 id / 颜色。
///
/// 2.52 之前这里硬编码了 endfield / arknights / wuling 三套，卡片那边另有 <see cref="AppearanceCatalog"/>；
/// 两边 id 集合不同步时会出现「卡片切了包、设置页没切」的半套外观。现在 id 与数据都在外观包里，
/// 这里只做投影与查找，保证「选一个包 = 三层一起换」。
/// </summary>
public static class SettingsAppearanceCatalog
{
    static List<SettingsAppearancePack> _cache;

    public static List<SettingsAppearancePack> Load()
    {
        List<SettingsAppearancePack> cached = _cache;
        if (cached is not null) return new List<SettingsAppearancePack>(cached);

        var list = new List<SettingsAppearancePack>();
        foreach (AppearancePack pack in AppearanceCatalog.Load())
        {
            if (pack.SettingsPage is not null) list.Add(pack.SettingsPage);
        }

        _cache = list;
        return new List<SettingsAppearancePack>(list);
    }

    public static SettingsAppearancePack Find(string id)
    {
        List<SettingsAppearancePack> packs = Load();
        string wanted = AppearanceCatalog.NormalizeId(id);
        foreach (SettingsAppearancePack pack in packs)
        {
            if (string.Equals(pack.Id, wanted, StringComparison.OrdinalIgnoreCase)) return pack;
        }

        // 未知 / 空 id 回退默认包：设置窗的几何 / 字体总得有个值，不能返回 null。
        return packs.Count > 0 ? packs[0] : null;
    }
}
