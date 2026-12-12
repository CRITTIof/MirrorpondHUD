using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// C6.2 网格层几何缓存：一次构建 <see cref="StreamGeometry"/> 并 Freeze，
/// 之后每帧只换 Transform / OpacityMask / 高亮矩形，绝不重建几何（设计 §8.4）。
/// 线在交点两侧各留 <see cref="Gap"/>，交点画 <see cref="DotRadius"/> 半径的点。
/// </summary>
internal static class GridGeometryCache
{
    internal const double Gap = 3.0;
    // 设计 §8.3 规定交点半径 1 DIP；八边形顶点落在该半径上，视觉直径约 2 DIP。
    internal const double DotRadius = 1.0;

    /// <summary>4K 160 格构建超过这个预算就把交点降级为每 5 格一个（O4）。</summary>
    internal const double BuildBudgetMs = 8.0;

    internal const int DenseDotStride = 5;

    internal sealed class Entry
    {
        public Geometry Lines;
        public Geometry Dots;
        public double BuildMs;
        public bool DotsDegraded;
        public double Step;
        public int Columns;
        public int Rows;
    }

    internal static Entry Build(FreeLayoutModel.GridMetrics metrics, string screenName)
    {
        var watch = Stopwatch.StartNew();
        var lines = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (StreamGeometryContext context = lines.Open())
        {
            double width = metrics.Columns * metrics.Step;
            double height = metrics.Rows * metrics.Step;
            for (int column = 0; column <= metrics.Columns; column++)
            {
                double x = column * metrics.Step;
                AppendBrokenLine(context, true, x, height, metrics.Rows, metrics.Step);
            }
            for (int row = 0; row <= metrics.Rows; row++)
            {
                double y = row * metrics.Step;
                AppendBrokenLine(context, false, y, width, metrics.Columns, metrics.Step);
            }
        }
        lines.Freeze();

        Entry entry = new()
        {
            Lines = lines,
            Step = metrics.Step,
            Columns = metrics.Columns,
            Rows = metrics.Rows
        };

        entry.Dots = BuildDots(metrics, 1);
        watch.Stop();
        entry.BuildMs = watch.Elapsed.TotalMilliseconds;

        if (entry.BuildMs > BuildBudgetMs)
        {
            entry.Dots = BuildDots(metrics, DenseDotStride);
            entry.DotsDegraded = true;
            Log.Warn($"网格构建耗时 {entry.BuildMs:0.0}ms 超过 {BuildBudgetMs:0}ms 预算，"
                     + $"交点已降级为每 {DenseDotStride} 格（{screenName} {metrics.Columns}×{metrics.Rows}）");
        }
        return entry;
    }

    /// <summary>竖线（<paramref name="vertical"/>=true）在每一行交点两侧断开，留出 gap。</summary>
    static void AppendBrokenLine(StreamGeometryContext context, bool vertical, double fixedCoordinate,
                                 double length, int crossings, double step)
    {
        double edge = Gap / 2.0;
        if (crossings <= 0)
        {
            AppendSegment(context, vertical, fixedCoordinate, 0, length);
            return;
        }

        double start = 0;
        for (int index = 0; index <= crossings; index++)
        {
            double crossing = index * step;
            double end = Math.Max(start, crossing - edge);
            if (end > start) AppendSegment(context, vertical, fixedCoordinate, start, end);
            start = Math.Min(length, crossing + edge);
        }
        if (start < length) AppendSegment(context, vertical, fixedCoordinate, start, length);
    }

    static void AppendSegment(StreamGeometryContext context, bool vertical, double fixedCoordinate,
                              double from, double to)
    {
        if (to - from < 0.01) return;
        if (vertical)
        {
            context.BeginFigure(new Point(fixedCoordinate, from), false, false);
            context.LineTo(new Point(fixedCoordinate, to), true, false);
        }
        else
        {
            context.BeginFigure(new Point(from, fixedCoordinate), false, false);
            context.LineTo(new Point(to, fixedCoordinate), true, false);
        }
    }

