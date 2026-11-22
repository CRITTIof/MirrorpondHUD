using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 数据源 → 刷新 ====================

/// <summary>
/// 数据源 ·「刷新」分区（阶段 2 M3）：采样间隔。
/// 选项数组与保存映射共用 <see cref="SettingsDeviceCatalog.RefreshOptions"/>（经上下文设备源），
/// 不在模块里另抄一份毫秒候选。
/// </summary>
internal sealed class DataRefreshSection : SettingsSectionBase
{
    SettingsSectionContext _context;
    ComboBox _refresh;
    bool _syncing;

    public override string Id => "data.refresh";

    public override string Title => "刷新";

    public override int Order => 10;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _refresh = SettingsSectionControls.HostCombo(140);
        _refresh.Margin = new Thickness(8, 0, 0, 0);
        _refresh.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Behavior is null) return;
            IReadOnlyList<int> options = _context.Devices?.RefreshOptions;
            int index = _refresh.SelectedIndex;
            if (options is null || index < 0 || index >= options.Count) return;
            _context.Settings.Behavior.RefreshMs = options[index];
            _context.Changed?.Invoke();
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = "采样间隔", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_refresh);
        row.Children.Add(DataSectionChrome.Hint("间隔越短越流畅，CPU 占用略高",
            new Thickness(12, 0, 0, 0), VerticalAlignment.Center));

        SettingsSectionControls.AddWholeRow(form, row, new Thickness(0));
        Reload(context.Settings);
        return form;
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Behavior is null || _refresh is null) return;

        _syncing = true;
        try
        {
            (IReadOnlyList<string> items, int index) = _context.Devices.GetRefreshOptions(settings.Behavior.RefreshMs);
            _refresh.ItemsSource = items;
            _refresh.SelectedIndex = index;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>
    /// 与旧 ReadUi 对齐：保存时以下拉最后值为准（候选外的旧值由 GetRefreshOptions
    /// 归一化到兜底档位 500 毫秒，而不是原样留在设置树里）。
    /// </summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Behavior is null || _refresh is null) return;
        IReadOnlyList<int> options = _context.Devices.RefreshOptions;
        int index = _refresh.SelectedIndex;
        if (options is null || index < 0 || index >= options.Count) return;
        _context.Settings.Behavior.RefreshMs = options[index];
    }
}

// ==================== 数据源 → 设备数据 ====================

/// <summary>
/// 数据源 ·「设备数据」分区：CPU / GPU / 内存 / 磁盘 / 网络五个开关。
///
/// 这五个开关同时决定 GPU / 磁盘 / 网卡三个分区是否整段显示：分区之间没有直接引用，
/// 通过 <see cref="SettingsSectionContext.VisibilityHub"/> 通知，宿主容器再按
/// <see cref="ISettingsSectionVisibility"/> 收起自身（旧页是隐藏外层 StackPanel，效果一致）。
/// 写回只走 <c>Changed</c>（只标脏）：旧页这些开关确实调了 <c>UiChanged</c>，
/// 但那会连带清掉主题名 / 外观包身份（阶段 2 修复 C-1 的结论适用于全部非外观字段）。
/// </summary>
internal sealed class DataDevicesSection : SettingsSectionBase, ISettingsSectionHostMargin
{
    SettingsSectionContext _context;
    CardToggle _cpu;
    CardToggle _gpu;
    CardToggle _memory;
    CardToggle _disk;
    CardToggle _network;
    bool _syncing;

    public override string Id => "data.devices";

    public override string Title => "设备数据";

    public override int Order => 20;

    /// <summary>
    /// 迁移前这三个设备分组嵌在本分区的折叠组里，组间距落在它们之后（见
    /// <see cref="ISettingsSectionHostMargin"/>）；新结构里本分区不带下间距，
    /// 那 12px 由「键盘输入」的上边距补回，默认与任意开关组合下都与旧页一致。
    /// </summary>
    public Thickness? HostMargin => new Thickness(0);

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        var panel = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        _cpu = AddToggle(panel, "CPU");
        _gpu = AddToggle(panel, "GPU");
        _memory = AddToggle(panel, "内存");
        _disk = AddToggle(panel, "磁盘");
        _network = AddToggle(panel, "网络");

