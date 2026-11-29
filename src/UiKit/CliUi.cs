using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// W5-06 / 设置页控件套件：颜色文本输入的两种语义。
/// <see cref="Flexible"/> 沿用旧手输框行为（6 位 RRGGBB 或 8 位 AARRGGBB，均可省略 <c>#</c>）；
/// <see cref="StrictRgb"/> 只收 6 位 —— 单独改 RGB 的紧凑输入框旁边已另有 alpha 控件，
/// 若这里也接受 8 位，用户输 <c>#80F5F5F0</c> 会被静默理解成另一种颜色而不是显式报错。
/// 两种语义共用 <see cref="CardPalette.TryNormalizeColorText"/> 这一个出口，避免各界面各写一套。
/// </summary>
public enum ColorTextMode
{
    /// <summary>6 位 RRGGBB 或 8 位 AARRGGBB，均可省略 <c>#</c>。</summary>
    Flexible,

    /// <summary>只收 6 位 RRGGBB（可省略 <c>#</c>），8 位带 alpha 一律判非法。</summary>
    StrictRgb,
}

/// <summary>
/// 把「卡片前景色」当主题色的取色工具。
/// 面板里的所有灰阶（分隔线、小面板底、滑块拇指）都由它按同一个前景色算出来，
/// 所以换一套配色时面板内部不会留下写死的白 / 黑。
/// </summary>
public static class CardPalette
{
    /// <summary>
    /// W5-07：样式没给前景色 / 给了非法值时的兜底前景。全程序集只此一份 ——
    /// 之前 UiKit 20 个文件里复制了 51 处字面量，调一个「深色卡片上的文字基色」要改 20 个文件。
    /// 派生灰阶（Muted/Border/Panel）仍由 <see cref="ThemeResolver"/> 在
    /// <see cref="StyleSettings.Foreground"/> 为空时按纯白派生，两者语义不同，这里不合并。
    /// </summary>
    public static readonly Color FallbackForeground = Color.FromRgb(0xE6, 0xED, 0xF3);

    /// <summary>
    /// 配置里的颜色令牌 → <see cref="Color"/>，非法值回落 <paramref name="fallback"/>。
    /// 这里刻意保持<b>严格</b>（必须带 <c>#</c>，见 <see cref="ColorCode"/>）：落盘的令牌由
    /// <see cref="Settings"/> 归一化成 <c>#RRGGBB</c> / <c>#AARRGGBB</c>，能放宽的只有用户手输框，
    /// 那条规则在 <see cref="TryParseColorText"/> 里。两处语义不同，不能合成一个出口。
    /// </summary>
    public static Color TryColor(string hex, Color fallback)
    {
        if (!ColorCode.TryParse(hex, out var a, out var r, out var g, out var b)) return fallback;
        return Color.FromArgb(a, r, g, b);
    }

    /// <summary>
    /// W5-06：UiKit 内颜色文本的默认校验入口（灵活语义）。规则与 <see cref="ColorCode"/> 同一语义，
    /// 但允许省略 <c>#</c>（表单取色器与系统取色器的手输框都按这一条走）：
    /// 6 位 = RRGGBB、8 位 = AARRGGBB。此前两套规则对同一串 <c>FF2F6FEB</c> 给出两种结论 ——
    /// 系统取色器把它截成 <c>#FF2F6E</c>，表单取色器判红框。
    /// 需要「只收 6 位」时走 <see cref="TryParseColorText(string, ColorTextMode, out Color)"/>。
    /// </summary>
    public static bool TryParseColorText(string text, out Color color)
    {
        color = Colors.Transparent;
        string value = (text ?? "").Trim();
        if (value.Length == 0) return false;
        if (value[0] != '#') value = "#" + value;

        if (!ColorCode.TryParse(value, out byte a, out byte r, out byte g, out byte b)) return false;
        color = Color.FromArgb(a, r, g, b);
        return true;
    }

    /// <summary>
    /// W5-06 / 设置页控件套件：颜色文本 → 可直接回填输入框的规范写法（<c>#RRGGBB</c> / <c>#AARRGGBB</c>，统一大写）。
    /// 把「能省 <c>#</c>」和「8 位 alpha 是否允许」两条规则从各输入框里收回来：
    /// 半透明颜色只有 <see cref="ColorTextMode.Flexible"/> 收，<see cref="ColorTextMode.StrictRgb"/> 见到 8 位直接拒绝，
    /// 由调用方报错而不是悄悄换成另一个颜色。长度先于字符校验，<c>xyz</c> / 5 位 / 7 位一律 false。
    /// </summary>
    /// <param name="text">用户输入的原始文本；首尾空白会被裁掉，<c>#</c> 可省略。</param>
    /// <param name="mode">颜色文本语义：灵活模式收 6/8 位，严格模式只收 6 位。</param>
    /// <param name="normalized">成功时为可回填的规范写法；失败时为空串（不是原输入），调用方无需先清空。</param>
    /// <returns>输入是否合法。</returns>
    public static bool TryNormalizeColorText(string text, ColorTextMode mode, out string normalized)
    {
        normalized = "";

        string value = (text ?? "").Trim();
        if (value.Length > 0 && value[0] == '#') value = value.Substring(1);
        if (value.Length == 0) return false;

        // 去掉 # 后只剩两种合法长度：8 位 AARRGGBB（仅灵活模式）、6 位 RRGGBB。
        // 这里先判长度，再交给 ColorCode 校字符，避免为 8 位严格模式补一套重复的十六进制校验。
        bool withAlpha = value.Length == 8;
        if (value.Length != 6 && !(withAlpha && mode == ColorTextMode.Flexible)) return false;
        if (!ColorCode.TryParse("#" + value, out _, out _, out _, out _)) return false;

        normalized = "#" + value.ToUpperInvariant();
        return true;
    }