    /// <summary>交点用小八边形画，比上千个 EllipseGeometry 便宜，1 DIP 下肉眼看仍是圆点。</summary>
    static Geometry BuildDots(FreeLayoutModel.GridMetrics metrics, int stride)
    {
        var dots = new StreamGeometry();
        using (StreamGeometryContext context = dots.Open())
        {
            for (int row = 0; row <= metrics.Rows; row += stride)
            {
                for (int column = 0; column <= metrics.Columns; column += stride)
                {
                    double cx = column * metrics.Step;
                    double cy = row * metrics.Step;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        double angle = Math.PI * 2 * corner / 8.0;
                        var point = new Point(cx + Math.Cos(angle) * DotRadius, cy + Math.Sin(angle) * DotRadius);
                        if (corner == 0) context.BeginFigure(point, true, true);
                        else context.LineTo(point, true, false);
                    }
                }
            }
        }
        dots.Freeze();
        return dots;
    }
}

/// <summary>
/// 单屏网格窗口：穿透、不激活、Topmost，尺寸等于该屏工作区物理像素。
/// 只负责画；显隐 / 密度 / 高亮由 <see cref="GridLayerHost"/> 驱动。
/// </summary>
internal sealed class GridLayerWindow : Window
{
    readonly ScreenInfo _screen;
    readonly GridCanvas _canvas = new();
    readonly GridHighlightCanvas _highlightCanvas = new();
    RectangleGeometry _followClip;
    double _lastOpacity = -1;
    GridGeometryCache.Entry _entry;
    string _entryKey = "";
    Color _lineColor;
    Color _highlightColor;

    internal GridLayerWindow(ScreenInfo screen, StyleSettings style)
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

        double scaleX = FreeLayoutModel.ScaleOf(screen.ScaleX);
        double scaleY = FreeLayoutModel.ScaleOf(screen.ScaleY);
        Width = Math.Max(1, screen.WorkWidth / scaleX);
        Height = Math.Max(1, screen.WorkHeight / scaleY);
        var layer = new Grid();
        layer.Children.Add(_canvas);
        layer.Children.Add(_highlightCanvas);
        Content = layer;

        ThemeTokens tokens = ThemeResolver.Resolve(style);
        _lineColor = ThemeResolver.WithAlpha(tokens.Muted, 1.0);
        _highlightColor = ThemeResolver.WithAlpha(tokens.Accent, 0.9);
        _canvas.ActiveColor = _lineColor;
        // 设计 §8.3：线宽固定 1 物理 px，不能在 150% 屏画成 1.5 DIP 的灰带。
        _canvas.LineThicknessDip = 1.0 / scaleX;
        _highlightCanvas.ActiveColor = _lineColor;
        _highlightCanvas.DangerColor = ThemeResolver.WithAlpha(tokens.Danger, 0.9);