        SettingsSectionControls.AddWholeRow(form, panel, new Thickness(0));
        Reload(context.Settings);
        return form;
    }

    CardToggle AddToggle(Panel panel, string text)
    {
        CardToggle toggle = SettingsSectionControls.HostToggle(text);
        toggle.Margin = new Thickness(0, 0, 24, 10);
        toggle.Checked += (sender, e) => WriteDataFlags();
        toggle.Unchecked += (sender, e) => WriteDataFlags();
        panel.Children.Add(toggle);
        return toggle;
    }

    void WriteDataFlags()
    {
        if (_syncing || _context?.Settings?.Data is null) return;

        DataSettings data = _context.Settings.Data;
        data.ShowCpu = _cpu.IsChecked == true;
        data.ShowGpu = _gpu.IsChecked == true;
        data.ShowMemory = _memory.IsChecked == true;
        data.ShowDisk = _disk.IsChecked == true;
        data.ShowNetwork = _network.IsChecked == true;

        _context.Changed?.Invoke();
        // GPU / 磁盘 / 网卡分区整段显隐由它们的 IsVisible 决定，这里只负责喊一声。
        _context.VisibilityHub?.Notify();
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Data is null || _cpu is null) return;

        _syncing = true;
        try
        {
            _cpu.IsChecked = settings.Data.ShowCpu;
            _gpu.IsChecked = settings.Data.ShowGpu;
            _memory.IsChecked = settings.Data.ShowMemory;
            _disk.IsChecked = settings.Data.ShowDisk;
            _network.IsChecked = settings.Data.ShowNetwork;
        }
        finally
        {
            _syncing = false;
        }
    }
}

// ==================== 数据源 → GPU 选择 ====================

/// <summary>
/// 数据源 ·「GPU 选择」分区：第 0 项「汇总（所有 GPU）」，<c>GpuIndex=-1</c> 表示汇总。
///
/// 保存保护（S-05）：枚举失败 / 0 张 GPU 时 <see cref="SettingsDeviceCatalog.GetGpuOptions"/>
/// 会摆「正在检测」占位项并置失败位；此时模块不写回设置树，保存前再把保护值恢复一次，
/// 绝不把占位值当成用户选择落盘。保护值默认是装载时的值，失败在装载后才落定时取
/// 失败落定前的面板值（旧 <c>ApplyDeviceSnapshots</c> 语义，I-1 修复）。整段显隐由 <c>Data.ShowGpu</c> 决定。
/// </summary>
internal sealed class DataGpuSection : SettingsSectionBase, ISettingsSectionVisibility, ISettingsDeviceOptionsReceiver
{
    SettingsSectionContext _context;
    ComboBox _gpu;
    bool _syncing;
    int _originalGpuIndex;

    public override string Id => "data.gpu";

    public override string Title => "GPU 选择";

    public override int Order => 30;

    public bool IsVisible => _context?.Settings?.Data is null || _context.Settings.Data.ShowGpu;

