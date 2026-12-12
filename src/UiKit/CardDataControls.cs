using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>数据控件的语气色，和 <see cref="ThemeTokens"/> 的 Accent / Danger / Muted 对齐。</summary>
public enum CardBadgeTone
{
    Neutral,
    Info,
    Success,
    Warning,
    Danger,
    Accent
}

/// <summary>指标块的趋势方向。</summary>
public enum CardMetricTrend
{
    None,
    Up,
    Down,
    Flat
}

// =====================================================================================
// CardBadge / CardTag / CardMetricTile
// =====================================================================================

/// <summary>
/// 小徽标：状态、计数、只读标记。单行、自动省略，不抢标题。
/// </summary>
public sealed class CardBadge : Border, ICardFormControl
{
    readonly TextBlock _text;
    string _textValue = "";
    StyleSettings _style;
    CardBadgeTone _tone = CardBadgeTone.Neutral;
    // K-24：保存原始圆角。Tone setter 不能用已计算的 CornerRadius.TopLeft 回灌，
    // 否则每次换色调都会在“缩小 0.55 倍”上再叠一次，圆角逐次漂移。
    double _corner = 4;

    public CardBadge(string text = null, CardBadgeTone tone = CardBadgeTone.Neutral)
    {
        Padding = new Thickness(6, 1, 6, 2);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(4);
        VerticalAlignment = VerticalAlignment.Center;
        _text = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Text = text;
        Child = _text;
        _tone = tone;
        ApplyStyle(null, 4);
    }

    public event Action<string> TextChanged;

    public string Text
    {
        get => _textValue;
        set
        {
            _textValue = value ?? "";
            HudTypography.Apply(_text, _textValue);
            var handler = TextChanged;
            if (handler is not null) handler(_textValue);
        }
    }

    public CardBadgeTone Tone
    {
        get => _tone;
        set { _tone = value; ApplyStyle(_style, _corner); }
    }

    public bool Dot { get; set; }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        AutomationProperties.SetName(this, $"徽标 {_textValue}");
        _style = style ?? new StyleSettings();
        _corner = cornerRadius;
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color tone = CardDataStyle.ToneColor(tokens, _tone);

        CornerRadius = new CornerRadius(CardPalette.Corner(Math.Min(6, cornerRadius * 0.55), 2));
        Background = CardPalette.Brush(tone, 0.12);
        BorderBrush = CardPalette.Brush(tone, 0.28);
        _text.FontFamily = CardPalette.ResolveFont(_style.FontFamily);
        _text.FontSize = Math.Max(9, _style.FontSize - 2);
        _text.Foreground = CardPalette.Brush(tone);
    }
}

/// <summary>
/// 标签 / 胶囊：比徽标更圆，适合多个并列；可选“×”移除。
/// </summary>
public sealed class CardTag : Border, ICardFormControl
{
    readonly StackPanel _row;
    readonly TextBlock _text;
    string _textValue = "";
    readonly TextBlock _remove;
    StyleSettings _style;
    CardBadgeTone _tone = CardBadgeTone.Neutral;
    double _corner = 10;
    bool _removable;

    public CardTag(string text = null, CardBadgeTone tone = CardBadgeTone.Neutral)
    {
        Padding = new Thickness(8, 2, 8, 3);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        VerticalAlignment = VerticalAlignment.Center;
        _text = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Text = text;
        _remove = new TextBlock
        {
            Text = "×",
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Hand,
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Center
        };
        _remove.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            var handler = Removed;
            if (handler is not null) handler(this);
        };
        _row = new StackPanel { Orientation = Orientation.Horizontal };
        _row.Children.Add(_text);
        _row.Children.Add(_remove);
        Child = _row;
        _tone = tone;
        ApplyStyle(null, 10);
    }

    public event Action<CardTag> Removed;

    public string Text
    {
        get => _textValue;
        set
        {
            _textValue = value ?? "";
            HudTypography.Apply(_text, _textValue);
        }
    }

    public CardBadgeTone Tone
    {
        get => _tone;
        set { _tone = value; ApplyStyle(_style, _corner); }
    }

    public bool Removable
    {
        get => _removable;
        set
        {
            _removable = value;
            _remove.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        AutomationProperties.SetName(this, $"标签 {_textValue}");
        _style = style ?? new StyleSettings();
        _corner = cornerRadius;
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color tone = CardDataStyle.ToneColor(tokens, _tone);

        CornerRadius = new CornerRadius(CardPalette.Corner(Math.Min(14, cornerRadius + 4), 6));
        Background = CardPalette.Brush(tone, 0.10);
        BorderBrush = CardPalette.Brush(tone, 0.24);

        FontFamily family = CardPalette.ResolveFont(_style.FontFamily);
        _text.FontFamily = family;
        _text.FontSize = Math.Max(9, _style.FontSize - 2);
        _text.Foreground = CardPalette.Brush(tone);
        _remove.FontFamily = family;
        _remove.FontSize = Math.Max(10, _style.FontSize);
        _remove.Foreground = CardPalette.Brush(tone, 0.7);
    }
}

/// <summary>
/// 监控 / 行情 / 任务概览用的小指标块：标题、主数值 + 单位、趋势、说明。
/// </summary>
public sealed class CardMetricTile : Border, ICardFormControl
{
    readonly StackPanel _root;
    readonly TextBlock _title;
    readonly TextBlock _value;
    readonly TextBlock _unit;
    readonly TextBlock _delta;
    readonly TextBlock _caption;
    readonly TextBlock _icon;

    StyleSettings _style;
    double _cornerRadius = 8;
    CardBadgeTone _tone = CardBadgeTone.Accent;
    CardMetricTrend _trend = CardMetricTrend.None;
    string _titleValue = "";
    string _valueText = "";
    string _unitValue = "";
    string _captionValue = "";
    string _deltaValue = "";

    public CardMetricTile(string title = null, string value = "0")
    {
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 8, 10, 8);
        MinWidth = 96;

