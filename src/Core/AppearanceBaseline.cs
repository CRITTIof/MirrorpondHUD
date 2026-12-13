using System;
using System.Collections.Generic;
using System.Reflection;

namespace MirrorpondHUD.Core;

/// <summary>
/// 卡片层（外观包三层 Schema §3.2）：圆角族、边缘条、滚动条/括号形态、材质、卡片背景图、七开关。
///
/// 字段默认值 = 宿主基线 H = 现代包取值（§7.1 方案 A）。内置包显式写全自己那一段，
/// 自检逐字段断言「字段默认 == 现代包」，所以默认值与包数据不许各写一套。
/// </summary>
public sealed class CardAppearance
{
    public string CornerStyle = "Apple";

    public bool EdgeBarEnabled;
    public double EdgeBarWidth = 3;
    public string EdgeBarColor = "";
    public bool EdgeBarWipe;

    public string ScrollbarStyle = "Default";
    public string BracketStyle = "Default";

    public bool Acrylic = true;
    public bool GlassEdge = true;
    public int BlurRadius = 18;
    public int BlurFps = 10;
    public string GlassMode = "DesktopFeed";
    public string GlassSource = "Auto";
    public string GlassLens = "Off";

    public string BackgroundImage = "";
    public double BackgroundImageOpacity = 1.0;
    public string BackgroundImageStretch = "UniformToFill";

    /// <summary>
    /// 七开关。现代包取 shadow / buttons = true、其余五项 false：
    /// 黑卡靠柔和环境遮蔽与 modern 按钮族分层，但取消铭牌 / 角括号 / 切角 / 选中竖条 / 分段进度
    /// （Meta=false 的代价见 <see cref="AppearanceCatalog"/> 里现代包的注释）。
    /// </summary>
    public EndfieldStyleSettings Endfield = new()
    {
        Shadow = true,
        SelectionBar = false,
        Buttons = true,
        SegmentProgress = false,
        Meta = false,
        CornerBrackets = false,
        CutCorners = false
    };
}

/// <summary>
/// 外观包视觉快照（外观包三层 Schema §5.1 I1/I2、§5.2）。
///
/// 快照 = 宿主基线 H ⊕ 主题层（.mptheme）⊕ 卡片层，在内存里算完再整块写进设置。
/// 为什么不用「往当前外观打补丁」：.mptheme 是增量语义（null = 保留当前值），
/// 增量套用永远清不掉 C21 那批没有 owner 的字段（CornerStyle / EdgeBar 四项 /
/// ScrollbarStyle / BracketStyle / 材质 / 背景图），换个包就会残留上一套的值。
/// 快照把「包 + 基线」变成唯一输入，与切换前的外观无关，因此天然幂等、可自检。
/// </summary>
public static class AppearanceBaseline
{
    /// <summary>
    /// 主题层写入的 Style 字段（§3.1，含 Overlay.CornerRadius / Overlay.Shadow 与 Cli 四项——
    /// 后两者不在 StyleSettings 里，单独列在这里只为自检的 owner 唯一性核对）。
    /// </summary>
    public static readonly string[] ThemeStyleFields =
    {
        "Foreground", "Background", "BackgroundOpacity", "Accent", "Danger", "Success", "Warning", "Progress",
        "Muted", "Border", "Panel", "Scrollbar", "ScrollbarHot",
        "FontFamily", "MonoFont", "FontSize", "Bold", "IconScale", "LineHeight", "TextAlignment", "Markdown",
        "Padding", "ProgressShape", "RingShape",
        "TextOutline", "OutlineColor", "OutlineThickness",
        "MonoReadouts", "Decoration", "DecorationDensity",
        "ContourLevels", "ContourEvening", "ContourRelief", "ContourSmooth", "ContourMinLoopArea",
        "MotionProfile", "TextEffect", "TextParticleSize", "TextParticleCount", "TextParticleSpeed",
        "TextParticleNearest", "TextParticleGeometry", "LoopEffect", "LoopDurationMs", "LoopAmplitude",
        "LoopPulseThickness", "LoopScanlineThickness", "ContourSpeed"
    };