    /// <summary>
    /// W5-06 / 设置页控件套件：按 <paramref name="mode"/> 归一化后再解析成颜色。
    /// 先归一化再解析，保证「输入框显示的值」和「实际生效的值」是同一条规则算出来的。
    /// </summary>
    public static bool TryParseColorText(string text, ColorTextMode mode, out Color color)
    {
        color = Colors.Transparent;
        return TryNormalizeColorText(text, mode, out string normalized)
            && TryParseColorText(normalized, out color);
    }

    /// <summary>
    /// W5-02：两色线性插值（amount 0~1），结果保留<b>底色</b>的 alpha —— 沿用按钮悬停 / 按下
    /// 填充的旧行为（半透明强调色不该被悄悄变成不透明）。需要不透明结果时，调用方先把底色
    /// 换成不透明色再混（例如拖放覆盖层必须盖住底下的字）。
    /// </summary>
    public static Color Blend(Color baseColor, Color other, double amount)
    {
        double t = Math.Max(0.0, Math.Min(1.0, amount));
        return Color.FromArgb(
            baseColor.A,
            (byte)Math.Round(baseColor.R + (other.R - baseColor.R) * t),
            (byte)Math.Round(baseColor.G + (other.G - baseColor.G) * t),
            (byte)Math.Round(baseColor.B + (other.B - baseColor.B) * t));
    }

    /// <summary>W5-02：颜色 → 可直接嵌进 XAML 属性值的 <c>#AARRGGBB</c> 文本（全程序集唯一实现）。</summary>
    public static string Hex(Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>按最终颜色缓存已冻结的画刷：同一套令牌在每次换肤 / 每帧绘制里复用同一个实例（K-30）。</summary>
    static readonly Dictionary<uint, SolidColorBrush> BrushCache = new();

    // 令牌颜色是有限的几种灰阶 + 强调 / 危险 / 成功色，512 足够覆盖全部组合；
    // 超限整表清空即可，不需要 LRU。
    const int BrushCacheCapacity = 512;

    public static SolidColorBrush Brush(Color color, double alpha) => Brush(ThemeResolver.WithAlpha(color, alpha));

    /// <summary>令牌通常是「已带 alpha」的最终颜色，直接刷。</summary>
    public static SolidColorBrush Brush(Color color)
    {
        uint key = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        lock (BrushCache)
        {
            if (BrushCache.TryGetValue(key, out var cached)) return cached;
        }

        // 冻结是画刷复用与跨线程共享的前提；这里统一建，调用方不必再自己 Freeze。
        var brush = new SolidColorBrush(color);
        brush.Freeze();

        lock (BrushCache)
        {
            if (BrushCache.Count >= BrushCacheCapacity) BrushCache.Clear();
            BrushCache[key] = brush;
        }
        return brush;
    }

    public static FontFamily ResolveFont(string name) => HudFont.Resolve(name);

    // 画笔只由（颜色, 粗细）决定，和画刷一样按二元组缓存：换肤后颜色变了自然换键，
    // 超限整表清空。图表 / 角括号这类每帧绘制的路径不再每次 new Pen + Freeze。
    static readonly Dictionary<long, Pen> PenCache = new();

    const int PenCacheCapacity = 256;

    public static Pen Pen(Color color, double thickness)
    {
        double width = Math.Max(0.5, thickness);
        long key = ((long)Math.Round(width * 100.0) << 32)
                   | (((long)color.A << 24) | ((long)color.R << 16) | ((long)color.G << 8) | color.B);
        lock (PenCache)
        {
            if (PenCache.TryGetValue(key, out var cached)) return cached;
        }

        var pen = new Pen(Brush(color), width);
        pen.Freeze();

        lock (PenCache)
        {
            if (PenCache.Count >= PenCacheCapacity) PenCache.Clear();
            PenCache[key] = pen;
        }
        return pen;
    }

    /// <summary>
    /// M2：圆角下限只在「用户确实要圆角」时生效。cornerRadius = 0 必须真的得到 0，
    /// 不能被各控件自己的 Math.Max(6, …) 之类悄悄抬回 6px。
    /// 调用方传自己的最小值（例如内嵌小面板 3、浮层 6、徽标 2）。
    /// </summary>
    public static double Corner(double radius, double minimum)
    {
        if (radius <= 0.01) return 0.0;
        return Math.Max(minimum, radius);
    }
}

/// <summary>
/// CLI 面板要能被宿主叫去接键盘输入：命令行是热键唤起的，弹出来就得能直接打字，
/// 不能像别的卡片那样非要用鼠标点一下输入框。
/// </summary>
public interface ICliFocusTarget
{
    /// <summary>会话开始（热键唤起）：命令行在这里清掉上一轮的记录并复位状态，AI 对话保留上下文。</summary>
    void Begin();

