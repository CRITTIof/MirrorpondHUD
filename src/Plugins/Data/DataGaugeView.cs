using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 数据仪表卡的富内容视图：只读 <see cref="ICardMetricsHost.Snapshot"/>，250ms 刷新一次。
///
/// 两级显示模型（<see cref="DataExtras.DisplayKind"/> + <see cref="DataExtras.DisplayShape"/>）：
///  · Bar：每项一行实心条，<see cref="CardProgressBar.Shape"/> = 直角 / 圆角 / 分段；
///  · Ring：每项一个大环，<see cref="CardProgressRing.Shape"/> 同上；
///  · Compact：每项一行 <see cref="CardInlineRing"/>（左标签 / 中间百分数或分数 / 右侧 34 DIP 小环），
///    形态同样走 <see cref="CardInlineRing.Shape"/>，不会因为项数或布局撑成大环。
///
/// 显式设置总是覆盖全局主题的 ProgressShape / RingShape（这里从不传 Auto）。
/// 各布局均按 <see cref="DataExtras.Items"/> 动态建控件（未勾选的项不建、不取值）；
/// 预热帧与 GPU 不可用显示"—"，不显示假 0。
/// </summary>
internal sealed class DataGaugeView : Grid
{
    const double RefreshMs = 250;

    readonly StyleSettings _style;
    readonly CardSourceState _sourceState = new();
    readonly CardStatus _sourceStatus;
    MetricsSnapshot _lastGoodSnapshot;
    double? _lastGpu;
    readonly bool _gpuSelected;
    readonly double _corner;
    readonly ICardMetricsHost _metricsHost;
    readonly MetricsSnapshot _initial;
    readonly DispatcherTimer _timer;
    readonly DispatcherTimer _motionTimer;
    BehaviorSettings _behavior;
    readonly Dictionary<FrameworkElement, MeterTrack> _tracks = new();

    sealed class MeterTrack
    {
        public readonly DataMeterTransition Transition = new();
        public Action<double> Write;
    }

    static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    readonly string _kind;
    readonly string _shape;
    readonly List<RingCell> _rings = new();
    readonly List<BarCell> _bars = new();
    readonly List<InlineCell> _inlines = new();

    readonly FontFamily _font;
    readonly Brush _labelBrush;
    readonly Brush _valueBrush;
    readonly Brush _mutedBrush;

    bool _disposed;
    bool _wanted = true;
    DateTime _lastStamp = DateTime.MinValue;

    sealed class RingCell
    {
        public string Key;
        public CardProgressRing Ring;
        public FrameworkElement Fallback;
    }

    sealed class BarCell
    {
        public string Key;
        public CardProgressBar Bar;
        public TextBlock Value;
    }

    sealed class InlineCell
    {
        public string Key;
        public CardInlineRing Ring;
    }

    public DataGaugeView(Settings settings, ICardHost host, MetricsSnapshot initial,
                         string kind, string shape, string items, string cardId = null)
    {
        _style = settings?.Style ?? new StyleSettings();
        _behavior = settings?.Behavior ?? new BehaviorSettings();
        _corner = Math.Max(0, settings?.Overlay?.CornerRadius ?? 10);
        _metricsHost = host as ICardMetricsHost;
        _initial = initial;
        _kind = DataCard.NormalizeKind(kind);
        _shape = DataCard.NormalizeShape(shape);

        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color foreground = CardPalette.TryColor(_style.Foreground, Color.FromRgb(0xE6, 0xED, 0xF3));
        _font = CardPalette.ResolveFont(_style.FontFamily);
        _labelBrush = CardPalette.Brush(foreground, 0.72);
        _valueBrush = CardPalette.Brush(foreground, 0.96);
        _mutedBrush = CardPalette.Brush(tokens.Muted);

        // 富内容自己定宽（与歌词卡同一约定），不跟宿主指针宽度走。
        Width = Math.Max(280, Math.Min(460, _style.FixedWidth > 0 ? _style.FixedWidth : 340));
        Margin = new Thickness(Math.Max(12, _style.Padding), 8, Math.Max(12, _style.Padding), 8);

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        List<string> selected = DataCard.SplitItems(items);
        _gpuSelected = selected.Contains(DataCard.Gpu);
        if (DataCard.IsBarKind(_kind)) BuildBars(selected);
        else if (DataCard.IsRingKind(_kind)) BuildRings(selected);
        else BuildCompact(selected);
        _sourceStatus = new CardStatus { Margin = new Thickness(0, 8, 0, 0), ShowIcon = false };
        _sourceStatus.ApplyStyle(_style, _corner);
        SetRow(_sourceStatus, 1);
        Children.Add(_sourceStatus);
        _sourceState.RegisterRetry(cardId, () =>
        {
            if (_disposed || !IsVisible) return false;
            _lastStamp = DateTime.MinValue;
            Refresh();
            return true;
        });

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(RefreshMs)
        };
        _timer.Tick += (s, e) => Refresh();
        _motionTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _motionTimer.Tick += (s, e) => AnimateFrame();

