using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 卡片里的表单控件统一换肤入口。插件实现 <c>ICardStyleAware</c> 时，
/// 对每个表单控件调用 <see cref="ApplyStyle"/> 即可跟随主题变化。
/// </summary>
public interface ICardFormControl
{
    void ApplyStyle(StyleSettings style, double cornerRadius);
}

/// <summary>
/// 主题化滑块：标题 + 当前值 + 圆角滑轨 + 圆形拖动块。
/// 用于音量 / 透明度 / 阈值等数值设置。
/// </summary>
public sealed class CardSlider : Grid, ICardFormControl
{
    readonly TextBlock _label;
    string _labelValue = "";
    readonly TextBlock _valueText;
    readonly Slider _slider;

    StyleSettings _style;
    ThemeTokens _tokens;
    Color _foreground;
    bool _updating;

    public CardSlider(string label = null, double minimum = 0, double maximum = 100, double value = 0)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        _valueText = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_label);
        SetColumn(_valueText, 1);
        header.Children.Add(_valueText);
        Children.Add(header);

        _slider = new Slider
        {
            Minimum = minimum,
            Maximum = Math.Max(minimum, maximum),
            SmallChange = 1,
            LargeChange = Math.Max(1, (maximum - minimum) / 10.0),
            IsMoveToPointEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 3, 0, 0)
        };
        _slider.ValueChanged += (s, e) =>
        {
            UpdateValueText();
            if (!_updating) RaiseValueChanged(_slider.Value);
        };
        SetRow(_slider, 1);
        Children.Add(_slider);

        Step = 1;
        Label = label;
        Value = value;
        ApplyStyle(null, 8);
    }

    public event Action<double> ValueChanged;

    public Slider InnerSlider => _slider;

    public string Label
    {
        get => _labelValue;
        set { _labelValue = value ?? ""; HudTypography.Apply(_label, _labelValue); }
    }

    public double Minimum
    {
        get => _slider.Minimum;
        set
        {
            _slider.Minimum = value;
            if (_slider.Maximum < value) _slider.Maximum = value;
            RefreshValueText();
        }
    }

    public double Maximum
    {
        get => _slider.Maximum;
        set
        {
            _slider.Maximum = Math.Max(_slider.Minimum, value);
            RefreshValueText();
        }
    }

    public double Value
    {
        get => _slider.Value;
        set
        {
            _updating = true;
            try { _slider.Value = Math.Max(_slider.Minimum, Math.Min(_slider.Maximum, value)); }
            finally { _updating = false; }
            RefreshValueText();
        }
    }

    /// <summary>数值显示格式，默认 0.##。</summary>
    public string ValueFormat { get; set; } = "0.##";

    double _step = 1;

    /// <summary>拖动步进；0 = 连续拖动。</summary>
    public double Step
    {
        get => _step;
        set
        {
            _step = Math.Max(0, value);
            _slider.SmallChange = _step > 0 ? _step : 1;
            _slider.TickFrequency = _step;
            _slider.IsSnapToTickEnabled = _step > 0;
        }
    }

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style ?? new StyleSettings();
        _tokens = ThemeResolver.Resolve(_style);
        _foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);

        FontFamily family = CardPalette.ResolveFont(_style.FontFamily);
        _label.FontFamily = family;
        _label.FontSize = Math.Max(10, _style.FontSize - 1);
        _label.Foreground = CardPalette.Brush(_foreground, 0.72);
        _valueText.FontFamily = family;
        _valueText.FontSize = Math.Max(10, _style.FontSize - 1);
        _valueText.Foreground = CardPalette.Brush(_foreground, 0.92);

        _slider.Template = BuildSliderTemplate(
            CardPalette.Brush(_tokens.Muted, 0.18),
            CardPalette.Brush(_tokens.Accent),
            CardPalette.Brush(_foreground, 0.18));
        _slider.MinHeight = 22;
        RefreshValueText();
    }

    void RefreshValueText() => UpdateValueText();

    // K-34：格式串来自设置，非法格式不能让 ToString 抛 FormatException（旧实现会直接崩 UI）。
    void UpdateValueText() => _valueText.Text = CardFormat.Number(_slider.Value, ValueFormat);

    void RaiseValueChanged(double value)
    {
        Action<double> handler = ValueChanged;
        if (handler is not null) handler(value);
    }

    static ControlTemplate BuildSliderTemplate(Brush track, Brush accent, Brush border)
    {
        string xaml =
            "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"{x:Type Slider}\">" +
            "<Grid Height=\"22\" Background=\"Transparent\">" +
            "<Border Height=\"4\" CornerRadius=\"2\" Background=\"" + track + "\" VerticalAlignment=\"Center\"/>" +
            "<Track x:Name=\"PART_Track\" VerticalAlignment=\"Center\">" +
            "<Track.DecreaseRepeatButton><RepeatButton IsTabStop=\"False\" Focusable=\"False\">" +
            "<RepeatButton.Template><ControlTemplate TargetType=\"{x:Type RepeatButton}\">" +
            "<Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template>" +
            "</RepeatButton></Track.DecreaseRepeatButton>" +
            "<Track.Thumb><Thumb Width=\"14\" Height=\"14\">" +
            "<Thumb.Template><ControlTemplate TargetType=\"{x:Type Thumb}\">" +
            "<Border CornerRadius=\"7\" Background=\"" + accent + "\" BorderThickness=\"2\" BorderBrush=\"" + border + "\"/>" +
            "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
            "<Track.IncreaseRepeatButton><RepeatButton IsTabStop=\"False\" Focusable=\"False\">" +
            "<RepeatButton.Template><ControlTemplate TargetType=\"{x:Type RepeatButton}\">" +
            "<Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template>" +
            "</RepeatButton></Track.IncreaseRepeatButton>" +
            "</Track></Grid></ControlTemplate>";

        // K-29：模板只由这三个颜色决定，按颜色缓存，换肤不重解析。
        return CardTemplates.Get(
            $"CardForm.Slider|{CardTemplates.KeyOf(track)}|{CardTemplates.KeyOf(accent)}|{CardTemplates.KeyOf(border)}",
            () => (ControlTemplate)XamlReader.Parse(xaml), "滑块模板");
    }
}

/// <summary>主题化开关：方形勾选框 + 文案；继承 CheckBox 的 Checked/Unchecked。</summary>
public sealed class CardToggle : CheckBox, ICardFormControl
{
    // 换肤每次都会走 ApplyStyle；全局样式缺失属于环境问题，只告警一次，避免刷屏。
    static bool _warnedMissingGlobalStyle;

    // XAML 里 <ui:CardToggle .../> 必须有无参构造：可选参数构造在 XAML 反射里会走
    // DynamicMethodRuntime.CreateInstanceWithCtor，实测在 Measure 阶段抛 NullReferenceException。
    public CardToggle() : this(null) { }

    public CardToggle(string text)
    {
        Content = text ?? "";
        Cursor = Cursors.Hand;
        FocusVisualStyle = null;
        VerticalContentAlignment = VerticalAlignment.Center;
        ApplyStyle(null, 8);
    }