        _icon = new TextBlock { Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        _title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Title = title;
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(_icon);
        titleRow.Children.Add(_title);

        _value = new TextBlock { VerticalAlignment = VerticalAlignment.Bottom };
        Value = value ?? "0";
        _unit = new TextBlock { Margin = new Thickness(4, 0, 0, 1), VerticalAlignment = VerticalAlignment.Bottom };
        var valueRow = new StackPanel { Orientation = Orientation.Horizontal };
        valueRow.Children.Add(_value);
        valueRow.Children.Add(_unit);

        _delta = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        _caption = new TextBlock { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var foot = new StackPanel { Orientation = Orientation.Horizontal };
        foot.Children.Add(_delta);
        foot.Children.Add(_caption);

        _root = new StackPanel { Orientation = Orientation.Vertical };
        _root.Children.Add(titleRow);
        _root.Children.Add(valueRow);
        _root.Children.Add(foot);
        Child = _root;

        ApplyStyle(null, 8);
    }

    public string Title
    {
        get => _titleValue;
        set { _titleValue = value ?? ""; HudTypography.Apply(_title, _titleValue); }
    }

    public string Value
    {
        get => _valueText;
        set { _valueText = value ?? ""; HudTypography.Apply(_value, _valueText); }
    }

    public string Unit
    {
        get => _unitValue;
        set { _unitValue = value ?? ""; HudTypography.Apply(_unit, _unitValue); }
    }

    public string Caption
    {
        get => _captionValue;
        set { _captionValue = value ?? ""; HudTypography.Apply(_caption, _captionValue); }
    }

    public string Delta
    {
        get => _deltaValue;
        // K-23：Delta 赋值后必须重算趋势标记，否则 SetValue 每帧刷新会把 ▲/▼ 吃掉。
        // 排版接入后文本在 Inlines 里，不能再用 _delta.Text 读回来，所以用字段保存原文。
        set { _deltaValue = value ?? ""; UpdateTrend(); }
    }

    public string Icon
    {
        get => _icon.Text ?? "";
        set
        {
            _icon.Text = value ?? "";
            _icon.Visibility = string.IsNullOrEmpty(_icon.Text) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public CardBadgeTone Tone
    {
        get => _tone;
        set { _tone = value; ApplyStyle(_style, _cornerRadius); }
    }

    public CardMetricTrend Trend
    {
        get => _trend;
        set { _trend = value; UpdateTrend(); }
    }

    /// <summary>一次设置主数值、趋势文字与说明，便于监控卡每帧刷新。</summary>
    public void SetValue(string value, string delta = null, string caption = null)
    {
        Value = value;
        if (delta is not null) Delta = delta;
        if (caption is not null) Caption = caption;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        AutomationProperties.SetName(this, $"指标 {Title} {Value} {Unit}".Trim());
        _style = style ?? new StyleSettings();
        _cornerRadius = cornerRadius;
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);
        Color tone = CardDataStyle.ToneColor(tokens, _tone);

        CornerRadius = new CornerRadius(CardPalette.Corner(Math.Min(14, cornerRadius), 4));
        Background = CardPalette.Brush(tokens.Panel);
        BorderBrush = CardPalette.Brush(tokens.Border);

        FontFamily family = CardPalette.ResolveFont(_style.FontFamily);
        double baseSize = Math.Max(9, _style.FontSize);
        _title.FontFamily = family;
        _title.FontSize = Math.Max(9, baseSize - 2);
        _title.Foreground = CardPalette.Brush(foreground, 0.58);
        _icon.FontFamily = family;
        _icon.FontSize = Math.Max(9, baseSize - 1);
        _icon.Foreground = CardPalette.Brush(tone, 0.9);

        _value.FontFamily = family;
        _value.FontSize = Math.Max(16, baseSize + 10);
        _value.FontWeight = FontWeights.SemiBold;
        _value.Foreground = CardPalette.Brush(foreground, 0.96);
        _unit.FontFamily = family;
        _unit.FontSize = Math.Max(9, baseSize - 2);
        _unit.Foreground = CardPalette.Brush(foreground, 0.55);

        _delta.FontFamily = family;
        _delta.FontSize = Math.Max(9, baseSize - 3);
        _caption.FontFamily = family;
        _caption.FontSize = Math.Max(9, baseSize - 3);
        _caption.Foreground = CardPalette.Brush(tokens.Muted);
        UpdateTrend();
    }

    void UpdateTrend()
    {
        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        Color foreground = CardPalette.TryColor(_style is null ? null : _style.Foreground,
            CardPalette.FallbackForeground);
        string marker;
        Color color;
        switch (_trend)
        {
            case CardMetricTrend.Up: marker = "▲ "; color = tokens.Accent; break;
            case CardMetricTrend.Down: marker = "▼ "; color = tokens.Danger; break;
            case CardMetricTrend.Flat: marker = "■ "; color = tokens.Muted; break;
            default: marker = ""; color = tokens.Muted; break;
        }
        _deltaValue = marker + _deltaValue.TrimStart('▲', '▼', '■', ' ');
        // 趋势标记是符号，数字与单位仍按脚本规则直立，不整块转斜体。
        HudTypography.Apply(_delta, _deltaValue);
        _delta.Foreground = CardPalette.Brush(color);
        _delta.Tag = foreground;
    }
}

// =====================================================================================
// CardGauge / CardProgressRing
// =====================================================================================

/// <summary>
/// 单值仪表盘：240° 圆弧 + 中间数值 + 标签。适合 CPU / 温度 / 音量等单值展示。
/// </summary>
public sealed class CardGauge : FrameworkElement, ICardFormControl
{
    StyleSettings _style;

    // W5-12：令牌与前景色在 ApplyStyle 里算一次（和 CardChartControls 的 _tokens 同一做法），
    // OnRender 每帧只读字段 —— 原来每次重绘都要 new ThemeTokens + 最多 9 次 ColorCode.TryParse。
    ThemeTokens _tokens = ThemeResolver.Resolve(null);
    Color _foreground = CardPalette.FallbackForeground;
    CardBadgeTone _tone = CardBadgeTone.Accent;
    double _value;
    double _minimum;
    double _maximum = 100;
    string _label = "";
    string _unit = "";
    string _valueFormat = "0";

    public CardGauge()
    {
        MinWidth = 96;
        MinHeight = 64;
        SnapsToDevicePixels = true;
    }

    public double Value { get => _value; set { _value = value; InvalidateVisual(); } }
    public double Minimum { get => _minimum; set { _minimum = value; InvalidateVisual(); } }
    public double Maximum { get => _maximum; set { _maximum = value; InvalidateVisual(); } }
    public string Label { get => _label; set { _label = value ?? ""; InvalidateVisual(); } }
    public string Unit { get => _unit; set { _unit = value ?? ""; InvalidateVisual(); } }
    public string ValueFormat { get => _valueFormat; set { _valueFormat = value ?? "0"; InvalidateVisual(); } }
    public CardBadgeTone Tone { get => _tone; set { _tone = value; InvalidateVisual(); } }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        AutomationProperties.SetName(this, $"仪表 {_label} {_value}{_unit}".Trim());
        _style = style ?? new StyleSettings();
        _tokens = ThemeResolver.Resolve(_style);
        _foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 120 : Math.Min(availableSize.Width, 220);
        double height = double.IsInfinity(availableSize.Height) ? 84 : Math.Min(availableSize.Height, 160);
        return new Size(Math.Max(80, width), Math.Max(56, height));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 4 || h < 4) return;

        ThemeTokens tokens = _tokens;
        Color foreground = _foreground;
        Color tone = CardDataStyle.ToneColor(tokens, _tone);
        FontFamily family = CardPalette.ResolveFont(_style?.FontFamily);

        double thickness = Math.Max(3, Math.Min(w, h) * 0.055);
        double pad = thickness + 4;
        double radius = Math.Max(1, Math.Min(w - pad * 2, h - pad * 2) / 2);
        var center = new Point(w / 2, h * 0.58);
        const double start = 150;
        const double sweep = 240;

        DrawArc(dc, center, radius, start, sweep, thickness, CardPalette.Brush(tokens.Border));
        double ratio = Ratio();
        if (ratio > 0.002)
            DrawArc(dc, center, radius, start, sweep * ratio, thickness, CardPalette.Brush(tone));

        // K-34：格式串非法时回退默认格式，不让 OnRender 抛 FormatException。
        string value = CardFormat.Number(_value, _valueFormat) + (_unit ?? "");
        double valueSize = Math.Max(12, Math.Min(30, radius * 0.62));
        var valueText = CardDataStyle.Text(value, family, valueSize, FontWeights.SemiBold,
            CardPalette.Brush(foreground, 0.96), this);
        dc.DrawText(valueText, new Point((w - valueText.Width) / 2, center.Y - valueText.Height * 0.62));

        if (!string.IsNullOrEmpty(_label))
        {
            var label = CardDataStyle.Text(_label, family, Math.Max(8, valueSize * 0.42),
                FontWeights.Normal, CardPalette.Brush(tokens.Muted), this);
            dc.DrawText(label, new Point((w - label.Width) / 2, center.Y + valueText.Height * 0.55));
        }
    }

