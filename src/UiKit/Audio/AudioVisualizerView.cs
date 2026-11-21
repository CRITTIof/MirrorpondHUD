using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui.Controls.Audio;

/// <summary>
/// 音频可视化视图：柱状 / 波形 / 环形三种模式。
///
/// 设计约束：
///  · 只读 <see cref="AudioCaptureService.Latest"/> 的不可变快照；不碰 COM、不开线程。
///  · 没有真实信号时**只显示状态文字**（等待 / 无设备 / 独占 / 重建 / 静音），绝不画假频谱；
///    只有用户显式选择 <c>Source=Demo</c> 时才画演示信号，并在状态行写明“演示信号 · 非系统音频”。
///  · 颜色全部来自 <see cref="ThemeResolver"/> 与 <see cref="StyleSettings.Foreground"/>，无硬编码色值。
///  · 30 fps 由 <c>CompositionTarget.Rendering</c> 驱动；隐藏 / 卸载时解绑并停止采集。
/// </summary>
public sealed class AudioVisualizerView : FrameworkElement, IDisposable
{
    public const double DefaultWidth = 320;
    public const double DefaultHeight = 120;

    const double RingSpinDegreesPerSecond = 8.0;
    const double TextFontSize = 11.0;
    const double WaveThickness = 2.0;

    /// <summary>
    /// 2.53.0 批次 D：前台模式下的最小出帧间隔（15fps）。设置窗交互时 UI 线程被整窗合成占满，
    /// 30fps 的柱状图用户看不出差别，却实际吃掉了前台窗口的帧预算。
    /// </summary>
    const double ShedFrameSeconds = 1.0 / 15.0;

    readonly Stopwatch _clock = Stopwatch.StartNew();

    AudioCaptureService _service;
    AudioVisualizerSettings _settings = new();
    AudioFrameSnapshot _snapshot;
    AudioCaptureStatus _status = new(AudioCaptureState.Stopped, "未启动", 0, false, 0);
    long _lastSequence = -1;
    long _demoSequence;
    double _lastTickSeconds;
    double _rotation;
    bool _loaded;
    bool _visible = true;
    bool _hooked;
    bool _disposed;

    /// <summary>上一帧是否处于降载：降载结束后的第一帧先空着，与其他泵错峰重启。</summary>
    bool _shedWasActive;

    string _statusText = "";
    FormattedText _statusLayout;
    double _statusLayoutWidth = double.NaN;

    StyleSettings _style = new();
    Typeface _typeface = new("Microsoft YaHei UI");
    Brush _barBrush;
    Brush _peakBrush;
    Brush _waveBrush;
    Brush _waveMirrorBrush;
    Brush _ringBrush;
    Brush _textBrush;
    Brush _baselineBrush;
    Pen _wavePen;
    Pen _waveMirrorPen;
    double _cornerRadius = 10;

    public AudioVisualizerView()
    {
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        IsHitTestVisible = false;
        Focusable = false;
        Width = DefaultWidth;
        Height = DefaultHeight;

        ApplyStyle(null, 10);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    /// <summary>当前状态行文字（演示 / 等待 / 失败），供宿主排障或自检读取。</summary>
    public string StatusText => _statusText;

    /// <summary>最近一次发布的帧序号；没有数据时为 -1。</summary>
    public long FrameSequence => _snapshot is null ? -1 : _snapshot.Sequence;

    // ==================== 宿主接口 ====================

    public void SetSettings(AudioVisualizerSettings settings)
    {
        if (settings is null) return;

        AudioVisualizerSettings copy = settings.Clone();
        copy.Normalize();
        bool sourceChanged = copy.Source != _settings.Source;
        string previousMode = _settings.Mode;
        _settings = copy;

        if (sourceChanged)
        {
            if (!string.Equals(_settings.Mode, previousMode, StringComparison.Ordinal)) _rotation = 0;
            _snapshot = null;
            _lastSequence = -1;
            RefreshCapture();
            RefreshPreviewState();
            InvalidateVisual();
            return;
        }

        if (!string.Equals(_settings.Mode, previousMode, StringComparison.Ordinal))
        {
            _rotation = 0;
            _statusLayout = null;
        }

        if (_service is not null) _service.Configure(_settings);
        RefreshPreviewState();
        InvalidateVisual();
    }

    /// <summary>主题 / 圆角变化：重建画刷与文字排版，不重启采集。</summary>
    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style ?? new StyleSettings();
        _cornerRadius = Math.Max(0, cornerRadius);
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);