    public string Text
    {
        get => Content as string ?? ""; set => Content = value ?? "";
    }

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        StyleSettings s = style ?? new StyleSettings();
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);

        FontFamily = CardPalette.ResolveFont(s.FontFamily);
        FontSize = Math.Max(10, s.FontSize - 1);
        Foreground = CardPalette.Brush(foreground, 0.92);

        // P9 / Task 5 / 整分支评审 I-3：设置页复选框只保留 Theme.xaml 的全局 CheckBox 样式（15×15、圆角 2）。
        // 设计 §4.5 的优先级是「宿主具名 SettingsCheckBox > 全局隐式 CheckBox」：宿主档位将来由
        // 分区模块显式套 SettingsCheckBox 换肤，插件卡片读不到同名样式时仍走全局隐式样式。
        // 这里刻意不再自绘回退模板——两套模板会让设置页和卡片设置出现两种勾选框；
        // 两者都取不到时宁可用系统默认外观，但缺失原因必须进日志，不静默降级。
        Style host = TryFindResource(SettingsControlStyles.CheckBox) as Style;
        Style global = Application.Current?.TryFindResource(typeof(CheckBox)) as Style;
        Style applied = IsUsableCheckBoxStyle(host) ? host : (IsUsableCheckBoxStyle(global) ? global : null);
        Style = applied;
        if (applied is null && !_warnedMissingGlobalStyle)
        {
            _warnedMissingGlobalStyle = true;
            Log.Warn($"设置页复选框样式缺失（{SettingsControlStyles.CheckBox} / 全局 CheckBox），使用默认样式");
        }
    }

    /// <summary>样式 TargetType 必须能套在本控件上；空 TargetType 视为可套（WPF 允许不写）。</summary>
    static bool IsUsableCheckBoxStyle(Style style) =>
        style is not null && (style.TargetType is null || style.TargetType.IsAssignableFrom(typeof(CardToggle)));
}

/// <summary>主题化下拉选择：标题 + ComboBox。</summary>
public sealed class CardSelect : Grid, ICardFormControl
{
    readonly TextBlock _label;
    string _labelValue = "";
    readonly ComboBox _combo;
    bool _updating;

    public CardSelect(string label = null, IEnumerable<string> items = null)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { Margin = new Thickness(0, 0, 0, 3) };
        Children.Add(_label);
        SetRow(_label, 0);

        _combo = new ComboBox
        {
            MinHeight = 30,
            Padding = new Thickness(6, 3, 6, 3),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _combo.SelectionChanged += (s, e) =>
        {
            if (_updating) return;
            Action<string> handler = SelectionChanged;
            if (handler is not null) handler(SelectedItem);
        };
        SetRow(_combo, 1);
        Children.Add(_combo);

        Label = label;
        if (items is not null) ItemsSource = items;
        ApplyStyle(null, 8);
    }

    public event Action<string> SelectionChanged;

