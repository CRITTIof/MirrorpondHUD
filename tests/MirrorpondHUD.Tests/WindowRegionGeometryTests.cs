using MirrorpondHUD.Ui;
using MirrorpondHUD.Core;
using System.Windows.Media;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class WindowRegionGeometryTests
{
    [Fact]
    public void NormalizesAppleCornerStyle()
    {
        Assert.Equal("Apple", Settings.NormalizeCornerStyle("Apple"));
        Assert.Equal("Apple", Settings.NormalizeCornerStyle("连续曲率"));
        Assert.Equal("Round", Settings.NormalizeCornerStyle("unknown"));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(24)]
    [InlineData(80)]
    public void AppleGeometryPreservesSuperellipseOutline(double radius)
    {
        Assert.False(CardShapeGeometry.IsApple("Round"));
        Assert.True(CardShapeGeometry.IsApple("Apple"));
        var size = new System.Windows.Size(200, 100);
        var round = CardShapeGeometry.Build(size, "Round", radius, false, null).GetFlattenedPathGeometry();
        var apple = CardShapeGeometry.Build(size, "Apple", radius, false, null).GetFlattenedPathGeometry();
        Assert.Single(apple.Figures);
        Assert.True(apple.Figures[0].IsClosed);
        Assert.True(apple.FillContains(new System.Windows.Point(100, 50)));

        // WPF 会把连续直线合并为 PolyLineSegment，Segments.Count 不是采样点数，更不能证明曲率。
        // 沿角的对角线，四次超椭圆在半径约 16% 处进入内部，普通圆角约 29% 才进入。
        // 20% 应只在 Apple 内，10% 应仍在两者外；同时验证四角对称和短边半径夹取。
        double effectiveRadius = System.Math.Min(radius, size.Height / 2);
        foreach (bool right in new[] { false, true })
        {
            foreach (bool bottom in new[] { false, true })
            {
                var inside = CornerPoint(size, effectiveRadius * 0.2, right, bottom);
                var outside = CornerPoint(size, effectiveRadius * 0.1, right, bottom);
                Assert.True(apple.FillContains(inside), $"Apple 圆角应包含 {inside}，半径={radius}");
                Assert.False(round.FillContains(inside), $"普通圆角不应包含 {inside}，半径={radius}");
                Assert.False(apple.FillContains(outside), $"Apple 圆角不应包含 {outside}，半径={radius}");
            }
        }
    }

    [Theory]
    [InlineData("Left")]
    [InlineData("Right")]
    [InlineData("Top")]
    [InlineData("Bottom")]
    [InlineData(null)]
    public void EdgeBarSideProducesClosedGeometryInEveryDirection(string side)
    {
        var size = new System.Windows.Size(200, 100);
        var geometry = CardShapeGeometry.Build(size, "Apple", 12, true, side).GetFlattenedPathGeometry();

        Assert.Single(geometry.Figures);
        Assert.True(geometry.Figures[0].IsClosed);
        Assert.True(geometry.FillContains(new System.Windows.Point(100, 50)));
    }

    static System.Windows.Point CornerPoint(System.Windows.Size size, double inset, bool right, bool bottom) =>
        new(right ? size.Width - inset : inset, bottom ? size.Height - inset : inset);

    [Fact]
    public void UsesPhysicalPixelsAndClampsCornerToShortSide()
    {
        bool created = WindowRegionGeometry.TryCreate(400, 240, 22, 1.5, 1.25, out var parameters);

        Assert.True(created);
        Assert.Equal(400, parameters.Width);
        Assert.Equal(240, parameters.Height);
        Assert.Equal(66, parameters.EllipseWidth);
        Assert.Equal(55, parameters.EllipseHeight);
    }

    [Fact]
    public void RejectsEmptyWindowBounds()
    {
        Assert.False(WindowRegionGeometry.TryCreate(0, 240, 22, 1, 1, out _));
        Assert.False(WindowRegionGeometry.TryCreate(400, 0, 22, 1, 1, out _));
    }
}