    double Ratio()
    {
        double span = _maximum - _minimum;
        if (Math.Abs(span) < 1e-9) return 0;
        return Math.Max(0, Math.Min(1, (_value - _minimum) / span));
    }

    static void DrawArc(DrawingContext dc, Point center, double radius, double startDegrees, double sweepDegrees,
                        double thickness, Brush brush)
    {
        if (radius <= 0 || Math.Abs(sweepDegrees) < 0.01) return;

        double start = startDegrees * Math.PI / 180.0;
        double end = (startDegrees + sweepDegrees) * Math.PI / 180.0;
        Point p1 = new(center.X + radius * Math.Cos(start), center.Y + radius * Math.Sin(start));
        Point p2 = new(center.X + radius * Math.Cos(end), center.Y + radius * Math.Sin(end));

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(p1, false, false);
            ctx.ArcTo(p2, new Size(radius, radius), 0, Math.Abs(sweepDegrees) > 180,
                      sweepDegrees >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                      true, false);
        }
        geometry.Freeze();

        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }
}

/// <summary>
/// 圆环进度：完整圆环 + 中央百分比 / 数值。适合下载、任务完成度、配额。
/// </summary>
public sealed class CardProgressRing : FrameworkElement, ICardFormControl
{
    StyleSettings _style;

    // W5-12：同 CardGauge —— 令牌 / 前景色在 ApplyStyle 缓存，OnRender 只读。
    ThemeTokens _tokens = ThemeResolver.Resolve(null);
    Color _foreground = CardPalette.FallbackForeground;
    CardBadgeTone _tone = CardBadgeTone.Accent;
    double _value;
    double _minimum;
    double _maximum = 100;
    string _label = "";
    string _valueFormat = "0'%'";
    bool _showValue = true;
    double _ringThickness = 6;
    PenLineCap _cap = PenLineCap.Round;
    CardMeterShape _shape = CardMeterShape.Auto;

    const int RingSegmentCount = 28;
    const double RingSegmentGapPx = 1.6;
    const double RingSegmentMinPitchPx = 4.0;
    Geometry[] _segmentGeometry;
    double _segmentRadius = -1;
    double _segmentSweep = double.NaN;
    double _segmentCenterX = double.NaN;
    double _segmentCenterY = double.NaN;
    int _segmentCount;

    public CardProgressRing()
    {
        // 30 是紧凑圆环（CardInlineRing 34 DIP）的下限；默认不显式给尺寸时
        // MeasureOverride 仍返回 96，所以大环观感不变，只是不再把显式 34 撑成 64。
        MinWidth = 30;
        MinHeight = 30;
        SnapsToDevicePixels = true;
    }

    public double Value { get => _value; set { _value = value; InvalidateVisual(); } }
    public double Minimum { get => _minimum; set { _minimum = value; InvalidateVisual(); } }
    public double Maximum { get => _maximum; set { _maximum = value; InvalidateVisual(); } }
    public string Label { get => _label; set { _label = value ?? ""; InvalidateVisual(); } }
    public string ValueFormat { get => _valueFormat; set { _valueFormat = value ?? "0"; InvalidateVisual(); } }
    public bool ShowValue { get => _showValue; set { _showValue = value; InvalidateVisual(); } }
    public double RingThickness { get => _ringThickness; set { _ringThickness = Math.Max(2, value); InvalidateVisual(); } }