    public string Label
    {
        get => _labelValue;
        set
        {
            _labelValue = value ?? "";
            HudTypography.Apply(_label, _labelValue);
            _label.Visibility = string.IsNullOrEmpty(_labelValue) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public IEnumerable<string> ItemsSource
    {
        get => _combo.ItemsSource as IEnumerable<string>; set => _combo.ItemsSource = value;
    }

    public string SelectedItem
    {
        get => _combo.SelectedItem as string;
        set
        {
            _updating = true;
            try { _combo.SelectedItem = value; }
            finally { _updating = false; }
        }
    }

    public int SelectedIndex
    {
        get => _combo.SelectedIndex; set => _combo.SelectedIndex = value;
    }

    public ComboBox InnerComboBox => _combo;

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        StyleSettings s = style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(s.FontFamily);

        _label.FontFamily = family;
        _label.FontSize = Math.Max(10, s.FontSize - 1);
        _label.Foreground = CardPalette.Brush(foreground, 0.72);

        _combo.FontFamily = family;
        _combo.FontSize = Math.Max(10, s.FontSize - 1);
        _combo.Foreground = CardPalette.Brush(foreground, 0.92);
        _combo.Background = CardPalette.Brush(foreground, 0.06);
        _combo.BorderBrush = CardPalette.Brush(foreground, 0.22);
        _combo.BorderThickness = new Thickness(1);
        _combo.ItemContainerStyle = BuildItemStyle(foreground, tokens.Accent);
        _combo.Template = BuildComboTemplate(
            CardPalette.Brush(foreground, 0.06),
            CardPalette.Brush(foreground, 0.22),
            CardPalette.Brush(CompositeOver(
                tokens.Panel,
                CardPalette.TryColor(s.Background, Color.FromRgb(0x0D, 0x11, 0x17)))),
            CardPalette.Brush(foreground, 0.92),
            CardPalette.Brush(tokens.Accent));
    }

    /// <summary>
    /// 弹层底色合成：<c>tokens.Panel</c> 默认是 <c>#0DF5F5F0</c>（alpha=0x0D），直接当 Popup 背景
    /// 会透出下面的卡片 / 桌面，看起来就是「下拉背景透明」。这里把 Panel 按 source-over 叠加到
    /// 卡片不透明底色（<see cref="StyleSettings.Background"/>，7 位 #RRGGBB）上，结果 alpha 固定 255。
    /// 用户自定义的半透明 Panel 仍然生效（只影响叠加比例），所以不需要把 Panel 令牌改成不透明。
    /// </summary>
    static Color CompositeOver(Color top, Color bottom)
    {
        double alpha = Math.Max(0.0, Math.Min(1.0, top.A / 255.0));
        byte r = (byte)Math.Round(top.R * alpha + bottom.R * (1 - alpha));
        byte g = (byte)Math.Round(top.G * alpha + bottom.G * (1 - alpha));
        byte b = (byte)Math.Round(top.B * alpha + bottom.B * (1 - alpha));
        return Color.FromArgb(255, r, g, b);
    }

    static ControlTemplate BuildComboTemplate(Brush background, Brush border, Brush panel, Brush foreground, Brush accent)
    {
        string xaml =
            "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"{x:Type ComboBox}\">" +
            "<Grid>" +
            "<ToggleButton x:Name=\"Toggle\" Focusable=\"False\" ClickMode=\"Press\" " +
            "IsChecked=\"{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}\">" +
            "<ToggleButton.Template><ControlTemplate TargetType=\"{x:Type ToggleButton}\">" +
            "<Border Background=\"" + background + "\" BorderBrush=\"" + border + "\" BorderThickness=\"1\" CornerRadius=\"6\">" +
            "<Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width=\"22\"/></Grid.ColumnDefinitions>" +
            "<ContentPresenter Margin=\"8,0,0,0\" VerticalAlignment=\"Center\"/>" +
            "<TextBlock Grid.Column=\"1\" Text=\"▾\" Foreground=\"" + foreground + "\" " +
            "HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/></Grid>" +
            "</Border></ControlTemplate></ToggleButton.Template>" +
            "</ToggleButton>" +
            "<ContentPresenter x:Name=\"ContentSite\" Margin=\"8,0,30,0\" IsHitTestVisible=\"False\" " +
            "VerticalAlignment=\"Center\" HorizontalAlignment=\"Left\" Content=\"{TemplateBinding SelectionBoxItem}\" " +
            "ContentTemplate=\"{TemplateBinding SelectionBoxItemTemplate}\"/>" +
            "<Popup x:Name=\"PART_Popup\" Placement=\"Bottom\" IsOpen=\"{TemplateBinding IsDropDownOpen}\" " +
            "StaysOpen=\"False\" AllowsTransparency=\"True\" Focusable=\"False\" PopupAnimation=\"Fade\">" +
            "<Border Background=\"" + panel + "\" BorderBrush=\"" + border + "\" BorderThickness=\"1\" " +
            "CornerRadius=\"6\" Padding=\"3\" SnapsToDevicePixels=\"True\" MinWidth=\"{TemplateBinding ActualWidth}\" MaxHeight=\"260\">" +
            "<ScrollViewer VerticalScrollBarVisibility=\"Auto\" HorizontalScrollBarVisibility=\"Disabled\">" +
            "<ItemsPresenter/></ScrollViewer></Border></Popup>" +
            "</Grid>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property=\"IsKeyboardFocusWithin\" Value=\"True\"><Setter TargetName=\"Toggle\" Property=\"Focusable\" Value=\"True\"/></Trigger>" +
            "<Trigger Property=\"IsDropDownOpen\" Value=\"True\"><Setter TargetName=\"Toggle\" Property=\"Focusable\" Value=\"False\"/></Trigger>" +
            "</ControlTemplate.Triggers>" +
            "</ControlTemplate>";
        // K-29：下拉框模板只由这五个颜色决定。
        return CardTemplates.Get(
            $"CardForm.Combo|{CardTemplates.KeyOf(background)}|{CardTemplates.KeyOf(border)}|{CardTemplates.KeyOf(panel)}|{CardTemplates.KeyOf(foreground)}|{CardTemplates.KeyOf(accent)}",
            () => (ControlTemplate)XamlReader.Parse(xaml), "下拉框模板");
    }

    /// <summary>
    /// 下拉项自绘：去掉系统 ComboBoxItem 的蓝色高亮，选中态用强调色淡底 + 强调色文字，
    /// 悬停用前景色淡底；与弹层 Border / 卡片主题保持同一套令牌。
    /// </summary>
    static Style BuildItemStyle(Color foreground, Color accent)
    {
        const string templateXaml =
            "<ControlTemplate TargetType=\"{x:Type ComboBoxItem}\" " +
            "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "<Border x:Name=\"ItemHost\" Background=\"Transparent\" CornerRadius=\"4\" " +
            "Padding=\"{TemplateBinding Padding}\" Margin=\"2,1\" SnapsToDevicePixels=\"True\">" +
            "<ContentPresenter HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\" " +
            "VerticalAlignment=\"Center\"/></Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property=\"IsHighlighted\" Value=\"True\">" +
            "<Setter TargetName=\"ItemHost\" Property=\"Background\" Value=\"%HOVER%\"/></Trigger>" +
            "<Trigger Property=\"IsSelected\" Value=\"True\">" +
            "<Setter TargetName=\"ItemHost\" Property=\"Background\" Value=\"%SELECTED%\"/>" +
            "<Setter Property=\"Foreground\" Value=\"%SELECTEDTEXT%\"/></Trigger>" +
            "<Trigger Property=\"IsEnabled\" Value=\"False\">" +
            "<Setter Property=\"Opacity\" Value=\"0.45\"/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        string hover = CardTemplates.Hex(ThemeResolver.WithAlpha(foreground, 0.08));
        string selected = CardTemplates.Hex(ThemeResolver.WithAlpha(accent, 0.20));
        string selectedText = CardTemplates.Hex(accent);
        ControlTemplate template = CardTemplates.Get(
            $"CardForm.ComboItem|{hover}|{selected}|{selectedText}",
            () => (ControlTemplate)XamlReader.Parse(templateXaml
                .Replace("%HOVER%", hover)
                .Replace("%SELECTED%", selected)
                .Replace("%SELECTEDTEXT%", selectedText)),
            "下拉项模板");

        var style = new Style(typeof(ComboBoxItem));
        style.Setters.Add(new Setter(Control.ForegroundProperty, CardPalette.Brush(foreground, 0.92)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }
}

/// <summary>主题化数字输入：标题 + 文本输入，失焦 / 回车提交并夹紧范围。</summary>
public sealed class CardNumberInput : Grid, ICardFormControl
{
    readonly TextBlock _label;
    string _labelValue = "";
    readonly CardTextBox _box;

    StyleSettings _style;
    ThemeTokens _tokens;
    Color _foreground;

    public CardNumberInput(string label = null, double value = 0, double minimum = 0, double maximum = 100)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { Margin = new Thickness(0, 0, 0, 3) };
        Children.Add(_label);
        SetRow(_label, 0);

        _box = new CardTextBox
        {
            MinHeight = 30,
            Padding = new Thickness(8, 3, 8, 3),
            TextAlignment = TextAlignment.Right
        };
        _box.LostKeyboardFocus += (s, e) => Commit();
        _box.PreviewKeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Commit();
        };
        SetRow(_box, 1);
        Children.Add(_box);

        Minimum = minimum;
        Maximum = maximum;
        Label = label;
        Value = value;
        ApplyStyle(null, 8);
    }

    public event Action<double> ValueChanged;

    public string Label
    {
        get => _labelValue;
        set
        {
            _labelValue = value ?? "";
            HudTypography.Apply(_label, _labelValue);
            _label.Visibility = string.IsNullOrEmpty(_labelValue) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public double Minimum { get; set; }
    public double Maximum { get; set; }

    public double Value
    {
        get => Parse(_box.Text); set => _box.Text = CardFormat.Number(Math.Max(Minimum, Math.Min(Maximum, value)), ValueFormat);
    }

    public string ValueFormat { get; set; } = "0.##";

    public CardTextBox InnerTextBox => _box;

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style ?? new StyleSettings();
        _tokens = ThemeResolver.Resolve(_style);
        _foreground = CardPalette.TryColor(_style.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(_style.FontFamily);

        _label.FontFamily = family;
        _label.FontSize = Math.Max(10, _style.FontSize - 1);
        _label.Foreground = CardPalette.Brush(_foreground, 0.72);
        _box.ApplyStyle(_style, cornerRadius);
    }

    void Commit()
    {
        double value = Parse(_box.Text);
        value = Math.Max(Minimum, Math.Min(Maximum, value));
        _box.Text = CardFormat.Number(value, ValueFormat);

        Action<double> handler = ValueChanged;
        if (handler is not null) handler(value);
    }

    /// <summary>
    /// 解析用户输入的数字：先按当前区域，再按不变区域（"." 当小数点）。
    ///
    /// 为什么要第二遍：de-DE 这类区域的小数点是逗号，用户（或粘来的配置值）写 1.5 时当前区域
    /// 解析失败，继续走到范围夹紧就会静默变成别的数值；再按 Invariant 试一次能救回最常见的英文写法。
    /// 两遍都失败返回 false，由调用方把原因写进状态行 / 日志——不在这里静默回落成最小值，
    /// 那正是"设置看起来保存了、值却不对"的来源。
    /// </summary>
    public static bool TryParseNumber(string text, out double value)
    {
        string trimmed = (text ?? "").Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    double Parse(string text)
    {
        // 失焦提交不能留非法文本，所以控件内部仍要有个兜底值；需要区分「输入非法」的调用方
        // 请直接用 TryParseNumber，别从这个私有方法反推。
        if (!TryParseNumber(text, out double value)) value = Minimum;
        return Math.Max(Minimum, Math.Min(Maximum, value));
    }
}

/// <summary>
/// 颜色行的两种布局。
/// <see cref="Adaptive"/> 保持卡片设置沿用的三列（标题 / 色块 / 输入框），不加取色按钮，
/// 避免插件卡片的行宽与列顺序被设置页需求带着变；<see cref="Fixed248"/> 是宿主设置页的固定行：
/// 宽 248、标题列 76，色块在输入框右侧，最右是「选择…」按钮，与迁移前的 SettingsColorRow 对齐。
/// </summary>
public enum ColorFieldLayout
{
    /// <summary>卡片表单布局：标题 + 色块 + 输入框（Task 3 之前的列顺序）。</summary>
    Adaptive,

    /// <summary>设置页布局：宽 248，色块在输入框右侧，最右为取色按钮。</summary>
    Fixed248,
}

/// <summary>
/// 主题化颜色选择：标题 + 色块预览 + 颜色文本输入，并可打开宿主取色器。
///
/// 颜色文本的合法性只走 <see cref="CardPalette.TryNormalizeColorText"/> 这一个出口，本控件不复制
/// 十六进制解析：输入框能提交的写法、色块显示的颜色、回调给设置树的值必须来自同一条规则，
/// 否则又会出现「输入框接受、落盘被改写成另一个颜色」的历史问题（W5-06）。
/// </summary>
public sealed class CardColorPicker : Grid, ICardFormControl
{
    const double FixedWidth = 248;
    const double FixedLabelWidth = 76;

    readonly TextBlock _label;
    string _labelValue = "";
    readonly Border _preview;
    readonly CardTextBox _box;
    readonly Button _picker;
    bool _updating;
    bool _isValid;
    bool _allowEmpty;
    string _hint = "";
    ColorTextMode _mode = ColorTextMode.Flexible;
    ColorFieldLayout _layout = ColorFieldLayout.Adaptive;
    StyleSettings _style;
    double _cornerRadius = 8;
    Color _foreground = CardPalette.FallbackForeground;
    Color _danger = Color.FromRgb(0xD1, 0x43, 0x43);
    Brush _emptyPreviewBrush;

    /// <summary>
    /// XAML 无参构造（Task 6 评审 I-1）：设置页的 8 组颜色行直接在 XAML 里写
    /// <c>&lt;ui:CardColorPicker/&gt;</c>，而 XAML 编译器只把真正的无参构造当作可用类型
    /// （带默认值的构造函数会让 x:Name 报 MC3054）。标签与初始值留给 XAML 属性与 code-behind。
    ///
    /// 整分支评审 I-5：这里的默认值必须与 <see cref="CardColorPicker(string, string)"/> 的默认值一致
    /// （旧代码 <c>new CardColorPicker()</c> 就是 <c>#FF2F6FEB</c>）；宿主 XAML 需要空初值的地方
    /// 已显式写 <c>Text=""</c>，避免两套构造默认值。
    /// </summary>
    public CardColorPicker() : this(null, "#FF2F6FEB") { }

    public CardColorPicker(string label = null, string value = "#FF2F6FEB")
    {
        // 四列常驻，Adaptive / Fixed248 只换列宽与子元素所在列：面板切换布局时不重建可视树，
        // 截图与自检拿到的始终是同一个实例，输入框里的文本也不会因为重挂父级而丢失。
        for (int i = 0; i < 4; i++)
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _label = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Children.Add(_label);

        _preview = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        Children.Add(_preview);

        _box = new CardTextBox { MinHeight = 30, Padding = new Thickness(8, 3, 8, 3) };
        _box.TextChanged += (s, e) => RefreshValidation(!_updating);
        // 失焦 / Enter 才把文本回填成规范写法：逐键补 #、转大写会抢光标，
        // 用户在中间插入字符时尤其明显；回调值在 TextChanged 阶段已经是归一化结果。
        _box.LostFocus += (s, e) => CommitNormalize();
        _box.PreviewKeyDown += OnBoxPreviewKeyDown;
        Children.Add(_box);

        _picker = new Button
        {
            Content = "选择…",
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(8, 0, 0, 0),
            MinHeight = 26,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "选择颜色"
        };
        _picker.Click += OnPickerClick;
        Children.Add(_picker);

        // 取色器必须挂在宿主 Window 上才能模态；控件脱离窗口（卡片自检 / 离屏预览）时
        // 直接禁用按钮并留日志，而不是等用户点了才抛异常或静默无反应。
        // 固定布局还要等进入可视树后再解析宿主的 Settings* 部件样式（见 InstallHostStyleKeys）：
        // 资源不存在时保留隐式样式，不能用未解析的 DynamicResource 把隐式样式顶掉。
        Loaded += (s, e) =>
        {
            UpdatePickerAvailability();
            if (_layout == ColorFieldLayout.Fixed248) InstallHostStyleKeys();
        };

        ApplyLayout();
        Label = label;
        Value = value;
        ApplyStyle(null, 8);
    }

    public event Action<string> ValueChanged;

    public string Label
    {
        get => _labelValue;
        set
        {
            _labelValue = value ?? "";
            HudTypography.Apply(_label, _labelValue);
            ApplyLayout();
        }
    }

    public string Value
    {
        get => _box.Text ?? "";
        set => SetValueText(value, false);
    }

    /// <summary>
    /// <see cref="Value"/> 的兼容别名：Task 6 迁移宿主颜色行时保留原 TextBox 的 <c>x:Name</c>，
    /// code-behind 继续写 <c>.Text</c>。读写都落到同一个值，不出现两套语义。
    /// </summary>
    public string Text
    {
        get => Value;
        set => Value = value;
    }

    /// <summary>
    /// 提交尚未失焦的输入（整分支评审 I-1）：把合法写法（例如省略 <c>#</c> 的 <c>F5F5F0</c>）
    /// 归一化后回填到输入框与 <see cref="Value"/>；非法值不写，保持原样标红。
    ///
    /// 为什么需要它：读边界（设置窗 <c>ReadUi</c>）直接读 <see cref="Text"/>，而 TextChanged 只校验
    /// 与回调归一化值、不回填原文；用户输入 <c>F5F5F0</c> 后直接点“保存”时，设置树会拿到原文，
    /// 再被模型层 <c>NormalizeColorToken</c> 当成非法值丢弃。失焦 / Enter 与保存前提交必须走同一实现。
    /// </summary>
    public void CommitPendingEdits() => CommitNormalize();

    /// <summary>空串是否合法（设置页「空 = 派生 / 跟随」的颜色令牌）。</summary>
    public bool AllowEmpty
    {
        get => _allowEmpty;
        set
        {
            if (_allowEmpty == value) return;
            _allowEmpty = value;
            RefreshValidation(false);
        }
    }

    /// <summary>
    /// 行内说明：作为输入框 / 色块的 ToolTip（迁移前 SettingsColorRow 的 hover 提示），
    /// 空值合法时也用它解释「空 = 派生 / 跟随」。
    /// </summary>
    public string Hint
    {
        get => _hint;
        set
        {
            _hint = value ?? "";
            RefreshValidation(false);
        }
    }

    /// <summary>取色器明暗：设置窗传入当前设置窗明暗，卡片里保持明亮。</summary>
    public bool Dark { get; set; }

    /// <summary>颜色文本语义；严格模式只收 6 位，避免 alpha 被静默改写成另一种颜色。</summary>
    public ColorTextMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            RefreshValidation(false);
        }
    }

    public ColorFieldLayout Layout
    {
        get => _layout;
        set
        {
            if (_layout == value) return;
            _layout = value;
            ApplyLayout();
        }
    }

    /// <summary>取色按钮：宿主可挂额外行为（例如联动外观预览）。取消取色不会写值。</summary>
    public Button PickerButton => _picker;

    /// <summary>
    /// 留空时色块显示的颜色：设置页「空 = 派生」的状态色（成功 / 警告 / 进度条）由宿主演算
    /// 派生值后交给这里，用户才不会把「空」看成「没有颜色」。null = 维持透明（旧行为）。
    /// </summary>
    public Brush EmptyPreviewBrush
    {
        get => _emptyPreviewBrush;
        set
        {
            // CardPalette.Brush 按颜色缓存并冻结画刷，引用相等就是颜色没变，不必重绘。
            if (ReferenceEquals(_emptyPreviewBrush, value)) return;
            _emptyPreviewBrush = value;
            RefreshValidation(false);
        }
    }

    /// <summary>
    /// 当前输入是否合法（已计入 <see cref="AllowEmpty"/> 的空值与 <see cref="Mode"/>）。
    /// 宿主设置页直接读它，不再复制长度 / 十六进制判断。
    /// </summary>
    public bool IsValid => _isValid;

    public CardTextBox InnerTextBox => _box;

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style ?? new StyleSettings();
        _cornerRadius = cornerRadius;
        _danger = ThemeResolver.Resolve(_style).Danger;

        // Fixed248 是设置页布局：字体 / 颜色必须由宿主隐式样式与 Settings* 部件样式决定。
        // 这里只保存取色器要用的字体，不能把卡片调色板的本地值盖到宿主控件上（浅色设置页会白字）。
        if (_layout == ColorFieldLayout.Adaptive) ApplyCardStyling();
        else RefreshValidation(false);
    }

    /// <summary>卡片布局的原始视觉：标题 / 色块 / 输入框全部走 StyleSettings 调色板。</summary>
    void ApplyCardStyling()
    {
        StyleSettings s = _style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(s.FontFamily);

        _label.ClearValue(TextBlock.ForegroundProperty);
        _label.FontFamily = family;
        _label.FontSize = Math.Max(10, s.FontSize - 1);
        _label.Foreground = CardPalette.Brush(foreground, 0.72);

        _foreground = foreground;
        _danger = tokens.Danger;

        // 宿主模式清掉过 CardTextBox 的默认几何，切回卡片布局时补回来。
        _box.BorderThickness = new Thickness(1);
        _box.Padding = new Thickness(8, 3, 8, 3);
        _box.VerticalContentAlignment = VerticalAlignment.Center;
        _box.ApplyStyle(s, _cornerRadius);
        RefreshValidation(false);
    }

    /// <summary>
    /// 设置页布局的样式：清掉卡片调色板的本地值；具名部件样式存在时挂 DynamicResource，
    /// 不存在时显式套宿主隐式 TextBox / Button 样式（WPF 隐式样式不匹配派生类）。只在
    /// Fixed248 使用 —— 卡片插件没有设置页令牌，继续走 <see cref="ApplyCardStyling"/>。
    /// </summary>
    void ApplyHostStyling()
    {
        _label.ClearValue(TextBlock.FontFamilyProperty);
        _label.ClearValue(TextBlock.FontSizeProperty);
        _label.ClearValue(TextBlock.ForegroundProperty);
        // 迁移前的 SettingsColorRow 标题用次要文字色；但只有宿主确实没有 SettingsColorLabel
        // 部件样式时才落本地 TextSecondary（整分支评审 I-3）：有具名样式时颜色归样式，
        // 外观包替换同名 key 才能生效；本地 Set 值会把它永久压住。
        if (TryFindResource(SettingsControlStyles.ColorLabel) is not System.Windows.Style &&
            TryFindResource("TextSecondary") is Brush)
            _label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

        _box.ClearValue(Control.TemplateProperty);
        _box.ClearValue(Control.ForegroundProperty);
        _box.ClearValue(Control.BackgroundProperty);
        _box.ClearValue(Control.BorderBrushProperty);
        _box.ClearValue(Control.BorderThicknessProperty);
        _box.ClearValue(Control.PaddingProperty);
        _box.ClearValue(Control.FontFamilyProperty);
        _box.ClearValue(Control.FontSizeProperty);
        _box.ClearValue(Control.VerticalContentAlignmentProperty);
        _box.ClearValue(TextBoxBase.CaretBrushProperty);
        _box.ClearValue(TextBoxBase.SelectionBrushProperty);

        RefreshValidation(false);
    }

    /// <summary>
    /// 只在宿主确实定义了部件样式时才挂 DynamicResource：未解析的动态 Style 会压制隐式样式，
    /// 让按钮 / 输入框退回系统模板（探针已验证）。资源缺失时保持 Style 为空，由隐式样式托底。
    /// </summary>
    void InstallHostStyleKeys()
    {
        ApplyHostStyling();
        SetStyleIfAvailable(_label, SettingsControlStyles.ColorLabel, null);
        SetStyleIfAvailable(_preview, SettingsControlStyles.ColorSwatch, null);
        SetStyleIfAvailable(_box, SettingsControlStyles.ColorInput, typeof(TextBox));
        SetStyleIfAvailable(_picker, SettingsControlStyles.ColorPickerButton, typeof(Button));
    }

    static void SetStyleIfAvailable(FrameworkElement element, string key, Type fallbackTargetType)
    {
        if (element.TryFindResource(key) is Style style &&
            (style.TargetType is null || style.TargetType.IsAssignableFrom(element.GetType())))
        {
            element.SetResourceReference(FrameworkElement.StyleProperty, key);
            return;
        }

        // 具名 SettingsColorInput 在 Task 7 之前还不存在；WPF 的隐式样式只按“确切类型”匹配，
        // CardTextBox 不会命中 TargetType=TextBox 的隐式样式，所以这里必须显式取宿主基础样式
        // 赋给派生控件，否则 Fixed248 会退回 Aero2 白框。
        if (fallbackTargetType is not null &&
            Application.Current?.TryFindResource(fallbackTargetType) is Style fallback &&
            (fallback.TargetType is null || fallback.TargetType.IsAssignableFrom(element.GetType())))
        {
            element.Style = fallback;
            return;
        }

        element.ClearValue(FrameworkElement.StyleProperty);
    }

    void ClearHostStyleKeys()
    {
        _label.ClearValue(FrameworkElement.StyleProperty);
        _preview.ClearValue(FrameworkElement.StyleProperty);
        _box.ClearValue(FrameworkElement.StyleProperty);
        _picker.ClearValue(FrameworkElement.StyleProperty);
    }

    /// <summary>宿主危险色优先；取不到资源时退回卡片危险色，保证非法输入始终可见。</summary>
    Brush DangerBrush() =>
        _layout == ColorFieldLayout.Fixed248 && TryFindResource("Danger") is Brush hostDanger
            ? hostDanger
            : CardPalette.Brush(_danger);

    /// <summary>
    /// 应用列布局。Fixed248 的列宽与迁移前的 SettingsColorRow 一致（76 标签 / 弹性输入 /
    /// 20 色块 / 自适应按钮），标签为空时把标签列收成 0，让 XAML 里由外层标签承担标题的行
    /// 仍能用满 248px；Adaptive 恢复旧三列，取色按钮折叠。
    /// </summary>
    void ApplyLayout()
    {
        bool fixedLayout = _layout == ColorFieldLayout.Fixed248;
        bool hasLabel = !string.IsNullOrEmpty(Label);

        Width = fixedLayout ? FixedWidth : double.NaN;
        HorizontalAlignment = fixedLayout ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;

        _label.Visibility = hasLabel ? Visibility.Visible : Visibility.Collapsed;
        SetColumn(_label, 0);
        SetColumn(_preview, fixedLayout ? 2 : 1);
        SetColumn(_box, fixedLayout ? 1 : 2);
        SetColumn(_picker, 3);

        // Adaptive 必须保持旧三列（标题 / 色块 / 输入框）：卡片插件没有宿主 Window，
        // 也不该因为设置页需要取色按钮而把每一行拉宽。
        ColumnDefinitions[0].Width = fixedLayout
            ? new GridLength(hasLabel ? FixedLabelWidth : 0)
            : GridLength.Auto;
        ColumnDefinitions[1].Width = fixedLayout ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        ColumnDefinitions[2].Width = fixedLayout ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        ColumnDefinitions[3].Width = GridLength.Auto;

        _preview.Margin = fixedLayout ? new Thickness(8, 0, 0, 0) : new Thickness(0, 0, 8, 0);
        _picker.Visibility = fixedLayout ? Visibility.Visible : Visibility.Collapsed;

        // 卡片输入框固定 30 高（原行为）；设置页沿用宿主 TextBox 的自然高度，
        // 否则迁移 15 行镜像时每行凭空长高几像素，整页布局会整体下移。
        _box.MinHeight = fixedLayout ? 0 : 30;

        if (fixedLayout)
        {
            ApplyHostStyling();
            // 未进入可视树时查不到 Window 级资源；等 Loaded 再挂部件样式，期间靠系统/隐式样式。
            if (IsLoaded) InstallHostStyleKeys();
        }
        else
        {
            ClearHostStyleKeys();
            ApplyCardStyling();
        }

        if (IsLoaded) UpdatePickerAvailability();
        else if (fixedLayout && Window.GetWindow(this) is null) _picker.IsEnabled = false;
    }

    /// <summary>没有宿主 Window 时取色器无法模态，按钮直接禁用；原因写日志，不静默。</summary>
    void UpdatePickerAvailability()
    {
        bool hasWindow = Window.GetWindow(this) is not null;
        _picker.IsEnabled = hasWindow;
        if (!hasWindow && _layout == ColorFieldLayout.Fixed248)
            Log.Warn("CardColorPicker 未挂到宿主窗口，取色按钮已禁用");
    }

    void OnPickerClick(object sender, RoutedEventArgs e)
    {
        Window owner = Window.GetWindow(this);
        if (owner is null)
        {
            UpdatePickerAvailability();
            Log.Warn("CardColorPicker 没有宿主窗口，取色请求已忽略");
            return;
        }

        string picked = HudColorPicker.Pick(owner, Value, Dark, _style);
        if (picked is null) return; // 取消或取色器打不开：保持原值，绝不写设置树

        SetValueText(picked, true);
        _box.Focus();
        _box.CaretIndex = Value.Length;
    }

    void OnBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        CommitNormalize();
    }

