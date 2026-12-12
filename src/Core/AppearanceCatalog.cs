using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 2.46.0：外观包（2.52 起是三层 Schema 的唯一容器）。
///
/// 一个外观包 = 主题层（.mptheme 令牌）+ 卡片层（chrome 配方）+ 设置页层（调色板 / 几何）。
/// 三层合成一份**完整视觉快照**（<see cref="StyleSnapshot"/>）：切包时整块替换视觉字段，
/// 不再往当前外观上打补丁。原因见 docs/design/appearance-pack-外观包三层Schema.md §5：
/// .mptheme 的 ApplyTo 是增量语义（null = 保留当前值），打补丁永远清不掉
/// CornerStyle / EdgeBar / ScrollbarStyle / BracketStyle / 材质 / 背景图这些「没有 owner」的字段，
/// 换个包就会残留上一套的值（C21 现场）。
///
/// P2：内置包曾收敛到唯一 endfield；P6 增加 arknights / wuling；
/// 2.52 增加 **modern（现代）并设为默认**，endfield / arknights / wuling 全部保留可切。
/// </summary>
public sealed class AppearancePack
{
    public string Id = "";
    public string Name = "";
    public string Description = "";

    /// <summary>主题层所在的 .mptheme id（内嵌资源文件名，见 <see cref="ThemeCatalog"/>）。</summary>
    public string ThemeId = "";

    /// <summary>
    /// 设置页层 id（写入 <see cref="BehaviorSettings.SettingsAppearanceId"/>）。
    /// 内置四包都填成与卡片包一致的 id；空 = 不覆盖用户单独选的设置页外观。
    /// </summary>
    public string SettingsAppearanceId = "";

    /// <summary>卡片层（§3.2）：圆角族、边缘条、滚动条 / 括号形态、材质、背景图、七开关。</summary>
    public CardAppearance Cards = new();

    /// <summary>设置页层（§3.3）：调色板与几何。由 <see cref="SettingsAppearanceCatalog"/> 暴露给设置窗。</summary>
    public SettingsAppearancePack SettingsPage;

    /// <summary>
    /// 完整视觉快照（§5.1 I1）：H ⊕ 主题层 ⊕ 卡片层 的合成结果，<see cref="AppearanceBaseline.Build"/> 生成。
    /// 生成时已 Normalize，因此幂等；<see cref="AppearanceRuntime.TryApply"/> 与启动重放共用它。
    /// </summary>
    public StyleSettings StyleSnapshot;

    /// <summary>快照里的 Cli 四项（cliPanel 段，§3.1）。</summary>
    public CliSettings CliSnapshot;

    /// <summary>快照里的窗口圆角（Overlay.CornerRadius，主题层 Shape.CornerRadius 拥有）。</summary>
    public double CornerRadius = 22;

    /// <summary>快照里的窗口阴影（Overlay.Shadow，主题层 Shape.Shadow 拥有）。</summary>
    public bool Shadow = true;
}

/// <summary>
/// 内置外观包目录。主题文档仍由 <see cref="ThemeCatalog"/> 提供，这里只做
/// “外观包 → 主题 + 卡片层 + 设置页层”的装配，并生成完整视觉快照。
/// 找不到对应主题的包会被跳过并留 Warn，避免选到一个空外观。
/// </summary>
public static class AppearanceCatalog
{
    /// <summary>默认内置外观包 id（现代包）。</summary>
    public const string ModernId = "modern";

    /// <summary>默认外观包 id；新设置默认值与 v7→v8 迁移目标都是它。</summary>
    public const string DefaultId = ModernId;

    /// <summary>内置包 id 全集（顺序 = 设置页下拉顺序，默认包在首位）。</summary>
    public static readonly string[] BuiltInIds = { ModernId, "endfield", "arknights", "wuling" };

    static List<AppearancePack> _cache;

    /// <summary>
    /// 把旧配置里的外观包 id 归一为当前 id。P2 删除了 endfield-ink / endfield-paper 两份主题，
    /// 旧配置读进来要落到默认包，不能让下拉框指向已经不存在的包。
    /// 空串代表用户主动改成了「自定义」，保持不动；未知 id 原样返回，由 <see cref="Find"/> 回退首项。
    /// 注意：endfield / arknights / wuling 仍是有效内置包，这里**不能**把它们归一掉。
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