        SourceInitialized += OnSourceInitialized;
    }

    internal string Device => _screen.DeviceName ?? "";

    internal ScreenInfo Screen => _screen;

    void OnSourceInitialized(object sender, EventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        if (!Native.SetExStyle(handle, Native.GetExStyle(handle) | Native.WsExTransparent
                               | Native.WsExNoActivate | Native.WsExToolWindow))
        {
            Log.Warn("网格层穿透设置失败");
        }

        if (!Native.SetWindowPos(handle, IntPtr.Zero, _screen.WorkLeft, _screen.WorkTop,
                                 _screen.WorkWidth, _screen.WorkHeight,
                                 Native.SwpNoZorder | Native.SwpNoActivate))
        {
            Log.Warn("网格层定位失败");
        }
    }

    internal void ShowLayer()
    {
        if (!IsVisible) Show();
        if (!IsVisible) return;
        // Show 之后 Topmost 可能被宿主其它置顶窗压住，重新抬一次（不激活）。
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            Native.SetWindowPos(handle, Native.HwndTopmost, 0, 0, 0, 0,
                                Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate);
        }
    }

    internal void HideLayer()
    {
        if (IsVisible) Hide();
    }

    /// <summary>
    /// 网格度量换算到窗口 DIP 坐标：Step 是物理像素（吸附用），但网格窗口按 DIP 布局，
    /// 150% 下必须除以缩放，否则线距与吸附落点差 1.5 倍（线与卡片永远对不上）。
    /// </summary>
    internal static FreeLayoutModel.GridMetrics MetricsDip(ScreenInfo screen, string density)
    {
        if (screen is null) return default;
        double scaleX = FreeLayoutModel.ScaleOf(screen.ScaleX);
        double scaleY = FreeLayoutModel.ScaleOf(screen.ScaleY);
        int columns = string.Equals(Settings.NormalizeGridDensity(density), Settings.GridDensityDense,
            StringComparison.Ordinal) ? 160 : 80;
        double widthDip = Math.Max(1, screen.WorkWidth / scaleX);
        double heightDip = Math.Max(1, screen.WorkHeight / scaleY);
        double step = Math.Max(1, widthDip / columns);
        int rows = Math.Max(1, (int)Math.Floor(heightDip / step));
        return new FreeLayoutModel.GridMetrics(0, 0, step, columns, rows, 0, 0);
    }

    /// <summary>按当前密度 / 主题重建几何（只在缓存键变化时真正重建）。</summary>
    internal void RefreshGeometry(Settings settings, double opacity)
    {
        OverlaySettings overlay = settings.Overlay;
        FreeLayoutModel.GridMetrics metrics = MetricsDip(_screen, overlay.GridDensity);

        string key = $"{overlay.GridDensity}|{_screen.WorkWidth}x{_screen.WorkHeight}@{_screen.ScaleX:0.###}"
                     + $"|{settings.Style.Foreground}|{settings.Style.Background}";
        if (_entry is null || !string.Equals(key, _entryKey, StringComparison.Ordinal))
        {
            _entry = GridGeometryCache.Build(metrics, _screen.DeviceName ?? "?");
            _entryKey = key;
            _canvas.SetGeometry(_entry.Lines, _entry.Dots);
            Log.Info($"网格几何构建：{metrics.Columns}×{metrics.Rows} 格，step={metrics.Step:0.###} DIP，"
                     + $"{_entry.BuildMs:0.0}ms，交点降级={(_entry.DotsDegraded ? "是" : "否")}（{_screen.DeviceName}）");
        }

        // 密度 / 主题没变时不要无谓地重绘画布：拖动每一帧都走 RefreshGeometry，
        // 4K 下整屏几何重绘正是此前 p95 300ms+ 的主因。
        if (Math.Abs(_lastOpacity - opacity) > 0.001)
        {
            _lastOpacity = opacity;
            _canvas.Opacity = opacity;
        }
    }

    internal void SetHighlight(Rect? rect, bool valid)
    {
        _highlightCanvas.Highlight = rect;
        _highlightCanvas.HighlightValid = valid;
        _highlightCanvas.InvalidateVisual();
    }

    /// <summary>
    /// 跟随卡片：把静态网格裁到被拖卡片本体外扩 3 格的范围，边界内全不透明。
    /// 用矩形 Clip 而不是径向 OpacityMask，避免 4K 下每帧重新合成整屏。
    /// </summary>
    internal void SetFollow(Rect? bodyRectDip, double step)
    {
        if (bodyRectDip is null || step <= 0.5)
        {
            if (_canvas.Clip is not null) _canvas.Clip = null;
            return;
        }

        Rect rect = bodyRectDip.Value;
        double pad = step * 3;
        var clip = new Rect(rect.X - pad, rect.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2);
        // 用矩形裁剪代替全屏径向 OpacityMask：4K 下给整块画布套遮罩会让 WPF
        // 每帧重新合成整屏（实测帧间隔 57–110ms），裁剪只影响一块局部区域。
        if (_followClip is null)
        {
            _followClip = new RectangleGeometry(clip);
            _canvas.Clip = _followClip;
        }
        else
        {
            _followClip.Rect = clip;
        }
    }

}

/// <summary>网格层画布：静态几何 + 跟随遮罩 + 候选落点高亮。</summary>
internal sealed class GridCanvas : FrameworkElement
{
    Geometry _lines;
    Geometry _dots;
    Pen _linePen;
    Brush _dotBrush;

    internal Color ActiveColor;

    /// <summary>网格线宽（DIP）。由屏缩放反算，保证物理像素恒为 1。</summary>
    internal double LineThicknessDip = 1.0;