        _typeface = new Typeface(CardPalette.ResolveFont(_style.FontFamily),
                                 FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        Color accent = tokens.Accent;
        _barBrush = BuildVerticalGradient(ThemeResolver.WithAlpha(accent, 1.0), ThemeResolver.WithAlpha(accent, 0.42));
        _peakBrush = CardPalette.Brush(foreground, 0.88);
        _waveBrush = CardPalette.Brush(accent, 0.95);
        _waveMirrorBrush = CardPalette.Brush(accent, 0.32);
        _ringBrush = CardPalette.Brush(accent, 0.95);
        _textBrush = CardPalette.Brush(foreground, 0.64);
        _baselineBrush = CardPalette.Brush(foreground, 0.10);
        _wavePen = BuildPen(_waveBrush, WaveThickness);
        _waveMirrorPen = BuildPen(_waveMirrorBrush, WaveThickness);

        _statusLayout = null;
        _statusLayoutWidth = double.NaN;
        UpdateClip();
        InvalidateVisual();
    }

    /// <summary>宿主显示这张卡：开始采集并挂上渲染回调。</summary>
    public void Resume()
    {
        _visible = true;
        if (_loaded) HookRendering();
        RefreshCapture();
        InvalidateVisual();
    }

    /// <summary>宿主隐藏这张卡：停采集、解绑渲染回调。</summary>
    public void Suspend()
    {
        _visible = false;
        UnhookRendering();
        _service?.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnhookRendering();
        _service?.Dispose();
        _service = null;
    }

    // ==================== 布局 / 渲染循环 ====================