    void FocusInput();

    void Cancel();
}

/// <summary>
/// 卡片的滚动条：一根 7 px 的圆角滑块，颜色跟着卡片前景色，
/// 和「AI 对话 / 命令行」面板的底、描边是同一套灰阶 —— 深色卡片上不会出现系统那条亮白的滚动条。
///
/// 做成一个可复用的 Style：任何 ScrollViewer 只要把自己的 Resources 里塞进
/// <c>typeof(ScrollBar)</c> → 这个 Style，下面的滑块就统一了（含设置页预览）。
/// </summary>
public static class CliScrollBars
{
    const string TemplateFormat =
        "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
        "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
        "<ControlTemplate x:Key=\"Thumb\" TargetType=\"Thumb\">" +
        "<Border x:Name=\"Bd\" CornerRadius=\"3\" Margin=\"2,2,2,2\" Background=\"%THUMB%\"/>" +
        "<ControlTemplate.Triggers>" +
        "<Trigger Property=\"IsMouseOver\" Value=\"True\">" +
        "<Setter TargetName=\"Bd\" Property=\"Background\" Value=\"%THUMBHOT%\"/></Trigger>" +
        "<Trigger Property=\"IsDragging\" Value=\"True\">" +
        "<Setter TargetName=\"Bd\" Property=\"Background\" Value=\"%THUMBHOT%\"/></Trigger>" +
        "</ControlTemplate.Triggers>" +
        "</ControlTemplate>" +
        "<Style x:Key=\"Bar\" TargetType=\"ScrollBar\">" +
        "<Setter Property=\"Width\" Value=\"7\"/>" +
        "<Setter Property=\"Height\" Value=\"Auto\"/>" +
        "<Setter Property=\"Background\" Value=\"Transparent\"/>" +
        "<Setter Property=\"Template\"><Setter.Value>" +
        "<ControlTemplate TargetType=\"ScrollBar\">" +
        "<Grid Background=\"Transparent\" SnapsToDevicePixels=\"True\">" +
        "<Track x:Name=\"PART_Track\" IsDirectionReversed=\"True\">" +
        "<Track.Thumb><Thumb MinHeight=\"20\" Template=\"{StaticResource Thumb}\"/></Track.Thumb>" +
        "</Track>" +
        "</Grid>" +
        "</ControlTemplate>" +
        "</Setter.Value></Setter>" +
        "</Style>" +
        "</ResourceDictionary>";

    /// <summary>2.46.3：全局滚动条样式；卡片 Apply 时同步，所有 ScrollViewer 一起换。</summary>
    public static string Mode = "Default";

    static readonly Dictionary<string, Style> Cache = new(StringComparer.Ordinal);

    /// <summary>按令牌生成（并缓存）滚动条样式：常态 / 悬停两块颜色来自主题。</summary>
    public static Style For(Color thumb, Color hot)
    {
        string key = $"{thumb}|{hot}|{Mode}";
        Style style;
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out style)) return style;
        }

        // 注意不能用 string.Format：模板里的 {StaticResource ...} 会被当成占位符。
        string template = TemplateFormat;
        if (string.Equals(Mode, "Chat", StringComparison.OrdinalIgnoreCase))
        {
            // AI 对话设计稿：6px 方头、无内缩；轨道用中性灰，滑块仍是主题色。
            template = template
                .Replace("CornerRadius=\"3\" Margin=\"2,2,2,2\"", "CornerRadius=\"0\" Margin=\"0\"")
                .Replace("<Setter Property=\"Width\" Value=\"7\"/>", "<Setter Property=\"Width\" Value=\"6\"/>")
                .Replace("<Thumb MinHeight=\"20\"", "<Thumb Width=\"6\" MinWidth=\"0\" MinHeight=\"20\"")
                .Replace("<Grid Background=\"Transparent\" SnapsToDevicePixels=\"True\">",
                         "<Grid Background=\"Transparent\" SnapsToDevicePixels=\"True\">"
                         + "<Border Width=\"6\" HorizontalAlignment=\"Center\" Background=\"%THUMBHOT%\"/>")
                .Replace("<Thumb Width=\"6\" MinWidth=\"0\" MinHeight=\"20\"",
                         "<Thumb Width=\"6\" MinWidth=\"0\" MinHeight=\"20\" HorizontalAlignment=\"Center\"");
        }

        string xaml = template
            .Replace("%THUMB%", thumb.ToString())
            .Replace("%THUMBHOT%", hot.ToString());

        // K-29：模板是字符串拼的，颜色串异常就会抛 XamlParseException。失败只记日志并返回
        // null，Apply 会保留系统滚动条，异常不允许逸出到调用方（换肤 / 卡片构造）的 UI 线程。
        try
        {
            var dictionary = (ResourceDictionary)XamlReader.Parse(xaml);
            style = (Style)dictionary["Bar"];
        }
        catch (Exception ex)
        {
            Log.Error($"滚动条模板解析失败，已回退系统滚动条：{ex.GetType().Name}：{ex.Message}");
            return null;
        }

        lock (Cache)
        {
            if (Cache.Count > 16) Cache.Clear();
            Cache[key] = style;
        }
        return style;
    }

    /// <summary>把统一滑块挂到一个滚动区域上（只影响这个子树）。</summary>
    public static void Apply(FrameworkElement host, Color thumb, Color hot)
    {
        if (host is null) return;

        // 模板不可用（解析失败已记日志）时保留上一次 / 系统的滚动条，不把 null 塞进资源。
        Style style = For(thumb, hot);
        if (style is not null) host.Resources[typeof(ScrollBar)] = style;
    }
}

