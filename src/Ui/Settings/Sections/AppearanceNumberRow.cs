using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 外观页 M4c 共用的「滑块 + 数字框」行（背景 / 装饰 / 等高线）。
///
/// 语义逐条照搬迁移前的 <c>BindNumberBox</c>：回车 / 失焦提交，非法输入回落到滑块当前值，
/// 输入超范围按滑块区间钳制；拖动滑块时数字框跟手，但用户正在输入时不覆盖未敲完的文本。
/// 写回目标是调用方给的字段写回委托（<c>notify=false</c> 用于保存前提交，不触发标脏）。
///
/// 单独抽出来而不是三个模块各自复制：背景 4 行、装饰 1 行、等高线 5 行，重复十份后
/// 「数字框什么时候同步、什么时候不覆盖」很容易各自漂移。
/// </summary>
internal sealed class AppearanceNumberRow
{
    readonly Slider _slider;
    readonly TextBox _box;
    readonly string _format;
    readonly Action<double, bool> _write;

    /// <summary>正在程序化套值（Reload / 提交回填）：此时滑块变化不是用户操作。</summary>
    bool _programmatic;

    AppearanceNumberRow(Slider slider, TextBox box, string format, Action<double, bool> write)
    {
        _slider = slider;
        _box = box;
        _format = format;
        _write = write;
    }

    public Slider Slider => _slider;

    public TextBox Box => _box;

    /// <summary>把已有控件接成一行（角处理 / 边缘条 / 背景图不透明度这种要多控件混排的行）。</summary>
    public static AppearanceNumberRow Attach(Slider slider, TextBox box, string format,
                                             Action<double, bool> write)
    {
        if (slider is null || box is null) throw new ArgumentNullException(nameof(slider));

        var row = new AppearanceNumberRow(slider, box, format, write);
        slider.ValueChanged += (sender, e) => row.OnSliderChanged();
        box.LostFocus += (sender, e) => row.CommitPendingEdits();
        box.KeyDown += (sender, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            row.CommitPendingEdits();
        };
        return row;
    }

    /// <summary>
    /// 建一整行：110px 标签列由 <see cref="CardFormRow"/> 提供，内容列是旧页的
    /// 横向 StackPanel（滑块 + 数字框 + 可选单位 / 行内说明）。
    /// </summary>
    public static AppearanceNumberRow Add(CardSettingsForm form, string label, string unit, double unitMargin,
                                          double minimum, double maximum, double tick, string format,
                                          Action<double, bool> write, Thickness margin,
                                          double sliderWidth = 260, double boxWidth = 58,
                                          Thickness? boxMargin = null, TextBlock inlineHint = null)
    {
        Slider slider = SettingsSectionControls.HostSlider(sliderWidth, minimum, maximum);
        if (tick > 0)
        {
            slider.IsSnapToTickEnabled = true;
            slider.TickFrequency = tick;
        }

        TextBox box = SettingsSectionControls.HostText(boxWidth, boxMargin ?? new Thickness(10, 0, 0, 0));
        box.TextAlignment = TextAlignment.Right;

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(slider);
        content.Children.Add(box);
        if (!string.IsNullOrEmpty(unit))
        {
            content.Children.Add(new TextBlock
            {
                Text = unit,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(unitMargin, 0, 0, 0),
            });
        }

        if (inlineHint is not null)
        {
            // 旧 XAML 的行内说明是 VerticalAlignment="Center"；横向 StackPanel 里若用默认
            // Stretch，文字会贴在行顶，迁移前后的 1px 基线差截图能看出来（M4b 已踩过）。
            inlineHint.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(inlineHint);
        }

        CardFormRow formRow = form.AddRow(label, content);
        formRow.Margin = margin;

        AppearanceNumberRow row = Attach(slider, box, format, write);
        row.ResetBox();
        return row;
    }

    /// <summary>Reload 套值：只改控件，不触发写回、不标脏。调用方负责外层 <c>_syncing</c> 语义。</summary>
    public void SetValue(double value)
    {
        _programmatic = true;
        try
        {
            _slider.Value = value;
            _box.Text = value.ToString(_format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _programmatic = false;
        }
    }

    /// <summary>保存前提交未失焦输入（页宿主 CommitPendingEdits 转发）。</summary>
    public void CommitPendingEdits()
    {
        if (!double.TryParse((_box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.CurrentCulture, out double value))
        {
            // 非法输入不写树：与旧 BindNumberBox 一致，回落到滑块当前值。
            ResetBox();
            return;
        }

        value = Math.Max(_slider.Minimum, Math.Min(_slider.Maximum, value));
        _programmatic = true;
        try
        {
            _slider.Value = value;
            _box.Text = value.ToString(_format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _programmatic = false;
        }

        // 提交路径不触发标脏 / 清主题身份（旧页保存前提交也不经过 UiChanged）。
        _write(value, false);
    }

    void OnSliderChanged()
    {
        if (_programmatic) return;

        _programmatic = true;
        try
        {
            if (!_box.IsKeyboardFocusWithin)
                _box.Text = _slider.Value.ToString(_format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _programmatic = false;
        }

        _write(_slider.Value, true);
    }

    void ResetBox()
    {
        _programmatic = true;
        try
        {
            _box.Text = _slider.Value.ToString(_format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _programmatic = false;
        }
    }
}