    // 固定尺寸：截图 / 设置窗预览 / SizeToContent 走同一套测量，不依赖父级给的约束。
    protected override Size MeasureOverride(Size availableSize) => new(DefaultWidth, DefaultHeight);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateClip();
        _statusLayout = null;
        _statusLayoutWidth = double.NaN;
        InvalidateVisual();
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loaded = true;
        if (_visible) HookRendering();
        RefreshCapture();
    }

    void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _loaded = false;
        UnhookRendering();
        _service?.Stop();
    }

    void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) Resume();
        else Suspend();
    }

    void HookRendering()
    {
        if (_hooked) return;
        CompositionTarget.Rendering += OnRendering;
        _hooked = true;
        _lastTickSeconds = _clock.Elapsed.TotalSeconds;
    }

    void UnhookRendering()
    {
        if (!_hooked) return;
        CompositionTarget.Rendering -= OnRendering;
        _hooked = false;
    }

    void OnRendering(object sender, EventArgs e)
    {
        if (_disposed || !_visible) return;

        // 2.53.0 批次 D：设置窗 / 命令行 / 弹窗在前台时，把 UI 线程让出去。
        //  · 完全被遮住：柱状图 / 波形整块在设置窗后面，推进与重绘都没有意义，这一帧直接不做事；
        //  · 只是被前台界面抢线程：降到 15fps（30fps 的柱状图在背后，用户看不出差别）。
        UiLoadShedLevel level = UiLoadShed.LevelFor(this);
        if (level == UiLoadShedLevel.Occluded) return;

        bool shed = level != UiLoadShedLevel.None;
        bool resumeAfterShed = _shedWasActive && !shed;
        _shedWasActive = shed;

        double now = _clock.Elapsed.TotalSeconds;
        if (resumeAfterShed)
        {
            // 恢复错峰：降载结束后的第一帧先空着，避免和等高线 / 玻璃泵在同一帧一起重启。
            _lastTickSeconds = now;
            return;
        }

        if (shed && now - _lastTickSeconds < ShedFrameSeconds)
        {
            // 不够一帧就走：_lastTickSeconds 不动，下一帧的 dt 自然累加，转速不会被打折。
            return;
        }

        double dt = now - _lastTickSeconds;
        _lastTickSeconds = now;
        if (dt < 0 || dt > 0.5) dt = 1.0 / 30.0;

        AudioFrameSnapshot snapshot;
        AudioCaptureStatus status;
        if (IsDemo())
        {
            snapshot = BuildDemoFrame(now);
            status = new AudioCaptureStatus(AudioCaptureState.Running, "", 0, false, 0);
        }
        else
        {
            AudioCaptureService service = _service;
            snapshot = service is null ? null : service.Latest;
            status = service is null ? _status : service.Status;
        }

        bool statusChanged = !ReferenceEquals(status, _status);
        _status = status;
        _snapshot = snapshot;

        if (IsStreaming() && string.Equals(_settings.Mode, AudioVisualizerSettings.ModeRing, StringComparison.Ordinal))
            _rotation += RingSpinDegreesPerSecond * Math.PI / 180.0 * dt;

        string text = ComposeStatusText();
        if (!string.Equals(text, _statusText, StringComparison.Ordinal))
        {
            _statusText = text;
            _statusLayout = null;
            InvalidateVisual();
        }
        else if (statusChanged || (snapshot is not null && snapshot.Sequence != _lastSequence))
        {
            InvalidateVisual();
        }

        if (snapshot is not null) _lastSequence = snapshot.Sequence;
    }

    bool IsDemo() => AudioVisualizerSettings.NormalizeSource(_settings.Source) == AudioVisualizerSettings.SourceDemo;

    bool IsStreaming() => _status is not null && _status.IsStreaming;

    bool HasSignal() => _snapshot is not null && _snapshot.HasSignal;

    string ComposeStatusText()
    {
        if (IsDemo()) return "演示信号 · 非系统音频";

        AudioCaptureStatus status = _status;
        if (status is null) return "";

        switch (status.State)
        {
            case AudioCaptureState.Running:
                if (status.Muted) return "系统已静音";
                return HasSignal() ? "" : "等待音频播放…";
            case AudioCaptureState.WaitingForAudio:
                return status.Muted ? "系统已静音 · 等待音频播放…" : "等待音频播放…";
            case AudioCaptureState.Starting:
                return "正在连接系统音频…";
            case AudioCaptureState.Recovering:
                return status.Message;
            case AudioCaptureState.NoDevice:
            case AudioCaptureState.DeviceBusy:
            case AudioCaptureState.UnsupportedFormat:
            case AudioCaptureState.AccessDenied:
            case AudioCaptureState.Failed:
                return status.Message;
            case AudioCaptureState.Stopped:
                return "等待系统音频…";
            default:
                return "";
        }
    }

    /// <summary>
    /// 让当前状态在任意渲染路径下都成立：Demo 立即有一帧合成频谱；
    /// System 从服务（若已启动）读快照，否则至少把“等待 / 失败”文案准备好。
    /// 幂等：交互式渲染里 OnRendering 已经刷新过，这里只做兜底。
    /// </summary>
    void RefreshPreviewState()
    {
        if (IsDemo())
        {
            if (_snapshot is null) _snapshot = BuildDemoFrame(_clock.Elapsed.TotalSeconds);
        }
        else if (_service is not null)
        {
            _snapshot = _service.Latest;
            _status = _service.Status;
        }

        string text = ComposeStatusText();
        if (string.Equals(text, _statusText, StringComparison.Ordinal)) return;

        _statusText = text;
        _statusLayout = null;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (_barBrush is null) ApplyStyle(null, _cornerRadius);

        // 离屏截图（RenderTargetBitmap）不会触发 Loaded / CompositionTarget.Rendering，
        // 所以首帧必须在这里自给：Demo 现场合成一帧，System 至少把状态文案准备好。
        RefreshPreviewState();

        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 4 || height < 4) return;

        AudioFrameSnapshot snapshot = _snapshot;
        bool drawSignal = snapshot is not null && snapshot.HasSignal && (IsDemo() || IsStreaming());

        // 有信号且需要说明状态（演示信号 / 系统已静音）时，底部预留一条状态带，
        // 避免文字压在柱子上；没有信号时整张卡片居中显示状态。
        double statusHeight = drawSignal && _statusText.Length > 0
            ? Math.Min(18, Math.Max(13, height * 0.15))
            : 0;
        double signalHeight = Math.Max(8, height - statusHeight);

        if (drawSignal)
        {
            switch (AudioVisualizerSettings.NormalizeMode(_settings.Mode))
            {
                case AudioVisualizerSettings.ModeWaveform:
                    DrawWaveform(drawingContext, snapshot, width, signalHeight);
                    break;
                case AudioVisualizerSettings.ModeRing:
                    DrawRing(drawingContext, snapshot, width, signalHeight);
                    break;
                default:
                    DrawBars(drawingContext, snapshot, width, signalHeight);
                    break;
            }
        }

        DrawStatus(drawingContext, width, height, statusHeight);
    }

    // ==================== 三种模式 ====================

    void DrawBars(DrawingContext dc, AudioFrameSnapshot snapshot, double width, double height)
    {
        int count = Math.Max(1, Math.Min(_settings.BarCount, snapshot.Bands.Length));
        double margin = 2;
        double areaWidth = Math.Max(1, width - margin * 2);
        double areaHeight = Math.Max(1, height - margin * 2);
        double baseline = height - margin;
        bool mirror = _settings.Mirror;
        int slots = mirror ? count * 2 : count;
        double slot = areaWidth / slots;
        double gapRatio = Math.Max(0, Math.Min(60, _settings.Gap)) / 100.0;
        double barWidth = Math.Max(1.0, slot * (1.0 - gapRatio));
        double center = margin + areaWidth / 2.0;

        dc.DrawRectangle(_baselineBrush, null, new Rect(margin, baseline - 0.5, areaWidth, 1.0));

        for (int i = 0; i < count; i++)
        {
            float value = snapshot.Bands[i];
            float peakValue = snapshot.Peaks.Length > i ? snapshot.Peaks[i] : 0f;
            double barHeight = Math.Max(0, value * areaHeight);
            if (barHeight < 0.4 && peakValue <= 0.012) continue;

            double radius = Math.Min(barWidth, barHeight) * Math.Max(0, Math.Min(1, _settings.Round)) / 2.0;
            double rightX;
            double leftX;
            if (mirror)
            {
                rightX = center + (i + 0.5) * slot - barWidth / 2.0;
                leftX = center - (i + 0.5) * slot - barWidth / 2.0;
            }
            else
            {
                rightX = margin + i * slot + (slot - barWidth) / 2.0;
                leftX = rightX;
            }

            if (barHeight >= 0.4)
            {
                dc.DrawRoundedRectangle(_barBrush, null,
                    new Rect(rightX, baseline - barHeight, barWidth, barHeight), radius, radius);
                if (mirror)
                    dc.DrawRoundedRectangle(_barBrush, null,
                        new Rect(leftX, baseline - barHeight, barWidth, barHeight), radius, radius);
            }

            if (!_settings.PeakCaps || peakValue <= 0.012) continue;
            double peakHeight = Math.Min(areaHeight, peakValue * areaHeight);
            double capHeight = Math.Max(1.2, Math.Min(2.4, barWidth * 0.18));
            double capY = baseline - peakHeight - capHeight;
            dc.DrawRoundedRectangle(_peakBrush, null,
                new Rect(rightX, capY, barWidth, capHeight), capHeight / 2, capHeight / 2);
            if (mirror)
                dc.DrawRoundedRectangle(_peakBrush, null,
                    new Rect(leftX, capY, barWidth, capHeight), capHeight / 2, capHeight / 2);
        }
    }

    void DrawWaveform(DrawingContext dc, AudioFrameSnapshot snapshot, double width, double height)
    {
        float[] wave = snapshot.Wave;
        if (wave is null || wave.Length < 2) return;

        double margin = 2;
        double areaWidth = Math.Max(1, width - margin * 2);
        double amplitude = Math.Max(1, (height - margin * 2) / 2.0 - WaveThickness);
        double middle = height / 2.0;

        dc.DrawLine(BuildPen(_baselineBrush, 1.0), new Point(margin, middle), new Point(width - margin, middle));

        StreamGeometry geometry = BuildWaveGeometry(wave, margin, areaWidth, middle, amplitude, 1.0);
        dc.DrawGeometry(null, _wavePen, geometry);

        if (!_settings.Mirror) return;
        StreamGeometry mirrored = BuildWaveGeometry(wave, margin, areaWidth, middle, amplitude, -1.0);
        dc.DrawGeometry(null, _waveMirrorPen, mirrored);
    }

    static StreamGeometry BuildWaveGeometry(float[] wave, double left, double width, double middle,
                                            double amplitude, double direction)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            for (int i = 0; i < wave.Length; i++)
            {
                double x = left + i * width / (wave.Length - 1.0);
                double y = middle - wave[i] * amplitude * direction;
                var point = new Point(x, y);
                if (i == 0) context.BeginFigure(point, false, false);
                else context.LineTo(point, true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    void DrawRing(DrawingContext dc, AudioFrameSnapshot snapshot, double width, double height)
    {
        int count = Math.Max(1, Math.Min(_settings.BarCount, snapshot.Bands.Length));
        double outer = Math.Max(2, Math.Min(width, height) / 2.0 - 3);
        double inner = outer * 0.35;
        double span = Math.PI * 2 / count;
        double gapRatio = Math.Max(0, Math.Min(60, _settings.Gap)) / 100.0;
        double lineWidth = Math.Max(1.2, span * ((inner + outer) / 2.0) * (1.0 - gapRatio));

        Pen pen = BuildPen(_ringBrush, lineWidth);
        double cx = width / 2.0;
        double cy = height / 2.0;

        for (int i = 0; i < count; i++)
        {
            double value = Math.Max(0, Math.Min(1, snapshot.Bands[i]));
            double angle = -Math.PI / 2 + _rotation + i * span;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            double from = inner;
            double to = inner + value * (outer - inner);
            if (to <= from + 0.5) continue;

            dc.DrawLine(pen, new Point(cx + cos * from, cy + sin * from),
                             new Point(cx + cos * to, cy + sin * to));

            float peak = snapshot.Peaks.Length > i ? snapshot.Peaks[i] : 0f;
            if (!_settings.PeakCaps || peak <= 0.012) continue;
            double peakRadius = inner + Math.Min(1, peak) * (outer - inner);
            double dot = Math.Max(1.1, Math.Min(2.6, lineWidth * 0.32));
            dc.DrawEllipse(_peakBrush, null, new Point(cx + cos * peakRadius, cy + sin * peakRadius), dot, dot);
        }
    }

    // ==================== 文字 / 主题 ====================

    void DrawStatus(DrawingContext dc, double width, double height, double stripHeight)
    {
        if (_statusText.Length == 0 || _textBrush is null) return;

        if (_statusLayout is null || !_statusLayoutWidth.Equals(width))
        {
            _statusLayoutWidth = width;
            _statusLayout = new FormattedText(_statusText, CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, _typeface, TextFontSize, _textBrush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = Math.Max(10, width - 8),
                Trimming = TextTrimming.CharacterEllipsis
            };
        }

        double x;
        double y;
        if (stripHeight > 0)
        {
            x = 4;   // 底部状态带：左对齐，像一行状态而不是浮在频谱上
            y = height - stripHeight + Math.Max(0, (stripHeight - _statusLayout.Height) / 2);
        }
        else
        {
            x = Math.Max(4, (width - _statusLayout.Width) / 2);
            y = Math.Max(4, (height - _statusLayout.Height) / 2);
        }

        dc.DrawText(_statusLayout, new Point(x, y));
    }

    void UpdateClip()
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        Clip = new RectangleGeometry(new Rect(0, 0, width, height), _cornerRadius, _cornerRadius);
    }

    static Brush BuildVerticalGradient(Color top, Color bottom)
    {
        var brush = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
        brush.Freeze();
        return brush;
    }

    static Pen BuildPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    // ==================== 演示信号（仅显式选择时） ====================

    AudioFrameSnapshot BuildDemoFrame(double now)
    {
        int count = Math.Max(8, Math.Min(128, _settings.BarCount));
        var bands = new float[count];
        var peaks = new float[count];
        double sensitivity = Math.Max(0.5, Math.Min(3.0, _settings.Sensitivity));

        for (int i = 0; i < count; i++)
        {
            double t = i / (double)Math.Max(1, count - 1);
            // 底噪 0.16 + 两个包络：柱状模式有清晰的起伏，环形模式也能连成一个完整的环。
            double profile = 0.16
                             + Math.Exp(-Math.Pow((t - 0.32) / 0.30, 2)) * 0.62
                             + Math.Exp(-Math.Pow((t - 0.72) / 0.18, 2)) * 0.24;
            double movement = 0.60 + 0.40 * Math.Sin(now * 2.1 + i * 0.55);
            double value = Math.Max(0, Math.Min(1, profile * movement * sensitivity * 0.9));
            bands[i] = (float)value;
            peaks[i] = (float)Math.Min(1, value * 1.08);
        }

        var wave = new float[SpectrumAnalyzer.WavePoints];
        for (int i = 0; i < wave.Length; i++)
        {
            double phase = i / (double)wave.Length * Math.PI * 6;
            wave[i] = (float)(Math.Sin(phase + now * 3.2) * 0.38 + Math.Sin(phase * 0.5 + now * 1.7) * 0.14);
        }

        _demoSequence++;
        return new AudioFrameSnapshot(bands, peaks, wave, 0.32f, _demoSequence, now, true);
    }

    // ==================== 采集生命周期 ====================

    void RefreshCapture()
    {
        if (IsDemo())
        {
            _service?.Stop();
            _snapshot = null;
            _lastSequence = -1;
            _status = new AudioCaptureStatus(AudioCaptureState.Running, "", 0, false, 0);
            InvalidateVisual();
            return;
        }

        if (!_visible || !_loaded || _disposed) return;

        _service ??= new AudioCaptureService();
        _service.Configure(_settings);
        _service.Start();
    }
}
