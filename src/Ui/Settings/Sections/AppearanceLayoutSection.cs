using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 布局 ====================

/// <summary>
/// 外观 ·「布局」分区（C3）：布局方式（纵向 / 横向 / 自由）、水平对齐、垂直对齐。
///
/// 为什么独立成区而不塞进「卡片」：布局是几何，写回必须走 <see cref="SettingsSectionContext.Changed"/>
/// （只标脏 + 实时预览）；一旦挂到 <see cref="SettingsSectionContext.AppearanceChanged"/>，
/// 每次改对齐都会清主题身份 / 重建外观预览，把用户刚选的主题顶回默认（C-1 事故同源）。
///
/// 上下文关联按「同一个下拉在模式切换时重建选项」实现：纵向时垂直对齐只列顶对齐 / 居中，
/// 横向时列四档，自由布局两轴都置灰。重建只改显示，不回写字段——从横向带过来的「底对齐」
/// 在切回横向时仍能选回来，真正收窄发生在保存链路的 <c>Settings.Normalize</c>（会记 Warn）。
/// </summary>
internal sealed class AppearanceLayoutSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    ComboBox _mode;
    ComboBox _hAnchor;
    ComboBox _vAnchor;

    /// <summary>正在程序化套值（Reload / 重建选项）：此时选中变化不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.layout";

    public override string Title => "布局";

    /// <summary>排在「卡片」（12）与「文字」（15）之间：紧挨着卡片几何相关设置。</summary>
    public override int Order => 13;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // 建控件期间加选项会自动改变 SelectedIndex：不当成用户操作，否则创建分区就标脏、
        // 还会把刚读到的垂直对齐写成第一档。Reload 结束时统一解开。
        _syncing = true;

        _mode = SettingsSectionControls.HostCombo(220);
        _mode.HorizontalAlignment = HorizontalAlignment.Left;
        _mode.ToolTip = "纵向：卡片自上而下一列；横向：卡片自左向右一行；自由：两轴都不自动排列";
        _mode.Items.Add(SettingsSectionControls.HostItem("纵向卡片", Settings.LayoutModeVertical));
        _mode.Items.Add(SettingsSectionControls.HostItem("横向卡片", Settings.LayoutModeHorizontal));
        _mode.Items.Add(SettingsSectionControls.HostItem("自由布局", Settings.LayoutModeFree));
        _mode.SelectionChanged += (sender, e) => WriteMode();
        AddRow(form, "布局方式", _mode);

        _hAnchor = SettingsSectionControls.HostCombo(220);
        _hAnchor.HorizontalAlignment = HorizontalAlignment.Left;
        _hAnchor.ToolTip = "横向排列：整行的左 / 中 / 右基准；纵向排列：每张卡片的左边缘基准";
        _hAnchor.Items.Add(SettingsSectionControls.HostItem("左对齐", Settings.HAnchorLeft));
        _hAnchor.Items.Add(SettingsSectionControls.HostItem("居中", Settings.HAnchorCenter));
        _hAnchor.Items.Add(SettingsSectionControls.HostItem("右对齐", Settings.HAnchorRight));
        _hAnchor.Items.Add(SettingsSectionControls.HostItem("自动（左右）", Settings.HAnchorAuto));
        _hAnchor.SelectionChanged += (sender, e) => WriteHorizontal();
        AddRow(form, "水平对齐", _hAnchor, "边缘条方向跟随对齐。");

        _vAnchor = SettingsSectionControls.HostCombo(220);
        _vAnchor.HorizontalAlignment = HorizontalAlignment.Left;
        _vAnchor.ToolTip = "纵向排列：顶对齐或纵向居中；横向排列：整行在屏幕上的上 / 中 / 下位置";
        _vAnchor.SelectionChanged += (sender, e) => WriteVertical();
        AddRow(form, "垂直对齐", _vAnchor);

        Reload(context.Settings);
        return form;
    }

    static void AddRow(CardSettingsForm form, string label, FrameworkElement content, string hint = null)
    {
        CardFormRow row = form.AddRow(label, content, hint);
        row.Margin = new Thickness(0, 0, 0, 16);
    }

    // ==================== 写回 ====================

    void WriteMode()
    {
        if (_syncing) return;

        OverlaySettings overlay = _context?.Settings?.Overlay;
        if (overlay is null) return;

        overlay.LayoutMode = Settings.NormalizeLayoutMode(Tag(_mode));
        RebuildVerticalItems(overlay.VerticalAnchor);
        SyncEnabled();
        _context.Changed?.Invoke();
    }

    void WriteHorizontal()
    {
        if (_syncing) return;

        OverlaySettings overlay = _context?.Settings?.Overlay;
        if (overlay is null) return;

        overlay.HorizontalAnchor = Settings.NormalizeHorizontalAnchor(Tag(_hAnchor));
        _context.Changed?.Invoke();
    }

    void WriteVertical()
    {
        if (_syncing) return;

        OverlaySettings overlay = _context?.Settings?.Overlay;
        if (overlay is null) return;

        overlay.VerticalAnchor = Settings.NormalizeVerticalAnchor(Tag(_vAnchor));
        _context.Changed?.Invoke();
    }

    static string Tag(ComboBox combo) => (combo?.SelectedItem as ComboBoxItem)?.Tag as string;

    /// <summary>
    /// 按当前布局方式重建垂直对齐选项：纵向只有顶 / 中（C4 的“纵向居中”就是中档），
    /// 横向四档，自由布局四档但置灰。回填选中项按字段值，选不中时回落第一项。
    /// </summary>
    void RebuildVerticalItems(string selected)
    {
        if (_vAnchor is null) return;

        string mode = Settings.NormalizeLayoutMode(Tag(_mode));
        _syncing = true;
        try
        {
            _vAnchor.Items.Clear();
            _vAnchor.Items.Add(SettingsSectionControls.HostItem("顶对齐", Settings.VAnchorTop));
            _vAnchor.Items.Add(SettingsSectionControls.HostItem("居中", Settings.VAnchorMiddle));
            if (!string.Equals(mode, Settings.LayoutModeVertical, StringComparison.Ordinal))
            {
                _vAnchor.Items.Add(SettingsSectionControls.HostItem("底对齐", Settings.VAnchorBottom));
                _vAnchor.Items.Add(SettingsSectionControls.HostItem("自动（上下）", Settings.VAnchorAuto));
            }

            string wanted = Settings.NormalizeVerticalAnchor(selected);
            int index = 0;
            for (int i = 0; i < _vAnchor.Items.Count; i++)
            {
                if (_vAnchor.Items[i] is ComboBoxItem item
                    && string.Equals(item.Tag as string, wanted, StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            }
            _vAnchor.SelectedIndex = index;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>自由布局下两轴都不参与排列，下拉置灰；切回纵向 / 横向时恢复。</summary>
    void SyncEnabled()
    {
        bool free = string.Equals(Settings.NormalizeLayoutMode(Tag(_mode)), Settings.LayoutModeFree, StringComparison.Ordinal);
        if (_hAnchor is not null)
        {
            _hAnchor.IsEnabled = !free;
            _hAnchor.Opacity = free ? 0.5 : 1.0;
        }
        if (_vAnchor is not null)
        {
            _vAnchor.IsEnabled = !free;
            _vAnchor.Opacity = free ? 0.5 : 1.0;
        }
    }

    public override void Reload(Settings settings)
    {
        OverlaySettings overlay = settings?.Overlay;
        if (overlay is null || _mode is null) return;

        string mode = Settings.NormalizeLayoutMode(overlay.LayoutMode);

        _syncing = true;
        try
        {
            _mode.SelectedIndex = mode == Settings.LayoutModeHorizontal ? 1
                : mode == Settings.LayoutModeFree ? 2 : 0;
            _hAnchor.SelectedIndex = AnchorIndex(Settings.NormalizeHorizontalAnchor(overlay.HorizontalAnchor));
        }
        finally
        {
            _syncing = false;
        }

        // 先重建垂直选项（内部自管 _syncing），再统一开关状态。
        RebuildVerticalItems(overlay.VerticalAnchor);
        SyncEnabled();
    }

    static int AnchorIndex(string anchor) => anchor switch
    {
        Settings.HAnchorLeft => 0,
        Settings.HAnchorCenter => 1,
        Settings.HAnchorRight => 2,
        _ => 3
    };
}