    /// <summary>
    /// 线帽：Round = 圆角环（默认，保持 2.47 旧观感），Flat = 直角环。
    /// 轨道、满环、弧段三处画笔都必须吃这个值，否则满环与弧段的端头会不一致。
    /// </summary>
    public PenLineCap Cap
    {
        get => _cap;
        set
        {
            if (_cap == value) return;
            _cap = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// 圆环几何形态：Auto（默认）= 沿用 <see cref="Cap"/> 的旧观感；
    /// Square / Round 直接覆盖线帽；Segmented = 28 段直角环（轨道也分段）。
    /// </summary>
    public CardMeterShape Shape
    {
        get => _shape;
        set
        {
            if (_shape == value) return;
            _shape = value;
            InvalidateVisual();
        }
    }

    public CardBadgeTone Tone { get => _tone; set { _tone = value; InvalidateVisual(); } }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        AutomationProperties.SetName(this, $"进度 {_label} {_value}".Trim());
        _style = style ?? new StyleSettings();
        _tokens = ThemeResolver.Resolve(_style);
        _foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // 显式 Width/Height 必须被尊重：CardInlineRing 的小环是 34 DIP，
        // 若仍按“最小 56”测量，列宽/裁剪会把圆环切成一小段。
        bool autoWidth = double.IsNaN(Width);
        bool autoHeight = double.IsNaN(Height);
        double width = autoWidth
            ? (double.IsInfinity(availableSize.Width) ? 96 : Math.Min(availableSize.Width, 180))
            : Width;
        double height = autoHeight
            ? (double.IsInfinity(availableSize.Height) ? 96 : Math.Min(availableSize.Height, 180))
            : Height;
        return new Size(
            autoWidth ? Math.Max(56, width) : Math.Max(1, width),
            autoHeight ? Math.Max(56, height) : Math.Max(1, height));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 4 || h < 4) return;

        ThemeTokens tokens = _tokens;
        Color foreground = _foreground;
        Color tone = CardDataStyle.ToneColor(tokens, _tone);
        FontFamily family = CardPalette.ResolveFont(_style?.FontFamily);

        double thickness = RingThicknessFor(w, h, _ringThickness);
        double radius = RingRadiusFor(w, h, thickness);
        var center = new Point(w / 2, h / 2);
        double ratio = Ratio();
        CardMeterShape shape = ResolveShape();

        if (shape == CardMeterShape.Segmented)
        {
            // K-39 的同一原则：分段几何与颜色无关，按中心 / 半径 / 段数缓存；OnRender 只画。
            DrawSegmentedRing(dc, center, radius, thickness,
                CardPalette.Brush(tokens.Border), CardPalette.Brush(tone), ratio,
                SegmentCountFor(radius));
        }
        else
        {
            PenLineCap cap = shape == CardMeterShape.Square ? PenLineCap.Square
                           : shape == CardMeterShape.Round ? PenLineCap.Round
                           : _cap;
            var track = new Pen(CardPalette.Brush(tokens.Border), thickness)
            {
                StartLineCap = cap,
                EndLineCap = cap
            };
            track.Freeze();
            dc.DrawEllipse(null, track, center, radius, radius);

            if (ratio > 0.002)
            {
                if (ratio >= 0.999)
                {
                    var full = new Pen(CardPalette.Brush(tone), thickness)
                    {
                        StartLineCap = cap,
                        EndLineCap = cap
                    };
                    full.Freeze();
                    dc.DrawEllipse(null, full, center, radius, radius);
                }
                else
                {
                    DrawArc(dc, center, radius, -90, 360 * ratio, thickness, CardPalette.Brush(tone), cap);
                }
            }
        }

        if (!_showValue) return;

        string value = CardFormat.Number(_value, _valueFormat);
        double valueSize = Math.Max(10, Math.Min(30, radius * 0.58));
        var text = CardDataStyle.Text(value, family, valueSize, FontWeights.SemiBold,
            CardPalette.Brush(foreground, 0.96), this);
        dc.DrawText(text, new Point((w - text.Width) / 2,
            center.Y - text.Height / 2 - (string.IsNullOrEmpty(_label) ? 0 : text.Height * 0.28)));

        if (!string.IsNullOrEmpty(_label))
        {
            var label = CardDataStyle.Text(_label, family, Math.Max(8, valueSize * 0.38),
                FontWeights.Normal, CardPalette.Brush(tokens.Muted), this);
            dc.DrawText(label, new Point((w - label.Width) / 2, center.Y + text.Height * 0.42));
        }
    }

    double Ratio()
    {
        double span = _maximum - _minimum;
        if (Math.Abs(span) < 1e-9) return 0;
        return Math.Max(0, Math.Min(1, (_value - _minimum) / span));
    }

    /// <summary>Auto = 旧线帽；显式 Shape 覆盖；全局令牌由设置任务后续加入，缺字段时保持旧观感。</summary>
    CardMeterShape ResolveShape()
    {
        if (_shape != CardMeterShape.Auto) return _shape;
        return CardMeterShapeParser.FromStyle(_style, ring: true);
    }

    static double RingThicknessFor(double w, double h, double requested)
        => Math.Max(2, Math.Min(requested, Math.Min(w, h) * 0.16));

    static double RingRadiusFor(double w, double h, double thickness)
        => Math.Max(1, (Math.Min(w, h) - thickness) / 2 - 3);

    /// <summary>
    /// 分段数：正常尺寸固定 28；34 DIP 小环周长只有约 78px，28 段每段弧长 1.5px、
    /// 间隙 1.3px，会糊成一圈。这里按“每段至少 4px 节距”降到最少 8 段：
    /// 34 DIP / 线宽 3 时约 19 段（节距 4.1px、段长 2.5px、间隙 1.6px）。
    /// </summary>
    internal static int SegmentCountFor(double radius)
    {
        if (radius <= 0) return 8;
        double circumference = 2 * Math.PI * radius;
        if (circumference / RingSegmentCount >= RingSegmentMinPitchPx) return RingSegmentCount;
        int count = (int)Math.Floor(circumference / RingSegmentMinPitchPx);
        return Math.Max(8, Math.Min(RingSegmentCount, count));
    }

    /// <summary>分段角：段间至少 1.6px 弧长、且不超过单步 50%；同时返回像素值供自检断言。</summary>
    internal static (double GapDegrees, double SweepDegrees, double GapPx, double DashPx)
        SegmentAngles(int segments, double radius)
    {
        double step = 360.0 / Math.Max(2, segments);
        double circumference = Math.Max(1, 2 * Math.PI * radius);
        double gap = Math.Min(step * 0.50, 360.0 * RingSegmentGapPx / circumference);
        gap = Math.Max(0.35, gap);
        double sweep = Math.Max(0.35, step - gap);
        return (gap, sweep,
                Math.PI * radius * gap / 180.0,
                Math.PI * radius * sweep / 180.0);
    }

    /// <summary>自检用：紧凑尺寸下的实际线宽 / 半径 / 段数 / 间隙 / 段长 / 外缘。</summary>
    internal static (double Thickness, double Radius, int Segments, double GapPx, double DashPx, double OuterEdge)
        MeasureForTest(double size, double requestedThickness)
    {
        double thickness = RingThicknessFor(size, size, requestedThickness);
        double radius = RingRadiusFor(size, size, thickness);
        int segments = SegmentCountFor(radius);
        (double _, double _, double gapPx, double dashPx) = SegmentAngles(segments, radius);
        return (thickness, radius, segments, gapPx, dashPx, radius + thickness / 2.0);
    }

