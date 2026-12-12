using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MirrorpondHUD.Ui;

/// <summary>
/// C8 G0 边缘光玻璃：不抓屏、不加逐帧 CPU，只给卡片补“玻璃有边”的观感。
///
/// 三层都是纯装饰（IsHitTestVisible=false）：
/// · 1px 边缘：左上白 28% → 中段 8% → 右下黑 12%，跟随圆角；
/// · 顶部高光：顶部 35% 高度，白 14% → 透明；
/// · 底部内阴影：底部 25% 高度，透明 → 黑 10%。
///
/// 颜色故意不取主题令牌：这是光学高光/阴影，不是品牌色；取 Accent 会让黄色主题整圈发黄。
/// 画刷全部 Freeze，尺寸/圆角变化只改几何，不重建画刷。
/// </summary>
internal sealed class GlassEdgeLayer : Grid
{
    readonly Border _rim;
    readonly Border _top;
    readonly Border _bottom;

    public GlassEdgeLayer()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;

        _rim = new Border
        {
            IsHitTestVisible = false,
            BorderThickness = new Thickness(1),
            BorderBrush = BuildRimBrush(),
        };
        _top = new Border
        {
            IsHitTestVisible = false,
            Background = BuildTopBrush(),
        };
        _bottom = new Border
        {
            IsHitTestVisible = false,
            Background = BuildBottomBrush(),
        };

        Children.Add(_top);
        Children.Add(_bottom);
        Children.Add(_rim);
        Visibility = Visibility.Collapsed;
    }

    /// <summary>按卡片圆角/切角同步形状；切角卡片没有圆弧，边缘光退化为直角细边。</summary>
    public void Apply(bool enabled, string cornerStyle, double radiusDip)
    {
        if (!enabled)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        bool cut = string.Equals(cornerStyle, "Cut", StringComparison.OrdinalIgnoreCase);
        double radius = cut ? 0 : Math.Max(0, radiusDip);
        var all = new CornerRadius(radius);
        _rim.CornerRadius = all;
        _top.CornerRadius = new CornerRadius(radius, radius, 0, 0);
        _bottom.CornerRadius = new CornerRadius(0, 0, radius, radius);
    }

    static LinearGradientBrush BuildRimBrush()
    {
        // 左上迎光、右下背光：不是均匀描边，否则看起来像贴了一圈白胶带。
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x47, 0xFF, 0xFF, 0xFF), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x1F, 0x00, 0x00, 0x00), 1.0));
        brush.Freeze();
        return brush;
    }

    static LinearGradientBrush BuildTopBrush()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.35));
        brush.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
        brush.Freeze();
        return brush;
    }

    static LinearGradientBrush BuildBottomBrush()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        brush.GradientStops.Add(new GradientStop(Colors.Transparent, 0.0));
        brush.GradientStops.Add(new GradientStop(Colors.Transparent, 0.75));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x1A, 0x00, 0x00, 0x00), 1.0));
        brush.Freeze();
        return brush;
    }
}