    internal void SetGeometry(Geometry lines, Geometry dots)
    {
        _lines = lines;
        _dots = dots;
        InvalidateVisual();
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

/// <summary>
/// 候选落点高亮单独一层：只让这一层失效重绘，静态网格的 4K 几何不会被带着重画。
/// </summary>
internal sealed class GridHighlightCanvas : FrameworkElement
{
    internal Color ActiveColor;
    internal Color DangerColor;
    internal Rect? Highlight;
    internal bool HighlightValid = true;

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Highlight is not Rect highlight || highlight.Width < 1 || highlight.Height < 1) return;

        Color color = HighlightValid ? ActiveColor : DangerColor;
        var brush = new SolidColorBrush(Color.FromArgb(36, color.R, color.G, color.B));
        brush.Freeze();
        var pen = new Pen(new SolidColorBrush(color), 1.5);
        pen.Freeze();
        drawingContext.DrawRectangle(brush, pen, highlight);
    }
}

/// <summary>
/// 网格层生命周期：每屏一窗，只在布局编辑态且 GridDisplay != off 时显示；
/// 退出编辑隐藏并保留窗口 / 几何缓存（再次进入不重建）；屏签名变化时重建。
/// </summary>
internal sealed class GridLayerHost : IDisposable
{
    readonly Dictionary<string, GridLayerWindow> _windows = new(StringComparer.Ordinal);
    readonly FreeLayoutHost _host;
    GridHaloWindow _halo;
    CardSlot _dragSlot;
    bool _editing;
    bool _dragging;
    bool _disposed;
    string _signature = "";

