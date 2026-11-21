using System.Windows.Media;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 颜色文本归一化：设置页的颜色输入框有两种语义 ——
/// 普通输入框允许 8 位带 alpha（<see cref="ColorTextMode.Flexible"/>），
/// 而「只改 RGB」的紧凑输入只接受 6 位（<see cref="ColorTextMode.StrictRgb"/>）。
/// 两条规则都收敛到 <see cref="CardPalette.TryNormalizeColorText"/>，避免各界面各写一套。
/// </summary>
public sealed class ColorTextTests
{
    [Theory]
    [InlineData("F5F5F0", ColorTextMode.Flexible, "#F5F5F0")]
    [InlineData("f5f5f0", ColorTextMode.Flexible, "#F5F5F0")]
    [InlineData("80F5F5F0", ColorTextMode.Flexible, "#80F5F5F0")]
    [InlineData("F5F5F0", ColorTextMode.StrictRgb, "#F5F5F0")]
    [InlineData("#80F5F5F0", ColorTextMode.StrictRgb, null)]
    // 严格模式拒绝 8 位是无条件的：省略 # 的 80F5F5F0 也不能被当成合法 6 位输入。
    [InlineData("80F5F5F0", ColorTextMode.StrictRgb, null)]
    [InlineData("xyz", ColorTextMode.Flexible, null)]
    public void NormalizesOrRejects(string input, ColorTextMode mode, string expected)
    {
        bool ok = CardPalette.TryNormalizeColorText(input, mode, out string normalized);
        Assert.Equal(expected is not null, ok);
        if (ok) Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("#F5F5F0", ColorTextMode.StrictRgb, "#F5F5F0")]   // 带 # 的 6 位，严格模式照样接受
    [InlineData(" F5F5F0 ", ColorTextMode.Flexible, "#F5F5F0")]   // 首尾空白先裁掉
    [InlineData("F5F5F", ColorTextMode.Flexible, null)]           // 5 位既不是 RGB 也不是 ARGB
    [InlineData("F5F5F0F", ColorTextMode.Flexible, null)]         // 7 位同理
    [InlineData("GGGGGG", ColorTextMode.Flexible, null)]          // 6 位但非十六进制
    [InlineData("", ColorTextMode.Flexible, null)]
    [InlineData(null, ColorTextMode.StrictRgb, null)]
    public void NormalizesEdgeCases(string input, ColorTextMode mode, string expected)
    {
        bool ok = CardPalette.TryNormalizeColorText(input, mode, out string normalized);
        Assert.Equal(expected is not null, ok);
        if (ok) Assert.Equal(expected, normalized);
    }

    [Fact]
    public void ParsesColorWithAndWithoutAlpha()
    {
        Assert.True(CardPalette.TryParseColorText("80F5F5F0", ColorTextMode.Flexible, out Color withAlpha));
        Assert.Equal(Color.FromArgb(0x80, 0xF5, 0xF5, 0xF0), withAlpha);

        Assert.True(CardPalette.TryParseColorText("F5F5F0", ColorTextMode.StrictRgb, out Color opaque));
        Assert.Equal(Color.FromArgb(0xFF, 0xF5, 0xF5, 0xF0), opaque);

        Assert.False(CardPalette.TryParseColorText("#80F5F5F0", ColorTextMode.StrictRgb, out _));
    }

    [Fact]
    public void LegacyOverloadStaysFlexible()
    {
        Assert.True(CardPalette.TryParseColorText("80F5F5F0", out Color color));
        Assert.Equal(Color.FromArgb(0x80, 0xF5, 0xF5, 0xF0), color);
    }
}