    public event EventHandler VisibilityChanged;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        // 分区之间没有直接引用：父开关变化由页内枢纽广播，容器再按 IsVisible 收起本分区。
        SettingsSectionVisibilityHub hub = _context.VisibilityHub;
        if (hub is not null) hub.Changed += OnVisibilitySourceChanged;

        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _gpu = SettingsSectionControls.HostCombo(260);
        _gpu.HorizontalAlignment = HorizontalAlignment.Left;
        _gpu.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Data is null) return;
            // 失败轮的占位项不是用户可确认的选择：不写回，保存前会恢复到失败落定前的保护值。
            if (_context.Devices.Failed) return;

            int index = _gpu.SelectedIndex;
            if (index < 0) return;
            // 与旧 ReadUi 同一口径：下标 0 = 汇总（-1），下标 n = GPU n-1。
            _context.Settings.Data.GpuIndex = Math.Max(0, index) - 1;
            _context.Changed?.Invoke();
        };

        SettingsSectionControls.AddWholeRow(form, _gpu, new Thickness(0));
        Reload(context.Settings);
        return form;
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Data is null || _gpu is null) return;

        _originalGpuIndex = settings.Data.GpuIndex;
        Fill(settings.Data.GpuIndex);
        RaiseVisibilityChanged();
    }

    /// <summary>
    /// 后台快照到位：按面板当前选择重填（新出现的 GPU 不会把用户已选的那一项挤掉）。
    /// 如果失败恰好在这轮回填中落定，把回填前的面板值记成保护值：旧 <c>ApplyDeviceSnapshots</c>
    /// 也是先读控件再填充、确认失败后写回这里读到的值 —— 失败前已经改过的选择不能被作废。
    /// </summary>
    public void RefreshDeviceOptions()
    {
        if (_gpu is null) return;
        int current = CurrentGpuIndex();
        Fill(current);
        if (_context.Devices.Failed) _originalGpuIndex = current;
    }

    /// <summary>
    /// 失败保存保护（S-05）：枚举失败时写回保护值。保护值一般在装载时取自设置值；
    /// 若失败在装载之后才落定，<see cref="RefreshDeviceOptions"/> 会把它更新为失败落定前的
    /// 面板值（旧 ApplyDeviceSnapshots 的语义），保存只回滚到这里，不会顺手作废失败前的有效修改。
    /// 枚举成功但设置里的下标越界（换机器 / 拔显卡）时，与旧 ReadUi 一样据此归一化到
    /// 下拉实际显示的那一项（通常是汇总），不让设置树与界面长期不一致。
    /// </summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Data is null || _gpu is null) return;
        if (_context.Devices.Failed)
        {
            _context.Settings.Data.GpuIndex = _originalGpuIndex;
            return;
        }

        int index = _gpu.SelectedIndex;
        if (index < 0) return;
        _context.Settings.Data.GpuIndex = Math.Max(0, index) - 1;
    }

    void Fill(int current)
    {
        bool old = _syncing;
        _syncing = true;
        try
        {
            (IReadOnlyList<string> items, int index) = _context.Devices.GetGpuOptions(current);
            _gpu.ItemsSource = items;
            _gpu.SelectedIndex = index;
        }
        finally
        {
            _syncing = old;
        }
    }

    int CurrentGpuIndex() => _syncing ? _originalGpuIndex : Math.Max(0, _gpu.SelectedIndex) - 1;

    void OnVisibilitySourceChanged(object sender, EventArgs e) => RaiseVisibilityChanged();

    void RaiseVisibilityChanged() => VisibilityChanged?.Invoke(this, EventArgs.Empty);
}

// ==================== 数据源 → 磁盘分区 ====================

