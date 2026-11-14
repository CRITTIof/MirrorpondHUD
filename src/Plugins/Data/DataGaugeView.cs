using System;
using System.Collections.Generic;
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
/// 两种几何语言：
///  · RingSquare / RingRound：三个 <see cref="CardProgressRing"/>（CPU / 内存 / GPU），
///    直角 / 圆角只差 <see cref="CardProgressRing.Cap"/>；
///  · BarSquare / BarRound：四行 <see cref="CardProgressBar"/>（CPU / 内存 / GPU / 磁盘），
///    关掉分段、加厚到 6px，直角 / 圆角只差 <see cref="CardProgressBar.SquareCap"/>。
///
/// 数值全部来自宿主采样；预热帧与宿主没采到快照时显示"—"，不显示假 0。
/// </summary>
internal sealed class DataGaugeView : Grid
{
    const double RefreshMs = 250;
    const double RingSize = 92;

    readonly StyleSettings _style;
    readonly double _corner;
    readonly ICardMetricsHost _metricsHost;
    readonly MetricsSnapshot _initial;
    readonly DispatcherTimer _timer;
    readonly List<CardProgressRing> _rings = new();
    readonly List<FrameworkElement> _ringFallbacks = new();
    readonly List<CardProgressBar> _bars = new();
    readonly List<TextBlock> _barValues = new();

    readonly FontFamily _font;
    readonly Brush _labelBrush;
    readonly Brush _valueBrush;
    readonly Brush _mutedBrush;
    readonly string _mode;

    bool _disposed;
    bool _wanted = true;
    DateTime _lastStamp = DateTime.MinValue;

    public DataGaugeView(Settings settings, ICardHost host, MetricsSnapshot initial, string mode)
    {
        _style = settings?.Style ?? new StyleSettings();
        _corner = Math.Max(0, settings?.Overlay?.CornerRadius ?? 10);
        _metricsHost = host as ICardMetricsHost;
        _initial = initial;
        _mode = DataCard.NormalizeMode(mode);

        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color foreground = CardPalette.TryColor(_style.Foreground, Color.FromRgb(0xE6, 0xED, 0xF3));
        _font = CardPalette.ResolveFont(_style.FontFamily);
        _labelBrush = CardPalette.Brush(foreground, 0.72);
        _valueBrush = CardPalette.Brush(foreground, 0.96);
        _mutedBrush = CardPalette.Brush(tokens.Muted);

        // 富内容自己定宽（与歌词卡同一约定）：不跟宿主指针宽度走，避免设置窗 / 截图时被压扁。
        Width = Math.Max(280, Math.Min(460, _style.FixedWidth > 0 ? _style.FixedWidth : 340));
        Margin = new Thickness(Math.Max(12, _style.Padding), 8, Math.Max(12, _style.Padding), 8);

        if (IsRingMode(_mode)) BuildRings();
        else BuildBars();

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(RefreshMs)
        };
        _timer.Tick += (s, e) => Refresh();

        Loaded += (s, e) =>
        {
            _disposed = false;
            StartTimer();
        };
        Unloaded += (s, e) =>
        {
            _disposed = true;
            _timer.Stop();
        };
        IsVisibleChanged += (s, e) =>
        {
            if (IsVisible) StartTimer();
            else _timer.Stop();
        };

