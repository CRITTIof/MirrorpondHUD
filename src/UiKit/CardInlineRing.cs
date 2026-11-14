using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 低调圆环（2.49.2）：一行里“左侧项目名 + 中间百分数 / 分数 + 右侧小圆环”。
///
/// 为什么单独做成控件：账号卡 / 数据仪表卡都要在数据行右侧放一个 30–36 DIP 的小圆环，
/// 但 <see cref="CardProgressRing"/> 是“环 + 居中大数值”的展示型控件，塞进列表行会把行高
/// 撑到 64px 以上。这里只复用它的 Shape 绘制（同一个 <see cref="CardMeterShape"/> 与主题色），
/// 布局压到单行，圆环不画内部数值，数值由左侧 TextBlock 负责。
///
/// 数值文本默认按 <see cref="FractionMode"/> 自动生成；需要“181/199”这类精确读数时
/// 直接给 <see cref="ValueText"/> 赋字符串即可，之后 Value 变化不会覆盖显式文本。
/// </summary>
public sealed class CardInlineRing : Grid, ICardFormControl
{
    const double DefaultRingSize = 34;
    const double DefaultRingThickness = 3;

    readonly TextBlock _label;
    readonly TextBlock _value;
    readonly CardProgressRing _ring;

    string _valueOverride;
    bool _fractionMode;
    CardBadgeTone _tone = CardBadgeTone.Accent;
    double _ringSize = DefaultRingSize;
    double _ringThickness = DefaultRingThickness;
    string _percentFormat = "0";
    string _fractionFormat = "0.##";

    public CardInlineRing(string label = null)
    {
        SnapsToDevicePixels = true;
        MinHeight = 30;

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _label = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Children.Add(_label);

        _value = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 8, 0)
        };
        SetColumn(_value, 1);
        Children.Add(_value);

        _ring = new CardProgressRing
        {
            ShowValue = false,
            MinWidth = 0,
            MinHeight = 0,
            Width = _ringSize,
            Height = _ringSize,
            RingThickness = _ringThickness,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        SetColumn(_ring, 2);
        Children.Add(_ring);

        Label = label;
        ApplyStyle(null, 8);
        UpdateValueText();
    }

    /// <summary>左侧项目名（CPU / 理智 / 每日任务……）。</summary>
    public string Label
    {
        get => _label.Text ?? "";
        set
        {
            _label.Text = value ?? "";
            UpdateAutomationName();
        }
    }

    /// <summary>当前值；百分比模式按 Minimum–Maximum 夹取，分数模式显示原值。</summary>
    public double Value
    {
        get => _ring.Value;
        set
        {
            _ring.Value = value;
            UpdateValueText();
            UpdateAutomationName();
        }
    }

    /// <summary>百分比下限，默认 0。</summary>
    public double Minimum
    {
        get => _ring.Minimum;
        set { _ring.Minimum = value; UpdateValueText(); }
    }

    /// <summary>百分比上限，默认 100；分数模式也用作分母。</summary>
    public double Maximum
    {
        get => _ring.Maximum;
        set { _ring.Maximum = value; UpdateValueText(); }
    }

    /// <summary>
    /// 显示文本。默认自动生成（百分数 / 分数）；赋非空字符串后固定使用它，
    /// 赋 null / 空串恢复自动生成。
    /// </summary>
    public string ValueText
    {
        get => _value.Text ?? "";
        set
        {
            _valueOverride = string.IsNullOrEmpty(value) ? null : value;
            UpdateValueText();
        }
    }

    /// <summary>true = “181/199”，false（默认）= “91%”。</summary>
    public bool FractionMode
    {
        get => _fractionMode;
        set
        {
            if (_fractionMode == value) return;
            _fractionMode = value;
            UpdateValueText();
        }
    }

    /// <summary>圆环形态；Auto 时跟随全局 RingShape / 旧线帽。</summary>
    public CardMeterShape Shape
    {
        get => _ring.Shape;
        set => _ring.Shape = value;
    }

    /// <summary>圆环语气色，默认强调色。</summary>
    public CardBadgeTone Tone
    {
        get => _tone;
        set { _tone = value; _ring.Tone = value; }
    }

    /// <summary>圆环直径（DIP），建议 30–36；超出范围会自动夹紧。</summary>
    public double RingSize
    {
        get => _ringSize;
        set
        {
            double next = Math.Max(24, Math.Min(48, value));
            if (Math.Abs(_ringSize - next) < 0.01) return;
            _ringSize = next;
            _ring.Width = next;
            _ring.Height = next;
        }
    }

    /// <summary>圆环线宽（DIP），默认 3；超出范围会自动夹紧。</summary>
    public double RingThickness
    {
        get => _ringThickness;
        set
        {
            double next = Math.Max(1.5, Math.Min(8, value));
            if (Math.Abs(_ringThickness - next) < 0.01) return;
            _ringThickness = next;
            _ring.RingThickness = next;
        }
    }

    /// <summary>百分比格式，默认 "0"（显示为 91%）。</summary>
    public string PercentFormat
    {
        get => _percentFormat;
        set { _percentFormat = string.IsNullOrWhiteSpace(value) ? "0" : value; UpdateValueText(); }
    }

    /// <summary>分数格式，默认 "0.##"（181/199、12.5/20）。</summary>
    public string FractionFormat
    {
        get => _fractionFormat;
        set { _fractionFormat = string.IsNullOrWhiteSpace(value) ? "0.##" : value; UpdateValueText(); }
    }

    /// <summary>内层圆环，需要更细的控制（Cap / 自定义 ValueFormat）时可直接访问。</summary>
    public CardProgressRing InnerRing => _ring;

    /// <summary>一次设置数值与显示文本；text 为 null / 空串时按当前模式自动生成。</summary>
    public void SetValue(double value, string text = null)
    {
        _ring.Value = value;
        if (text is not null) _valueOverride = string.IsNullOrEmpty(text) ? null : text;
        UpdateValueText();
        UpdateAutomationName();
    }

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        StyleSettings s = style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, Color.FromRgb(0xE6, 0xED, 0xF3));
        FontFamily family = CardPalette.ResolveFont(s.FontFamily);
        FontFamily mono = CardPalette.ResolveFont(tokens.MonoFont);
        double size = Math.Max(10, s.FontSize - 1);

        _label.FontFamily = family;
        _label.FontSize = size;
        _label.Foreground = CardPalette.Brush(foreground, 0.70);

        _value.FontFamily = mono;
        _value.FontSize = size;
        _value.Foreground = CardPalette.Brush(foreground, 0.94);
        Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);

        _ring.Width = _ringSize;
        _ring.Height = _ringSize;
        _ring.MinWidth = 0;
        _ring.MinHeight = 0;
        _ring.RingThickness = _ringThickness;
        _ring.Tone = _tone;
        _ring.ApplyStyle(s, cornerRadius);

        UpdateValueText();
        UpdateAutomationName();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    void UpdateValueText() => _value.Text = _valueOverride ?? AutoValueText();

    string AutoValueText()
    {
        if (_fractionMode)
            return CardFormat.Number(_ring.Value, _fractionFormat)
                   + "/" + CardFormat.Number(_ring.Maximum, _fractionFormat);

        double span = _ring.Maximum - _ring.Minimum;
        double percent = span > 0.000001 ? (_ring.Value - _ring.Minimum) / span * 100.0 : 0;
        percent = Math.Max(0, Math.Min(100, percent));
        return CardFormat.Number(percent, _percentFormat) + "%";
    }

    void UpdateAutomationName() => AutomationProperties.SetName(this, (Label + " " + ValueText).Trim());
}