/// <summary>
/// 数据源 ·「磁盘分区」分区：固定盘勾选。<c>DiskDrives</c> 为空列表 = 全部固定磁盘。
///
/// 枚举没到位时摆「固定磁盘正在检测…」占位（不能显示「未检测到固定磁盘」，那是假结论），
/// 同时把装载白名单原样列出（勾选、禁用），保存前恢复白名单，绝不把占位当成空列表落盘。
/// 只有「快照不可用」才走这条恢复路径（阶段 2 M3 修复 I-1）：GPU / 网卡枚举失败但磁盘
/// 快照可用时，面板上的勾选仍是用户可确认的真实选择，保存照常按面板写回（旧 ReadUi
/// 处理磁盘时根本不看全局失败位）。
/// 整段显隐由 <c>Data.ShowDisk</c> 决定。
/// </summary>
internal sealed class DataDrivesSection : SettingsSectionBase, ISettingsSectionVisibility,
    ISettingsDeviceOptionsReceiver, ISettingsDriveSaveState
{
    SettingsSectionContext _context;
    WrapPanel _panel;
    bool _syncing;
    bool _snapshotAvailable;
    List<string> _originalWhitelist = new();

    public override string Id => "data.drives";

    public override string Title => "磁盘分区";

    public override int Order => 40;

    public bool IsVisible => _context?.Settings?.Data is null || _context.Settings.Data.ShowDisk;

    public event EventHandler VisibilityChanged;

    /// <summary>
    /// 本次保存是否会恢复装载白名单（I-1）：只有快照不可用（冷缓存 / 磁盘枚举失败）才回滚。
    /// 其它设备失败而磁盘快照可用时返回 false，状态行不能连磁盘一起承诺「保留原选择」。
    /// </summary>
    public bool PreservesDriveWhitelistOnSave => !_snapshotAvailable;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        // 分区之间没有直接引用：父开关变化由页内枢纽广播，容器再按 IsVisible 收起本分区。
        SettingsSectionVisibilityHub hub = _context.VisibilityHub;
        if (hub is not null) hub.Changed += OnVisibilitySourceChanged;

        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };
        TextBlock hint = form.AddDescription("用于统计剩余空间。");
        hint.Margin = new Thickness(0, 0, 0, 6);

        _panel = new WrapPanel();
        SettingsSectionControls.AddWholeRow(form, _panel, new Thickness(0));

        Reload(context.Settings);
        return form;
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Data is null || _panel is null) return;

        _originalWhitelist = settings.Data.DiskDrives is null
            ? new List<string>()
            : new List<string>(settings.Data.DiskDrives);
        Fill(_originalWhitelist, previous: null);
        RaiseVisibilityChanged();
    }

    /// <summary>后台快照到位：面板现有勾选优先，新出现的磁盘按装载白名单勾选。</summary>
    public void RefreshDeviceOptions()
    {
        if (_panel is null) return;
        Fill(_originalWhitelist, ReadPanelState());
    }

    /// <summary>
    /// 保存前收口（S-05 / I-1）：只有磁盘快照不可用时才恢复装载白名单。此时面板上只有
    /// 禁用占位项，「全部未勾选」会被 ReadUi 口径误读成「全部磁盘」，所以必须恢复。
    /// 磁盘快照可用时，即使其它设备（GPU / 网卡）枚举失败，面板勾选仍是可信的真实选择，
    /// 照常写回（与旧 ReadUi 只看 DrivesPanel 一致）。
    /// </summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Data is null || _panel is null) return;

        if (!_snapshotAvailable)
        {
            _context.Settings.Data.DiskDrives = new List<string>(_originalWhitelist);
            return;
        }

        WriteDrives();
    }

    void Fill(List<string> whitelist, Dictionary<string, bool> previous)
    {
        _panel.Children.Clear();

        List<string> names = whitelist ?? new List<string>();
        bool all = names.Count == 0;

        (IReadOnlyList<string> items, bool available) = _context.Devices.GetFixedDriveOptions();
        _snapshotAvailable = available;

        bool old = _syncing;
        _syncing = true;
        try
        {
            if (items.Count == 0)
            {
                if (available)
                {
                    _panel.Children.Add(new TextBlock { Text = "未检测到固定磁盘" });
                    return;
                }

                // 后台还在枚举：把装载白名单原样摆出来（禁用），再放一条「检测中」占位。
                // Tag 保持真实磁盘名，回填时「面板现有勾选优先」仍能认出它们。
                foreach (string name in names)
                {
                    _panel.Children.Add(PlaceholderToggle(name, name, isChecked: true));
                }
                _panel.Children.Add(PlaceholderToggle("固定磁盘正在检测…", "", isChecked: false));
                return;
            }

            foreach (string drive in items)
            {
                bool isChecked = all || names.Contains(drive);
                if (previous is not null && previous.TryGetValue(drive, out bool state)) isChecked = state;

                CardToggle toggle = SettingsSectionControls.HostToggle(drive);
                toggle.Tag = drive;
                toggle.Margin = new Thickness(0, 0, 20, 8);
                toggle.IsChecked = isChecked;
                toggle.Checked += (sender, e) => WriteDrives();
                toggle.Unchecked += (sender, e) => WriteDrives();
                _panel.Children.Add(toggle);
            }
        }
        finally
        {
            _syncing = old;
        }
    }

    CardToggle PlaceholderToggle(string text, string tag, bool isChecked)
    {
        CardToggle toggle = SettingsSectionControls.HostToggle(text);
        toggle.Tag = tag;
        toggle.Margin = new Thickness(0, 0, 20, 8);
        toggle.IsChecked = isChecked;
        toggle.IsEnabled = false;
        return toggle;
    }

    void WriteDrives()
    {
        if (_syncing || _context?.Settings?.Data is null || _panel is null) return;
        // 占位阶段（快照不可用）的勾选不是用户选择，不写回；失败位属于其它设备且磁盘
        // 快照可用时仍以面板为准（I-1，与 CommitPendingEdits 同一口径）。
        if (!_snapshotAvailable) return;

        var selected = new List<string>();
        var all = new List<string>();
        foreach (object child in _panel.Children)
        {
            // 只统计真实磁盘项：占位项的 Tag 是空串，不能参与「全选 = 空列表」判定。
            if (child is not CheckBox box || box.Tag is not string name || name.Length == 0) continue;
            all.Add(name);
            if (box.IsChecked == true) selected.Add(name);
        }
        // 快照可用但没有固定磁盘：旧 ReadUi 对空面板同样写空列表（0 == 0 → 全部），保持一致。
        // 只有占位阶段（快照不可用）才由 CommitPendingEdits 恢复装载白名单。
        _context.Settings.Data.DiskDrives = selected.Count == all.Count ? new List<string>() : selected;
        _context.Changed?.Invoke();
    }

    Dictionary<string, bool> ReadPanelState()
    {
        var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (_panel is null) return states;
        foreach (object child in _panel.Children)
        {
            if (child is CheckBox box && box.Tag is string name && name.Length > 0)
                states[name] = box.IsChecked == true;
        }
        return states;
    }

    void OnVisibilitySourceChanged(object sender, EventArgs e) => RaiseVisibilityChanged();

    void RaiseVisibilityChanged() => VisibilityChanged?.Invoke(this, EventArgs.Empty);
}

