using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class MarkdownViewTests
{
    [Fact]
    public void LinkDestinationBalancesParenthesesAndUnescapesDelimiters() => ParticleContainmentTests.RunSta(() =>
    {
        var view = new MarkdownView(new StyleSettings())
        {
            Text = "[文档](https://example.com/wiki/Function_(mathematics)) 和 [转义](https://example.com/a\\(b\\))"
        };
        var links = view.Document.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines).OfType<Hyperlink>().ToArray();
        Assert.Equal(2, links.Length);
        Assert.Equal("https://example.com/wiki/Function_(mathematics)", links[0].NavigateUri.AbsoluteUri);
        Assert.Equal("https://example.com/a(b)", links[1].NavigateUri.AbsoluteUri);
        Assert.Equal("文档 和 转义\r\n", new TextRange(view.Document.ContentStart, view.Document.ContentEnd).Text);
    });

    [Fact]
    public void LargeMalformedInlineInputRemainsLiteralWithinInteractiveBudget() => ParticleContainmentTests.RunSta(() =>
    {
        var view = new MarkdownView(new StyleSettings());
        string input = new string('[', 1500000) + "\n\n" + string.Concat(Enumerable.Repeat("[x](javascript:", 12000));
        var watch = Stopwatch.StartNew();
        view.Text = input;
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"畸形行内文本解析耗时 {watch.Elapsed}");
        string actual = new TextRange(view.Document.ContentStart, view.Document.ContentEnd).Text;
        Assert.Contains(new string('[', 1500000), actual);
        Assert.Contains("[x](javascript:", actual);
        Assert.DoesNotContain(view.Document.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines), inline => inline is Hyperlink);
    });

    [Fact]
    public void ReplyRendersNativeBlocksAndSelectableText() => ParticleContainmentTests.RunSta(() =>
    {
        var view = new MarkdownView(new StyleSettings())
        {
            Text = "# 标题\n\n段落 **粗体** 与 *斜体* [链接](https://example.com)\n\n- 项目\n- 第二项\n\n> 引用\n\n---\n\n| 名称 | 值 |\n| --- | --- |\n| 测试 | 42 |\n\n```cs\nvar n = 42;\n```"
        };
        Assert.True(view.IsReadOnly);
        Assert.True(view.IsDocumentEnabled);
        Assert.Contains(view.Document.Blocks, block => block is List);
        Assert.Contains(view.Document.Blocks, block => block is Table);
        var text = new TextRange(view.Document.ContentStart, view.Document.ContentEnd).Text;
        Assert.Contains("标题", text);
        Assert.Contains("var n = 42;", text);
        Assert.DoesNotContain("**粗体**", text);
        Assert.Contains(view.Document.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines), inline => inline is Hyperlink);
        view.SelectAll();
        Assert.Contains("第二项", view.Selection.Text);
    });

    [Fact]
    public void LiteralHtmlUnsafeLinksAndUnclosedFenceRemainReadable() => ParticleContainmentTests.RunSta(() =>
    {
        var view = new MarkdownView(new StyleSettings()) { Text = "<script>test</script> [危险](javascript:alert) **未闭合\n\n```\n<a>源码</a>" };
        var text = new TextRange(view.Document.ContentStart, view.Document.ContentEnd).Text;
        Assert.Contains("<script>test</script>", text);
        Assert.Contains("[危险](javascript:alert)", text);
        Assert.Contains("**未闭合", text);
        Assert.Contains("<a>源码</a>", text);
        Assert.DoesNotContain(view.Document.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines), inline => inline is Hyperlink);
        var code = view.Document.Blocks.OfType<Section>().Single();
        var copy = (Button)code.Blocks.OfType<BlockUIContainer>().Single().Child;
        Assert.Equal("<a>源码</a>", copy.Tag);
    });

    [Fact]
    public void CodeCopyRetainsBlankLinesAndMarkdownCharacters() => ParticleContainmentTests.RunSta(() =>
    {
        var view = new MarkdownView(new StyleSettings()) { Text = "```txt\n\n**原文**\n\n```" };
        var code = view.Document.Blocks.OfType<Section>().Single();
        var copy = (Button)code.Blocks.OfType<BlockUIContainer>().Single().Child;
        Assert.Equal("\n**原文**\n", copy.Tag);
        Assert.Contains("**原文**", new TextRange(code.ContentStart, code.ContentEnd).Text);
    });

    [Fact]
    public void ThemeUpdatePreservesDocumentSelectionAndPlainCommandOutput() => ParticleContainmentTests.RunSta(() =>
    {
        var style = new StyleSettings();
        var panel = new CliEntryPanel(style, new CliSettings(), CardPalette.FallbackForeground, 0);
        var plain = panel.AddText("**原始命令输出**", 1, false, 0, 0);
        var view = panel.AddMarkdown("## 回答\n\n**内容**");
        var document = view.Document;
        view.SelectAll();
        string selection = view.Selection.Text;
        style.FontSize += 3;
        style.Foreground = "#123456";
        panel.ApplyStyle(style, CardPalette.TryColor(style.Foreground, CardPalette.FallbackForeground), 0);
        Assert.Same(document, view.Document);
        Assert.Equal(selection, view.Selection.Text);
        Assert.Equal("**原始命令输出**", plain.Text);
        Assert.Equal(style.FontSize - 1, view.Document.FontSize);
    });
}
