using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>仅解释 Markdown 文本语法的原生只读文档；不加载 HTML、图片或嵌入资源。</summary>
public sealed class MarkdownView : RichTextBox
{
    readonly List<Action<ThemeTokens, double>> _themeUpdates = new();
    StyleSettings _style;
    string _text = "";

    public MarkdownView(StyleSettings style)
    {
        _style = style ?? new StyleSettings();
        IsReadOnly = true;
        IsDocumentEnabled = true;
        IsUndoEnabled = false;
        AcceptsTab = false;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Document = new FlowDocument { PagePadding = new Thickness(0) };
        ApplyStyle(_style);
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? "";
            if (next == _text) return;
            _text = next;
            _themeUpdates.Clear();
            Document.Blocks.Clear();
            ParseBlocks(next.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'), Document.Blocks);
            ApplyStyle(_style);
        }
    }

    /// <summary>只改文档属性和已登记令牌，避免重建文档导致选区、滚动和代码内容丢失。</summary>
    public void ApplyStyle(StyleSettings style)
    {
        _style = style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        MarkdownTextStyle body = TextStyle(0);
        double size = Settings.Clamp(body.FontSize, 6, 96);
        Foreground = CardPalette.Brush(CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground));
        FontFamily = CardPalette.ResolveFont(string.IsNullOrWhiteSpace(body.FontFamily) ? _style.FontFamily : body.FontFamily);
        FontSize = size;
        Document.Foreground = Foreground;
        Document.FontFamily = FontFamily;
        Document.FontSize = size;
        Document.FontWeight = body.Bold ? FontWeights.Bold : FontWeights.Normal;
        Document.LineHeight = body.LineHeight > 0 ? Settings.Clamp(body.LineHeight, 1, 160) : size * 1.5;
        Document.TextAlignment = _style.TextAlignment switch
        {
            "Center" => TextAlignment.Center,
            "Right" => TextAlignment.Right,
            "Justify" => TextAlignment.Justify,
            _ => TextAlignment.Left
        };
        SelectionBrush = CardPalette.Brush(tokens.Accent);
        foreach (var update in _themeUpdates) update(tokens, size);
    }

    MarkdownTextStyle TextStyle(int index) => (_style.Markdown ?? new MarkdownStyleSettings()).GetTextStyle(index) ?? new MarkdownStyleSettings().GetTextStyle(index);

    void ApplyTypography(TextElement element, int index, string fallbackFont)
    {
        MarkdownTextStyle text = TextStyle(index);
        element.FontSize = Settings.Clamp(text.FontSize, 6, 96);
        element.FontFamily = CardPalette.ResolveFont(string.IsNullOrWhiteSpace(text.FontFamily) ? fallbackFont : text.FontFamily);
        element.FontWeight = text.Bold ? FontWeights.Bold : FontWeights.Normal;
        if (element is Block block)
            block.LineHeight = text.LineHeight > 0 ? Settings.Clamp(text.LineHeight, 1, 160) : element.FontSize * 1.5;
    }

    void ParseBlocks(string[] lines, BlockCollection output)
    {
        for (int i = 0; i < lines.Length;)
        {
            string line = lines[i];
            string trimmed = line.TrimStart();
            if (string.IsNullOrWhiteSpace(line)) { i++; continue; }
            if (TryFence(trimmed, out char fence, out int count))
            {
                string language = trimmed.Substring(count).Trim();
                var code = new List<string>();
                i++;
                while (i < lines.Length && !IsFenceEnd(lines[i], fence, count))
                {
                    code.Add(lines[i++]);
                }
                if (i < lines.Length) i++;
                AddCode(output, language, string.Join("\n", code));
                continue;
            }
            int heading = HeadingLevel(trimmed);
            if (heading > 0)
            {
                var paragraph = Paragraph(trimmed.Substring(heading + 1).TrimEnd(' ', '#'));
                _themeUpdates.Add((tokens, size) => ApplyTypography(paragraph, heading, Document.FontFamily.Source));
                output.Add(paragraph);
                i++;
                continue;
            }
            if (IsRule(trimmed))
            {
                var rule = new Paragraph { Margin = new Thickness(0, 5, 0, 8), BorderThickness = new Thickness(0, 0, 0, 1), FontSize = 1, LineHeight = 1 };
                _themeUpdates.Add((tokens, size) => rule.BorderBrush = CardPalette.Brush(tokens.Border));
                output.Add(rule);
                i++;
                continue;
            }
            if (i + 1 < lines.Length && line.Contains('|') && IsTableDivider(lines[i + 1]))
            {
                string[] headers = Cells(line);
                var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 8) };
                for (int c = 0; c < headers.Length; c++) table.Columns.Add(new TableColumn());
                var group = new TableRowGroup();
                table.RowGroups.Add(group);
                AddTableRow(group, headers, headers.Length, true);
                i += 2;
                while (i < lines.Length && !string.IsNullOrWhiteSpace(lines[i]) && lines[i].Contains('|'))
                    AddTableRow(group, Cells(lines[i++]), headers.Length, false);
                output.Add(table);
                continue;
            }
            if (trimmed.StartsWith('>'))
            {
                var quote = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('>'))
                {
                    string text = lines[i++].TrimStart().Substring(1);
                    quote.Add(text.StartsWith(' ') ? text.Substring(1) : text);
                }
                var section = new Section { BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 0, 0, 0), Margin = new Thickness(0, 4, 0, 8) };
                _themeUpdates.Add((tokens, size) => section.BorderBrush = CardPalette.Brush(tokens.Accent));
                // 引用只去一层标记；有界解析避免恶意深层嵌套耗尽调用栈。
                foreach (string text in quote) section.Blocks.Add(Paragraph(text));
                output.Add(section);
                continue;
            }
            if (TryListItem(trimmed, out bool ordered, out string item))
            {
                var list = new System.Windows.Documents.List { MarkerStyle = ordered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, Padding = new Thickness(22, 0, 0, 0), Margin = new Thickness(0, 2, 0, 8) };
                if (ordered && int.TryParse(trimmed.Substring(0, trimmed.IndexOf('.')), out int start) && start > 0) list.StartIndex = start;
                do
                {
                    list.ListItems.Add(new ListItem(Paragraph(item)));
                    i++;
                } while (i < lines.Length && TryListItem(lines[i].TrimStart(), out bool nextOrdered, out item) && nextOrdered == ordered);
                output.Add(list);
                continue;
            }
            var body = new StringBuilder(line);
            i++;
            while (i < lines.Length && !string.IsNullOrWhiteSpace(lines[i]) && !StartsBlock(lines, i))
                body.Append('\n').Append(lines[i++]);
            output.Add(Paragraph(body.ToString()));
        }
    }

    Paragraph Paragraph(string text)
    {
        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 7) };
        AddInlines(paragraph.Inlines, text, 0);
        return paragraph;
    }

    void AddInlines(InlineCollection output, string text, int depth)
    {
        if (depth >= 16) { output.Add(new Run(text)); return; }
        var delimiters = new InlineDelimiters(text);
        var plain = new StringBuilder();
        void Flush() { if (plain.Length > 0) { output.Add(new Run(plain.ToString())); plain.Clear(); } }
        for (int i = 0; i < text.Length;)
        {
            char ch = text[i];
            if (ch == '\\' && i + 1 < text.Length && "\\`*_{}[]()#+-.!>|".Contains(text[i + 1]))
            { plain.Append(text[i + 1]); i += 2; continue; }
            if (ch == '`')
            {
                int count = 1;
                while (i + count < text.Length && text[i + count] == '`') count++;
                string marker = new('`', count);
                int end = delimiters.CodeEnds.TryGetValue(i, out int codeEnd) ? codeEnd : -1;
                if (end >= 0)
                {
                    Flush();
                    var run = new Run(text.Substring(i + count, end - i - count));
                    _themeUpdates.Add((tokens, size) => { ApplyTypography(run, 7, tokens.MonoFont); run.Background = CardPalette.Brush(tokens.Panel); });
                    output.Add(run);
                    i = end + count;
                    continue;
                }
                plain.Append(marker);
                i += count;
                continue;
            }
            if (ch == '[')
            {
                int labelEnd = delimiters.Brackets.TryGetValue(i, out int closingBracket) ? closingBracket : -1;
                int targetEnd = labelEnd >= 0 && labelEnd + 1 < text.Length && text[labelEnd + 1] == '('
                    && delimiters.Parentheses.TryGetValue(labelEnd + 1, out int closingParenthesis) ? closingParenthesis : -1;
                if (targetEnd >= 0 && Uri.TryCreate(UnescapeDestination(text.Substring(labelEnd + 2, targetEnd - labelEnd - 2)), UriKind.Absolute, out var uri)
                    && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeMailto))
                {
                    Flush();
                    var link = new Hyperlink { NavigateUri = uri, ToolTip = uri.AbsoluteUri };
                    AddInlines(link.Inlines, text.Substring(i + 1, labelEnd - i - 1), depth + 1);
                    link.RequestNavigate += (s, e) =>
                    {
                        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
                        catch (Exception ex) { Log.Warn($"打开 Markdown 链接失败：{ex.Message}"); link.ToolTip = $"打开链接失败：{ex.Message}"; }
                        e.Handled = true;
                    };
                    _themeUpdates.Add((tokens, size) => link.Foreground = CardPalette.Brush(tokens.Accent));
                    output.Add(link);
                    i = targetEnd + 1;
                    continue;
                }
                // 整段无效链接一次退回原文，防止嵌套坏地址重复复制、解析同一条长后缀。
                if (targetEnd >= 0)
                {
                    plain.Append(text, i, targetEnd - i + 1);
                    i = targetEnd + 1;
                    continue;
                }
            }
            if (ch is '*' or '_')
            {
                if (ch == '_' && i > 0 && char.IsLetterOrDigit(text[i - 1])) { plain.Append(ch); i++; continue; }
                int count = i + 1 < text.Length && text[i + 1] == ch ? 2 : 1;
                if (i + 2 < text.Length && text[i + 2] == ch && count == 2) count = 3;
                string marker = new(ch, count);
                int end = text.IndexOf(marker, i + count, StringComparison.Ordinal);
                // 下划线夹在词内按原文显示，避免把标识符意外变成斜体。
                if (end > i + count && !(ch == '_' && i > 0 && char.IsLetterOrDigit(text[i - 1])))
                {
                    Flush();
                    Span span = count == 1 ? new Italic() : new Bold();
                    if (count == 3) span.FontStyle = FontStyles.Italic;
                    AddInlines(span.Inlines, text.Substring(i + count, end - i - count), depth + 1);
                    output.Add(span);
                    i = end + count;
                    continue;
                }
            }
            plain.Append(ch);
            i++;
        }
        Flush();
    }

    // 先线性配对，再按位置查询；缺失闭合符的长回复不会为每个 '[' 重扫剩余全文。
    sealed class InlineDelimiters
    {
        internal readonly Dictionary<int, int> Brackets = new();
        internal readonly Dictionary<int, int> Parentheses = new();
        internal readonly Dictionary<int, int> CodeEnds = new();

        internal InlineDelimiters(string text)
        {
            var brackets = new Stack<int>();
            var parentheses = new Stack<int>();
            var codeRuns = new Dictionary<int, int>();
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\\' && i + 1 < text.Length) { i++; continue; }
                if (ch == '[') brackets.Push(i);
                else if (ch == ']' && brackets.Count > 0) Brackets[brackets.Pop()] = i;
                else if (ch == '(') parentheses.Push(i);
                else if (ch == ')' && parentheses.Count > 0) Parentheses[parentheses.Pop()] = i;
                else if (ch == '`')
                {
                    int start = i;
                    while (i + 1 < text.Length && text[i + 1] == '`') i++;
                    int count = i - start + 1;
                    if (codeRuns.TryGetValue(count, out int previous)) CodeEnds[previous] = start;
                    codeRuns[count] = start;
                }
            }
        }
    }

    static string UnescapeDestination(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '(' or ')' or '\\') i++;
            result.Append(text[i]);
        }
        return result.ToString();
    }

    void AddCode(BlockCollection output, string language, string code)
    {
        var section = new Section { Padding = new Thickness(8), Margin = new Thickness(0, 3, 0, 8) };
        var copy = new Button { Content = string.IsNullOrEmpty(language) ? "复制代码" : $"复制代码 · {language}", Tag = code, IsEnabled = code.Length > 0, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(6, 2, 6, 2) };
        copy.Click += (s, e) =>
        {
            try { Clipboard.SetText(code); copy.Content = "已复制"; }
            catch (ExternalException ex) { Log.Warn($"复制 Markdown 代码失败：{ex.Message}"); copy.Content = "复制失败，请重试"; }
            e.Handled = true;
        };
        section.Blocks.Add(new BlockUIContainer(copy));
        section.Blocks.Add(new Paragraph(new Run(code)) { Margin = new Thickness(0), TextAlignment = TextAlignment.Left });
        _themeUpdates.Add((tokens, size) =>
        {
            section.Background = CardPalette.Brush(tokens.Panel);
            ApplyTypography(section, 7, tokens.MonoFont);
            copy.Foreground = Document.Foreground;
            copy.Background = CardPalette.Brush(tokens.Panel);
            copy.BorderBrush = CardPalette.Brush(tokens.Border);
            copy.FontFamily = Document.FontFamily;
            copy.FontSize = size;
        });
        output.Add(section);
    }

    void AddTableRow(TableRowGroup group, string[] cells, int count, bool header)
    {
        var row = new TableRow();
        for (int i = 0; i < count; i++)
        {
            var cell = new TableCell(Paragraph(i < cells.Length ? cells[i] : "")) { Padding = new Thickness(6, 4, 6, 4), BorderThickness = new Thickness(0, 0, 0, 1) };
            if (header) cell.FontWeight = FontWeights.Bold;
            _themeUpdates.Add((tokens, size) => { cell.BorderBrush = CardPalette.Brush(tokens.Border); if (header) cell.Background = CardPalette.Brush(tokens.Panel); });
            row.Cells.Add(cell);
        }
        group.Rows.Add(row);
    }

    static bool TryFence(string text, out char fence, out int count)
    {
        fence = text.Length > 0 ? text[0] : '\0';
        count = 0;
        if (fence is not ('`' or '~')) return false;
        while (count < text.Length && text[count] == fence) count++;
        return count >= 3;
    }

    static bool IsFenceEnd(string text, char fence, int count) => TryFence(text.TrimStart(), out char close, out int length) && close == fence && length >= count && text.Trim().Length == length;
    static int HeadingLevel(string text)
    {
        int count = 0;
        while (count < text.Length && text[count] == '#') count++;
        return count is >= 1 and <= 6 && count < text.Length && text[count] == ' ' ? count : 0;
    }

    static bool IsRule(string text)
    {
        string compact = text.Replace(" ", "");
        return compact.Length >= 3 && compact[0] is '-' or '*' or '_' && compact.All(ch => ch == compact[0]);
    }

    static bool TryListItem(string text, out bool ordered, out string content)
    {
        ordered = false;
        content = "";
        if (text.Length > 2 && text[0] is '-' or '*' or '+' && text[1] == ' ') { content = text.Substring(2); return true; }
        int dot = text.IndexOf('.');
        if (dot is > 0 and <= 9 && dot + 1 < text.Length && text[dot + 1] == ' ' && text.Substring(0, dot).All(char.IsDigit))
        { ordered = true; content = text.Substring(dot + 2); return true; }
        return false;
    }

    static string[] Cells(string text) => Regex.Split(text.Trim().Trim('|'), @"(?<!\\)\|").Select(cell => cell.Trim().Replace("\\|", "|")).ToArray();
    static bool IsTableDivider(string text) => text.Contains('|') && Cells(text).All(cell => cell.Trim(':').Length >= 3 && cell.Trim(':').All(ch => ch == '-'));
    static bool StartsBlock(string[] lines, int i)
    {
        string text = lines[i].TrimStart();
        return TryFence(text, out _, out _) || HeadingLevel(text) > 0 || IsRule(text) || text.StartsWith('>') || TryListItem(text, out _, out _)
            || (i + 1 < lines.Length && text.Contains('|') && IsTableDivider(lines[i + 1]));
    }
}
