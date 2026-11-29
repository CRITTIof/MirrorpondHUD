using System;
using System.Globalization;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MirrorpondHUD.Ui.Controls;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class ParticleContainmentTests
{
    internal static void RunSta(Action action)
    {
        ExceptionDispatchInfo error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    [Fact]
    public void MovingParticlesCanTravelOutsideNewGlyphs() => RunSta(() =>
    {
        var view = new CardParticleText
        {
            TextFont = new FontFamily("Arial"), TextSize = 40,
            TextWeight = FontWeights.Normal, ParticleSize = 4, ParticleCount = 1600
        };
        TextOptions.SetTextFormattingMode(view, TextFormattingMode.Display);
        view.Measure(new Size(240, 70));
        view.Arrange(new Rect(0, 0, 240, 70));
        Assert.Equal(ParticlePlayResult.Primed, view.Play("OOOO", Colors.White));
        Assert.Equal(ParticlePlayResult.Animated, view.Play("HHHH", Colors.White));
        view.UpdateLayout();
        try
        {
            var bitmap = new RenderTargetBitmap(240, 70, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var pixels = new byte[240 * 70 * 4];
            bitmap.CopyPixels(pixels, 240 * 4, 0);
            var text = new FormattedText("HHHH", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(view.TextFont, FontStyles.Normal, view.TextWeight, FontStretches.Normal),
                40, Brushes.White, null, TextFormattingMode.Display,
                VisualTreeHelper.GetDpi(view).PixelsPerDip) { MaxTextWidth = 240 };
            Geometry glyphs = text.BuildGeometry(new Point());
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen()) dc.DrawGeometry(Brushes.White, null, glyphs);
            var mask = new RenderTargetBitmap(240, 70, 96, 96, PixelFormats.Pbgra32);
            mask.Render(visual);
            var ink = new byte[pixels.Length];
            mask.CopyPixels(ink, 240 * 4, 0);
            int visible = 0;
            int outside = 0;
            for (int y = 0; y < 70; y++)
                for (int x = 0; x < 240; x++)
                {
                    if (pixels[(y * 240 + x) * 4 + 3] < 128) continue;
                    visible++;
                    // 抗锯齿边缘按实际字形覆盖率判断，不能把半覆盖像素误算成外溢。
                    int alpha = (y * 240 + x) * 4 + 3;
                    if (pixels[alpha] > ink[alpha] + 2) outside++;
                }
            Assert.True(visible > 0);
            Assert.True(outside > 0, "换句时应保留旧位置，允许粒子穿过字形外的空白");
        }
        finally { view.Reset(); }
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void EveryTargetIsInsideGlyphFill(double scale) => RunSta(() =>
    {
        var sampler = new ParticleTextSampler();
        foreach (string value in new[] { "O细文字i", "HHHH", "W.," })
        {
            Assert.True(sampler.TrySample(value, new FontFamily("Arial"), 19, FontWeights.Normal,
                240, new DpiScale(scale, scale), 1600, new Random(7), out var targets));
            Assert.All(targets, point => Assert.True(sampler.InkGeometry.FillContains(point, 0.001, ToleranceType.Absolute),
                $"目标点 {point} 不在 {value} 的字形内部"));
        }
    });

    [Fact]
    public void MixedTextTargetsRespectGlyphsAndRegionOffset() => RunSta(() =>
    {
        var canvas = new TextCanvas { FontFamily = new FontFamily("Arial"), FontSize = 24, Text = "OOOO HHHH" };
        canvas.Measure(new Size(300, 80));
        canvas.Arrange(new Rect(0, 0, 300, 80));
        var layer = new ParticleTextLayer();
        var build = typeof(ParticleTextLayer).GetMethod("BuildTargets", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (bool outline in new[] { false, true })
        {
            object[] args = { canvas, 300d, 80d, 800, outline, new HashSet<int> { 5, 6, 7, 8 }, null };
            Assert.True((bool)build.Invoke(layer, args));
            var targets = (List<Point>)args[6];
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
                canvas.DrawForParticles(dc, null);
            Assert.NotEmpty(targets);
            Assert.All(targets, point => Assert.True(point.X > 40));
            Assert.All(targets, point => Assert.True(ParticleTextSampler.ContainsInk(visual.Drawing, point)));
            Assert.Null(layer.OpacityMask);
        }
    });

    [Fact]
    public void InkTestExcludesHolesAndRespectsTransformsAndClip() => RunSta(() =>
    {
        var geometry = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, 20, 20)),
            new RectangleGeometry(new Rect(5, 5, 10, 10)), GeometryCombineMode.Exclude, null);
        var group = new DrawingGroup { Transform = new TranslateTransform(50, 10),
            ClipGeometry = new RectangleGeometry(new Rect(0, 0, 10, 20)) };
        group.Children.Add(new GeometryDrawing(Brushes.White, null, geometry));
        Assert.True(ParticleTextSampler.ContainsInk(group, new Point(52, 12)));
        Assert.False(ParticleTextSampler.ContainsInk(group, new Point(60, 20)));
        Assert.False(ParticleTextSampler.ContainsInk(group, new Point(68, 12)));
        Assert.False(ParticleTextSampler.ContainsInk(group, new Point(30, 12)));
    });
}
