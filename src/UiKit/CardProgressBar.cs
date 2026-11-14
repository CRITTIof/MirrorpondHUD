using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 卡片进度条的唯一实现（2.47.0）。
///
/// 以前媒体 / 中转站走 <see cref="CardStatus"/>，歌词卡自己拼一条 3px Border：
/// 后者既不吃「分段进度」开关，也没有进度条颜色令牌，改一处颜色要改两套代码。
/// 现在两种形态都收在这里：
///  · 分段（终末地 M5）：<see cref="CardSegmentBar"/>，28 段直角块，与仪表读数同一几何语言；
///  · 连续：3px 半圆端头，旧观感。
/// 只有这一个控件同时改值 / 换色，调用方拿 0–1 的进度直接赋值即可。
/// </summary>
public sealed class CardProgressBar : Grid
{
    readonly CardSegmentBar _segment;
    readonly Grid _legacy;
    readonly Border _track;
    readonly Border _fill;
    StyleSettings _style;
    bool _segmented = true;
    bool? _forcedSegmented;
    double _barThickness = 3;
    bool _squareCap;
    double _value;

    public CardProgressBar()
    {
        SnapsToDevicePixels = true;

        _segment = new CardSegmentBar
        {
            Height = 4,
            Value = 0,
            Segments = 28,
            Gap = 2
        };

        _track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5) };
        _fill = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        // 连续态只有 3px，而分段态 4px；垂直居中让 1px 差落在上下而不是整条贴顶。
        _legacy = new Grid { VerticalAlignment = VerticalAlignment.Center };
        _legacy.Children.Add(_track);
        _legacy.Children.Add(_fill);

        Children.Add(_legacy);
        Children.Add(_segment);
        SizeChanged += (s, e) => UpdateFillWidth();
    }

    /// <summary>0–1 的确定进度；越界自动夹紧。</summary>
    public double Value
    {
        get => _value;
        set
        {
            double next = Math.Max(0, Math.Min(1, value));
            if (Math.Abs(_value - next) < 1e-9) return;
            _value = next;
            _segment.Value = next;
            UpdateFillWidth();
        }
    }

    /// <summary>true = 直角分段；false = 连续条（厚度由 <see cref="BarThickness"/> 决定）。</summary>
    public bool Segmented => _segmented;

    /// <summary>
    /// 强制分段开关；null（默认）= 跟随样式的「分段进度」令牌。
    /// 必须在 <see cref="ApplyStyle"/> 之后调用也能覆盖——数据仪表卡的直角条要
    /// 「实心直角」而不是 28 段分段，就是靠这里把分段关掉。
    /// </summary>
    public bool? ForcedSegmented
    {
        get => _forcedSegmented;
        set
        {
            if (_forcedSegmented == value) return;
            _forcedSegmented = value;
            ApplyMode();
        }
    }

    /// <summary>
    /// 连续态（非分段）的条高（DIP）。默认 3 保持旧观感；数据仪表卡用 6 让
    /// 直角 / 圆角进度条在四行布局里仍然看得清。分段态不受影响。
    /// </summary>
    public double BarThickness
    {
        get => _barThickness;
        set
        {
            double next = Math.Max(1, Math.Min(16, value));
            if (Math.Abs(_barThickness - next) < 1e-9) return;
            _barThickness = next;
            ApplyGeometry();
        }
    }

    /// <summary>连续态是否直角：true = 端头切平，false = 半圆端头（默认，旧观感）。</summary>
    public bool SquareCap
    {
        get => _squareCap;
        set
        {
            if (_squareCap == value) return;
            _squareCap = value;
            ApplyGeometry();
        }
    }

    /// <summary>轨道画刷（连续 / 分段共用）。</summary>
    public Brush TrackBrush
    {
        get => _track.Background;
        set
        {
            _track.Background = value;
            _segment.TrackBrush = value;
        }
    }

    /// <summary>填充画刷。状态色覆盖由调用方决定（<see cref="CardStatus"/> 按 Kind 换色）。</summary>
    public Brush FillBrush
    {
        get => _fill.Background;
        set
        {
            _fill.Background = value;
            _segment.FillBrush = value;
        }
    }

    /// <summary>
    /// 按卡片样式刷新：分段开关取「终末地视觉 → 分段进度」，轨道按前景色派生，
    /// 填充取进度条颜色令牌（空配置时等于强调色）。
    /// </summary>
    public void ApplyStyle(StyleSettings style)
    {
        StyleSettings s = style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, Color.FromRgb(0xE6, 0xED, 0xF3));

        TrackBrush = CardPalette.Brush(foreground, 0.12);
        FillBrush = CardPalette.Brush(tokens.Progress);

        _style = s;
        _segmented = EndfieldVisuals.SegmentProgress(s);
        ApplyMode();
        ApplyGeometry();
    }

    /// <summary>把「默认令牌 / 强制值」解析成实际形态。强制值优先，且 ApplyStyle 之后设置也生效。</summary>
    void ApplyMode()
    {
        bool segmented = _forcedSegmented ?? (_style is null ? true : EndfieldVisuals.SegmentProgress(_style));
        _segmented = segmented;
        _segment.Visibility = segmented ? Visibility.Visible : Visibility.Collapsed;
        _legacy.Visibility = segmented ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>连续态的厚度与端头：直角 = 圆角 0，圆角 = 半高。</summary>
    void ApplyGeometry()
    {
        double thickness = Math.Max(1, _barThickness);
        _track.Height = thickness;
        _fill.Height = thickness;

        double radius = _squareCap ? 0 : thickness / 2.0;
        _track.CornerRadius = new CornerRadius(radius);
        _fill.CornerRadius = new CornerRadius(radius);
    }

    void UpdateFillWidth() => _fill.Width = Math.Max(0, _track.ActualWidth * _value);
}
