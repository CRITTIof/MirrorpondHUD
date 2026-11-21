using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 2.46.0：外观包（前期脚手架）。
///
/// 一个外观包 = 一套主题令牌 + 一组卡片 chrome 配方。现阶段主题令牌直接复用
/// <see cref="ThemeDocument"/>（.mptheme），chrome 复用 <see cref="EndfieldStyleSettings"/> 的
/// 开关集合；后续新增风格只需要在 <see cref="AppearanceCatalog"/> 里登记包并指向新的主题文档，
/// 不需要改卡片渲染代码。设置窗的组件配方（settings.xaml）留到下一阶段接入。
///
/// P2 主题收敛：内置外观只保留唯一「终末地」，原来的「终末地 · 墨」「终末地 · 纸」两包与
/// endfield-ink / endfield-paper 两份主题一起删除，当前 settings.json 的外观即新主题。
/// P6 扩展：新增 arknights（罗德岛）与 wuling（武陵）两包，chrome 按各自文档分别开关；
/// 默认仍是 <see cref="AppearanceCatalog.DefaultId"/>，两套都不是第二套终末地。
/// </summary>
public sealed class AppearancePack
{
    public string Id = "";
    public string Name = "";
    public string Description = "";
    public string ThemeId = "";

    /// <summary>
    /// P9：本包同时携带的设置页外观 id（写入 <see cref="BehaviorSettings.SettingsAppearanceId"/>）。
    /// 空 = 不覆盖用户单独选的设置页外观；内置三包都填成与卡片包一致的 id。
    /// </summary>
    public string SettingsAppearanceId = "";

    public EndfieldStyleSettings Chrome = new();
}

/// <summary>
/// 内置外观包目录。主题文档仍由 <see cref="ThemeCatalog"/> 提供，这里只做“外观包 → 主题 + chrome”的映射。
/// 找不到对应主题的包会被跳过并留 Warn，避免选到一个空外观。
/// P6：endfield（终末地）、arknights（明日方舟 · 罗德岛）、wuling（武陵）三个包并列；
/// 旧 id 归一化（<see cref="NormalizeId"/>）继续只服务 endfield-ink / endfield-paper。
/// </summary>
public static class AppearanceCatalog
{
    /// <summary>唯一内置外观包 id；新设置的默认值与旧 id 的迁移目标都是它。</summary>
    public const string DefaultId = "endfield";

    static List<AppearancePack> _cache;

    /// <summary>
    /// 把旧配置里的外观包 id 归一为当前 id。P2 主题收敛删除了 endfield-ink / endfield-paper，
    /// 旧配置读进来要落到唯一的 endfield，不能让下拉框指向已经不存在的包；
    /// 空串代表用户主动改成了「自定义」，保持不动。未知 id 原样返回，由 <see cref="Find"/> 回退首项。
    /// </summary>
    public static string NormalizeId(string id)
    {
        switch ((id ?? "").Trim().ToLowerInvariant())
        {
            case "endfield-ink":
            case "endfield-paper":
                return DefaultId;
            default:
                return (id ?? "").Trim();
        }
    }

    public static List<AppearancePack> Load()
    {
        List<AppearancePack> cached = _cache;
        if (cached is not null) return new List<AppearancePack>(cached);

        List<ThemePreset> themes = ThemeCatalog.Load();
        var list = new List<AppearancePack>
        {
            // 当前 settings.json 的外观导出成 docs/themes/endfield.mptheme，包与主题共用 endfield 这个 id；
            // chrome 全开 = 终末地 M2–M8 原观感（阴影 / 选中条 / 按钮 / 分段进度 / 编号页脚 / 角括号 / 切角）。
            Make(DefaultId, "终末地", "当前外观：暖黑、纸白、信号黄、切角/边缘条。", DefaultId, true, DefaultId),

            // 罗德岛：直角钢板 + 4px 色条 + 1px 细框；不用环境阴影、不用角括号（docs/design/ui-arknights-明日方舟界面.md §2 / §3.5）。
            new AppearancePack
            {
                Id = "arknights",
                Name = "明日方舟 · 罗德岛",
                Description = "黑白灰钢板、4px 色条、1px 细框、单一信号青；来自罗德岛终端。",
                ThemeId = "arknights",
                SettingsAppearanceId = "arknights",
                Chrome = new EndfieldStyleSettings
                {
                    Shadow = false,
                    SelectionBar = true,
                    Buttons = false,
                    SegmentProgress = false,
                    Meta = true,
                    CornerBrackets = false,
                    CutCorners = true
                }
            },

            // 武陵：暖墨 / 宣纸 / 朱砂的硬边纸片（docs/design/ui-endfield-wuling-终末地武陵界面.md §5.3「不要投影」）。
            new AppearancePack
            {
                Id = "wuling",
                Name = "武陵",
                Description = "暖墨、宣纸、朱砂与息壤绿；区域风格纸片，不是第二套终末地。",
                ThemeId = "wuling",
                SettingsAppearanceId = "wuling",
                Chrome = new EndfieldStyleSettings
                {
                    Shadow = false,
                    SelectionBar = true,
                    Buttons = true,
                    SegmentProgress = true,
                    Meta = true,
                    CornerBrackets = true,
                    CutCorners = true
                }
            }
        };

        var valid = new List<AppearancePack>();
        foreach (AppearancePack pack in list)
        {
            bool exists = themes.Exists(t => string.Equals(t.Id, pack.ThemeId, StringComparison.OrdinalIgnoreCase));
            if (!exists)
            {
                Log.Warn($"外观包 {pack.Id} 指向的主题 {pack.ThemeId} 不存在，已跳过");
                continue;
            }
            valid.Add(pack);
        }

        _cache = valid;
        return new List<AppearancePack>(valid);
    }