// ==================== 数据源 → 网卡 ====================

/// <summary>
/// 数据源 ·「网卡」分区：下拉第 0 项是自动选择（<c>NetworkAdapter=""</c>），右侧「刷新」按钮
/// 让宿主后台重查 PDH（不在 UI 线程同步等 120ms+），随后只重填选项、保留用户当前选择。
/// 枚举失败时保留保护值：装载时即失败就是装载值，失败在装载后才落定则是失败落定前的面板值
/// （见 <see cref="RefreshDeviceOptions"/>，I-1 修复）。整段显隐由 <c>Data.ShowNetwork</c> 决定。
/// </summary>
internal sealed class DataNetworkSection : SettingsSectionBase, ISettingsSectionVisibility, ISettingsDeviceOptionsReceiver
{
    SettingsSectionContext _context;
    ComboBox _adapter;
    bool _syncing;
    string _originalAdapter = "";

    public override string Id => "data.network";

    public override string Title => "网卡";

    public override int Order => 50;

    public bool IsVisible => _context?.Settings?.Data is null || _context.Settings.Data.ShowNetwork;

    public event EventHandler VisibilityChanged;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        // 分区之间没有直接引用：父开关变化由页内枢纽广播，容器再按 IsVisible 收起本分区。
        SettingsSectionVisibilityHub hub = _context.VisibilityHub;
        if (hub is not null) hub.Changed += OnVisibilitySourceChanged;

        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _adapter = SettingsSectionControls.HostCombo(380);
        _adapter.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Data is null) return;
            // 失败轮的占位项不是用户可确认的选择：不写回，保存前会恢复到保护值。
            if (_context.Devices.Failed) return;

            int index = _adapter.SelectedIndex;
            if (index < 0) return;
            _context.Settings.Data.NetworkAdapter = index <= 0 ? "" : (_adapter.SelectedItem as string ?? "");
            _context.Changed?.Invoke();
        };

        var refresh = new Button { Content = "刷新", Margin = new Thickness(8, 0, 0, 0) };
        refresh.Click += (sender, e) => RefreshAdaptersClick();

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_adapter);
        row.Children.Add(refresh);

        SettingsSectionControls.AddWholeRow(form, row, new Thickness(0));
        Reload(context.Settings);
        return form;
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Data is null || _adapter is null) return;

        _originalAdapter = settings.Data.NetworkAdapter ?? "";
        Fill(_originalAdapter);
        RaiseVisibilityChanged();
    }

    /// <summary>
    /// 后台快照到位：按面板当前选择重填，不覆盖用户已选网卡。失败若在这轮回填中才落定，
    /// 把回填前的面板值记成保护值（旧 ApplyDeviceSnapshots 先读控件再 Fill 的语义），
    /// 保存只回滚到这里，失败前已经改过的网卡选择不被作废。
    /// </summary>
    public void RefreshDeviceOptions()
    {
        if (_adapter is null) return;
        string current = CurrentAdapter();
        Fill(current);
        if (_context.Devices.Failed) _originalAdapter = current;
    }

    /// <summary>
    /// 与旧 ReadUi 对齐：保存时以下拉最后值为准（失败轮恢复保护值；枚举成功但原网卡
    /// 已不在列表里时归一化为自动选择 <c>""</c>，与旧页的下标 0 写回一致）。
    /// </summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Data is null || _adapter is null) return;
        if (_context.Devices.Failed)
        {
            _context.Settings.Data.NetworkAdapter = _originalAdapter;
            return;
        }

        int index = _adapter.SelectedIndex;
        if (index < 0) return;
        _context.Settings.Data.NetworkAdapter = index <= 0 ? "" : (_adapter.SelectedItem as string ?? "");
    }

    /// <summary>
    /// 「刷新」按钮：先让 provider 后台重查（PDH，不在 UI 线程同步枚举），再按旧快照填一次，
    /// 最后让宿主安排回填 —— 真实列表到位后只替换选项，用户当前选中项由回填逻辑保留。
    /// 重查本身失败时把点击前的选择记成保护值，不让保存回滚掉这次有效修改。
    /// </summary>
    void RefreshAdaptersClick()
    {
        string current = CurrentAdapter();
        _context?.Devices.RequestAdapterRefresh();
        Fill(current);
        // Fill 本身可能把本轮失败位落定（PDH 重查失败）：此时用户当前选择才是「失败落定前」
        // 的有效值，记成保护值，避免 CommitPendingEdits 回滚到装载值把这次修改丢掉。
        if (_context?.Devices.Failed == true) _originalAdapter = current;
        _context?.ScheduleDeviceSnapshot?.Invoke();
    }

    void Fill(string current)
    {
        bool old = _syncing;
        _syncing = true;
        try
        {
            (IReadOnlyList<string> items, int index) = _context.Devices.GetAdapterOptions(current);
            _adapter.ItemsSource = items;
            _adapter.SelectedIndex = index;
        }
        finally
        {
            _syncing = old;
        }
    }

    string CurrentAdapter()
    {
        if (_syncing || _adapter is null) return _originalAdapter;
        return _adapter.SelectedIndex <= 0 ? "" : (_adapter.SelectedItem as string ?? "");
    }

    void OnVisibilitySourceChanged(object sender, EventArgs e) => RaiseVisibilityChanged();

    void RaiseVisibilityChanged() => VisibilityChanged?.Invoke(this, EventArgs.Empty);
}