    /// <summary>
    /// 统一写值入口。合法值先归一化再落进输入框；非法值原样显示、标红且不回调，
    /// 保证 ValueChanged 的订阅者拿到的永远是可落盘的规范写法。
    /// </summary>
    void SetValueText(string text, bool notify)
    {
        if (TryNormalizeText(text, out string normalized))
        {
            SetBoxTextQuietly(normalized);
            RefreshValidation(notify);
            return;
        }

        SetBoxTextQuietly(text ?? "");
        RefreshValidation(false);
    }

    void SetBoxTextQuietly(string text)
    {
        _updating = true;
        try { _box.Text = text ?? ""; }
        finally { _updating = false; }
    }

    /// <summary>失焦 / Enter 时把输入框回填成规范写法，但不重复触发 ValueChanged（值早已按归一化回调过）。</summary>
    void CommitNormalize()
    {
        if (!TryNormalizeText(_box.Text, out string normalized)) return;
        if (string.Equals(_box.Text ?? "", normalized, StringComparison.Ordinal)) return;

        SetBoxTextQuietly(normalized);
        _box.CaretIndex = normalized.Length;
        RefreshValidation(false);
    }

    /// <summary>唯一合法性判断：空串交给 AllowEmpty，其余全部委托 Task 2 的归一化。</summary>
    bool TryNormalizeText(string text, out string normalized)
    {
        normalized = "";
        string value = (text ?? "").Trim();
        if (value.Length == 0) return _allowEmpty;
        return CardPalette.TryNormalizeColorText(value, _mode, out normalized);
    }

