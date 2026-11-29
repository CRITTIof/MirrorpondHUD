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
/// 输入超范围按滑块区间钳制，聚焦时全选；拖动滑块时数字框跟手，但用户正在输入时不覆盖
/// 未敲完的文本。
///
/// 两条提交路径必须分开（阶段 2 M4c 修复 round 1，I-1）：
/// · <see cref="CommitInteractive"/> = 用户回车 / 失焦，<c>notify=true</c>（外观字段要标脏、
///   清主题身份并重建预览，与旧 <c>BindNumberBox</c> 的 <c>UiChanged()</c> 同一语义）；
/// · <see cref="CommitPendingEdits"/> = 保存前收口，<c>notify=false</c>（保存链路正在读树，
///   此时再标脏会顺手清掉用户刚选的主题身份）。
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
        if (slider is null) throw new ArgumentNullException(nameof(slider));
        if (box is null) throw new ArgumentNullException(nameof(box));

        var row = new AppearanceNumberRow(slider, box, format, write);
        slider.ValueChanged += (sender, e) => row.OnSliderChanged();
        box.LostFocus += (sender, e) => row.CommitInteractive();
        box.KeyDown += (sender, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            row.CommitInteractive();
            // 旧 BindNumberBox 语义：回车提交后把焦点交还页面，下一次输入不会继续落在框里。
            Keyboard.ClearFocus();
        };
        // 旧 BindNumberBox 的聚焦全选：点进数字框直接改整个值，不用先拖选。
        box.GotFocus += (sender, e) => box.SelectAll();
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
            // 滑块会把越界值钳到区间内（依赖属性强制转换），文本框显示钳制后的实际值，
            // 避免「框里 999、滑块 48」这种看起来能保存、实际保存另一个值的错觉。
            _box.Text = _slider.Value.ToString(_format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _programmatic = false;
        }
    }

    /// <summary>
    /// 用户提交（回车 / 失焦）：解析、钳制后写回并触发外观标脏。Enter 的焦点回收在
    /// <see cref="Attach"/> 的事件处理器里做，这里不碰焦点（失焦路径不能反过来抢焦点）。
    /// </summary>
    public void CommitInteractive() => Commit(notify: true);

    /// <summary>保存前提交未失焦输入（页宿主 CommitPendingEdits 转发）：只写树，不触发标脏。</summary>
    public void CommitPendingEdits() => Commit(notify: false);

    /// <summary>
    /// 两条提交路径共用：解析失败回落到滑块当前值；成功则钳制、同步滑块与格式化文本，
    /// 再按调用方语义决定是否通知外观变化。
    /// </summary>
    void Commit(bool notify)
    {
        if (!double.TryParse((_box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.CurrentCulture, out double value) || !double.IsFinite(value))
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
            _box.Text = _slider.Value.ToString(_format, CultureInfo.InvariantCulture);
            value = _slider.Value;
        }
        finally
        {
            _programmatic = false;
        }

        _write(value, notify);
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