// ==================== 数据源 → 键盘输入 ====================

/// <summary>
/// 数据源 ·「键盘输入」分区：记录按键开关、最近 / 重复 / 最大字符与清空记录。
/// 子选项只在「记录按键」打开时显示；数字框沿用旧页「保存时解析 + 钳制」的语义，
/// 半截输入不会被写进设置树（保存前由 <see cref="CommitPendingEdits"/> 统一收口）。
/// </summary>
internal sealed class DataKeyboardSection : SettingsSectionBase, ISettingsSectionHostMargin
{
    SettingsSectionContext _context;
    CardToggle _keys;
    StackPanel _options;
    TextBox _keyCount;
    TextBox _repeat;
    TextBox _maxChars;
    bool _syncing;

    public override string Id => "data.keyboard";

    public override string Title => "键盘输入";

    public override int Order => 60;

    /// <summary>
    /// 上边距 12 复刻迁移前落在「设备数据」折叠组末尾的那段组间距（见
    /// <see cref="ISettingsSectionHostMargin"/>）；配合「设备数据」下边距 0，
    /// 设备组与键盘组的距离与旧页在任意 GPU / 磁盘 / 网卡开关组合下一致。
    /// 下边距仍是分组默认的 12：覆盖 Margin 会整体替换样式值，漏掉它会把与 NVIDIA 分组的间距吃掉。
    /// </summary>
    public Thickness? HostMargin => new Thickness(0, 12, 0, 12);

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _keys = SettingsSectionControls.HostToggle("记录按键");
        _keys.Checked += (sender, e) => WriteShowKeyboard();
        _keys.Unchecked += (sender, e) => WriteShowKeyboard();
        SettingsSectionControls.AddWholeRow(form, _keys, new Thickness(0, 0, 0, 10));

