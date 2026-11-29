using System;

namespace MirrorpondHUD.Core;

/// <summary>Markdown 的八类文字各自保存排版；颜色仍跟随主题令牌。</summary>
public sealed class MarkdownStyleSettings
{
    public MarkdownTextStyle Body = new() { FontSize = 14 };
    public MarkdownTextStyle Heading1 = new() { FontSize = 24, Bold = true };
    public MarkdownTextStyle Heading2 = new() { FontSize = 22, Bold = true };
    public MarkdownTextStyle Heading3 = new() { FontSize = 20, Bold = true };
    public MarkdownTextStyle Heading4 = new() { FontSize = 18, Bold = true };
    public MarkdownTextStyle Heading5 = new() { FontSize = 16, Bold = true };
    public MarkdownTextStyle Heading6 = new() { FontSize = 15, Bold = true };
    public MarkdownTextStyle Code = new() { FontSize = 14 };

    /// <summary>0 = 正文，1–6 = 对应标题，7 = 代码；设置页和渲染共用分类。</summary>
    public MarkdownTextStyle GetTextStyle(int index) => index switch
    {
        0 => Body,
        1 => Heading1,
        2 => Heading2,
        3 => Heading3,
        4 => Heading4,
        5 => Heading5,
        6 => Heading6,
        7 => Code,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public void Normalize()
    {
        Body ??= new() { FontSize = 14 };
        Heading1 ??= new() { FontSize = 24, Bold = true };
        Heading2 ??= new() { FontSize = 22, Bold = true };
        Heading3 ??= new() { FontSize = 20, Bold = true };
        Heading4 ??= new() { FontSize = 18, Bold = true };
        Heading5 ??= new() { FontSize = 16, Bold = true };
        Heading6 ??= new() { FontSize = 15, Bold = true };
        Code ??= new() { FontSize = 14 };
        for (int i = 0; i < 8; i++)
        {
            MarkdownTextStyle text = GetTextStyle(i);
            double size = Settings.Clamp(text.FontSize, 6, 96);
            double height = Settings.Clamp(text.LineHeight, 0, 160);
            if (size != text.FontSize || height != text.LineHeight)
                Log.Warn($"Markdown 第 {i} 类文字的字号或行高越界，已修正");
            text.FontSize = size;
            text.LineHeight = height;
            text.FontFamily = text.FontFamily?.Trim() ?? "";
        }
    }
}

/// <summary>空字体继承正文或全局字体；代码默认使用主题等宽字体；行高 0 为自动。</summary>
public sealed class MarkdownTextStyle
{
    public string FontFamily = "";
    public double FontSize = 14;
    public bool Bold;
    public double LineHeight;
}
