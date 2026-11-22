using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区模块共用的宿主控件工厂。
///
/// 为什么需要它：迁移前行为页用的是设置窗的宿主原生控件（隐式样式），而不是卡片口径的
/// <see cref="CardSelect"/> / <see cref="CardSlider"/> —— 后者会带卡片调色板与自绘模板，
/// 直接把行为页截图改掉。设计要求「迁移后逐字节一致」，所以这里统一创建宿主控件、
/// 统一套 <c>Settings*</c> 具名样式（BasedOn 隐式样式，外观包仍可替换）。
///
/// 例外登记：下拉 / 滑块无法用 Card* 复刻宿主观感，按设计 §4.3 用
/// <c>// allow-settings-control: 原因</c> 标记，由 <c>tools/check-settings-controls.ps1</c> 识别。
/// 复选框仍用 <see cref="CardToggle"/>（它已改用 Theme.xaml 唯一模板），只清掉卡片本地前景。
/// </summary>
internal static class SettingsSectionControls
{
    /// <summary>宿主宽度固定的下拉框；选项由调用方按旧页顺序添加。</summary>
    // 这里刻意不挂 SettingsSelect：设置窗对 ComboBox 有窗口级隐式样式（不透明弹层 / 圆角 6），
    // 而 SettingsSelect 基于 Theme.xaml 的全局样式（圆角 4）；挂显式 Style 会绕过窗口级样式，
    // 角部抗锯齿立刻差 1px。保持无显式 Style，让隐式查找在挂进窗口后命中窗口级样式。
    internal static ComboBox HostCombo(double width)
    {
        // allow-settings-control: 宿主下拉必须沿用设置窗的隐式 ComboBox 模板（迁移前像素基线），CardSelect 是卡片口径。
        var combo = new ComboBox();
        combo.Width = width;
        return combo;
    }

    /// <summary>宿主下拉项；<paramref name="tag"/> 只在需要持久化规范值（如日志等级）时给。</summary>
    internal static ComboBoxItem HostItem(string text, string tag = null) =>
        new() { Content = text, Tag = tag };

    /// <summary>宿主单行输入框；宽度 / 外边距逐行给，复刻旧页的紧凑内联行。</summary>
    internal static TextBox HostText(double width, Thickness margin)
    {
        var box = new TextBox { Width = width, Margin = margin };
        CardFormRow.TryInstallStyleKey(box, SettingsControlStyles.TextInput);
        return box;
    }

    /// <summary>宿主滑块（固定宽度 0–4000）；卡片滑块的模板与标题列会改变旧页布局。</summary>
    internal static Slider HostSlider(double width, double minimum, double maximum)
    {
        // allow-settings-control: 固定宽度滑杆沿用宿主 Slider 样式（迁移前像素基线），CardSlider 带卡片调色板
        var slider = new Slider();
        slider.Width = width;
        slider.Minimum = minimum;
        slider.Maximum = maximum;
        CardFormRow.TryInstallStyleKey(slider, SettingsControlStyles.Slider);
        return slider;
    }

    /// <summary>
    /// 整行开关：<see cref="CardToggle"/> 的 Content 就是旧页复选框文案。
    /// 卡片调色板的本地字体 / 前景要清掉，交回 SettingsCheckBox / 全局隐式 CheckBox 样式。
    /// </summary>
    internal static CardToggle HostToggle(string text)
    {
        var toggle = new CardToggle(text);
        toggle.ClearValue(Control.FontFamilyProperty);
        toggle.ClearValue(Control.FontSizeProperty);
        toggle.ClearValue(Control.ForegroundProperty);
        return toggle;
    }

    /// <summary>
    /// 旧页的「整行」控件（横向 StackPanel / 整行复选框）不是宿主表单的 110px 标签列结构。
    /// 为保持迁移前后截图逐字节一致，仍借用 <see cref="CardSettingsForm.AddRow"/> 创建行容器，
    /// 但让内容跨两列、由内容自己承担标签与间距（旧页原本就是横向 StackPanel）。
    /// </summary>
    internal static CardFormRow AddWholeRow(CardSettingsForm form, FrameworkElement content, Thickness margin)
    {
        if (form is null || content is null) return null;

        CardFormRow row = form.AddRow("", content);
        row.Margin = margin;
        Grid.SetColumn(content, 0);
        Grid.SetColumnSpan(content, 2);
        return row;
    }
}
