using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 直接拖动卡片（不经过设置页的位置编辑）时的局部网格光晕：只在卡片本体外扩 3 格内显示，
/// 离卡片越远越淡。窗口本身只有「卡片 + 6 格」大小，径向遮罩也只作用在这块局部元素上，
/// 避免 4K 下给整屏网格套 OpacityMask 导致每帧重新合成整屏（J3 实测 57–110ms）。
/// </summary>
internal sealed class GridHaloWindow : Window
{
    readonly GridHaloCanvas _canvas = new();
    readonly ScreenInfo _screen;
    bool _hiding;

    internal GridHaloWindow(ScreenInfo screen, StyleSettings style)
    {
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        Width = 1;
        Height = 1;
        Content = _canvas;

        ApplyStyle(style);
        SourceInitialized += OnSourceInitialized;
    }

    internal string Device => _screen.DeviceName ?? "";

    internal bool Matches(ScreenInfo screen) => screen is not null
        && string.Equals(Device, screen.DeviceName ?? "", StringComparison.Ordinal)
        && _screen.WorkLeft == screen.WorkLeft
        && _screen.WorkTop == screen.WorkTop
        && _screen.WorkWidth == screen.WorkWidth
        && _screen.WorkHeight == screen.WorkHeight
        && Math.Abs(_screen.ScaleX - screen.ScaleX) < 0.0001;

    internal void ApplyStyle(StyleSettings style)
    {
        ThemeTokens tokens = ThemeResolver.Resolve(style);
        _canvas.ActiveColor = ThemeResolver.WithAlpha(tokens.Muted, 1.0);
        _canvas.LineThicknessDip = 1.0 / FreeLayoutModel.ScaleOf(_screen.ScaleX);
    }

    void OnSourceInitialized(object sender, EventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        if (!Native.SetExStyle(handle, Native.GetExStyle(handle) | Native.WsExTransparent
                               | Native.WsExNoActivate | Native.WsExToolWindow))
        {
            Log.Warn("网格光晕穿透设置失败");
        }
    }

    /// <summary>
    /// 更新光晕位置、裁剪与渐变。halo/body 都是目标屏工作区内的 DIP 坐标；
    /// 几何只随尺寸变化重建，拖动时仅移动窗口和改 Transform。
    /// </summary>
    internal void Update(Rect halo, Rect body, double step, double opacity)
    {
        double scaleX = FreeLayoutModel.ScaleOf(_screen.ScaleX);
        double scaleY = FreeLayoutModel.ScaleOf(_screen.ScaleY);

        Width = Math.Max(1, halo.Width);
        Height = Math.Max(1, halo.Height);
        _canvas.SetLayout(halo, body, step);
        _canvas.Opacity = opacity;

        if (!IsVisible)
        {
            Opacity = 0;
            Show();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else if (_hiding)
        {
            _hiding = false;
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        }

        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        int x = _screen.WorkLeft + (int)Math.Round(halo.X * scaleX);
        int y = _screen.WorkTop + (int)Math.Round(halo.Y * scaleY);
        int cx = Math.Max(1, (int)Math.Round(halo.Width * scaleX));
        int cy = Math.Max(1, (int)Math.Round(halo.Height * scaleY));
        if (!Native.SetWindowPos(handle, Native.HwndTopmost, x, y, cx, cy, Native.SwpNoActivate))
            Log.Warn("网格光晕定位失败");
    }

    /// <summary>拖动结束后淡出；下一次拖动会在窗口仍可见时取消淡出。</summary>
    internal void HideSoft()
    {
        if (!IsVisible)
        {
            Hide();
            return;
        }
        if (_hiding) return;
        _hiding = true;

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fade.Completed += (sender, e) =>
        {
            if (_hiding) Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    internal void HideNow()
    {
        _hiding = false;
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (IsVisible) Hide();
    }
}

/// <summary>
/// 局部网格绘制：静态几何按格宽构建一次，拖动时用取模平移对齐全局网格；
/// 裁剪排除卡片本体，径向遮罩让越靠近卡片的线越清楚。
/// </summary>
internal sealed class GridHaloCanvas : FrameworkElement
{
    Geometry _lines;
    Geometry _dots;
    Pen _linePen;
    Brush _dotBrush;
    double _entryStep = -1;
    double _entryWidth = -1;
    double _entryHeight = -1;
    readonly TranslateTransform _translate = new();

    internal Color ActiveColor;
    internal double LineThicknessDip = 1.0;

    internal GridHaloCanvas()
    {
        RenderTransform = _translate;
    }

    internal void SetLayout(Rect halo, Rect body, double step)
    {
        if (step <= 0.5 || halo.Width < 1 || halo.Height < 1) return;

        // 网格几何按「窗口尺寸 + 1 格」构建，平移量取工作区原点的模，线就永远落在全局格线上。
        double width = Math.Ceiling(halo.Width / step) * step + step * 2;
        double height = Math.Ceiling(halo.Height / step) * step + step * 2;
        if (_lines is null || Math.Abs(_entryStep - step) > 0.001
            || _entryWidth < width - 0.5 || _entryHeight < height - 0.5)
        {
            int columns = Math.Max(1, (int)Math.Ceiling(width / step));
            int rows = Math.Max(1, (int)Math.Ceiling(height / step));
            var metrics = new FreeLayoutModel.GridMetrics(0, 0, step, columns, rows, 0, 0);
            GridGeometryCache.Entry entry = GridGeometryCache.Build(metrics, "光晕");
            _lines = entry.Lines;
            _dots = entry.Dots;
            _entryStep = step;
            _entryWidth = width;
            _entryHeight = height;
        }

        _translate.X = -Mod(halo.X, step);
        _translate.Y = -Mod(halo.Y, step);

        double bodyX = body.X - halo.X;
        double bodyY = body.Y - halo.Y;
        var haloRect = new RectangleGeometry(new Rect(0, 0, halo.Width, halo.Height));
        var bodyRect = new RectangleGeometry(new Rect(bodyX, bodyY, Math.Max(0, body.Width), Math.Max(0, body.Height)));
        var clip = new CombinedGeometry(GeometryCombineMode.Exclude, haloRect, bodyRect);
        clip.Freeze();
        Clip = clip;

        double centerX = bodyX + body.Width / 2;
        double centerY = bodyY + body.Height / 2;
        var mask = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(centerX, centerY),
            GradientOrigin = new Point(centerX, centerY),
            RadiusX = Math.Max(1, halo.Width / 2),
            RadiusY = Math.Max(1, halo.Height / 2),
            SpreadMethod = GradientSpreadMethod.Pad
        };
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.0));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(225, 255, 255, 255), 0.55));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(90, 255, 255, 255), 0.82));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
        mask.Freeze();
        OpacityMask = mask;
        InvalidateVisual();
    }

    static double Mod(double value, double step)
    {
        double remainder = value % step;
        return remainder < 0 ? remainder + step : remainder;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_lines is null) return;

        if (_linePen is null || _linePen.Brush is null)
        {
            var lineBrush = new SolidColorBrush(Color.FromArgb(255, ActiveColor.R, ActiveColor.G, ActiveColor.B));
            lineBrush.Freeze();
            _linePen = new Pen(lineBrush, Math.Max(0.4, LineThicknessDip));
            _linePen.Freeze();
            var dotBrush = new SolidColorBrush(Color.FromArgb(200, ActiveColor.R, ActiveColor.G, ActiveColor.B));
            dotBrush.Freeze();
            _dotBrush = dotBrush;
        }

        drawingContext.DrawGeometry(null, _linePen, _lines);
        drawingContext.DrawGeometry(_dotBrush, null, _dots);
    }
}