    /// <summary>色块、描边、ToolTip 与「是否可提交」都由这里一次性刷新，避免各入口各写一套判断。</summary>
    void RefreshValidation(bool notify)
    {
        bool valid = TryNormalizeText(_box.Text, out string normalized);
        _isValid = valid;

        if (valid)
        {
            if (_layout == ColorFieldLayout.Fixed248)
            {
                // 合法时清掉本地描边，交给宿主 TextBox 样式（BorderSoft + 焦点强调色）；
                // 只有非法分支留下本地红框，合法后必须能恢复。
                _box.ClearValue(Control.BorderBrushProperty);
                if (TryFindResource("BorderSoft") is Brush)
                    _preview.SetResourceReference(Border.BorderBrushProperty, "BorderSoft");
                else
                    _preview.BorderBrush = CardPalette.Brush(_foreground, 0.24);
            }
            else
            {
                Brush border = CardPalette.Brush(_foreground, 0.24);
                _box.BorderBrush = border;
                _preview.BorderBrush = border;
            }

            // 空值（AllowEmpty 才走到这里）优先用宿主给的派生色；没有就维持透明，
            // 语义差异由 ToolTip 说明。合法描边在上面已经刷好，不再覆盖。
            if (normalized.Length > 0 && CardPalette.TryParseColorText(normalized, out Color color))
                _preview.Background = CardPalette.Brush(color);
            else
                _preview.Background = _emptyPreviewBrush ?? Brushes.Transparent;

            string emptyTip = _hint.Length > 0 ? _hint : "空 = 派生 / 跟随";
            _label.ToolTip = _hint.Length > 0 ? _hint : null;
            _box.ToolTip = normalized.Length > 0 ? (_hint.Length > 0 ? _hint : normalized) : emptyTip;
            _preview.ToolTip = normalized.Length > 0 ? normalized : emptyTip;

            if (notify) RaiseValueChanged(normalized);
            return;
        }

        Brush danger = DangerBrush();
        _preview.Background = Brushes.Transparent;
        _box.BorderBrush = danger;
        _preview.BorderBrush = danger;
        string message = InvalidMessage();
        _box.ToolTip = message;
        _preview.ToolTip = message;
        _label.ToolTip = _hint.Length > 0 ? _hint : null;
    }

