using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 卡片细节 ====================

/// <summary>
/// 外观 ·「卡片细节」分区：卡片组件自身的开关（选中左条 / 实心按钮 / 编号与页脚 / 角括号 /
/// 按钮切角）、滚动条与角括号两套皮肤、页脚内容与页脚行显隐。
///
/// 卡片外框的圆角 / 切角在「背景 → 角处理」，投影在「背景 → 投影」：这些选项会改变整个
/// 卡片轮廓，不属于组件细节。原先混在同一分组里的「环境阴影」已并入「投影」三选，
/// 「分段进度」由「背景 → 进度条」的“分段”直接表达，不在这里重复。
///
/// 几何照抄迁移前 XAML：110 缩进的 WrapPanel（每项右 18 / 下 8）、110 缩进的两组下拉
/// （下边距 8）、页脚行（下边距 10，内容列里输入框 360）。
///
/// 写回 <c>Style.Endfield</c>（开关 + 页脚文案）与 <c>Style.ScrollbarStyle</c> /
/// <c>Style.BracketStyle</c>，全部走 <see cref="SettingsSectionContext.AppearanceChanged"/>
/// （外观改动：标脏 + 清主题身份 + 重建预览）。窗口不再持有这些控件。
///
/// 页脚行只在「编号与页脚」开启时有意义：关闭时整行收起，保持设置页干净（旧
/// <c>UpdateEndfieldUiState</c> 的语义）。收起只改可见性，页脚文案仍保留在设置树里，
/// 重新打开后原样回来。
/// </summary>
internal sealed class AppearanceCardDetailSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    CardToggle _selection;
    CardToggle _buttons;
    CardToggle _meta;
    CardToggle _brackets;
    CardToggle _cutCorners;

    ComboBox _scrollbar;
    ComboBox _bracket;
    CardFormRow _footerRow;
    TextBox _footerText;

    /// <summary>正在程序化套值（Reload）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.details";

    public override string Title => "卡片细节";

    /// <summary>排在「动效」（60）之后、「高级」（90）之前，与迁移前页面顺序一致。</summary>
    public override int Order => 70;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        var flagPanel = new WrapPanel { Margin = new Thickness(110, 0, 0, 8) };
        _selection = AddFlag(flagPanel, "选中左条", "列表左缘 2px 竖条；大/中图标改为下缘 3px；关闭后只保留强调色淡底。");
        _buttons = AddFlag(flagPanel, "实心按钮", "主行动实心、次行动深色、4px 微圆角；关闭后回到描边按钮。");
        _meta = AddFlag(flagPanel, "编号与页脚", "卡片编号与底部页脚；信息与文本卡始终不显示。");
        _brackets = AddFlag(flagPanel, "角括号", "错误 / 警告状态的角括号，以及媒体异常时的四角记号。");
        _cutCorners = AddFlag(flagPanel, "按钮切角", "主行动按钮与角标的 45° 切角；卡片外框的切角在「背景 → 角处理」。");
        form.Children.Add(flagPanel);

        var styleRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(110, 0, 0, 8),
        };
        styleRow.Children.Add(new TextBlock
        {
            Text = "滚动条",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        _scrollbar = SettingsSectionControls.HostCombo(120);
        _scrollbar.Items.Add(SettingsSectionControls.HostItem("默认"));
        _scrollbar.Items.Add(SettingsSectionControls.HostItem("窄方条"));
        _scrollbar.SelectionChanged += (sender, e) => StyleChanged();
        styleRow.Children.Add(_scrollbar);
        styleRow.Children.Add(new TextBlock
        {
            Text = "角括号样式",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 8, 0),
        });
        _bracket = SettingsSectionControls.HostCombo(150);
        _bracket.Items.Add(SettingsSectionControls.HostItem("默认"));
        _bracket.Items.Add(SettingsSectionControls.HostItem("长横短竖"));
        _bracket.SelectionChanged += (sender, e) => StyleChanged();
        styleRow.Children.Add(_bracket);
        form.Children.Add(styleRow);

        // 页脚行：旧 Grid 的 110 标签列 + 内容列（输入框 360）。占位符只在用户输入时才有
        // 意义，收进 ToolTip，不再占一行小字。
        _footerText = SettingsSectionControls.HostText(360, new Thickness(0));
        _footerText.HorizontalAlignment = HorizontalAlignment.Left;
        _footerText.ToolTip = "留空 = 默认 v{version} · MON {monitor}；可用 {version} {monitor} {code} {name}";
        _footerText.TextChanged += (sender, e) => FooterTextChanged();

        _footerRow = form.AddRow("页脚内容", _footerText);
        _footerRow.Margin = new Thickness(0, 0, 0, 10);

        Reload(context.Settings);
        return form;
    }

    /// <summary>WrapPanel 里的一个卡片细节开关：整行控件由 WrapPanel 排版，间距落在自身外边距上。</summary>
    CardToggle AddFlag(Panel host, string text, string toolTip)
    {
        CardToggle toggle = SettingsSectionControls.HostToggle(text);
        toggle.Margin = new Thickness(0, 0, 18, 8);
        toggle.ToolTip = toolTip;
        toggle.Checked += (sender, e) => WriteFlags();
        toggle.Unchecked += (sender, e) => WriteFlags();
        host.Children.Add(toggle);
        return toggle;
    }

    // ==================== 写回 ====================

    void WriteFlags()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        EndfieldStyleSettings flags = style.Endfield ??= new EndfieldStyleSettings();
        flags.SelectionBar = _selection?.IsChecked == true;
        flags.Buttons = _buttons?.IsChecked == true;
        flags.Meta = _meta?.IsChecked == true;
        flags.CornerBrackets = _brackets?.IsChecked == true;
        flags.CutCorners = _cutCorners?.IsChecked == true;
        _context.AppearanceChanged?.Invoke();
        ApplyFooterState();
    }

    void StyleChanged()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        // 与旧 LoadEndfieldUi / ReadEndfieldUi 同一口径：第二项是「Chat」皮肤，其余回落默认。
        style.ScrollbarStyle = _scrollbar?.SelectedIndex == 1 ? "Chat" : "Default";
        style.BracketStyle = _bracket?.SelectedIndex == 1 ? "Chat" : "Default";
        _context.AppearanceChanged?.Invoke();
    }

    void FooterTextChanged()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        // 旧 ReadEndfieldUi 在保存时 Trim；改成直接写回后逐次 Trim，落盘值同样不带首尾空白。
        EndfieldStyleSettings flags = style.Endfield ??= new EndfieldStyleSettings();
        flags.FooterText = (_footerText?.Text ?? "").Trim();
        _context.AppearanceChanged?.Invoke();
    }

    /// <summary>页脚模板只在「编号与页脚」开启时有意义，关闭时整行收起（旧 UpdateEndfieldUiState）。</summary>
    void ApplyFooterState()
    {
        if (_footerRow is null) return;
        _footerRow.Visibility = _meta?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    // ==================== 回填 ====================

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _selection is null) return;

        EndfieldStyleSettings flags = style.Endfield ?? new EndfieldStyleSettings();
        _syncing = true;
        try
        {
            _selection.IsChecked = flags.SelectionBar;
            _buttons.IsChecked = flags.Buttons;
            _meta.IsChecked = flags.Meta;
            _brackets.IsChecked = flags.CornerBrackets;
            _cutCorners.IsChecked = flags.CutCorners;
            _footerText.Text = flags.FooterText ?? "";
            _scrollbar.SelectedIndex = IsChatStyle(style.ScrollbarStyle) ? 1 : 0;
            _bracket.SelectedIndex = IsChatStyle(style.BracketStyle) ? 1 : 0;
        }
        finally
        {
            _syncing = false;
        }

        ApplyFooterState();
    }

    static bool IsChatStyle(string value) =>
        string.Equals(value, "Chat", StringComparison.OrdinalIgnoreCase);
}