        var first = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };

        _keyCount = SettingsSectionControls.HostText(60, new Thickness(8, 0, 8, 0));
        WatchText(_keyCount);
        first.Children.Add(new TextBlock { Text = "显示最近", VerticalAlignment = VerticalAlignment.Center });
        first.Children.Add(_keyCount);
        first.Children.Add(new TextBlock { Text = "个按键      连续重复超过", VerticalAlignment = VerticalAlignment.Center });

        _repeat = SettingsSectionControls.HostText(60, new Thickness(8, 0, 8, 0));
        WatchText(_repeat);
        first.Children.Add(_repeat);
        first.Children.Add(new TextBlock { Text = "次折叠为 字符×次数", VerticalAlignment = VerticalAlignment.Center });

        var clear = new Button { Content = "清空记录", Margin = new Thickness(16, 0, 0, 0) };
        if (context.ClearKeys is null)
        {
            // 宿主没接清空回调时不能让按钮点了没反应（AGENTS §5 失败必须可见）：
            // 禁用并说明原因；Tooltip 需要 ShowOnDisabled 才能在禁用按钮上显示。
            clear.IsEnabled = false;
            clear.ToolTip = "按键记录不可用";
            ToolTipService.SetShowOnDisabled(clear, true);
        }
        clear.Click += (sender, e) =>
        {
            _context?.ClearKeys?.Invoke();
            _context?.SetStatus?.Invoke("按键记录已清空");
        };
        first.Children.Add(clear);

        var second = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        _maxChars = SettingsSectionControls.HostText(60, new Thickness(8, 0, 8, 0));
        WatchText(_maxChars);
        second.Children.Add(new TextBlock { Text = "最多显示", VerticalAlignment = VerticalAlignment.Center });
        second.Children.Add(_maxChars);
        second.Children.Add(new TextBlock { Text = "个字符", VerticalAlignment = VerticalAlignment.Center });
        second.Children.Add(DataSectionChrome.Hint("空格和分隔符也计入，默认 18",
            new Thickness(8, 0, 0, 0), VerticalAlignment.Center));

        _options = new StackPanel { Orientation = Orientation.Vertical };
        _options.Children.Add(first);
        _options.Children.Add(second);
        SettingsSectionControls.AddWholeRow(form, _options, new Thickness(0));

        Reload(context.Settings);
        return form;
    }

    void WatchText(TextBox box) => box.TextChanged += (sender, e) =>
    {
        if (!_syncing) _context?.Changed?.Invoke();
    };

    void WriteShowKeyboard()
    {
        if (_syncing || _context?.Settings?.Data is null) return;

        _context.Settings.Data.ShowKeyboard = _keys.IsChecked == true;
        _context.Changed?.Invoke();
        UpdateOptionsVisibility();
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Data is null || _keys is null) return;

        _syncing = true;
        try
        {
            _keys.IsChecked = settings.Data.ShowKeyboard;
            _keyCount.Text = settings.Data.KeyHistoryCount.ToString(CultureInfo.InvariantCulture);
            _repeat.Text = settings.Data.RepeatThreshold.ToString(CultureInfo.InvariantCulture);
            _maxChars.Text = settings.Data.MaxKeyChars.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }
        UpdateOptionsVisibility();
    }

    /// <summary>旧 ReadUi 的口径：非法输入回落当前设置值，再按最小值钳制。</summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Data is null || _keyCount is null) return;

        DataSettings data = _context.Settings.Data;
        int keyCount = Math.Max(1, ParseCount(_keyCount.Text, data.KeyHistoryCount));
        int repeat = Math.Max(1, ParseCount(_repeat.Text, data.RepeatThreshold));
        int maxChars = Math.Max(4, ParseCount(_maxChars.Text, data.MaxKeyChars));

        data.KeyHistoryCount = keyCount;
        data.RepeatThreshold = repeat;
        data.MaxKeyChars = maxChars;

        // 半截输入 / 下面被钳制的值要回填成实际生效值，避免用户以为没保存成功。
        bool old = _syncing;
        _syncing = true;
        try
        {
            _keyCount.Text = keyCount.ToString(CultureInfo.InvariantCulture);
            _repeat.Text = repeat.ToString(CultureInfo.InvariantCulture);
            _maxChars.Text = maxChars.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = old;
        }
    }

    void UpdateOptionsVisibility()
    {
        if (_options is null) return;
        _options.Visibility = _keys.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    static int ParseCount(string text, int fallback) =>
        int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value)
            ? value
            : fallback;
}

// ==================== 数据源 → NVIDIA 显卡 ====================