    /// <summary>分段直角环：轨道段与已填充段都按段绘制，段间留最小 1.6px 视觉间隙。</summary>
    void DrawSegmentedRing(DrawingContext dc, Point center, double radius, double thickness,
                           Brush trackBrush, Brush fillBrush, double ratio, int segments)
    {
        if (radius <= 1 || thickness <= 0 || segments < 2) return;

        (double gap, double sweep, double _, double _) = SegmentAngles(segments, radius);
        double step = 360.0 / segments;

        // 缓存键必须含中心：同一半径但控件宽高变化时，中心会移动，旧几何会画到控件外。
        if (_segmentGeometry is null ||
            _segmentCount != segments ||
            Math.Abs(_segmentRadius - radius) > 0.01 ||
            Math.Abs(_segmentSweep - sweep) > 0.001 ||
            Math.Abs(_segmentCenterX - center.X) > 0.01 ||
            Math.Abs(_segmentCenterY - center.Y) > 0.01)
        {
            _segmentCount = segments;
            _segmentRadius = radius;
            _segmentSweep = sweep;
            _segmentCenterX = center.X;
            _segmentCenterY = center.Y;
            _segmentGeometry = new Geometry[segments];
            for (int i = 0; i < segments; i++)
            {
                double start = -90 + i * step + gap / 2;
                _segmentGeometry[i] = RingArc(center, radius, start, sweep);
            }
        }

        var trackPen = new Pen(trackBrush, thickness)
        {
            StartLineCap = PenLineCap.Flat,
            EndLineCap = PenLineCap.Flat
        };
        trackPen.Freeze();

        var fillPen = new Pen(fillBrush, thickness)
        {
            StartLineCap = PenLineCap.Flat,
            EndLineCap = PenLineCap.Flat
        };
        fillPen.Freeze();

        int filled = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * segments);
        for (int i = 0; i < segments; i++)
            dc.DrawGeometry(null, i < filled ? fillPen : trackPen, _segmentGeometry[i]);
    }

    static Geometry RingArc(Point center, double radius, double startDegrees, double sweepDegrees)
    {
        double start = startDegrees * Math.PI / 180.0;
        double end = (startDegrees + sweepDegrees) * Math.PI / 180.0;
        var p1 = new Point(center.X + radius * Math.Cos(start), center.Y + radius * Math.Sin(start));
        var p2 = new Point(center.X + radius * Math.Cos(end), center.Y + radius * Math.Sin(end));

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(p1, false, false);
            ctx.ArcTo(p2, new Size(radius, radius), 0, sweepDegrees > 180,
                      SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    static void DrawArc(DrawingContext dc, Point center, double radius, double startDegrees, double sweepDegrees,
                        double thickness, Brush brush, PenLineCap cap)
    {
        if (radius <= 0 || Math.Abs(sweepDegrees) < 0.01) return;

        double start = startDegrees * Math.PI / 180.0;
        double end = (startDegrees + sweepDegrees) * Math.PI / 180.0;
        var p1 = new Point(center.X + radius * Math.Cos(start), center.Y + radius * Math.Sin(start));
        var p2 = new Point(center.X + radius * Math.Cos(end), center.Y + radius * Math.Sin(end));

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(p1, false, false);
            ctx.ArcTo(p2, new Size(radius, radius), 0, sweepDegrees > 180,
                      sweepDegrees >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                      true, false);
        }
        geometry.Freeze();

        var pen = new Pen(brush, thickness)
        {
            StartLineCap = cap,
            EndLineCap = cap
        };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }
}

// =====================================================================================
// CardTable
// =====================================================================================

/// <summary>表格列：表头、宽度、单元格取值 / 排序键。</summary>
public sealed class CardTableColumn
{
    public CardTableColumn(string header = null)
    {
        Header = header ?? "";
        Width = new GridLength(1, GridUnitType.Star);
    }

    public string Header { get; set; }

    /// <summary>列宽；默认 1*。固定宽度用 new GridLength(120)。</summary>
    public GridLength Width { get; set; }

    /// <summary>单元格文本；不设置时，若项是 <see cref="CardTableItem"/> 取对应 Cells。</summary>
    public Func<object, string> Value { get; set; }

    /// <summary>排序键；不设置时按 <see cref="Value"/> 的字符串排序。</summary>
    public Func<object, IComparable> SortKey { get; set; }

    public TextAlignment Alignment { get; set; } = TextAlignment.Left;

    public bool Sortable { get; set; } = true;
}

/// <summary>最简单的表格行：按列下标放 Cells。</summary>
public sealed class CardTableItem
{
    public CardTableItem(params object[] cells)
    {
        Cells = cells ?? new object[0];
    }

    public object[] Cells { get; private set; }
    public object Tag { get; set; }

    public string Cell(int index)
    {
        if (IndexOutOfRange(index)) return "";
        object value = Cells[index];
        return value is null ? "" : Convert.ToString(value, CultureInfo.CurrentCulture);
    }

    public void SetCell(int index, object value)
    {
        if (IndexOutOfRange(index)) return;
        Cells[index] = value;
    }

    bool IndexOutOfRange(int index) => index < 0 || index >= Cells.Length;

    public override string ToString()
    {
        var parts = new string[Cells.Length];
        for (int i = 0; i < Cells.Length; i++) parts[i] = Cell(i);
        return string.Join(" | ", parts);
    }
}

/// <summary>
/// 卡片内表格：表头、虚拟化行、列宽、点击表头排序、单选 / 多选、双击 / 回车激活。
/// </summary>
public sealed class CardTable : Grid, ICardFormControl
{
    readonly Grid _header;
    readonly Border _headerHost;
    readonly CardTableListBox _list;
    readonly Border _emptyHost;
    readonly TextBlock _emptyText;
    readonly ObservableCollection<CardTableColumn> _columns = new();
    readonly ObservableCollection<object> _rows = new();
    readonly CardTableRowComparer _comparer;

    ListCollectionView _view;
    IList _externalItems;
    StyleSettings _style;

    // W5-12：表头按列重建时原来每列都 ThemeResolver.Resolve 一次，这里随 ApplyStyle 缓存。
    ThemeTokens _tokens = ThemeResolver.Resolve(null);
    double _cornerRadius = 8;
    string _emptyTextValue = "暂无数据";
    int _sortIndex = -1;
    bool _sortDescending;

    // K-35：排序前的先后次序快照。WPF 的 CustomSort 底层排序不稳定，主键相同的行会乱跳；
    // 用它当次级比较键，保证同一份数据排两次结果一致、同主键内保持原有先后。
    readonly Dictionary<object, int> _stableOrder = new(ReferenceEqualityComparer.Instance);

    public CardTable()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        MinHeight = 80;