    public static AppearancePack Find(string id)
    {
        List<AppearancePack> packs = Load();
        string wanted = NormalizeId(id);
        foreach (AppearancePack pack in packs)
        {
            if (string.Equals(pack.Id, wanted, StringComparison.OrdinalIgnoreCase)) return pack;
        }

        // 未知 id（含空串 = 自定义）回退到唯一的包：卡片渲染用的是已经落盘的具体令牌，
        // 这里只决定“套用 / 显示哪个包”，不返回 null 让调用方去猜。
        return packs.Count > 0 ? packs[0] : null;
    }

    static AppearancePack Make(string id, string name, string description, string themeId, bool chrome,
                               string settingsAppearanceId) =>
        new AppearancePack
        {
            Id = id,
            Name = name,
            Description = description,
            ThemeId = themeId,
            SettingsAppearanceId = settingsAppearanceId,
            Chrome = new EndfieldStyleSettings
            {
                Shadow = chrome,
                SelectionBar = chrome,
                Buttons = chrome,
                SegmentProgress = chrome,
                Meta = chrome,
                CornerBrackets = chrome,
                CutCorners = chrome
            }
        };
}

/// <summary>
/// 应用外观包：调用方必须传入**克隆后的** Settings；这里先套主题令牌，再落 chrome 与身份字段。
/// 返回 false 表示包/主题不可用，调用方保留原设置并显示错误。
/// </summary>
public static class AppearanceRuntime
{
    public static bool TryApply(Settings settings, AppearancePack pack, out string error)
    {
        error = null;
        if (settings is null || settings.Style is null)
        {
            error = "设置树为空";
            return false;
        }
        if (pack is null)
        {
            error = "外观包不存在";
            return false;
        }

        ThemePreset theme = ThemeCatalog.Load().Find(
            t => string.Equals(t.Id, pack.ThemeId, StringComparison.OrdinalIgnoreCase));
        if (theme is null || theme.Document is null)
        {
            error = $"外观包 {pack.Id} 的主题 {pack.ThemeId} 不可用";
            return false;
        }

        theme.Document.ApplyTo(settings);
        EndfieldStyleSettings src = pack.Chrome ?? new EndfieldStyleSettings();
        settings.Style.Endfield = new EndfieldStyleSettings
        {
            Shadow = src.Shadow,
            SelectionBar = src.SelectionBar,
            Buttons = src.Buttons,
            SegmentProgress = src.SegmentProgress,
            Meta = src.Meta,
            CornerBrackets = src.CornerBrackets,
            CutCorners = src.CutCorners,
            FooterText = src.FooterText
        };
        // P9：选卡片外观包时同步设置页外观；空串表示不覆盖（保留用户单独选的设置页外观）。
        if (!string.IsNullOrWhiteSpace(pack.SettingsAppearanceId))
        {
            settings.Behavior ??= new BehaviorSettings();
            settings.Behavior.SettingsAppearanceId = pack.SettingsAppearanceId.Trim();
        }

        settings.Style.AppearanceId = pack.Id;
        settings.Style.ThemeName = pack.Name;
        return true;
    }
}
