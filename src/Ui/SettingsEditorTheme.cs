using System.Windows;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页「卡片编辑器」专用外观：把设置窗当前的 palette 令牌翻译成一个 <see cref="StyleSettings"/>，
/// 让卡片自己的设置区块（UiKit 的 CardSettingsForm / CardToggle / CardTextBox…）在设置页里
/// 使用设置页的明暗与强调色，而不是卡片本体的暖黑 / 白字。
///
/// 为什么不能直接复用卡片 Style：
/// · 卡片 Style 描述的是「桌面叠层上的卡片」，它的背景来自卡片主题（可能是深色暖黑、半透明玻璃、
///   自定义主题包），文字颜色和设置窗的 TextPrimary 没有关系；浅色设置页里套深色卡片样式，
///   标签就会变成浅色文字压在浅色底上（本轮用户截图的问题）。
/// · 卡片 Style 还带 BackgroundOpacity / BackgroundImage / Acrylic 等卡片专属字段，编辑器套用后
///   会画出不该出现在设置页的底纹。
/// · 颜色必须从 **当前生效的 DynamicResource** 取：外观包（SettingsAppearanceRuntime）和明暗切换
///   都会改这些画刷，取色时重新读一次，编辑器主题就自动跟随，不需要在 XAML 里写主题分支。
/// </summary>
internal static class SettingsEditorTheme
{
    /// <summary>编辑器正文字号：与设置窗 <c>FontSize="13"</c> 一致，保证标签与设置项同高。</summary>
    const double EditorFontSize = 13;

    /// <summary>
    /// 用设置页当前 palette 生成编辑器样式。调用方应在 <c>ApplySettingsAppearance()</c> 之后调用，
    /// 这样外观包/明暗已经写进 Application.Resources。
    /// </summary>
    public static StyleSettings Create()
    {
        Color text = ResourceColor("TextPrimary", Color.FromRgb(0xF2, 0xF2, 0xED));
        Color textSecondary = ResourceColor("TextSecondary", Color.FromRgb(0x9A, 0xA0, 0xA4));
        Color border = ResourceColor("BorderSoft", Color.FromRgb(0x2A, 0x2F, 0x32));
        Color accent = ResourceColor("Accent", Color.FromRgb(0xF2, 0xE9, 0x00));
        Color danger = ResourceColor("Danger", Color.FromRgb(0xFF, 0x6B, 0x5E));

        return new StyleSettings
        {
            FontFamily = ResourceFont("AppFontFamily"),
            FontSize = EditorFontSize,
            Bold = false,
            // 编辑器始终是不透明面板：设置页里的卡片区域本来就有 CardBg 底，这里不再叠透明/图片。
            Foreground = Hex(text),
            Background = Hex(ResourceColor("CardBg", Color.FromRgb(0x11, 0x14, 0x16))),
            BackgroundOpacity = 1,
            BackgroundImage = "",
            ImageOpacity = 1,
            Acrylic = false,
            GlassMode = "System",

            Accent = Hex(accent),
            Danger = Hex(danger),
            // 软色直接给设置页的二级文字 / 描边 / 面板 / 滚动条令牌；空串会让 UiKit 按卡片前景派生，
            // 那样在浅色设置页里又会派生出偏亮的颜色，所以这里显式给值。
            Muted = Hex(textSecondary),
            Border = Hex(border),
            Panel = Hex(ResourceColor("PanelBg", Color.FromRgb(0x17, 0x1B, 0x1D))),
            Scrollbar = Hex(ResourceColor("Scrollbar", Color.FromRgb(0x3A, 0x41, 0x45))),
            ScrollbarHot = Hex(ResourceColor("ScrollbarHot", Color.FromRgb(0x5A, 0x64, 0x6A))),
            Progress = Hex(accent),

            // 状态色与强调色同源：编辑器里的成功/警告只用于小面积提示，不引入第二套语义。
            Success = "",
            Warning = "",
            OutlineColor = "#000000",
            TextOutline = false,

            // 这些是「卡片内容」的排版选项，编辑器不参与，保持默认即可。
            TextAlignment = "Left",
            TextEffect = "None",
            Decoration = "None",
            LoopEffect = "None",
            ThemeName = "",
            CardAlign = "Auto",
            CornerStyle = "Round"
        };
    }

    /// <summary>
    /// 编辑器区块的圆角：跟随设置页外观包的「内层」圆角令牌（endfield = 0，arknights = 更大的圆角）。
    /// 与卡片标题栏用的 SettingsCardRadius 分开：设置区块是窗口内容，不是卡片。
    /// </summary>
    public static double CornerRadius()
    {
        if (Application.Current?.TryFindResource("SettingsInnerRadius") is CornerRadius token)
            return token.TopLeft;
        return 7;
    }

    static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    static Color ResourceColor(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) is SolidColorBrush brush ? brush.Color : fallback;

    static string ResourceFont(string key)
    {
        if (Application.Current?.TryFindResource(key) is FontFamily family && !string.IsNullOrWhiteSpace(family.Source))
        {
            // 嵌入字体的 Source 是 "pack://…#Noto Sans SC"：取 # 后面的逻辑名，
            // 才能命中 HudFont.Resolve 对 Noto / 系统字体的已知映射，而不是把整串 URI 当系统字体名。
            string source = family.Source.Trim();
            int hash = source.LastIndexOf('#');
            return hash >= 0 && hash + 1 < source.Length ? source.Substring(hash + 1) : source;
        }
        return "Noto Sans SC";
    }
}
