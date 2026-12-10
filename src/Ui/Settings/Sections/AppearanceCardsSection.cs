using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 卡片 ====================

/// <summary>
/// 外观 ·「卡片」分区（阶段 2 M4d）：卡片对齐方式（自动 / 左对齐 / 右对齐）。
///
/// 几何逐像素照抄迁移前 XAML：110px 标签列 + 220px 左对齐下拉框，整行下边距 16px
/// （旧 <c>Grid Margin="0,0,0,16"</c>）。写回只走 <see cref="SettingsSectionContext.AppearanceChanged"/>
/// （外观字段：标脏 + 清主题身份 + 重建预览），只碰当前 <c>context.Settings</c>；
/// Reload 回填，未创建分区不提交。
/// </summary>
internal sealed class AppearanceCardsSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    ComboBox _align;
    CardToggle _validity;

    /// <summary>正在程序化套值（Reload）：此时 SelectedIndex 变化不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.cards";

    public override string Title => "卡片";

    /// <summary>
    /// 自下而上迁移：接在 legacy 的「配色方案」之后、「文字」（15）之前，与迁移前页面顺序一致。
    /// </summary>
    public override int Order => 12;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _align = SettingsSectionControls.HostCombo(220);
        _align.HorizontalAlignment = HorizontalAlignment.Left;
        _align.ToolTip = "左对齐：所有卡片的左边缘对齐；右对齐：右边缘对齐；自动：整叠卡片在屏幕左半边时左对齐、右半边时右对齐";
        _align.Items.Add(SettingsSectionControls.HostItem("自动", "Auto"));
        _align.Items.Add(SettingsSectionControls.HostItem("左对齐", "Left"));
        _align.Items.Add(SettingsSectionControls.HostItem("右对齐", "Right"));
        _align.SelectionChanged += (sender, e) => WriteAlign();

        CardFormRow row = form.AddRow("对齐方式", _align);
        row.Margin = new Thickness(0, 0, 0, 16);

        // C20：默认开。关闭只隐藏「有效 / 更新于」这类新鲜度文字，加载中与失败原因仍然显示；
        // 状态行保留一行占位，所以卡片高度不会随开关变化。
        _validity = form.AddToggle("有效性标记", true);
        _validity.Click += (sender, e) => WriteValidity();

        Reload(context.Settings);
        return form;
    }

    // ==================== 写回 ====================

    void WriteAlign()
    {
        if (_syncing) return;

        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        var item = _align.SelectedItem as ComboBoxItem;
        style.CardAlign = Settings.NormalizeCardAlign(item?.Tag as string);
        _context.AppearanceChanged?.Invoke();
    }

    void WriteValidity()
    {
        if (_syncing) return;

        StyleSettings style = _context?.Settings?.Style;
        if (style is null || _validity is null) return;

        style.ShowValidityMark = _validity.IsChecked == true;
        _context.AppearanceChanged?.Invoke();
    }

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _align is null) return;

        string align = Settings.NormalizeCardAlign(style.CardAlign);
        _syncing = true;
        try
        {
            // 旧 LoadUi / PushAppearanceControls 用 SelectedIndex 直接对齐三档。
            _align.SelectedIndex = align == "Left" ? 1 : align == "Right" ? 2 : 0;
            if (_validity is not null) _validity.IsChecked = style.ShowValidityMark;
        }
        finally
        {
            _syncing = false;
        }
    }
}