        Refresh();
    }

    /// <summary>宿主隐藏 / 显示卡片时调用；隐藏后不轮询，重新显示立刻补一帧。</summary>
    public void SetVisible(bool visible)
    {
        _wanted = visible;
        if (visible) StartTimer();
        else _timer.Stop();
    }

    void StartTimer()
    {
        // 截图 / 设置预览没有 ICardMetricsHost：只显示 CardRenderContext 里的快照，不轮询。
        if (_disposed || !_wanted || !IsLoaded || _metricsHost is null) return;

        if (!_timer.IsEnabled) _timer.Start();
        Refresh();
    }

    void Refresh()
    {
        if (_disposed) return;

        MetricsSnapshot snapshot = _metricsHost?.Snapshot ?? _initial;
        if (snapshot is not null)
        {
            if (snapshot.Timestamp == _lastStamp) return;
            _lastStamp = snapshot.Timestamp;
        }

        bool warmup = snapshot is null || snapshot.Warmup;
        if (_rings.Count > 0) UpdateRings(snapshot, warmup);
        if (_bars.Count > 0) UpdateBars(snapshot, warmup);
    }

    // ==================== 环形 ====================

    void BuildRings()
    {
        var row = new UniformGrid { Columns = 3, Rows = 1 };
        string[] labels = { "CPU", "内存", "GPU" };

        for (int i = 0; i < labels.Length; i++)
        {
            var cell = new Grid { Height = RingSize + 8, Margin = new Thickness(2, 0, 2, 0) };

            var ring = new CardProgressRing
            {
                Width = RingSize,
                Height = RingSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Minimum = 0,
                Maximum = 100,
                Label = labels[i],
                ValueFormat = "0'%'",
                RingThickness = 7
            };
            ring.Cap = _mode == DataCard.RingSquare ? PenLineCap.Flat : PenLineCap.Round;
            ring.ApplyStyle(_style, _corner);
            _rings.Add(ring);
            cell.Children.Add(ring);

            FrameworkElement fallback = BuildUnavailable(labels[i]);
            fallback.Visibility = Visibility.Collapsed;
            _ringFallbacks.Add(fallback);
            cell.Children.Add(fallback);

            row.Children.Add(cell);
        }

        Children.Add(row);
    }

    /// <summary>预热 / GPU 不可用时的占位：环本身不画值，中央显示"—" + 名称。</summary>
    FrameworkElement BuildUnavailable(string label)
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
            FontSize = Math.Max(14, Math.Min(24, RingSize * 0.24)),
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
        for (int i = 0; i < _rings.Count; i++)
        {
            CardProgressRing ring = _rings[i];
            bool available = !warmup && snapshot is not null;
            double percent = 0;

            switch (i)
            {
                case 0:
                    percent = snapshot?.CpuPercent ?? 0;
                    break;
                case 1:
                    percent = snapshot?.MemPercent ?? 0;
                    break;
                case 2:
                    available = available && snapshot.GpuAvailable;
                    percent = available ? snapshot.GpuPercent : 0;
                    break;
            }

            ring.Value = available ? SafePercent(percent) : 0;
            ring.ShowValue = available;
            ring.Tone = available ? CardBadgeTone.Accent : CardBadgeTone.Neutral;
            _ringFallbacks[i].Visibility = available ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    // ==================== 进度条 ====================

    void BuildBars()
    {
        var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        string[] labels = { "CPU", "内存", "GPU", "磁盘" };

        for (int i = 0; i < labels.Length; i++)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, i == labels.Length - 1 ? 0 : 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });

            var label = new TextBlock
            {
                Text = labels[i],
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
            // 直角 / 圆角进度条是「实心条」，不是终末地的 28 段分段：
            // 强制关分段、加厚到 6px，端头由 SquareCap 决定。
            bar.ForcedSegmented = false;
            bar.BarThickness = 6;
            bar.SquareCap = _mode == DataCard.BarSquare;
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);
            _bars.Add(bar);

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
            _barValues.Add(value);

            stack.Children.Add(row);
        }

        Children.Add(stack);
    }

    void UpdateBars(MetricsSnapshot snapshot, bool warmup)
    {
        for (int i = 0; i < _bars.Count; i++)
        {
            bool available = !warmup && snapshot is not null;
            double percent = 0;

            switch (i)
            {
                case 0:
                    percent = snapshot?.CpuPercent ?? 0;
                    break;
                case 1:
                    percent = snapshot?.MemPercent ?? 0;
                    break;
                case 2:
                    available = available && snapshot.GpuAvailable;
                    percent = available ? snapshot.GpuPercent : 0;
                    break;
                case 3:
                    percent = snapshot?.DiskPercent ?? 0;
                    break;
            }

            _bars[i].Value = available ? SafePercent(percent) / 100.0 : 0;
            _barValues[i].Text = available ? SafePercent(percent).ToString("0") + "%" : "—";
            _barValues[i].Foreground = available ? _valueBrush : _mutedBrush;
        }
    }

    static bool IsRingMode(string mode) =>
        string.Equals(mode, DataCard.RingSquare, StringComparison.Ordinal) ||
        string.Equals(mode, DataCard.RingRound, StringComparison.Ordinal);

    /// <summary>采样偶尔会带 NaN / Infinity（驱动返回非法值）；进度控件不接受，先夹成 0。</summary>
    static double SafePercent(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
        return Math.Max(0, Math.Min(100, value));
    }
}