    string InvalidMessage()
    {
        if (_allowEmpty)
            return _mode == ColorTextMode.StrictRgb ? "留空，或填 6 位 #RRGGBB" : "留空，或填 #RRGGBB / #AARRGGBB";
        return _mode == ColorTextMode.StrictRgb ? "需要 6 位 #RRGGBB" : "需要 #RRGGBB / #AARRGGBB";
    }

    void RaiseValueChanged(string value)
    {
        Action<string> handler = ValueChanged;
        if (handler is not null) handler(value);
    }
}

/// <summary>主题化分段选择：一排可点按钮，始终只有一个选中。</summary>
public sealed class CardSegmentedControl : Grid, ICardFormControl
{
    readonly TextBlock _label;
    string _labelValue = "";
    readonly StackPanel _items;
    readonly List<CardButton> _buttons = new();
    readonly List<string> _values = new();
    int _selectedIndex = -1;
    StyleSettings _style;
    double _cornerRadius = 8;

    public CardSegmentedControl(string label = null, params string[] options)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { Margin = new Thickness(0, 0, 0, 3) };
        Children.Add(_label);

        _items = new StackPanel { Orientation = Orientation.Horizontal };
        SetRow(_items, 1);
        Children.Add(_items);

        Label = label;
        if (options is not null) SetItems(options);
        ApplyStyle(null, 8);
    }

    public event Action<int, string> SelectionChanged;

    public string Label
    {
        get => _labelValue;
        set
        {
            _labelValue = value ?? "";
            HudTypography.Apply(_label, _labelValue);
            _label.Visibility = string.IsNullOrEmpty(_labelValue) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public IList<string> Items => _values.AsReadOnly();

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < -1 || value >= _buttons.Count) return;
            _selectedIndex = value;
            UpdateSelection();
        }
    }

    public string SelectedItem => _selectedIndex >= 0 && _selectedIndex < _values.Count ? _values[_selectedIndex] : null;

    public void SetItems(IEnumerable<string> options)
    {
        _values.Clear();
        _buttons.Clear();
        _items.Children.Clear();

        if (options is not null)
        {
            foreach (string option in options)
            {
                string value = option ?? "";
                int index = _values.Count;
                _values.Add(value);

                var button = new CardButton(value, CardButtonTone.Normal);
                button.Margin = new Thickness(0, 0, 6, 0);
                button.Click += (s, e) => Select(index, true);
                _buttons.Add(button);
                _items.Children.Add(button);
            }
        }

        if (_values.Count > 0) Select(0, false);
        ApplyStyleToButtons();
    }

    public void Select(int index, bool notify)
    {
        if (index < 0 || index >= _values.Count) return;
        _selectedIndex = index;
        UpdateSelection();
        if (notify)
        {
            Action<int, string> handler = SelectionChanged;
            if (handler is not null) handler(index, _values[index]);
        }
    }

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        StyleSettings s = style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(s.FontFamily);

        _style = s;
        _cornerRadius = cornerRadius;
        _label.FontFamily = family;
        _label.FontSize = Math.Max(10, s.FontSize - 1);
        _label.Foreground = CardPalette.Brush(foreground, 0.72);
        ApplyStyleToButtons();
    }

    void ApplyStyleToButtons()
    {
        StyleSettings style = _style ?? new StyleSettings();
        foreach (CardButton button in _buttons)
            button.ApplyStyle(style, _cornerRadius);
        UpdateSelection();
    }

    void UpdateSelection()
    {
        for (int i = 0; i < _buttons.Count; i++)
            _buttons[i].SetActive(i == _selectedIndex);
    }
}