    /// <summary>卡片层写入的 Style 字段（§3.2）。与 <see cref="ThemeStyleFields"/> 不允许有交集。</summary>
    public static readonly string[] CardStyleFields =
    {
        "CornerStyle", "EdgeBar", "EdgeBarWidth", "EdgeBarColor", "EdgeBarWipe",
        "ScrollbarStyle", "BracketStyle",
        "Acrylic", "GlassEdge", "BlurRadius", "BlurFps", "GlassMode", "GlassSource", "GlassLens",
        "BackgroundImage", "ImageOpacity", "ImageStretch",
        "Endfield"
    };

    /// <summary>身份字段：不进任何一层的数据表，由切包流程自己写（§3.4）。</summary>
    public static readonly string[] IdentityStyleFields = { "AppearanceId", "ThemeName" };

    /// <summary>
    /// 不进包的 Style 字段（§3.4）：布局与数据语义，切包必须原样保留。
    /// 快照整块替换 Style 时先把它们搬到快照对象上，否则切个外观会把用户的对齐 / 固定宽度清掉。
    /// </summary>
    public static readonly string[] PreservedStyleFields = { "CardAlign", "FixedWidth", "ShowValidityMark" };

    /// <summary>Cli 的四个字段：主题层 cliPanel 段拥有（§3.1）。</summary>
    static readonly string[] CliFieldNames = { "MaxWidth", "MaxHeight", "EntryMaxHeight", "MaxEntries" };

    /// <summary>快照参与比对 / 重放的 Style 字段全集（主题层 + 卡片层 + 身份）。</summary>
    public static IReadOnlyList<string> VisualFieldNames()
    {
        var names = new List<string>(ThemeStyleFields.Length + CardStyleFields.Length + IdentityStyleFields.Length);
        names.AddRange(ThemeStyleFields);
        names.AddRange(CardStyleFields);
        names.AddRange(IdentityStyleFields);
        return names;
    }

    /// <summary>
    /// 按 H ⊕ 主题层 ⊕ 卡片层 生成快照，写回 <paramref name="pack"/>。
    /// 主题文档缺失时调用方应跳过该包（AppearanceCatalog.Load 已做校验）。
    /// </summary>
    public static void Build(AppearancePack pack, ThemeDocument theme)
    {
        if (pack is null) return;

        var baseline = new Settings();
        theme?.ApplyTo(baseline);
        ApplyCards(baseline.Style, pack.Cards);

        // 走一次 Normalize：派生 LoopMotion、钳制手改越界值，保证快照本身是规范值，
        // 这样「重放快照」与「读默认设置」得到逐字段相同的结果（自检第 2/5 项）。
        baseline.Normalize();

        baseline.Style.AppearanceId = pack.Id;
        baseline.Style.ThemeName = pack.Name;

        pack.StyleSnapshot = CloneStyle(baseline.Style);
        pack.CliSnapshot = CloneCli(baseline.Cli);
        pack.CornerRadius = baseline.Overlay.CornerRadius;
        pack.Shadow = baseline.Overlay.Shadow;
    }

    /// <summary>
    /// 把一组视觉值整块写进设置：Style 整块替换（保留 §3.4 的非视觉字段）、Cli 四项、
    /// Overlay.CornerRadius / Shadow。返回被改动的字段名，供启动重放日志与自检使用。
    /// </summary>
    public static List<string> Apply(Settings settings, StyleSettings style, CliSettings cli, double cornerRadius, bool shadow)
    {
        var changed = new List<string>();
        if (settings is null || style is null) return changed;

        settings.Style ??= new StyleSettings();
        settings.Overlay ??= new OverlaySettings();

        StyleSettings target = CloneStyle(style);
        target.CardAlign = settings.Style.CardAlign;
        target.FixedWidth = settings.Style.FixedWidth;
        target.ShowValidityMark = settings.Style.ShowValidityMark;

        changed.AddRange(Diff(settings.Style, target));
        settings.Style = target;

        if (cli is not null)
        {
            CliSettings current = settings.Cli;
            CliSettings next = CloneCli(cli);
            if (current is not null)
            {
                foreach (string name in CliFieldNames)
                {
                    if (!ValueEquals(ReadField(current, name), ReadField(next, name))) changed.Add("Cli." + name);
                }
            }
            settings.Cli = next;
        }

        if (Math.Abs(settings.Overlay.CornerRadius - cornerRadius) > 1e-9) changed.Add("Overlay.CornerRadius");
        if (settings.Overlay.Shadow != shadow) changed.Add("Overlay.Shadow");
        settings.Overlay.CornerRadius = cornerRadius;
        settings.Overlay.Shadow = shadow;

        return changed;
    }