        _header = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        _headerHost = new Border
        {
            Child = _header,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 4)
        };
        Children.Add(_headerHost);
        SetRow(_headerHost, 0);

        _list = new CardTableListBox
        {
            Table = this,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            SelectionMode = SelectionMode.Single,
            MinHeight = 60
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
        VirtualizingPanel.SetIsVirtualizing(_list, true);
        VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(_list, true);
        _list.SelectionChanged += (s, e) =>
        {
            var handler = SelectionChanged;
            if (handler is not null) handler(this, e);
        };
        _list.MouseDoubleClick += (s, e) => RaiseActivated();
        _list.PreviewKeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            RaiseActivated();
        };
        Children.Add(_list);
        SetRow(_list, 1);

        _emptyText = new TextBlock
        {
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 12, 16, 12)
        };
        HudTypography.Apply(_emptyText, _emptyTextValue);
        _emptyHost = new Border { Child = _emptyText, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        SetRow(_emptyHost, 1);
        Children.Add(_emptyHost);

        _comparer = new CardTableRowComparer(this);
        _rows.CollectionChanged += (s, e) => { RefreshView(); RefreshEmpty(); };
        _columns.CollectionChanged += (s, e) => RebuildColumns();

        _view = new ListCollectionView(_rows);
        _list.ItemsSource = _view;

        ApplyStyle(null, 8);
    }

    public ObservableCollection<CardTableColumn> Columns => _columns;
    public ObservableCollection<object> Rows => _rows;

    /// <summary>设置外部数据源；传入集合后 <see cref="Rows"/> 不再控制显示。</summary>
    public IEnumerable ItemsSource
    {
        get => _view is null ? null : _view.SourceCollection as IEnumerable;
        set
        {
            if (_view is not null)
            {
                _view.CustomSort = null;
                _list.ItemsSource = null;
                _view = null;
            }

            _externalItems = value as IList;
            IEnumerable source = value;
            if (_externalItems is null && value is not null)
            {
                var copy = new List<object>();
                foreach (object item in value) copy.Add(item);
                _externalItems = copy;
                source = copy;
            }

            _view = new ListCollectionView(_externalItems ?? new List<object>());
            _view.CustomSort = _sortIndex >= 0 ? _comparer : null;
            _list.ItemsSource = _view;
            RefreshEmpty();
        }
    }

    public SelectionMode SelectionMode
    {
        get => _list.SelectionMode; set => _list.SelectionMode = value;
    }

    public object SelectedItem
    {
        get => _list.SelectedItem; set => _list.SelectedItem = value;
    }

    public int SelectedIndex
    {
        get => _list.SelectedIndex; set => _list.SelectedIndex = value;
    }

    public IList SelectedItems => _list.SelectedItems;
    public bool IsEmpty => _list.Items.Count == 0;
    public int Count => _list.Items.Count;

    /// <summary>当前视图顺序（排序后）的第 index 项；越界返回 null。</summary>
    public object GetItem(int index) => index >= 0 && index < _list.Items.Count ? _list.Items[index] : null;
    public int SortColumnIndex => _sortIndex;
    public bool SortDescending => _sortDescending;

    public string EmptyText
    {
        get => _emptyTextValue;
        set
        {
            _emptyTextValue = value ?? "";
            HudTypography.Apply(_emptyText, _emptyTextValue);
        }
    }

    public event SelectionChangedEventHandler SelectionChanged;
    public event Action<object> ItemActivated;
    public event Action<int, bool> SortChanged;

    public CardTableColumn AddColumn(string header, Func<object, string> value = null,
                                     Func<object, IComparable> sortKey = null, GridLength? width = null,
                                     TextAlignment alignment = TextAlignment.Left)
    {
        var column = new CardTableColumn(header)
        {
            Value = value,
            SortKey = sortKey,
            Alignment = alignment
        };
        if (width.HasValue) column.Width = width.Value;
        _columns.Add(column);
        return column;
    }

    public CardTableItem AddRow(params object[] cells)
    {
        var item = new CardTableItem(cells);
        _rows.Add(item);
        return item;
    }

    public void ClearRows()
    {
        if (_externalItems is not null) _externalItems.Clear();
        else _rows.Clear();
        RefreshView();
        RefreshEmpty();
    }

    public void SetEmptyText(string text) => EmptyText = text;

    public void ScrollToEnd()
    {
        if (_list.Items.Count == 0) return;
        _list.ScrollIntoView(_list.Items[_list.Items.Count - 1]);
    }

    public void SortBy(int columnIndex, bool descending)
    {
        if (columnIndex < 0 || columnIndex >= _columns.Count) return;
        _sortIndex = columnIndex;
        _sortDescending = descending;
        if (_view is not null)
        {
            // K-35：先记下当前次序当次级键；CustomSort 赋值本身会触发一次刷新，
            // 只有重复点击同一列（实例没变）时才需要补一次显式刷新，绝不再叠第二次。
            CaptureStableOrder();
            if (ReferenceEquals(_view.CustomSort, _comparer)) _view.Refresh();
            else _view.CustomSort = _comparer;
        }
        RebuildHeader();
        var handler = SortChanged;
        if (handler is not null) handler(columnIndex, descending);
    }

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style ?? new StyleSettings();
        _cornerRadius = cornerRadius;

        ThemeTokens tokens = ThemeResolver.Resolve(_style);
        _tokens = tokens;
        Color foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(_style.FontFamily);
        double size = Math.Max(9, _style.FontSize - 1);

        _headerHost.Background = CardPalette.Brush(tokens.Panel);
        _headerHost.BorderBrush = CardPalette.Brush(tokens.Border);

        _list.FontFamily = family;
        _list.FontSize = size;
        _list.Foreground = CardPalette.Brush(foreground);
        _list.ItemContainerStyle = CardDataStyle.TableRowStyle(
            tokens, foreground, _cornerRadius, EndfieldVisuals.SelectionBar(_style));

        _emptyText.FontFamily = family;
        _emptyText.FontSize = size;
        _emptyText.Foreground = CardPalette.Brush(tokens.Muted);
        _emptyHost.BorderThickness = new Thickness(1);
        _emptyHost.BorderBrush = CardPalette.Brush(tokens.Border);
        _emptyHost.CornerRadius = new CornerRadius(6);

        CliScrollBars.Apply(this, tokens.Scrollbar, tokens.ScrollbarHot);
        RebuildColumns();
    }

    internal string CellText(object item, int index)
    {
        if (index < 0 || index >= _columns.Count) return "";
        CardTableColumn column = _columns[index];
        if (column.Value is not null) return column.Value(item) ?? "";
        var row = item as CardTableItem;
        return row is null ? "" : row.Cell(index);
    }

    internal TextAlignment CellAlignment(int index) => index >= 0 && index < _columns.Count ? _columns[index].Alignment : TextAlignment.Left;

    internal GridLength ColumnWidth(int index) => index >= 0 && index < _columns.Count ? _columns[index].Width : new GridLength(1, GridUnitType.Star);

    internal int ColumnCount => _columns.Count;

    internal IComparable SortKeyOf(object item, int index)
    {
        if (index < 0 || index >= _columns.Count) return null;
        CardTableColumn column = _columns[index];
        if (column.SortKey is not null) return column.SortKey(item);
        return CellText(item, index);
    }

    void RebuildColumns()
    {
        RebuildHeader();

        // K-35：原来这里先 Items.Refresh() 再 _view.Refresh() —— 同一份视图被刷新两遍，
        // 容器也重建两遍。Items 的刷新就是转调视图刷新，保留一次即可。
        _view.Refresh();
    }

    /// <summary>K-35：刷新前记下每一项的先后位置，作为主键相同时的次级比较键。</summary>
    void CaptureStableOrder()
    {
        _stableOrder.Clear();
        if (_view is null) return;

        int index = 0;
        foreach (object item in _view)
        {
            if (item is null) continue;
            _stableOrder[item] = index++;
        }
    }

    /// <summary>主键相同（或类型不同已按字符串相等）时的稳定比较：沿用排序前的次序。</summary>
    internal int StableCompare(object x, object y)
    {
        bool hasLeft = _stableOrder.TryGetValue(x, out int left);
        bool hasRight = _stableOrder.TryGetValue(y, out int right);
        if (hasLeft && hasRight) return left.CompareTo(right);
        if (hasLeft) return -1;
        if (hasRight) return 1;

        // 排序后新加进来的行没有快照：按显示文本兜底，至少结果是确定的。
        return string.Compare(CellText(x, _sortIndex), CellText(y, _sortIndex), StringComparison.Ordinal);
    }

    void RebuildHeader()
    {
        _header.Children.Clear();
        _header.ColumnDefinitions.Clear();

        for (int i = 0; i < _columns.Count; i++)
        {
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = _columns[i].Width });
            CardTableColumn column = _columns[i];
            string label = column.Header ?? "";
            if (_sortIndex == i) label += _sortDescending ? "  ▼" : "  ▲";

            var text = new TextBlock
            {
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = Alignment(column.Alignment),
                FontFamily = CardPalette.ResolveFont(_style is null ? null : _style.FontFamily),
                FontSize = Math.Max(9, (_style is null ? 13 : _style.FontSize) - 2),
                Foreground = CardPalette.Brush(_tokens.Muted)
            };
            HudTypography.Apply(text, label);
            var host = new Border
            {
                Child = text,
                Padding = new Thickness(6, 4, 6, 4),
                Background = Brushes.Transparent,
                Cursor = column.Sortable ? Cursors.Hand : Cursors.Arrow
            };
            int index = i;
            if (column.Sortable)
            {
                host.MouseLeftButtonUp += (s, e) =>
                {
                    bool desc = _sortIndex == index && !_sortDescending;
                    SortBy(index, desc);
                };
            }
            Grid.SetColumn(host, i);
            _header.Children.Add(host);
        }
    }

    static HorizontalAlignment Alignment(TextAlignment alignment)
    {
        switch (alignment)
        {
            case TextAlignment.Center: return HorizontalAlignment.Center;
            case TextAlignment.Right: return HorizontalAlignment.Right;
            default: return HorizontalAlignment.Left;
        }
    }

    void RefreshView()
    {
        if (_view is null) return;
        _view.Refresh();
    }

    void RefreshEmpty()
    {
        int count = _view is null ? 0 : _view.Count;
        _emptyHost.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_view is not null && count == 0) HudTypography.Apply(_emptyText, _emptyTextValue);
    }

    void RaiseActivated()
    {
        object item = _list.SelectedItem;
        if (item is null) return;
        var handler = ItemActivated;
        if (handler is not null) handler(item);
    }

    sealed class CardTableListBox : ListBox
    {
        public CardTable Table;

        protected override DependencyObject GetContainerForItemOverride() => new CardTableRow();

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            var row = element as CardTableRow;
            if (row is not null) row.Build(Table, item);
        }
    }

    sealed class CardTableRow : ListBoxItem
    {
        public void Build(CardTable table, object item)
        {
            if (table is null) return;

            var grid = new Grid();
            for (int i = 0; i < table.ColumnCount; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = table.ColumnWidth(i) });
                var cell = new TextBlock
                {
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = table.CellAlignment(i) == TextAlignment.Center
                        ? HorizontalAlignment.Center
                        : table.CellAlignment(i) == TextAlignment.Right
                            ? HorizontalAlignment.Right
                            : HorizontalAlignment.Left
                };
                HudTypography.Apply(cell, table.CellText(item, i));
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            Content = grid;
        }
    }

    sealed class CardTableRowComparer : IComparer
    {
        readonly CardTable _table;

        public CardTableRowComparer(CardTable table) { _table = table; }

        public int Compare(object x, object y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;

            IComparable left = _table.SortKeyOf(x, _table.SortColumnIndex);
            IComparable right = _table.SortKeyOf(y, _table.SortColumnIndex);
            int result = CompareKeys(left, right);
            if (_table.SortDescending) result = -result;

            // 稳定排序（K-35）：主键相同沿用排序前的先后次序；降序不翻转次级键。
            return result != 0 ? result : _table.StableCompare(x, y);
        }

        /// <summary>
        /// K-35：混合类型的列（数字和文本混排）直接 CompareTo 会抛 ArgumentException，
        /// 异常从 ListCollectionView 的排序里冒出来就是 UI 线程崩溃。类型不同一律按
        /// 不区分区域性的字符串比较；同类型仍走原生比较，坏了也只按字符串兜底并记日志。
        /// </summary>
        int CompareKeys(IComparable left, IComparable right)
        {
            if (left is null) return right is null ? 0 : -1;
            if (right is null) return 1;

            if (left.GetType() != right.GetType())
                return CompareAsText(left, right);

            try
            {
                return left.CompareTo(right);
            }
            catch (ArgumentException ex)
            {
                Log.Warn($"表格第 {_table.SortColumnIndex + 1} 列的排序键不可比较，已按字符串排序：{ex.Message}");
                return CompareAsText(left, right);
            }
        }

        static int CompareAsText(IComparable left, IComparable right) =>
            string.Compare(Convert.ToString(left, CultureInfo.CurrentCulture),
                           Convert.ToString(right, CultureInfo.CurrentCulture),
                           StringComparison.Ordinal);
    }
}