/// <summary>
/// 表单一行：左侧标题 + 右侧内容；<see cref="SettingsFormProfile.ShowInlineHint"/> 打开时
/// 在内容下方追加一行 <c>SettingsFormHint</c>。
///
/// 为什么仍是 Grid 而不是 Control：卡片插件依赖「两列、标题在左」这个结构，且外观包只需要
/// 换叶子部件样式，不需要重写模板；结构级变化（标题在上 / 色块在左）留到阶段 4 再升级。
/// </summary>
public sealed class CardFormRow : Grid, ICardFormControl
{
    readonly TextBlock _label;
    string _labelValue = "";
    readonly TextBlock _hintText;
    readonly FrameworkElement _content;

    SettingsFormProfile _profile = SettingsFormProfile.CardDefault;
    StyleSettings _style;
    double _cornerRadius = 8;
    double? _hintSpacing;
    string _hint = "";

    public CardFormRow(string label, FrameworkElement content, SettingsFormProfile profile = null)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // 提示行常驻第二行（折叠时高度为 0）：切档位只改 Visibility，不重建可视树，
        // 截图 / 自检拿到的始终是同一实例，行顺序也不会因为 Hint 出现而变。
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        Children.Add(_label);

        _hintText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        // 提示行横跨两列、由 Profile.HintIndent 控制左缩进：宿主设置页要能复刻迁移前
        // Margin="110,0,0,10"（对齐内容列）与不缩进的整段说明两种位置；
        // 放在内容列里再叠加缩进会变成 110 + 110。
        SetColumn(_hintText, 0);
        SetColumnSpan(_hintText, 2);
        SetRow(_hintText, 1);
        Children.Add(_hintText);

        _content = content;
        if (_content is not null)
        {
            SetColumn(_content, 1);
            Children.Add(_content);
        }

        // 具名部件样式先挂：之后 ApplyStyle 只落卡片档位需要的本地值，宿主档位交给样式，
        // 否则本地 Set 值会永久盖住外观包替换后的 SettingsFormLabel / SettingsFormHint。
        TryInstallStyleKey(this, SettingsControlStyles.FormRow);
        TryInstallStyleKey(_label, SettingsControlStyles.FormLabel);
        TryInstallStyleKey(_hintText, SettingsControlStyles.FormHint);

        Label = label;
        _profile = profile ?? SettingsFormProfile.CardDefault;
        ApplyProfile();
        ApplyStyle(null, 8);
    }

    public string Label
    {
        get => _labelValue;
        set { _labelValue = value ?? ""; HudTypography.Apply(_label, _labelValue); }
    }

    /// <summary>行内提示文案。档位 <see cref="SettingsFormProfile.ShowInlineHint"/> 为 false 时只保存不显示。</summary>
    public string Hint
    {
        get => _hint;
        set
        {
            _hint = value ?? "";
            HudTypography.Apply(_hintText, _hint);
            RefreshHintVisibility();
        }
    }

    /// <summary>
    /// 该行的提示间距覆盖（px）；null = 用档位的 <see cref="SettingsFormProfile.HintSpacing"/>。
    /// 旧设置页的「内容 → 提示」并不全是主模式的 10（还有 8 等例外），逐行覆盖比再拆档位更准确；
    /// 提示缩进仍由档位 <see cref="SettingsFormProfile.HintIndent"/> 决定。
    /// </summary>
    public double? HintSpacing
    {
        get => _hintSpacing;
        set
        {
            if (_hintSpacing == value) return;
            _hintSpacing = value;
            ApplyProfile();
        }
    }

    /// <summary>
    /// 当前档位。切换后立即重算标签列宽 / 行距 / 标签字号 / 提示上间距与提示行，不重建可视树；
    /// 卡片设置默认 <see cref="SettingsFormProfile.CardDefault"/>，宿主设置页用
    /// <see cref="SettingsFormProfile.SettingsPage"/>。
    /// </summary>
    public SettingsFormProfile Profile
    {
        get => _profile;
        set
        {
            SettingsFormProfile next = value ?? SettingsFormProfile.CardDefault;
            if (ReferenceEquals(next, _profile)) return;
            _profile = next;
            ApplyProfile();
            ApplyStyle(_style, _cornerRadius);
        }
    }

    public FrameworkElement ContentElement => _content;

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style;
        _cornerRadius = cornerRadius;
        StyleSettings s = style ?? new StyleSettings();
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);

        // 字号是档位几何令牌（卡片 12 / 设置页 13），不从 StyleSettings 推导；
        // 字体与前景色则分档位：卡片吃调色板，宿主设置页交给 SettingsFormLabel / FormHint 样式，
        // 否则浅色设置页里的标签会变成卡片口径的 0.72 前景、无法被外观包替换。
        _label.FontSize = _profile.LabelFontSize;
        if (_profile.UseHostStyles)
        {
            _label.ClearValue(TextBlock.FontFamilyProperty);
            _label.ClearValue(TextBlock.ForegroundProperty);
            _hintText.ClearValue(TextBlock.FontFamilyProperty);
            _hintText.ClearValue(TextBlock.FontSizeProperty);
            _hintText.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            FontFamily family = CardPalette.ResolveFont(s.FontFamily);
            _label.FontFamily = family;
            _label.Foreground = CardPalette.Brush(foreground, 0.72);
            // 卡片档位正常不显示提示行；万一自定义档位打开，用卡片自己的说明文字口径兜底。
            _hintText.FontFamily = family;
            _hintText.FontSize = Math.Max(9, s.FontSize - 2);
            _hintText.Foreground = CardPalette.Brush(foreground, 0.45);
        }

        var form = _content as ICardFormControl;
        if (form is not null) form.ApplyStyle(s, cornerRadius);
    }

    void ApplyProfile()
    {
        ColumnDefinitions[0].Width = new GridLength(_profile.LabelWidth);
        Margin = new Thickness(0, 0, 0, _profile.RowSpacing);
        _label.FontSize = _profile.LabelFontSize;
        // 提示上间距是档位几何令牌（卡片兜底 3 / 设置页主模式 10），逐行可用 HintSpacing 覆盖；
        // 左缩进取档位 HintIndent（卡片 0 / 设置页 110）。两者都属于几何，外观包 recipe 不得覆盖。
        _hintText.Margin = new Thickness(_profile.HintIndent, _hintSpacing ?? _profile.HintSpacing, 0, 0);
        RefreshHintVisibility();
    }

    void RefreshHintVisibility() =>
        _hintText.Visibility = _profile.ShowInlineHint && !string.IsNullOrEmpty(_hint)
            ? Visibility.Visible
            : Visibility.Collapsed;

    /// <summary>
    /// 资源里确有该具名样式时才挂引用：未解析的 DynamicResource 会压制隐式样式
    /// （Task 3 的探针已验证），资源缺失时保持 <see cref="FrameworkElement.Style"/> 为空，由隐式样式托底。
    /// </summary>
    internal static void TryInstallStyleKey(FrameworkElement element, string key)
    {
        if (element.TryFindResource(key) is Style style &&
            (style.TargetType is null || style.TargetType.IsAssignableFrom(element.GetType())))
        {
            // 挂资源引用而不是固定 Style 实例：Task 7 的外观包运行时会替换同名 key。
            element.SetResourceReference(FrameworkElement.StyleProperty, key);
        }
    }
}

/// <summary>
/// 声明式卡片设置表单：插件只需 AddRow / AddSlider / AddToggle 等，
/// 主题变化时对整张表调用一次 ApplyStyle 即可。
/// </summary>
public sealed class CardSettingsForm : StackPanel, ICardFormControl
{
    readonly List<CardFormRow> _rows = new();
    readonly List<TextBlock> _descriptions = new();
    readonly List<Border> _dividers = new();

