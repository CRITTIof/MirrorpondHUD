using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 终末地视觉 ====================

/// <summary>
/// 外观 ·「终末地视觉」分区（阶段 2 M4b）：M2–M8 七个可分别关闭的终末地开关、滚动条 / 角括号
/// 两套皮肤、页脚内容与页脚行显隐。
///
/// 几何照抄迁移前 XAML：顶部说明（下边距 8）、110 缩进的 WrapPanel（每项右 18 / 下 8）、
/// 110 缩进的两组下拉（下边距 8）、110 缩进的说明（下边距 10）、页脚行（下边距 10，
/// 内容列里输入框 360 + 下方 4px 间距的占位符说明）。
///
/// 写回 <c>Style.Endfield</c>（七开关 + 页脚文案）与 <c>Style.ScrollbarStyle</c> /
/// <c>Style.BracketStyle</c>，全部走 <see cref="SettingsSectionContext.AppearanceChanged"/>
/// （外观改动：标脏 + 清主题身份 + 重建预览）。窗口不再持有这些控件。
///
/// 页脚行只在「编号与页脚」开启时有意义：关闭时整行收起，保持设置页干净（旧
/// <c>UpdateEndfieldUiState</c> 的语义）。收起只改可见性，页脚文案仍保留在设置树里，
/// 重新打开后原样回来。
/// </summary>
internal sealed class AppearanceEndfieldSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    CardToggle _shadow;
    CardToggle _selection;
    CardToggle _buttons;
    CardToggle _segment;
    CardToggle _meta;
    CardToggle _brackets;
    CardToggle _cutCorners;

    ComboBox _scrollbar;
    ComboBox _bracket;
    CardFormRow _footerRow;
    TextBox _footerText;

    /// <summary>正在程序化套值（Reload）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.endfield";

    public override string Title => "终末地视觉";

    /// <summary>排在「动效」（60）之后、「高级」（100）之前，与迁移前页面顺序一致。</summary>
    public override int Order => 70;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // 旧页这条说明不缩进，直接是页面 StackPanel 的子元素。
        form.Children.Add(SettingsSectionControls.HostHint(
            "M2–M8 可分别关闭；关闭后回到旧样式，默认全开。", new Thickness(0, 0, 0, 8)));

        var flagPanel = new WrapPanel { Margin = new Thickness(110, 0, 0, 8) };
        _shadow = AddFlag(flagPanel, "环境阴影", "M2：零偏移的四周均匀阴影；关闭后回到从上方打光的投影。");
        _selection = AddFlag(flagPanel, "选中左条", "M3：列表左缘 2px；大/中图标下缘 3px；关闭后只保留强调色淡底。");
        _buttons = AddFlag(flagPanel, "工业按钮", "M4：实心主行动、深色次行动、4px 微圆角；关闭后回到描边按钮。");
        _segment = AddFlag(flagPanel, "分段进度", "M5：28 段直角进度块；关闭后回到 3px 半圆端头。");
        _meta = AddFlag(flagPanel, "编号与页脚", "M6：卡片编号 / 页脚；信息与文本卡始终不显示。");
        _brackets = AddFlag(flagPanel, "角括号", "M7：错误 / 警告状态的角括号，以及媒体异常时的四角记号。");
        _cutCorners = AddFlag(flagPanel, "切角", "M8：主行动按钮与角标的 45° 切角；关闭后保留圆角矩形。");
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
            Text = "角括号",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 8, 0),
        });
        _bracket = SettingsSectionControls.HostCombo(150);
        _bracket.Items.Add(SettingsSectionControls.HostItem("默认"));
        _bracket.Items.Add(SettingsSectionControls.HostItem("长横短竖"));
        _bracket.SelectionChanged += (sender, e) => StyleChanged();
        styleRow.Children.Add(_bracket);
        form.Children.Add(styleRow);

        form.Children.Add(SettingsSectionControls.HostHint(
            "窄方条与长横短竖取自 AI 对话卡片设计稿；所有卡片的滚动条与角括号同步。",
            new Thickness(110, 0, 0, 10)));

        // 页脚行：旧 Grid 的 110 标签列 + 内容列（输入框 360、下方 4px 的占位符说明）。
        var footerContent = new StackPanel();
        _footerText = SettingsSectionControls.HostText(360, new Thickness(0));
        _footerText.HorizontalAlignment = HorizontalAlignment.Left;
        _footerText.ToolTip = "空 = 默认 v{version} · MON {monitor}";
        _footerText.TextChanged += (sender, e) => FooterTextChanged();
        footerContent.Children.Add(_footerText);
        TextBlock footerHint = SettingsSectionControls.HostHint(
            "占位符：{version} 版本、{monitor} 显示器序号、{code} 卡片编号、{name} 卡片名。",
            new Thickness(0, 4, 0, 0));
        footerContent.Children.Add(footerHint);

        _footerRow = form.AddRow("页脚内容", footerContent);
        _footerRow.Margin = new Thickness(0, 0, 0, 10);

        Reload(context.Settings);
        return form;
    }

    /// <summary>WrapPanel 里的一个 M2–M8 开关：整行控件由 WrapPanel 排版，间距落在自身外边距上。</summary>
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
        flags.Shadow = _shadow?.IsChecked == true;
        flags.SelectionBar = _selection?.IsChecked == true;
        flags.Buttons = _buttons?.IsChecked == true;
        flags.SegmentProgress = _segment?.IsChecked == true;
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
        if (style is null || _shadow is null) return;

        EndfieldStyleSettings flags = style.Endfield ?? new EndfieldStyleSettings();
        _syncing = true;
        try
        {
            _shadow.IsChecked = flags.Shadow;
            _selection.IsChecked = flags.SelectionBar;
            _buttons.IsChecked = flags.Buttons;
            _segment.IsChecked = flags.SegmentProgress;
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