/// <summary>数据控件共用的颜色 / 文本工具。</summary>
internal static class CardDataStyle
{
    /// <summary>
    /// W5-05：状态色的<b>唯一</b>映射。成功 / 警告 / 危险一律取主题令牌（用户能在主题里配），
    /// 强调 / 信息取 <see cref="ThemeTokens.Accent"/>，中性取 <see cref="ThemeTokens.Muted"/>。
    ///
    /// 此前同一语义有四套实现：状态行读令牌、徽标把 Success 归到强调蓝、Toast 硬编码
    /// <c>#3FB950</c> / <c>#D29922</c>、时间线把 Success 归强调色 —— 用户在同一张卡片上
    /// 能看到两个不同的“成功”色。现在 <see cref="CardStatus"/>、<see cref="CardBadge"/> /
    /// <see cref="CardTag"/> / <see cref="CardMetricTile"/> / <see cref="CardGauge"/> /
    /// <see cref="CardProgressRing"/>、<see cref="CardToast"/>、<see cref="CardTimelineItem"/>
    /// 都转调这里。
    ///
    /// 默认观感不变：<see cref="ThemeTokens.Success"/> 未配置时等于 Accent、
    /// <see cref="ThemeTokens.Warning"/> 未配置时等于前景 0.9。
    /// </summary>
    public static Color ToneColor(ThemeTokens tokens, CardBadgeTone tone)
    {
        switch (tone)
        {
            case CardBadgeTone.Success: return tokens.Success;
            case CardBadgeTone.Warning: return tokens.Warning;
            case CardBadgeTone.Danger: return tokens.Danger;
            case CardBadgeTone.Info:
            case CardBadgeTone.Accent: return tokens.Accent;
            default: return tokens.Muted;
        }
    }