    SettingsFormProfile _profile = SettingsFormProfile.CardDefault;
    StyleSettings _style;

    public CardSettingsForm()
    {
        Orientation = Orientation.Vertical;
    }

    /// <summary>
    /// 表单档位。默认 <see cref="SettingsFormProfile.CardDefault"/>，9 张内置卡的设置页不受影响；
    /// 宿主设置页在建行之前设为 <see cref="SettingsFormProfile.SettingsPage"/>。
    /// 行建好后再切档位同样生效：已有行按新口径重算，提示行只切换可见性。
    /// </summary>
    public SettingsFormProfile Profile
    {
        get => _profile;
        set
        {
            SettingsFormProfile next = value ?? SettingsFormProfile.CardDefault;
            if (ReferenceEquals(next, _profile)) return;
            _profile = next;
            foreach (CardFormRow row in _rows) row.Profile = next;
            foreach (Border line in _dividers) ApplyDividerChrome(line);
            ApplyDescriptionChrome();
        }
    }

    /// <summary>
    /// 加一行；<paramref name="hint"/> 只在设置页档位显示为内容下方的行内提示。
    /// <paramref name="hintSpacing"/> 是逐行提示间距覆盖（px），null = 用档位主模式；
    /// 旧设置页的例外说明（如 8）用它，不用为个别行改整张表单的档位。
    /// </summary>
    public CardFormRow AddRow(string label, FrameworkElement content, string hint = null,
                              double? hintSpacing = null)
    {
        var row = new CardFormRow(label, content, _profile) { Hint = hint, HintSpacing = hintSpacing };
        _rows.Add(row);
        Children.Add(row);
        return row;
    }

    public TextBlock AddDescription(string text)
    {
        var block = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        HudTypography.Apply(block, text);
        // 说明文字与行内提示共用 SettingsFormHint：宿主设置页里两者是同一档说明文字；
        // 卡片档位的本地值（ApplyStyle）仍会盖住样式，9 张内置卡的视觉不变。
        CardFormRow.TryInstallStyleKey(block, SettingsControlStyles.FormHint);
        _descriptions.Add(block);
        Children.Add(block);
        return block;
    }

    public void AddDivider()
    {
        var line = new Border();
        CardFormRow.TryInstallStyleKey(line, SettingsControlStyles.Divider);
        _dividers.Add(line);
        Children.Add(line);
        ApplyDividerChrome(line);
    }

    public CardSlider AddSlider(string label, double minimum, double maximum, double value)
    {
        var slider = new CardSlider(null, minimum, maximum, value);
        AddRow(label, slider);
        return slider;
    }

    public CardToggle AddToggle(string label, bool value = false)
    {
        var toggle = new CardToggle(null) { IsChecked = value };
        AddRow(label, toggle);
        return toggle;
    }

    /// <summary>
    /// 单行文本输入。用普通 <see cref="TextBox"/> 走应用级隐式样式（圆角由设置窗主题提供），
    /// 不再套 <see cref="CardTextBox"/> 的卡片自绘模板，避免设置页出现两种输入框。
    /// </summary>
    public TextBox AddText(string label, string value, double width = 0)
    {
        var box = new TextBox
        {
            Text = value ?? "",
            MinHeight = 30,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (width > 0) box.Width = width;
        AddRow(label, box);
        return box;
    }

    /// <summary>
    /// 密码输入。与 <see cref="AddText"/> 同一策略：普通 <see cref="PasswordBox"/>，
    /// 圆角/配色由 ui-settings 提供的全局 PasswordBox 隐式 Style 决定；没有全局样式时保持系统默认。
    /// </summary>
    public PasswordBox AddPassword(string label, double width = 0)
    {
        var box = new PasswordBox
        {
            MinHeight = 30,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (width > 0) box.Width = width;
        AddRow(label, box);
        return box;
    }

    public CardSelect AddSelect(string label, IEnumerable<string> options, string selected = null)
    {
        var select = new CardSelect(null, options);
        if (selected is not null) select.SelectedItem = selected;
        AddRow(label, select);
        return select;
    }

    public CardNumberInput AddNumber(string label, double value, double minimum, double maximum)
    {
        var number = new CardNumberInput(null, value, minimum, maximum);
        AddRow(label, number);
        return number;
    }

    /// <summary>
    /// 颜色行。<paramref name="allowEmpty"/> 打开「空 = 派生 / 跟随」，
    /// <paramref name="mode"/> 决定是否接受 8 位 alpha；卡片表单沿用无参 <see cref="AddColor"/>。
    /// </summary>
    public CardColorPicker AddColorField(string label, string value, bool allowEmpty = false,
                                         ColorTextMode mode = ColorTextMode.Flexible)
    {
        var color = new CardColorPicker(null, value) { AllowEmpty = allowEmpty, Mode = mode };
        AddRow(label, color);
        return color;
    }

    public CardColorPicker AddColor(string label, string value) => AddColorField(label, value);

    public CardSegmentedControl AddSegmented(string label, params string[] options)
    {
        var segment = new CardSegmentedControl(null, options);
        AddRow(label, segment);
        return segment;
    }

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        _style = style;
        StyleSettings s = style ?? new StyleSettings();
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);

        foreach (CardFormRow row in _rows) row.ApplyStyle(s, cornerRadius);
        ApplyDescriptionChrome();

        foreach (Border line in _dividers)
        {
            if (_profile.UseHostStyles) line.ClearValue(Border.BackgroundProperty);
            else line.Background = CardPalette.Brush(foreground, 0.10);
        }
    }

    /// <summary>
    /// 说明文字分档位刷新：卡片档位继续用调色板派生的 0.45 前景，宿主档位清掉本地值，
    /// 交给 <c>SettingsFormHint</c> 样式（外观包可替换）。切档位时也会调用，避免已经上过色的
    /// 说明文字在切到宿主页后仍留着卡片浅色。
    /// </summary>
    void ApplyDescriptionChrome()
    {
        StyleSettings s = _style ?? new StyleSettings();
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(s.FontFamily);

        foreach (TextBlock block in _descriptions)
        {
            if (_profile.UseHostStyles)
            {
                // 宿主设置页：字体/字号/颜色由 SettingsFormHint 样式与设置页令牌决定，
                // 清掉本地值后外观包替换同名 key 才能生效。
                block.ClearValue(TextBlock.FontFamilyProperty);
                block.ClearValue(TextBlock.FontSizeProperty);
                block.ClearValue(TextBlock.ForegroundProperty);
                continue;
            }

            block.FontFamily = family;
            block.FontSize = Math.Max(9, s.FontSize - 2);
            block.Foreground = CardPalette.Brush(foreground, 0.45);
        }
    }

    /// <summary>
    /// 分隔线几何分档位：卡片档位保持旧的 1px + 上下 4/8 边距并等 ApplyStyle 上色；
    /// 宿主档位把线宽 / 间距 / 颜色全部交给 <c>SettingsDivider</c> 样式（外观包可改），清掉本地值。
    /// </summary>
    void ApplyDividerChrome(Border line)
    {
        if (_profile.UseHostStyles)
        {
            line.ClearValue(FrameworkElement.HeightProperty);
            line.ClearValue(FrameworkElement.MarginProperty);
            line.ClearValue(Border.BackgroundProperty);
            return;
        }

        line.Height = 1;
        line.Margin = new Thickness(0, 4, 0, 8);
        // 样式里的 Divider 颜色只是兜底；卡片档位在未 ApplyStyle 前与旧行为一致（不显示），
        // ApplyStyle 之后才写入 cards 调色板的 0.10 前景线。
        line.Background = Brushes.Transparent;
    }
}