        Loaded += (s, e) =>
        {
            _disposed = false;
            StartTimer();
        };
        Unloaded += (s, e) =>
        {
            _disposed = true;
            _timer.Stop();
            FinishTransitions();
        };
        IsVisibleChanged += (s, e) =>
        {
            if (IsVisible) StartTimer();
            else
            {
                _timer.Stop();
                FinishTransitions();
            }
        };

        Refresh();
    }

    /// <summary>宿主隐藏 / 显示卡片时调用；隐藏后不轮询，重新显示立刻补一帧。</summary>
    public void SetVisible(bool visible)
    {
        _wanted = visible;
        if (visible) StartTimer();
        else
        {
            _timer.Stop();
            FinishTransitions();
        }
    }

    public void UpdateMotionSettings(Settings settings)
    {
        _behavior = settings?.Behavior ?? new BehaviorSettings();
        if (!_behavior.DataMeterMotion || _behavior.ReduceMotion) FinishTransitions();
    }

    void StartTimer()
    {
        // 截图 / 设置预览没有 ICardMetricsHost：只显示 CardRenderContext 里的快照，不轮询。
        if (_disposed || !_wanted || !IsLoaded || !IsVisible || _metricsHost is null) return;

        if (!_timer.IsEnabled) _timer.Start();
        Refresh();
    }

    void Refresh()
    {
        if (_disposed) return;

        MetricsSnapshot snapshot = _metricsHost is null ? _initial : _metricsHost.Snapshot;
        bool warmup = snapshot is null || snapshot.Warmup;
        if (!warmup)
        {
            _lastGoodSnapshot = snapshot;
            if (snapshot.GpuAvailable && double.IsFinite(snapshot.GpuPercent)) _lastGpu = snapshot.GpuPercent;
            _sourceState.Succeed(snapshot.Timestamp.ToUniversalTime());
        }
        else if (_lastGoodSnapshot is not null)
            _sourceState.Fail("采样暂不可用，保留上次结果");

        string status = _sourceState.Describe(DateTime.UtcNow, TimeSpan.FromSeconds(3));
        if (_gpuSelected && !warmup && !snapshot.GpuAvailable)
            status = CardSourceState.Combine(status, _lastGpu.HasValue ? "GPU 旧数据" : "GPU 不可用");
        _sourceStatus.SetText(status, warmup && _lastGoodSnapshot is null ? CardStatusKind.Info
            : status.Contains("旧数据") || status.Contains("不可用") ? CardStatusKind.Warning : CardStatusKind.Normal);

        // 暂时缺帧不能让仍有价值的读数归零，时间戳不变时仍更新上方新鲜度提示。
        snapshot = warmup && _lastGoodSnapshot is not null ? _lastGoodSnapshot : snapshot;
        warmup = snapshot is null || snapshot.Warmup;
        if (snapshot is not null)
        {
            if (snapshot.Timestamp == _lastStamp) return;
            _lastStamp = snapshot.Timestamp;
        }
        if (_rings.Count > 0) UpdateRings(snapshot, warmup);
        if (_bars.Count > 0) UpdateBars(snapshot, warmup);
        if (_inlines.Count > 0) UpdateCompact(snapshot, warmup);
    }

    // ==================== 环形 ====================

    void BuildRings(List<string> items)
    {
        // 3 项时保持旧尺寸；4 项时缩到 78，保证 340 宽卡片内四个环不挤在一起。
        double size = items.Count >= 4 ? 78 : items.Count == 3 ? 92 : 100;
        CardMeterShape shape = DataCard.ShapeOfDisplay(_shape);

        var row = new UniformGrid { Columns = Math.Max(1, items.Count), Rows = 1 };
        foreach (string key in items)
        {
            string label = DataCard.ItemLabel(key);
            var cell = new Grid { Height = size + 8, Margin = new Thickness(2, 0, 2, 0) };

            var ring = new CardProgressRing
            {
                Width = size,
                Height = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Minimum = 0,
                Maximum = 100,
                Label = label,
                ValueFormat = "0'%'",
                RingThickness = size >= 90 ? 7 : 6,
                Shape = shape
            };
            ring.ApplyStyle(_style, _corner);
            cell.Children.Add(ring);

            FrameworkElement fallback = BuildUnavailable(label, size);
            fallback.Visibility = Visibility.Collapsed;
            cell.Children.Add(fallback);

            _rings.Add(new RingCell { Key = key, Ring = ring, Fallback = fallback });
            row.Children.Add(cell);
        }

        Children.Add(row);
    }

    /// <summary>预热 / GPU 不可用时的占位：环本身不画值，中央显示"—" + 名称。</summary>
    FrameworkElement BuildUnavailable(string label, double size)
    {
        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        stack.Children.Add(new TextBlock
        {
            Text = "—",
            FontFamily = _font,
            FontSize = Math.Max(12, Math.Min(24, size * 0.24)),
            FontWeight = FontWeights.SemiBold,
            Foreground = _mutedBrush,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = _font,
            FontSize = Math.Max(9, _style.FontSize - 6),
            Foreground = _mutedBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        });
        return stack;
    }

    void UpdateRings(MetricsSnapshot snapshot, bool warmup)
    {
        foreach (RingCell cell in _rings)
        {
            bool available = TryPercent(snapshot, cell.Key, warmup, out double percent);
            SetMeter(cell.Ring, available ? SafePercent(percent) : 0, available, value => cell.Ring.Value = value);
            cell.Ring.ShowValue = available;
            cell.Ring.Tone = available ? CardBadgeTone.Accent : CardBadgeTone.Neutral;
            cell.Fallback.Visibility = available ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    // ==================== 进度条 ====================

    void BuildBars(List<string> items)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        CardMeterShape shape = DataCard.ShapeOfDisplay(_shape);

        for (int i = 0; i < items.Count; i++)
        {
            string key = items[i];
            var row = new Grid { Margin = new Thickness(0, 0, 0, i == items.Count - 1 ? 0 : 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });

            var label = new TextBlock
            {
                Text = DataCard.ItemLabel(key),
                FontFamily = _font,
                FontSize = Math.Max(10, _style.FontSize - 3),
                Foreground = _labelBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(label);

            var bar = new CardProgressBar
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            };
            bar.ApplyStyle(_style);
            bar.Shape = shape;
            // 分段形态用 28 段块、与厚度无关；连续形态 6px 让四行仍看得清。
            bar.BarThickness = 6;
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);

            var value = new TextBlock
            {
                Text = "—",
                FontFamily = _font,
                FontSize = Math.Max(11, _style.FontSize - 2),
                Foreground = _mutedBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(value, 2);
            row.Children.Add(value);

            _bars.Add(new BarCell { Key = key, Bar = bar, Value = value });
            stack.Children.Add(row);
        }

        Children.Add(stack);
    }

    void UpdateBars(MetricsSnapshot snapshot, bool warmup)
    {
        foreach (BarCell cell in _bars)
        {
            bool available = TryPercent(snapshot, cell.Key, warmup, out double percent);
            double value = available ? SafePercent(percent) : 0;

            SetMeter(cell.Bar, value / 100.0, available, current => cell.Bar.Value = current);
            cell.Value.Text = available ? value.ToString("0") + "%" : "—";
            cell.Value.Foreground = available ? _valueBrush : _mutedBrush;
        }
    }

    // ==================== 紧凑圆环 ====================

    void BuildCompact(List<string> items)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        CardMeterShape shape = DataCard.ShapeOfDisplay(_shape);

        for (int i = 0; i < items.Count; i++)
        {
            string key = items[i];
            // 不设固定 Width：行要铺满卡片，左侧标签才不会被居中到右边；
            // 显式 Stretch 也让意图不依赖 StackPanel 的默认对齐。
            // 圆环固定 34 DIP（DataCard.CompactRingSize），不随项数或布局撑大。
            var ring = new CardInlineRing(DataCard.ItemLabel(key))
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, i == items.Count - 1 ? 0 : 6),
                RingSize = DataCard.CompactRingSize,
                RingThickness = 3,
                PercentFormat = "0",
                FractionFormat = "0.0",
                Shape = shape
            };
            ring.ApplyStyle(_style, _corner);
            stack.Children.Add(ring);
            _inlines.Add(new InlineCell { Key = key, Ring = ring });
        }

        Children.Add(stack);
    }

    void UpdateCompact(MetricsSnapshot snapshot, bool warmup)
    {
        foreach (InlineCell cell in _inlines)
        {
            if (string.Equals(cell.Key, DataCard.Mem, StringComparison.Ordinal))
            {
                // 内存用"已用/总量"分数（12.6/31.9），环的比例仍是占用百分比。
                bool available = !warmup && snapshot is not null;
                double total = snapshot?.MemTotalGb ?? 0;
                if (available && total > 0.5)
                {
                    SetInline(cell.Ring, true, snapshot.MemUsedGb, total, true);
                }
                else if (available)
                {
                    // 极少数采样拿不到总量：退回百分数，别显示 "0/0"。
                    SetInline(cell.Ring, true, snapshot.MemPercent, 100, false);
                }
                else
                {
                    SetInline(cell.Ring, false, 0, 100, false);
                }
                continue;
            }

            bool percentAvailable = TryPercent(snapshot, cell.Key, warmup, out double percent);
            SetInline(cell.Ring, percentAvailable, percent, 100, false);
        }
    }

    /// <summary>统一写值；不可用时显示"—"，可用时清掉上一轮的显式文本、恢复自动生成。</summary>
    void SetInline(CardInlineRing ring, bool available, double value, double maximum, bool fraction)
    {
        if (!available)
        {
            ring.FractionMode = false;
            ring.Maximum = 100;
            ring.ValueText = null;
            ring.Tone = CardBadgeTone.Neutral;
            SetMeter(ring, 0, false, current => ring.SetValue(current));
            ring.SetValue(0, "—");
            return;
        }

        ring.FractionMode = fraction;
        ring.Maximum = fraction ? Math.Max(1, maximum) : 100;
        ring.Tone = CardBadgeTone.Accent;
        ring.ValueText = null;
        SetMeter(ring, value, true, current => ring.SetValue(current));
    }

    void SetMeter(FrameworkElement element, double value, bool available, Action<double> write)
    {
        if (!_tracks.TryGetValue(element, out MeterTrack track))
        {
            track = new MeterTrack { Write = write };
            _tracks.Add(element, track);
        }
        bool animate = available && !_disposed && _wanted && IsLoaded && IsVisible
            && _metricsHost is not null && _behavior.DataMeterMotion && !_behavior.ReduceMotion
            && Settings.NormalizeMotionProfile(_style.MotionProfile) != "Off"
            && UiLoadShed.LevelFor(this) != UiLoadShedLevel.Occluded;
        track.Transition.SetTarget(value, Now, _behavior.DataMeterDurationMs, animate);
        track.Write(track.Transition.Value);
        if (track.Transition.Active && !_motionTimer.IsEnabled) _motionTimer.Start();
    }

    void AnimateFrame()
    {
        if (_disposed || !_wanted || !IsVisible || UiLoadShed.LevelFor(this) == UiLoadShedLevel.Occluded)
        {
            FinishTransitions();
            return;
        }
        _motionTimer.Interval = TimeSpan.FromMilliseconds(
            UiLoadShed.LevelFor(this) == UiLoadShedLevel.Foreground ? 66 : 33);
        bool active = false;
        double now = Now;
        foreach (MeterTrack track in _tracks.Values)
        {
            if (!track.Transition.Active) continue;
            track.Write(track.Transition.Sample(now));
            active |= track.Transition.Active;
        }
        if (!active) _motionTimer.Stop();
    }

    void FinishTransitions()
    {
        _motionTimer.Stop();
        foreach (MeterTrack track in _tracks.Values)
        {
            if (!track.Transition.Active) continue;
            track.Transition.Finish();
            track.Write(track.Transition.Value);
        }
    }

    // ==================== 取值 ====================

    /// <summary>按数据项取百分比；GPU 不可用 / 预热 / 无快照都返回 false。</summary>
    bool TryPercent(MetricsSnapshot snapshot, string key, bool warmup, out double percent)
    {
        percent = 0;
        bool available = !warmup && snapshot is not null;

        if (string.Equals(key, DataCard.Cpu, StringComparison.Ordinal))
        {
            percent = snapshot?.CpuPercent ?? 0;
        }
        else if (string.Equals(key, DataCard.Mem, StringComparison.Ordinal))
        {
            percent = snapshot?.MemPercent ?? 0;
        }
        else if (string.Equals(key, DataCard.Gpu, StringComparison.Ordinal))
        {
            available = available && (snapshot.GpuAvailable || _lastGpu.HasValue);
            percent = snapshot is not null && snapshot.GpuAvailable ? snapshot.GpuPercent : _lastGpu ?? 0;
        }
        else if (string.Equals(key, DataCard.Disk, StringComparison.Ordinal))
        {
            percent = snapshot?.DiskPercent ?? 0;
        }

        return available;
    }

    /// <summary>采样偶尔会带 NaN / Infinity（驱动返回非法值）；进度控件不接受，先夹成 0。</summary>
    static double SafePercent(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
        return Math.Max(0, Math.Min(100, value));
    }
}