/// <summary>
/// 内部小面板：一轮问答 / 一条命令一块，自带内边距、自己的高度上限和自己的滑块。
/// 记录多了不会把整块面板顶高，也不会让所有记录去抢同一根滚动条。
/// </summary>
public sealed class CliEntryPanel : Border
{
    /// <summary>每段文字的原始参数：换肤时要按它重算颜色与字号。</summary>
    sealed class TextInfo
    {
        public double Alpha;
        public double SizeDelta;

        // K-33：调用方逐条指定过加粗（流式回答的小标题等）。换肤时若只按全局 _bold 重排，
        // 这些单条加粗会一起丢；原始参数必须连同加粗意图一起存下来。
        public bool Bold;
    }

    readonly ScrollViewer _scroller;
    readonly StackPanel _body;

    // W5-01：四角 L 括号只由 CornerBrackets 画。原来这里在 OnRender 里手绘 8 条 DrawLine，
    // 参数 22/16/1.4 + alpha150 与控件的对话形态 26/18/1.6 已经分叉。
    // 命令行面板本来就比状态行窄一档，所以这里用控件的可配属性下调，而不是另开一套绘制。
    readonly CornerBrackets _brackets;

    Color _foreground;
    double _fontSize;
    FontFamily _mono;
    StyleSettings _style;
    bool _bold;
    double _lineHeight;
    TextAlignment _alignment;

    public CliEntryPanel(StyleSettings style, CliSettings cli, Color foreground, double corner)
    {
        _style = style ?? new StyleSettings();
        _foreground = foreground;
        _fontSize = Math.Max(10, _style.FontSize - 1);
        _bold = _style.Bold;
        _lineHeight = _style.LineHeight;
        _alignment = ToTextAlignment(_style.TextAlignment);
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        _mono = new FontFamily(tokens.MonoFont);

        _body = new StackPanel { Orientation = Orientation.Vertical };

        _scroller = new ScrollViewer
        {
            Content = _body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(40, cli.EntryMaxHeight),
            Padding = new Thickness(0),
            Focusable = false
        };
        CliScrollBars.Apply(_scroller, tokens.Scrollbar, tokens.ScrollbarHot);

        Child = _scroller;
        Background = CardPalette.Brush(tokens.Panel);
        BorderBrush = CardPalette.Brush(tokens.Border);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(CardPalette.Corner(corner - 3, 3));
        Padding = new Thickness(8, 6, 4, 6);
        Margin = new Thickness(0, 0, 0, 6);

        _brackets = new CornerBrackets
        {
            ChatStyle = true,
            HorizontalArm = 22,
            VerticalArm = 16,
            Thickness = 1.4,
            Offset = 4
        };
        UpdateBrackets();
    }

