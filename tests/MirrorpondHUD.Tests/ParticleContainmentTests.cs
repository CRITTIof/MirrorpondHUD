using System;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MirrorpondHUD.Ui.Controls;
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
    public void MovingParticlesNeverPaintOutsideNewGlyphs() => RunSta(() =>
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
            Assert.True(outside == 0, $"外溢 {outside}；遮罩 {view.Clip?.Bounds}；参考 {glyphs.Bounds}；DPI {VisualTreeHelper.GetDpi(view).PixelsPerDip}");
        }
        finally { view.Reset(); }
    });
}