    internal GridLayerHost(FreeLayoutHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    internal void BeginEdit(Settings settings)
    {
        _dragging = false;
        _dragSlot = null;
        HideHalo(false);
        _editing = true;
        Sync(settings, null);
    }

    internal void EndEdit()
    {
        _editing = false;
        _dragging = false;
        _dragSlot = null;
        HideAll(false);
    }

    /// <summary>设置变化（密度 / 显示模式 / 主题）后刷新；非拖动 / 非编辑态不创建窗口。</summary>
    internal void Refresh(Settings settings)
    {
        if (!_editing && !_dragging) return;
        Sync(settings, _dragSlot);
    }

    /// <summary>
    /// 拖动中每帧调用。位置编辑态显示全屏网格；普通直接拖动按 GridDisplay
    /// 显示局部光晕（follow）或全屏（full）。要求很便宜（不重建几何）。
    /// </summary>
    internal void TrackDrag(CardSlot slot, Settings settings)
    {
        if (_disposed) return;
        _dragging = true;
        _dragSlot = slot;
        Sync(settings, slot);
    }

    internal void ClearDrag(Settings settings)
    {
        _dragging = false;
        _dragSlot = null;
        if (_editing) Sync(settings, null);
        else HideAll(true);
    }

    void Sync(Settings settings, CardSlot dragged)
    {
        if (_disposed || settings is null) return;
        OverlaySettings overlay = settings.Overlay;
        string mode = Settings.NormalizeGridDisplay(overlay.GridDisplay);
        bool off = string.Equals(mode, Settings.GridDisplayOff, StringComparison.Ordinal);
        bool dragging = _dragging && dragged?.Window is not null && dragged.Shown;
        if (off || (!_editing && !dragging))
        {
            HideAll(false);
            return;
        }

        // 位置编辑态一律全屏：编辑是「对齐画布」，跟随范围只用于日常直接拖动。
        bool fullScreen = _editing || string.Equals(mode, Settings.GridDisplayFull, StringComparison.Ordinal);
        if (!fullScreen)
        {
            ShowHalo(settings, dragged);
            return;
        }

        HideHalo(false);
        EnsureFullWindows(settings, mode, overlay);

        string draggedDevice = "";
        Rect? highlight = null;
        bool highlightValid = true;
        if (dragging)
        {
            // 候选落点与合法性都复用落位（CommitFreePlacement）的同一套尺寸 / 间距口径。
            if (_host.TryPreviewSnap(dragged, settings, out int x, out int y, out int width, out int height,
                    out ScreenInfo candidateScreen, out bool valid))
            {
                highlightValid = valid;
                if (candidateScreen is not null)
                {
                    draggedDevice = candidateScreen.DeviceName ?? "";
                    double scaleX = FreeLayoutModel.ScaleOf(candidateScreen.ScaleX);
                    double scaleY = FreeLayoutModel.ScaleOf(candidateScreen.ScaleY);
                    highlight = new Rect((x - candidateScreen.WorkLeft) / scaleX,
                        (y - candidateScreen.WorkTop) / scaleY, width / scaleX, height / scaleY);
                }
            }
        }

        foreach (GridLayerWindow window in _windows.Values)
        {
            ScreenInfo screen = window.Screen;
            string device = screen.DeviceName ?? "";
            window.RefreshGeometry(settings, 0.18);
            window.ShowLayer();
            // 编辑态与直接拖动的全屏模式都显示整块工作区，不再切局部裁剪。
            window.SetFollow(null, GridLayerWindow.MetricsDip(screen, overlay.GridDensity).Step);
            // 高亮只画在候选落点所在屏，其他屏坐标口径不同，画上去就是错位的框。
            bool onDraggedScreen = !dragging || string.Equals(device, draggedDevice, StringComparison.Ordinal);
            window.SetHighlight(onDraggedScreen ? highlight : null, highlightValid);
        }
    }

    void EnsureFullWindows(Settings settings, string mode, OverlaySettings overlay)
    {
        IList<ScreenInfo> screens = ScreenGeometry.All;
        var signature = new System.Text.StringBuilder(mode).Append('|').Append(overlay.GridDensity);
        foreach (ScreenInfo screen in screens)
        {
            signature.Append('|').Append(screen.DeviceName).Append(':')
                     .Append(screen.WorkLeft).Append(',').Append(screen.WorkTop).Append(',')
                     .Append(screen.WorkWidth).Append(',').Append(screen.WorkHeight).Append('@')
                     .Append(screen.ScaleX.ToString("0.###"));
        }

        string text = signature.ToString();
        if (string.Equals(text, _signature, StringComparison.Ordinal)) return;
        _signature = text;

        var alive = new HashSet<string>(StringComparer.Ordinal);
        foreach (ScreenInfo screen in screens)
        {
            string device = screen.DeviceName ?? "";
            alive.Add(device);
            if (!_windows.ContainsKey(device))
                _windows[device] = new GridLayerWindow(screen, settings.Style);
        }

        var stale = new List<string>();
        foreach (string device in _windows.Keys)
        {
            if (!alive.Contains(device)) stale.Add(device);
        }
        foreach (string device in stale)
        {
            _windows[device].Close();
            _windows.Remove(device);
        }
    }

    /// <summary>
    /// 普通直接拖动的局部光晕：卡片本体外扩 3 格，径向遮罩近亮远淡。
    /// 尺寸与位置每帧更新，但几何只在光晕尺寸变化时重建。
    /// </summary>
    void ShowHalo(Settings settings, CardSlot dragged)
    {
        if (dragged?.Window is null || !dragged.Shown
            || !_host.TryGetLiveBodyRect(dragged, out Rect bodyRect, out ScreenInfo screen)
            || screen is null)
        {
            HideHalo(true);
            return;
        }

        double scaleX = FreeLayoutModel.ScaleOf(screen.ScaleX);
        double scaleY = FreeLayoutModel.ScaleOf(screen.ScaleY);
        var body = new Rect((bodyRect.X - screen.WorkLeft) / scaleX,
            (bodyRect.Y - screen.WorkTop) / scaleY,
            bodyRect.Width / scaleX, bodyRect.Height / scaleY);
        double step = GridLayerWindow.MetricsDip(screen, settings.Overlay.GridDensity).Step;
        double pad = step * 3;
        var work = new Rect(0, 0, Math.Max(1, screen.WorkWidth / scaleX), Math.Max(1, screen.WorkHeight / scaleY));
        Rect halo = Rect.Intersect(new Rect(body.X - pad, body.Y - pad,
            body.Width + pad * 2, body.Height + pad * 2), work);
        if (halo.Width < step * 2 || halo.Height < step * 2)
        {
            HideHalo(true);
            return;
        }

        if (_halo is null || !_halo.Matches(screen))
        {
            _halo?.Close();
            _halo = new GridHaloWindow(screen, settings.Style);
        }
        else
        {
            _halo.ApplyStyle(settings.Style);
        }
        _halo.Update(halo, body, step, 1.0);
    }

    void HideFull()
    {
        foreach (GridLayerWindow window in _windows.Values) window.HideLayer();
    }

    void HideHalo(bool soft)
    {
        if (_halo is null) return;
        if (soft) _halo.HideSoft();
        else _halo.HideNow();
    }

    void HideAll(bool soft)
    {
        HideFull();
        HideHalo(soft);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (GridLayerWindow window in _windows.Values) window.Close();
        _windows.Clear();
        _halo?.Close();
        _halo = null;
    }
}