    /// <summary>W5-05：Toast 语气 → 上面那份状态色映射（只翻译枚举，不另写颜色）。</summary>
    public static Color ToneColor(ThemeTokens tokens, CardToastTone tone)
    {
        switch (tone)
        {
            case CardToastTone.Success: return ToneColor(tokens, CardBadgeTone.Success);
            case CardToastTone.Warning: return ToneColor(tokens, CardBadgeTone.Warning);
            case CardToastTone.Danger: return ToneColor(tokens, CardBadgeTone.Danger);
            default: return ToneColor(tokens, CardBadgeTone.Info);
        }
    }

    /// <summary>W5-05：时间线语气 → 上面那份状态色映射（只翻译枚举，不另写颜色）。</summary>
    public static Color ToneColor(ThemeTokens tokens, CardTimelineTone tone)
    {
        switch (tone)
        {
            case CardTimelineTone.Accent: return ToneColor(tokens, CardBadgeTone.Accent);
            case CardTimelineTone.Success: return ToneColor(tokens, CardBadgeTone.Success);
            case CardTimelineTone.Warning: return ToneColor(tokens, CardBadgeTone.Warning);
            case CardTimelineTone.Danger: return ToneColor(tokens, CardBadgeTone.Danger);
            default: return ToneColor(tokens, CardBadgeTone.Neutral);
        }
    }

    public static FormattedText Text(string text, FontFamily family, double size, FontWeight weight,
                                    Brush brush, Visual owner)
    {
        double pixelsPerDip = 1.0;
        try
        {
            pixelsPerDip = VisualTreeHelper.GetDpi(owner).PixelsPerDip;
        }
        catch (InvalidOperationException ex)
        {
            // W5-14：owner 还没接进合成树时 GetDpi 会抛这个（唯一真实原因），此时按 1.0 画。
            // 降级原因必须进日志；用 Debug 是因为它可能每帧命中，Warn 会刷爆日志队列。
            Log.Debug($"读取 DPI 失败，按 1.0 绘制文字：{ex.Message}");
        }

        return new FormattedText(
            text ?? "",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(family ?? new FontFamily("Microsoft YaHei UI"), FontStyles.Normal,
                         weight, FontStretches.Normal),
            Math.Max(1, size),
            brush,
            pixelsPerDip);
    }

    public static Style TableRowStyle(ThemeTokens tokens, Color foreground, double cornerRadius,
                                      bool selectionBar = true)
    {
        bool bar = selectionBar;
        string contentMargin = bar ? "4,0,0,0" : "0";
        string barSetter = bar
            ? "<Setter TargetName=\"Bar\" Property=\"Visibility\" Value=\"Visible\"/>"
            : "";
        double selectedAlpha = bar ? 0.24 : 0.16;

        const string templateXaml =
            "<ControlTemplate TargetType=\"ListBoxItem\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "<Border x:Name=\"ItemHost\" Background=\"{TemplateBinding Background}\" Padding=\"{TemplateBinding Padding}\" CornerRadius=\"0\">" +
            "<Grid>" +
            "<ContentPresenter Margin=\"%CONTENTMARGIN%\" HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\" VerticalAlignment=\"Center\"/>" +
            "<Border x:Name=\"Bar\" Width=\"2\" HorizontalAlignment=\"Left\" " +
            "VerticalAlignment=\"Stretch\" Background=\"%BAR%\" Visibility=\"Collapsed\"/>" +
            "</Grid></Border>" +
            "<ControlTemplate.Triggers><Trigger Property=\"IsSelected\" Value=\"True\">" +
            "%BARSETTER%" +
            "</Trigger></ControlTemplate.Triggers></ControlTemplate>";

        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 5, 6, 5)));
        style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0, 0, 1)));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(foreground)));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
        string finalTemplate = templateXaml
            .Replace("%BAR%", ThemeResolver.WithAlpha(tokens.Accent, 0.9).ToString())
            .Replace("%CONTENTMARGIN%", contentMargin)
            .Replace("%BARSETTER%", barSetter);

        // K-29：行模板只跟前景色 / 强调色 / 选项有关，按它们缓存；解析失败保持默认行样式。
        ControlTemplate rowTemplate = CardTemplates.Get(
            $"CardTable.Row|{CardTemplates.Hex(foreground)}|{CardTemplates.Hex(tokens.Accent)}|{contentMargin}|{barSetter}",
            () => (ControlTemplate)XamlReader.Parse(finalTemplate), "表格行模板");
        if (rowTemplate is not null)
            style.Setters.Add(new Setter(Control.TemplateProperty, rowTemplate));

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BackgroundProperty, CardPalette.Brush(foreground, 0.06)));
        style.Triggers.Add(hover);

        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Control.BackgroundProperty, CardPalette.Brush(tokens.Accent, selectedAlpha)));
        style.Triggers.Add(selected);

        return style;
    }
}