    /// <summary>逐字段比对两份 Style，返回有差异的包内字段名（顺序与 <see cref="VisualFieldNames"/> 一致）。</summary>
    public static List<string> Diff(StyleSettings current, StyleSettings target)
    {
        var names = new List<string>();
        if (current is null || target is null) return names;

        foreach (string name in VisualFieldNames())
        {
            if (!ValueEquals(ReadField(current, name), ReadField(target, name))) names.Add(name);
        }
        return names;
    }

    public static StyleSettings CloneStyle(StyleSettings style) =>
        style is null ? null : Json.Deserialize<StyleSettings>(Json.Serialize(style));

    public static CliSettings CloneCli(CliSettings cli) =>
        cli is null ? null : Json.Deserialize<CliSettings>(Json.Serialize(cli));

    static void ApplyCards(StyleSettings style, CardAppearance cards)
    {
        cards ??= new CardAppearance();
        style.CornerStyle = cards.CornerStyle;
        style.EdgeBar = cards.EdgeBarEnabled;
        style.EdgeBarWidth = cards.EdgeBarWidth;
        style.EdgeBarColor = cards.EdgeBarColor;
        style.EdgeBarWipe = cards.EdgeBarWipe;
        style.ScrollbarStyle = cards.ScrollbarStyle;
        style.BracketStyle = cards.BracketStyle;
        style.Acrylic = cards.Acrylic;
        style.BlurRadius = cards.BlurRadius;
        style.BlurFps = cards.BlurFps;
        style.GlassMode = cards.GlassMode;
        style.GlassSource = cards.GlassSource;
        style.GlassLens = cards.GlassLens;
        style.BackgroundImage = cards.BackgroundImage;
        style.ImageOpacity = cards.BackgroundImageOpacity;
        style.ImageStretch = cards.BackgroundImageStretch;
        style.Endfield = CloneEndfield(cards.Endfield);
    }

    /// <summary>
    /// Endfield 七开关 + 页脚模板的克隆（A6-04）：与 <see cref="CloneStyle"/> 走同一条 JSON 往返，
    /// 不再逐字段手写拷贝——新增 Endfield 字段只改契约，不需要回来补这第二份清单。
    ///
    /// 取舍：JSON 往返只搬 public 实例字段，结果与手写拷贝逐字段一致，但不会做归一化
    /// （<see cref="EndfieldStyleSettings.Normalize"/> 只属于配置加载 / 保存路径；克隆若顺手
    /// trim 页脚模板，会把调用方刚写进去的临时值静默改掉）。唯一需要兜底的是 FooterText：
    /// 反序列化出 null 时下游按「空 = 默认模板」处理，这里补成 ""。
    /// 入参为 null 时返回契约默认值（与 <c>new EndfieldStyleSettings()</c> 一致），
    /// 旧手写版本对 null 给的是「全关」组合，那只是当年逐字段补默认值的副作用，不是语义。
    /// </summary>
    static EndfieldStyleSettings CloneEndfield(EndfieldStyleSettings chrome)
    {
        if (chrome is null) return new EndfieldStyleSettings();

        EndfieldStyleSettings copy = Json.Deserialize<EndfieldStyleSettings>(Json.Serialize(chrome));
        if (copy is null) return new EndfieldStyleSettings();
        copy.FooterText ??= "";
        return copy;
    }

    static FieldInfo FindField(object target, string name) =>
        target?.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);

    static object ReadField(object target, string name) => FindField(target, name)?.GetValue(target);

    /// <summary>
    /// 值比对：字符串用 Ordinal；double 用容差（快照经过 JSON 往返，不保证位级相等）；
    /// Markdown / Endfield 这类嵌套块按序列化文本比较，避免为比较再写一层反射。
    /// </summary>
    static bool ValueEquals(object left, object right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left is string text) return string.Equals(text, right as string, StringComparison.Ordinal);
        if (left is double number) return right is double other && Math.Abs(number - other) < 1e-9;
        if (left is int integer) return right is int otherInt && integer == otherInt;
        if (left is bool flag) return right is bool otherFlag && flag == otherFlag;
        return string.Equals(Json.Serialize(left), Json.Serialize(right), StringComparison.Ordinal);
    }
}