    /// <summary>2.46.3：AI 对话设计稿的每轮角括号（长横短竖）；只画视觉，不参与命中。</summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!EndfieldVisuals.ChatBrackets(_style)) return;

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 24 || h < 20) return;

        _brackets.DrawInto(dc, new Rect(0, 0, w, h));
    }

    /// <summary>括号颜色跟着前景色走，并按对话设计稿压一层 alpha（150/255，沿用原手绘版观感）。</summary>
    void UpdateBrackets() => _brackets.ApplyStyle(ThemeResolver.WithAlpha(_foreground, 150.0 / 255.0));

    /// <summary>往里加一段文字，返回这个 TextBlock（流式回答要就地改它）。</summary>
    public TextBlock AddText(string text, double alpha, bool bold, double sizeDelta, double bottomMargin)
    {
        var block = new TextBlock
        {
            Text = text ?? "",
            TextWrapping = TextWrapping.Wrap,
            FontFamily = _mono,
            FontSize = _fontSize + sizeDelta,
            LineHeight = _lineHeight > 0 ? _lineHeight : Math.Max(_fontSize + 2, _fontSize * 1.5),
            Foreground = CardPalette.Brush(_foreground, alpha),
            FontWeight = (bold || _bold) ? FontWeights.SemiBold : FontWeights.Normal,
            TextAlignment = _alignment,
            Margin = new Thickness(0, 0, 4, bottomMargin),
            Tag = new TextInfo { Alpha = alpha, SizeDelta = sizeDelta, Bold = bold }
        };
        CardTextStyle.ApplyToElement(block, _style);

        _body.Children.Add(block);
        return block;
    }

    /// <summary>AI 回复使用可选择的原生文档；命令输出继续使用 AddText 的纯文本入口。</summary>
    public MarkdownView AddMarkdown(string text)
    {
        var view = new MarkdownView(_style) { Text = text, Margin = new Thickness(0, 0, 4, 0) };
        _body.Children.Add(view);
        return view;
    }

    /// <summary>就地换肤：面板底色 / 描边 / 滑块 / 等宽字体 / 已有文字的颜色与字号，全部按新令牌重算。</summary>
    public void ApplyStyle(StyleSettings style, Color foreground, double corner)
    {
        _style = style ?? new StyleSettings();
        _foreground = foreground;
        _fontSize = Math.Max(10, _style.FontSize - 1);
        _bold = _style.Bold;
        _lineHeight = _style.LineHeight;
        _alignment = ToTextAlignment(_style.TextAlignment);

        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        _mono = new FontFamily(tokens.MonoFont);
        Background = CardPalette.Brush(tokens.Panel);
        BorderBrush = CardPalette.Brush(tokens.Border);
        CornerRadius = new CornerRadius(CardPalette.Corner(corner - 3, 3));
        CliScrollBars.Apply(_scroller, tokens.Scrollbar, tokens.ScrollbarHot);
        UpdateBrackets();
        InvalidateVisual();

        foreach (UIElement child in _body.Children)
        {
            if (child is MarkdownView markdown) { markdown.ApplyStyle(_style); continue; }
            var block = child as TextBlock;
            if (block is null) continue;

            var info = block.Tag as TextInfo;
            double alpha = info is null ? 1.0 : info.Alpha;
            double delta = info is null ? 0.0 : info.SizeDelta;
            // K-33：逐条加粗意图 + 全局加粗，两者取或，与 AddText 的判定保持一致。
            bool bold = info is null ? _bold : info.Bold || _bold;

            block.FontSize = _fontSize + delta;
            block.LineHeight = _lineHeight > 0 ? _lineHeight : Math.Max(_fontSize + 2, _fontSize * 1.5);
            block.FontFamily = _mono;
            block.FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal;
            block.TextAlignment = _alignment;
            block.Foreground = CardPalette.Brush(_foreground, alpha);
            CardTextStyle.ApplyToElement(block, _style);
        }
    }

    public void ScrollToEnd()
    {
        _scroller.UpdateLayout();
        _scroller.ScrollToEnd();
    }

    public double FontSize => _fontSize;
    public StackPanel Body => _body;

    static TextAlignment ToTextAlignment(string value)
    {
        switch (Settings.NormalizeTextAlign(value))
        {
            case "Center": return TextAlignment.Center;
            case "Right": return TextAlignment.Right;
            case "Justify": return TextAlignment.Justify;
            default: return TextAlignment.Left;
        }
    }
}

/// <summary>
/// 「CLI 交互面板」的骨架：AI 对话与命令行共用这一套。
///
/// 版式与终端一致：标题行（名字 + 状态）→ 分隔线 → 记录区（每条记录一个内部小面板）→ 提示符输入行 → 状态行。
/// 两个卡片的差别只在「提交之后干什么」：AI 去请求接口，命令行去跑 shell。
/// 尺寸全部来自 <see cref="CliSettings"/>：整块面板的宽度 / 高度上限、内部小面板的高度上限。
/// </summary>
public abstract class CliPanelView : Grid, ICliFocusTarget
{
    /// <summary>等宽字体：终端样式；来自 ThemeTokens.MonoFont，随外观设置 / 主题实时更新。</summary>
    protected FontFamily MonoFamily;

    protected Settings HostSettings;
    protected StyleSettings StyleSet;
    protected ThemeTokens Tokens;
    protected CliSettings Cli;
    protected Color Foreground;
    protected double Corner;
    protected double Pad;
    protected double FontSize;
    protected readonly CardTextBox Input;

    readonly StackPanel _records;
    readonly ScrollViewer _recordView;
    readonly TextBlock _code;
    readonly TextBlock _title;
    readonly TextBlock _badge;
    readonly TextBlock _prompt;
    readonly TextBlock _status;
    readonly CardFooter _footer;
    readonly Border _headerHost;
    readonly Border _rule;
    readonly Border _recordHost;
    readonly Border _inputHost;
    readonly List<CliEntryPanel> _entries = new();

    bool _inputReadOnly;
    bool _statusError;

