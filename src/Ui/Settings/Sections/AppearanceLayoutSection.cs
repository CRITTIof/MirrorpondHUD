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
    ComboBox _gridDensity;
    ComboBox _gridDisplay;
    CardFormRow _hAnchorRow;
    CardFormRow _vAnchorRow;
    CardFormRow _gridDensityRow;
    CardFormRow _gridDisplayRow;

    /// <summary>正在程序化套值（Reload / 重建选项）：此时选中变化不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    /// <summary>C23：全局尺寸开关。开启时外观页的字号 / 宽度说了算，逐卡覆盖被忽略。</summary>
    CardToggle _useGlobal;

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
        _hAnchorRow = AddRow(form, "水平对齐", _hAnchor, "边缘条方向跟随对齐。");

        _vAnchor = SettingsSectionControls.HostCombo(220);
        _vAnchor.HorizontalAlignment = HorizontalAlignment.Left;
        _vAnchor.ToolTip = "纵向排列：顶对齐或纵向居中；横向排列：整行在屏幕上的上 / 中 / 下位置";
        _vAnchor.SelectionChanged += (sender, e) => WriteVertical();
        _vAnchorRow = AddRow(form, "垂直对齐", _vAnchor);

        // C6.2：自由布局的网格。只影响编辑时的视觉辅助与松手吸附粒度，
        // 切换密度不迁移任何 placement（设计 D10），所以这里只是两个普通字段。
        _gridDensity = SettingsSectionControls.HostCombo(220);
        _gridDensity.HorizontalAlignment = HorizontalAlignment.Left;
        _gridDensity.ToolTip = "普通：每屏 80 列；稠密：每屏 160 列。只改吸附粒度，不移动已放置的卡片";
        _gridDensity.Items.Add(SettingsSectionControls.HostItem("普通", Settings.GridDensityNormal));
        _gridDensity.Items.Add(SettingsSectionControls.HostItem("稠密", Settings.GridDensityDense));
        _gridDensity.SelectionChanged += (sender, e) => WriteGridDensity();
        _gridDensityRow = AddRow(form, "网格密度", _gridDensity);

        _gridDisplay = SettingsSectionControls.HostCombo(220);
        _gridDisplay.HorizontalAlignment = HorizontalAlignment.Left;
        _gridDisplay.ToolTip = "位置编辑时始终全屏；直接拖动卡片时，跟随只在卡片附近显示，全屏显示整块工作区";
        _gridDisplay.Items.Add(SettingsSectionControls.HostItem("关闭", Settings.GridDisplayOff));
        _gridDisplay.Items.Add(SettingsSectionControls.HostItem("全屏", Settings.GridDisplayFull));
        _gridDisplay.Items.Add(SettingsSectionControls.HostItem("跟随卡片", Settings.GridDisplayFollow));
        _gridDisplay.SelectionChanged += (sender, e) => WriteGridDisplay();
        _gridDisplayRow = AddRow(form, "网格显示", _gridDisplay);

        // C23：一个全局开关。关闭后外观页的字号 / 宽度只作为新增卡片的默认值，
        // 逐卡覆盖才生效；拖动卡片右 / 下边缘改尺寸也只在关闭时可提交。
        // 标签列只有 110px，「全部使用全局设定」放进去会折成两行；把它作为开关自身的文案，
        // 行标签压缩成「全局尺寸」，既保留完整说法又不换行。
        var globalToggle = new CardToggle("全部使用全局设定") { IsChecked = true };
        globalToggle.ToolTip = "开启：所有卡片共用外观页的字号与宽度；关闭：外观页的值只作为新增卡片的默认值，可拖动卡片边缘单独改尺寸";
        _useGlobal = globalToggle;
        _useGlobal.Click += (sender, e) => WriteUseGlobalGeometry();
        AddRow(form, "全局尺寸", _useGlobal);

        Reload(context.Settings);
        return form;
    }

    static CardFormRow AddRow(CardSettingsForm form, string label, FrameworkElement content, string hint = null)
    {
        CardFormRow row = form.AddRow(label, content, hint);
        row.Margin = new Thickness(0, 0, 0, 16);
        return row;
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

    /// <summary>网格密度：只改吸附粒度，placement 一个字节都不写（设计 D10）。</summary>
    void WriteGridDensity()
    {
        if (_syncing) return;

        OverlaySettings overlay = _context?.Settings?.Overlay;
        if (overlay is null) return;

        overlay.GridDensity = Settings.NormalizeGridDensity(Tag(_gridDensity));
        _context.Changed?.Invoke();
    }

    void WriteGridDisplay()
    {
        if (_syncing) return;

        OverlaySettings overlay = _context?.Settings?.Overlay;
        if (overlay is null) return;

        overlay.GridDisplay = Settings.NormalizeGridDisplay(Tag(_gridDisplay));
        _context.Changed?.Invoke();
    }

    static string Tag(ComboBox combo) => (combo?.SelectedItem as ComboBoxItem)?.Tag as string;

    /// <summary>
    /// C23 全局开关写回。这是几何开关而不是外观字段：只标脏走实时预览，
    /// 接 AppearanceChanged 会把用户主题顶回默认（C-1 事故同源）。
    /// </summary>
    void WriteUseGlobalGeometry()
    {
        if (_syncing) return;

        OverlaySettings overlay = _context?.Settings?.Overlay;
        if (overlay is null) return;

        overlay.UseGlobalGeometry = _useGlobal?.IsChecked == true;
        _context.Changed?.Invoke();
    }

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

    /// <summary>
    /// 自由布局下两轴都不参与排列：直接收起对齐行（留着置灰的下拉只会让人以为还能调），
    /// 同时显示网格两行——它们只在自由布局下有意义。切回纵向 / 横向时恢复。
    /// </summary>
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
        if (_hAnchorRow is not null) _hAnchorRow.Visibility = free ? Visibility.Collapsed : Visibility.Visible;
        if (_vAnchorRow is not null) _vAnchorRow.Visibility = free ? Visibility.Collapsed : Visibility.Visible;
        if (_gridDensityRow is not null) _gridDensityRow.Visibility = free ? Visibility.Visible : Visibility.Collapsed;
        if (_gridDisplayRow is not null) _gridDisplayRow.Visibility = free ? Visibility.Visible : Visibility.Collapsed;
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
            _gridDensity.SelectedIndex = string.Equals(Settings.NormalizeGridDensity(overlay.GridDensity),
                Settings.GridDensityDense, StringComparison.Ordinal) ? 1 : 0;
            string display = Settings.NormalizeGridDisplay(overlay.GridDisplay);
            _gridDisplay.SelectedIndex = display == Settings.GridDisplayOff ? 0
                : display == Settings.GridDisplayFull ? 1 : 2;
            if (_useGlobal is not null) _useGlobal.IsChecked = overlay.UseGlobalGeometry;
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