/// <summary>
/// 数据源 ·「NVIDIA 显卡」分区：启用 nvidia-smi 与采样间隔。
/// 采样间隔只在启用时显示；间隔候选与写回映射共用设备源里的 <c>NvidiaOptions</c>。
/// </summary>
internal sealed class DataNvidiaSection : SettingsSectionBase
{
    SettingsSectionContext _context;
    CardToggle _nvidia;
    StackPanel _options;
    ComboBox _interval;
    bool _syncing;

    public override string Id => "data.nvidia";

    public override string Title => "NVIDIA 显卡";

    public override int Order => 70;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        TextBlock hint = form.AddDescription("温度、显存与功耗。");
        hint.Margin = new Thickness(0, 0, 0, 6);

        _nvidia = SettingsSectionControls.HostToggle("启用 nvidia-smi 数据");
        _nvidia.Checked += (sender, e) => WriteShowNvidia();
        _nvidia.Unchecked += (sender, e) => WriteShowNvidia();
        SettingsSectionControls.AddWholeRow(form, _nvidia, new Thickness(0, 0, 0, 10));

        _interval = SettingsSectionControls.HostCombo(120);
        _interval.Margin = new Thickness(8, 0, 0, 0);
        _interval.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Data is null) return;
            IReadOnlyList<int> options = _context.Devices?.NvidiaOptions;
            int index = _interval.SelectedIndex;
            if (options is null || index < 0 || index >= options.Count) return;
            _context.Settings.Data.NvidiaIntervalMs = options[index];
            _context.Changed?.Invoke();
        };

        _options = new StackPanel { Orientation = Orientation.Horizontal };
        _options.Children.Add(new TextBlock { Text = "采样间隔", VerticalAlignment = VerticalAlignment.Center });
        _options.Children.Add(_interval);
        SettingsSectionControls.AddWholeRow(form, _options, new Thickness(0));

        Reload(context.Settings);
        return form;
    }

    void WriteShowNvidia()
    {
        if (_syncing || _context?.Settings?.Data is null) return;

        _context.Settings.Data.ShowNvidia = _nvidia.IsChecked == true;
        _context.Changed?.Invoke();
        UpdateOptionsVisibility();
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Data is null || _nvidia is null) return;

        _syncing = true;
        try
        {
            _nvidia.IsChecked = settings.Data.ShowNvidia;
            (IReadOnlyList<string> items, int index) =
                _context.Devices.GetNvidiaOptions(settings.Data.NvidiaIntervalMs);
            _interval.ItemsSource = items;
            _interval.SelectedIndex = index;
        }
        finally
        {
            _syncing = false;
        }
        UpdateOptionsVisibility();
    }

    /// <summary>与旧 ReadUi 对齐：保存时以采样间隔下拉最后值为准。</summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Data is null || _interval is null) return;
        IReadOnlyList<int> options = _context.Devices.NvidiaOptions;
        int index = _interval.SelectedIndex;
        if (options is null || index < 0 || index >= options.Count) return;
        _context.Settings.Data.NvidiaIntervalMs = options[index];
    }

    void UpdateOptionsVisibility()
    {
        if (_options is null) return;
        _options.Visibility = _nvidia.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>
/// 数据源页共用的小部件：旧页 <c>Style="{StaticResource Hint}"</c> 的说明文字。
/// 直接取 <c>Hint</c> 样式而不是 <c>SettingsFormHint</c>，是因为这些提示在迁移前就是 Hint 实例，
/// 迁移后必须逐像素一致；两者视觉同源（SettingsFormHint 基于 Hint），但保留原始 key 更容易追溯。
/// </summary>
internal static class DataSectionChrome
{
    /// <summary>Hint 样式缺失只记一次 Debug：每个说明文字都记会刷屏，而这个降级是良性的。</summary>
    static bool _missingHintStyleLogged;

    internal static TextBlock Hint(string text, Thickness margin, VerticalAlignment alignment)
    {
        var block = new TextBlock { Text = text ?? "", Margin = margin, VerticalAlignment = alignment };
        if (block.TryFindResource("Hint") is Style style)
        {
            block.Style = style;
        }
        else if (!_missingHintStyleLogged)
        {
            _missingHintStyleLogged = true;
            Log.Debug("数据源页缺少 Hint 样式，说明文字改用默认样式");
        }
        return block;
    }
}
