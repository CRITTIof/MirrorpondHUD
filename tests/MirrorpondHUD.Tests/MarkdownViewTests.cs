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
        Assert.Equal(style.Markdown.Body.FontSize, view.Document.FontSize);
    });

    [Fact]
    public void IndependentTypographyUpdatesAllHeadingLevelsAndCodeWithoutRebuilding() => ParticleContainmentTests.RunSta(() =>
    {
        var style = new StyleSettings();
        var view = new MarkdownView(style) { Text = "正文\n\n# 一\n## 二\n### 三\n#### 四\n##### 五\n###### 六\n\n```cs\n代码\n```\n\n行内 `代码`" };
        view.SelectAll();
        string selected = view.Selection.Text;
        var document = view.Document;
        style.Markdown.Body.FontSize = 17;
        style.Markdown.Body.FontFamily = "Arial";
        for (int i = 1; i <= 6; i++)
        {
            style.Markdown.GetTextStyle(i).FontSize = 30 + i;
            style.Markdown.GetTextStyle(i).LineHeight = 50 + i;
            style.Markdown.GetTextStyle(i).Bold = false;
        }
        style.Markdown.Code.FontSize = 19;
        style.Markdown.Code.FontFamily = "Consolas";
        view.ApplyStyle(style);
        Assert.Same(document, view.Document);
        Assert.Equal(selected, view.Selection.Text);
        Assert.Equal(17, document.FontSize);
        var paragraphs = document.Blocks.OfType<Paragraph>().ToArray();
        for (int i = 1; i <= 6; i++)
        {
            Assert.Equal(30 + i, paragraphs[i].FontSize);
            Assert.Equal(50 + i, paragraphs[i].LineHeight);
            Assert.Equal(FontWeights.Normal, paragraphs[i].FontWeight);
            Assert.Equal("Arial", paragraphs[i].FontFamily.Source);
        }
        Assert.Equal(19, document.Blocks.OfType<Section>().Single().FontSize);
        Assert.Equal(19, paragraphs.Last().Inlines.OfType<Run>().Last().FontSize);
    });

    [Fact]
    public void MarkdownSettingsNormalizeNullObjectsAndRoundTripFields()
    {
        var settings = new Settings();
        settings.Style.Markdown.Heading2 = null;
        settings.Style.Markdown.Body.FontSize = double.NaN;
        settings.Style.Markdown.Code.LineHeight = double.PositiveInfinity;
        settings.Style.Markdown.Heading1.FontFamily = "  Arial  ";
        settings.Normalize();
        Assert.Equal(22, settings.Style.Markdown.Heading2.FontSize);
        Assert.Equal(6, settings.Style.Markdown.Body.FontSize);
        Assert.Equal(160, settings.Style.Markdown.Code.LineHeight);
        var copy = Json.Deserialize<Settings>(Json.Serialize(settings));
        Assert.Equal("Arial", copy.Style.Markdown.Heading1.FontFamily);
        Assert.True(copy.Style.Markdown.Heading1.Bold);
        settings.Style.Markdown = null;
        settings.Normalize();
        Assert.Equal(14, settings.Style.Markdown.Body.FontSize);
    }
}