    /// <summary>该 id 是否为内置包（已归一）。空串与未知 id 都为 false。</summary>
    public static bool IsBuiltIn(string id)
    {
        string wanted = NormalizeId(id);
        if (wanted.Length == 0) return false;

        foreach (string builtIn in BuiltInIds)
        {
            if (string.Equals(builtIn, wanted, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static List<AppearancePack> Load()
    {
        List<AppearancePack> cached = _cache;
        if (cached is not null) return new List<AppearancePack>(cached);

        List<ThemePreset> themes = ThemeCatalog.Load();
        var valid = new List<AppearancePack>(BuiltInIds.Length);
        foreach (AppearancePack pack in BuildPacks())
        {
            ThemePreset theme = themes.Find(
                t => string.Equals(t.Id, pack.ThemeId, StringComparison.OrdinalIgnoreCase));
            if (theme is null || theme.Document is null)
            {
                Log.Warn($"外观包「{pack.Name}」（{pack.Id}）缺少主题 {pack.ThemeId}.mptheme，已跳过");
                continue;
            }

            AppearanceBaseline.Build(pack, theme.Document);
            valid.Add(pack);
        }

        if (valid.Count == 0)
        {
            // 主题资源全丢（安装不完整）时不能让默认包也消失：留一条 Warn，返回空表让 Find 返回 null。
            Log.Warn("内置外观包全部不可用：程序集里没有可解析的 .mptheme 资源");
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

        // 未知 id（含空串 = 自定义）回退到默认包：卡片渲染用的是已经落盘的具体令牌，
        // 这里只决定“套用 / 显示哪个包”，不返回 null 让调用方去猜。
        return packs.Count > 0 ? packs[0] : null;
    }

    static IEnumerable<AppearancePack> BuildPacks()
    {
        yield return Make(ModernId, "现代",
            "黑卡白字、桌面取样毛玻璃、Apple 连续曲率；不带铭牌编号。",
            ModernId, SettingsPagePacks.Modern(), new CardAppearance());

        yield return Make("endfield", "终末地",
            "暖黑、纸白、信号黄、切角与边缘条；铭牌编号与分段进度保留。",
            "endfield", SettingsPagePacks.Endfield(), new CardAppearance
            {
                // G0 边缘光是黑卡玻璃语汇；切角/边缘条主题保持无高光的硬边。
                GlassEdge = false,
                CornerStyle = "Round",
                EdgeBarEnabled = true,
                EdgeBarWidth = 3,
                EdgeBarColor = "",
                EdgeBarWipe = false,
                ScrollbarStyle = "Default",
                BracketStyle = "Default",
                Acrylic = false,
                GlassMode = "System",
                BackgroundImage = "",
                Endfield = new EndfieldStyleSettings
                {
                    Shadow = true,
                    SelectionBar = true,
                    Buttons = true,
                    SegmentProgress = true,
                    Meta = true,
                    CornerBrackets = true,
                    CutCorners = true
                }
            });

        yield return Make("arknights", "明日方舟 · 罗德岛",
            "冷灰、信号青、硬边卡片；保留铭牌编号，关闭阴影与按钮模板。",
            "arknights", SettingsPagePacks.Arknights(), new CardAppearance
            {
                // 硬边观感来自主题里的小圆角（cardRadius 2），不是 45° 切角；切角是终末地 / 武陵的语汇。
                GlassEdge = false,
                CornerStyle = "Round",
                Acrylic = false,
                GlassMode = "System",
                Endfield = new EndfieldStyleSettings
                {
                    Shadow = false,
                    SelectionBar = true,
                    Buttons = false,
                    SegmentProgress = false,
                    Meta = true,
                    CornerBrackets = false,
                    CutCorners = true
                }
            });

        yield return Make("wuling", "武陵",
            "暖墨、宣纸、朱砂；铭牌编号、角括号与分段进度全部保留。",
            "wuling", SettingsPagePacks.Wuling(), new CardAppearance
            {
                // 同上：纸片感来自 4px 小圆角，不用切角。
                GlassEdge = false,
                CornerStyle = "Round",
                Acrylic = false,
                GlassMode = "System",
                Endfield = new EndfieldStyleSettings
                {
                    Shadow = false,
                    SelectionBar = true,
                    Buttons = true,
                    SegmentProgress = true,
                    Meta = true,
                    CornerBrackets = true,
                    CutCorners = true
                }
            });
    }

    static AppearancePack Make(string id, string name, string description, string themeId,
                               SettingsAppearancePack settingsPage, CardAppearance cards) =>
        new()
        {
            Id = id,
            Name = name,
            Description = description,
            ThemeId = themeId,
            SettingsAppearanceId = id,
            SettingsPage = settingsPage,
            Cards = cards
        };
}

/// <summary>
/// 应用外观包：调用方必须传入**克隆后的** Settings；这里整块写快照 + 身份字段。
/// 返回 false 表示包/快照不可用，调用方保留原设置并显示错误。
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
        if (pack.StyleSnapshot is null)
        {
            error = $"外观包「{pack.Name}」的视觉快照不可用（主题 {pack.ThemeId} 缺失）";
            return false;
        }

        // §5.1 I3：快照只覆盖视觉字段，布局 / 卡片 / 行为数据由 Apply 内部原样保留。
        AppearanceBaseline.Apply(settings, pack.StyleSnapshot, pack.CliSnapshot, pack.CornerRadius, pack.Shadow);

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
