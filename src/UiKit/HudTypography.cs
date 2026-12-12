using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 混合排版：按文字体系把一段文本拆成 run —— 拉丁字母 / 英文单词用斜体，
/// 中文、数字、标点与空格保持直立。
///
/// 为什么不用正则改写 TextBlock.Text：Text 设值会重建整个内容，绑在 Text 上的 Binding 会被清掉，
/// 惰性生成的 ContentPresenter 文本也会被一起改写；而视觉树里还混着自绘的 TextCanvas。
/// 所以这里只提供“显式启用”的两条路径：
///   1) 代码里调用 <see cref="Apply"/>，把 Inlines 拆成带 FontStyle 的 Run；
///   2) XAML 里给自有 TextBlock 设附加属性 <see cref="MixedTextProperty"/>。
/// 代码 / CLI 文本不调用本类（或传 upright: true），保持直立等宽语义。
///
/// 斜体依赖 Maple Mono NF CN Italic 的真字形；用户自定义字体没有斜体面时由 WPF 合成倾斜。
/// </summary>
public static class HudTypography
{
    /// <summary>XAML 入口：在自有 TextBlock 上设它即可启用混合排版（不要同时再设 Text）。</summary>
    public static readonly DependencyProperty MixedTextProperty = DependencyProperty.RegisterAttached(
        "MixedText", typeof(string), typeof(HudTypography),
        new PropertyMetadata(null, OnMixedTextChanged));

    public static string GetMixedText(DependencyObject element)
        => element is null ? null : (string)element.GetValue(MixedTextProperty);

    public static void SetMixedText(DependencyObject element, string value)
        => element?.SetValue(MixedTextProperty, value);

    static void OnMixedTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is TextBlock block) Apply(block, e.NewValue as string);
    }

    /// <summary>
    /// 用混合排版重写 TextBlock 的内容。<paramref name="upright"/> 为 true 时整段直立
    /// （代码 / CLI / 数字面板使用），但同样支持换行。
    /// </summary>
    public static void Apply(TextBlock target, string text, bool upright = false)
    {
        if (target is null) return;

        target.Inlines.Clear();
        if (string.IsNullOrEmpty(text)) return;

        // TextBlock.Text 会把 \r\n / \r / \n 都当换行；Inlines 里的 Run 不处理，必须手动补 LineBreak。
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) target.Inlines.Add(new LineBreak());
            AppendRuns(target.Inlines, lines[i], upright);
        }
    }

    /// <summary>
    /// 把一行文本切成 (文本, 是否斜体) 的连续片段：同类的相邻字符合并，避免每字符一个 Run。
    /// 中文 / 数字 / 标点 / 空白全部 IsItalic=false；拉丁字母（含重音字母）为 true。
    /// </summary>
    public static IReadOnlyList<(string Text, bool Italic)> Split(string text)
    {
        var runs = new List<(string Text, bool Italic)>();
        if (string.IsNullOrEmpty(text)) return runs;

        int start = 0;
        bool italic = IsLatinLetter(text[0]);
        for (int i = 1; i < text.Length; i++)
        {
            bool next = IsLatinLetter(text[i]);
            if (next == italic) continue;
            runs.Add((text.Substring(start, i - start), italic));
            start = i;
            italic = next;
        }
        runs.Add((text.Substring(start), italic));
        return runs;
    }

    /// <summary>斜体片段数量：自检用来断言“拉丁斜体 / 中文直立”确实被拆出来了。</summary>
    public static int CountItalicRuns(string text)
    {
        int count = 0;
        foreach (var run in Split(text))
        {
            if (run.Italic) count++;
        }
        return count;
    }

    static void AppendRuns(InlineCollection inlines, string line, bool upright)
    {
        if (line.Length == 0) return;
        if (upright)
        {
            inlines.Add(new Run(line) { FontStyle = FontStyles.Normal });
            return;
        }

        foreach (var run in Split(line))
        {
            inlines.Add(new Run(run.Text) { FontStyle = run.Italic ? FontStyles.Italic : FontStyles.Normal });
        }
    }

    /// <summary>
    /// 判断是否拉丁字母（= 斜体候选）。数字、标点、空白、CJK 都返回 false。
    /// 覆盖 ASCII、Latin-1 字母区（跳过 × U+00D7 / ÷ U+00F7）、Latin Extended-A/B；
    /// 组合附加符（U+0300–U+036F）跟随拉丁字母，避免 é 之类被拆成两段。
    /// </summary>
    static bool IsLatinLetter(char c)
    {
        if (c is >= 'A' and <= 'Z') return true;
        if (c is >= 'a' and <= 'z') return true;
        if (c is >= '\u00C0' and <= '\u00D6') return true;   // À–Ö
        if (c is >= '\u00D8' and <= '\u00F6') return true;   // Ø–ö（排除 × U+00D7）
        if (c is >= '\u00F8' and <= '\u017F') return true;   // ø–ſ（排除 ÷ U+00F7，含 Latin Extended-A）
        if (c is >= '\u0180' and <= '\u024F') return true;   // Latin Extended-B
        if (c is >= '\u0300' and <= '\u036F') return true;   // 组合附加符
        return false;
    }
}