    protected CliPanelView(Settings settings, CliSettings cli)
    {
        HostSettings = settings;
        Cli = cli ?? new CliSettings();
        Cli.Normalize();
        // K-33：settings 与 settings.Style / Overlay 都可能是 null（宿主还没加载完设置），
        // 这里必须兜底，否则构造阶段就是 NRE。
        StyleSet = settings?.Style ?? new StyleSettings();
        Tokens = ThemeResolver.Resolve(StyleSet);
        MonoFamily = new FontFamily(Tokens.MonoFont);
        Corner = settings?.Overlay?.CornerRadius ?? 10;
        Foreground = CardPalette.TryColor(StyleSet.Foreground, CardPalette.FallbackForeground);
        FontSize = Math.Max(10, StyleSet.FontSize - 1);
        Pad = Math.Max(10, StyleSet.Padding * 0.85);

        Width = Math.Max(240, Cli.MaxWidth);
        Background = Brushes.Transparent;
        CliScrollBars.Apply(this, Tokens.Scrollbar, Tokens.ScrollbarHot);

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // 标题
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // 分隔线
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // 记录
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // 输入
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // 状态
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });  // 系统页脚

        // ---------- 标题行 ----------
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _code = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            Foreground = CardPalette.Brush(Tokens.Muted),
            FontSize = Math.Max(8, FontSize - 2),
            FontFamily = MonoFamily,
            Visibility = Visibility.Collapsed
        };

        _title = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = CardPalette.Brush(Foreground, 0.95),
            FontSize = FontSize + 1,
            FontFamily = MonoFamily,
            FontWeight = FontWeights.SemiBold
        };

        _badge = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = CardPalette.Brush(Tokens.Muted),
            FontSize = Math.Max(9, FontSize - 2),
            FontFamily = MonoFamily
        };

        var headerLeft = new StackPanel { Orientation = Orientation.Horizontal };
        headerLeft.Children.Add(_code);
        headerLeft.Children.Add(_title);
        Grid.SetColumn(_badge, 1);
        header.Children.Add(headerLeft);
        header.Children.Add(_badge);

        _headerHost = new Border
        {
            Child = header,
            Margin = new Thickness(Pad, Math.Max(6, Pad * 0.55), Pad, Math.Max(3, Pad * 0.3))
        };
        Children.Add(_headerHost);
        SetRow(_headerHost, 0);

        // 细横线：终端标题栏下面那条分隔线。
        _rule = new Border
        {
            Height = 1,
            Background = CardPalette.Brush(Foreground, 0.14),
            Margin = new Thickness(Pad, 0, Pad, Math.Max(4, Pad * 0.35))
        };
        Children.Add(_rule);
        SetRow(_rule, 1);

        // ---------- 记录区 ----------
        _records = new StackPanel { Orientation = Orientation.Vertical, Background = Brushes.Transparent };

        // 整块面板的高度上限去掉标题 / 输入 / 状态几行，剩下的给记录区；超出走外层滑块。
        double chrome = Pad * 2.4 + FontSize * 5.2;
        _recordView = new ScrollViewer
        {
            Content = _records,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(60, Cli.MaxHeight - chrome),
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Focusable = false
        };
        CliScrollBars.Apply(_recordView, Tokens.Scrollbar, Tokens.ScrollbarHot);

        _recordHost = new Border
        {
            Child = _recordView,
            Margin = new Thickness(Pad, 0, Pad, Math.Max(4, Pad * 0.4))
        };
        Children.Add(_recordHost);
        SetRow(_recordHost, 2);

        // ---------- 输入行 ----------
        var inputGrid = new Grid();
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _prompt = new TextBlock
        {
            Text = ">",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            Foreground = CardPalette.Brush(Foreground, 0.8),
            FontSize = FontSize + 1,
            FontFamily = MonoFamily,
            FontWeight = FontWeights.SemiBold
        };

        Input = new CardTextBox
        {
            AcceptsReturn = false,
            MaxLines = 1,
            MinHeight = Math.Max(24, FontSize * 2),
            VerticalContentAlignment = VerticalAlignment.Center,
            FontFamily = MonoFamily,
            FontSize = FontSize + 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 4, 2, 4),
            Foreground = CardPalette.Brush(Foreground, 0.95)
        };
        Input.ApplyStyle(StyleSet, Corner);
        Input.FontFamily = MonoFamily;
        Input.FontSize = FontSize + 1;
        Input.Background = Brushes.Transparent;
        Input.BorderThickness = new Thickness(0);
        Input.Padding = new Thickness(2, 4, 2, 4);
        Input.Foreground = CardPalette.Brush(Foreground, 0.95);
        Input.PreviewKeyDown += OnInputPreviewKeyDown;

        // 点卡片任何地方都当点终端：焦点回到提示符后面，不用对准输入框。
        PreviewMouseDown += (s, e) => { if (!Input.IsKeyboardFocusWithin && !_records.IsMouseOver) Input.Focus(); };

        Grid.SetColumn(_prompt, 0);
        Grid.SetColumn(Input, 1);
        inputGrid.Children.Add(_prompt);
        var inputCell = new Grid();
        inputCell.Children.Add(Input);
        // 输入和视觉光标共用坐标；不要移动 TextBox 本身，否则选区和输入法候选框会抖动。
        Grid.SetColumn(Input, 0);
        inputCell.Children.Add(new CliCaretLayer(Input));
        Grid.SetColumn(inputCell, 1);
        inputGrid.Children.Add(inputCell);

        _inputHost = new Border
        {
            Child = inputGrid,
            Margin = new Thickness(Pad, 0, Pad, Math.Max(3, Pad * 0.3))
        };
        Children.Add(_inputHost);
        SetRow(_inputHost, 3);

        // ---------- 状态行 ----------
        _status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = Math.Max(9, FontSize - 2),
            FontFamily = MonoFamily,
            Foreground = CardPalette.Brush(Foreground, 0.5),
            Margin = new Thickness(Pad, 1, Pad, Math.Max(5, Pad * 0.55))
        };
        Children.Add(_status);
        SetRow(_status, 4);

        // M6：系统页脚（版本 / 显示器），与卡片底部留白一起收尾。
        _footer = new CardFooter { Margin = new Thickness(Pad, 2, Pad, 0) };
        Children.Add(_footer);
        SetRow(_footer, 5);
    }

    // ==================== 就地换肤 ====================

    /// <summary>
    /// 只换外观、不重建：重新套用字体 / 颜色 / 内边距 / 圆角，所以对话历史与命令记录都还在。
    /// 宿主在「只改了外观」时调用它（<c>ICardStyleAware</c>），而不是销毁整个面板。
    ///
    /// 必须整份 <see cref="Settings"/> 传进来：保存设置时宿主会换成新对象，
    /// 圆角、CLI 尺寸、热键都要跟着新对象走；只传 Style / Cli 会继续读构造期那份旧配置。
    /// </summary>
    public void ApplyStyle(Settings settings)
    {
        if (settings is null) return;

        HostSettings = settings;
        StyleSet = settings.Style ?? new StyleSettings();
        Cli = settings.Cli ?? new CliSettings();
        Cli.Normalize();

        Tokens = ThemeResolver.Resolve(StyleSet);
        MonoFamily = new FontFamily(Tokens.MonoFont);
        Foreground = CardPalette.TryColor(StyleSet.Foreground, CardPalette.FallbackForeground);
        FontSize = Math.Max(10, StyleSet.FontSize - 1);
        Pad = Math.Max(10, StyleSet.Padding * 0.85);
        Corner = settings.Overlay is null ? 10 : settings.Overlay.CornerRadius;
        Width = Math.Max(240, Cli.MaxWidth);

        ApplyChrome();

        foreach (CliEntryPanel entry in _entries)
            entry.ApplyStyle(StyleSet, Foreground, Corner);

        OnApplyStyle();
    }

    void ApplyChrome()
    {
        _code.Foreground = CardPalette.Brush(Tokens.Muted);
        _code.FontSize = Math.Max(8, FontSize - 2);
        _code.FontFamily = MonoFamily;

        _title.Foreground = CardPalette.Brush(Foreground, 0.95);
        _title.FontSize = FontSize + 1;
        _title.FontFamily = MonoFamily;
        _title.FontWeight = StyleSet.Bold ? FontWeights.Bold : FontWeights.SemiBold;

        _badge.Foreground = CardPalette.Brush(Tokens.Muted);
        _badge.FontSize = Math.Max(9, FontSize - 2);
        _badge.FontFamily = MonoFamily;

        _headerHost.Margin = new Thickness(Pad, Math.Max(6, Pad * 0.55), Pad, Math.Max(3, Pad * 0.3));
        _rule.Background = CardPalette.Brush(Foreground, 0.14);
        _rule.Margin = new Thickness(Pad, 0, Pad, Math.Max(4, Pad * 0.35));
        _recordHost.Margin = new Thickness(Pad, 0, Pad, Math.Max(4, Pad * 0.4));
        _inputHost.Margin = new Thickness(Pad, 0, Pad, Math.Max(3, Pad * 0.3));

        CliScrollBars.Apply(_recordView, Tokens.Scrollbar, Tokens.ScrollbarHot);

        _prompt.Foreground = CardPalette.Brush(Foreground, _inputReadOnly ? 0.35 : 0.8);
        _prompt.FontSize = FontSize + 1;
        _prompt.FontFamily = MonoFamily;

        Input.ApplyStyle(StyleSet, Corner);
        Input.FontFamily = MonoFamily;
        Input.FontSize = FontSize + 1;
        Input.Background = Brushes.Transparent;
        Input.BorderThickness = new Thickness(0);
        Input.Padding = new Thickness(2, 4, 2, 4);
        Input.Foreground = CardPalette.Brush(Foreground, 0.95);

        _status.FontSize = Math.Max(9, FontSize - 2);
        _status.FontFamily = MonoFamily;
        _status.Foreground = CardPalette.Brush(
            _statusError ? Color.FromRgb(0xE5, 0x7B, 0x6E) : Foreground, _statusError ? 1.0 : 0.5);
        _status.Margin = new Thickness(Pad, 1, Pad, Math.Max(5, Pad * 0.55));
        _footer.Margin = new Thickness(Pad, 2, Pad, Math.Max(16, Pad * 0.9));
        _footer.ApplyStyle(StyleSet);

        // 记录区高度上限跟着字号 / 内边距重算；页脚占一行，也要扣掉。
        double chrome = Pad * 2.4 + FontSize * 5.2 + 16;
        _recordView.MaxHeight = Math.Max(60, Cli.MaxHeight - chrome);
        CardTextStyle.ApplyOutline(StyleSet, this);
    }

    /// <summary>子类自己的额外控件（如果有）在这里跟着换肤。</summary>
    protected virtual void OnApplyStyle() { }

    /// <summary>自检用：当前绑定的设置对象（宿主换设置后必须换成新对象）。</summary>
    internal Settings BoundSettings => HostSettings;

    /// <summary>自检用：当前卡片圆角。</summary>
    internal double BoundCorner => Corner;

    /// <summary>自检用：当前等宽字体名（主题的 monoFont 是否生效）。</summary>
    internal string BoundMono => MonoFamily is null ? "" : MonoFamily.Source;

    // ==================== 给子类用的零件 ====================

    protected void SetTitle(string text) => _title.Text = text ?? "";

    /// <summary>M6：面包屑前缀与系统页脚由卡片模块注入，不在这里猜卡片顺序。</summary>
    public void SetMeta(string code, string footer)
    {
        _code.Text = code ?? "";
        _code.Visibility = string.IsNullOrEmpty(_code.Text) ? Visibility.Collapsed : Visibility.Visible;
        _footer.Left = footer ?? "";
        _footer.ApplyStyle(StyleSet);
    }

    protected void SetBadge(string text, string tooltip)
    {
        _badge.Text = text ?? "";
        _badge.ToolTip = tooltip;
    }

    protected void SetPrompt(string text) => _prompt.Text = string.IsNullOrEmpty(text) ? ">" : text;

    /// <summary>
    /// 按命令行卡片的显式选项关闭输入法；默认保留中文输入。
    /// </summary>
    protected void DisableIme() => InputMethod.SetIsInputMethodEnabled(Input, false);

    protected void SetInputReadOnly(bool readOnly)
    {
        _inputReadOnly = readOnly;
        Input.IsReadOnly = readOnly;
        _prompt.Foreground = CardPalette.Brush(Foreground, readOnly ? 0.35 : 0.8);
    }

    protected void SetStatus(string text, bool error)
    {
        _statusError = error;
        _status.Text = text ?? "";
        _status.Foreground = CardPalette.Brush(
            error ? Color.FromRgb(0xE5, 0x7B, 0x6E) : Foreground, error ? 1.0 : 0.5);
    }

    /// <summary>开一个新的内部小面板（一轮问答 / 一条命令）。</summary>
    protected CliEntryPanel AddEntry()
    {
        var entry = new CliEntryPanel(StyleSet, Cli, Foreground, Corner);
        _entries.Add(entry);
        _records.Children.Add(entry);
        return entry;
    }

    /// <summary>只保留最近若干条记录：多了把最老的整块面板扔掉。</summary>
    protected void TrimEntries(int max)
    {
        int limit = Math.Max(1, max);
        while (_entries.Count > limit)
        {
            _records.Children.Remove(_entries[0]);
            _entries.RemoveAt(0);
        }
    }

    protected void ScrollRecordsToEnd()
    {
        _recordView.UpdateLayout();
        _recordView.ScrollToEnd();
        if (_entries.Count > 0) _entries[_entries.Count - 1].ScrollToEnd();
    }

    protected void ClearEntries()
    {
        _entries.Clear();
        _records.Children.Clear();
    }

    protected int EntryCount => _entries.Count;

    /// <summary>
    /// 离屏截图（--screenshot-cards）用的样张记录：真实卡片上要等用户提问 / 跑命令才有记录，
    /// 而这两块面板的观感（内部小面板、自己的滑块）只有在有记录时才看得出来。
    /// </summary>
    public void AddSampleRecord(string text, bool dim)
    {
        CliEntryPanel entry = AddEntry();
        entry.AddText(text ?? "", dim ? 0.72 : 0.95, false, 0, 0);
        TrimEntries(Cli.MaxEntries);
        ScrollRecordsToEnd();
    }

    // ==================== 输入 ====================

    void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // 输入法确认候选及翻页按键由系统处理，不触发提交、关闭或历史召回。
        if (e.Key == Key.ImeProcessed) return;
        if (HandleInputKey(e)) return;

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
            return;
        }

        if (e.Key != Key.Enter) return;

        e.Handled = true;
        SubmitInput();
    }

    /// <summary>子类可接管输入框里的特殊按键（例如命令行 ↑/↓ 历史）；返回 true 表示已处理。</summary>
    protected virtual bool HandleInputKey(KeyEventArgs e) => false;

    /// <summary>回车：子类接管（AI 发请求 / 命令行跑 shell）。</summary>
    protected abstract void SubmitInput();

    public virtual void Begin() { }

    public void FocusInput()
    {
        try
        {
            Input.Focus();
            Keyboard.Focus(Input);
            Input.CaretIndex = (Input.Text ?? "").Length;
        }
        catch (Exception ex)
        {
            // W5-14：这里原来是个空 catch，聚焦失败（窗口未激活 / 键盘焦点被别的 HWND 拿走）
            // 完全不可见。命令行是热键唤起的，“弹出来却打不了字”必须能查。
            Log.Warn($"命令行输入框聚焦失败：{ex.Message}");
        }
    }

    public virtual void Cancel() { }
}
