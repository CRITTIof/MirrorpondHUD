using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「数据源」「行为」两页的下拉框 / 勾选框填充。
///
/// 设备枚举已下沉到 <see cref="SettingsDeviceCatalog"/> / <see cref="SettingsDeviceProvider"/>
/// （后台快照、自己记日志）；这里只做两件事：把快照填进控件；冷缓存时先摆「保留原选择」的
/// 占位项，后台枚举完成后回填一次（P0-01：任何一步都不在 UI 线程上等设备 IO）。
/// 枚举失败时的可见占位（网卡的「自动选择」、磁盘的「未检测到固定磁盘」、显示器的「显示器 1」）
/// 仍由本文件生成，行为与拆分前一致。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>后台快照回填的轮询间隔与上限（120ms × 16 ≈ 2 秒）。</summary>
    const int DeviceSnapshotRetryIntervalMs = 120;
    const int DeviceSnapshotRetryLimit = 16;

    /// <summary>设备回填代次：每次 LoadUi 的磁盘填充递增，换主题 / Reload 的晚到回调直接作废。</summary>
    int _deviceSnapshotGeneration;

    /// <summary>装载时的磁盘白名单；回填时「面板现有勾选优先、新出现的磁盘按白名单」重建。</summary>
    List<string> _deviceDriveWhitelist;

    /// <summary>是否已挂过「窗口首次 Loaded 时回填」的一次性钩子。</summary>
    bool _deviceSnapshotLoadedHooked;

    // ==================== 下拉框数据 ====================

    void FillGpuCombo(int selected)
    {
        GpuCombo.ItemsSource = SettingsDeviceCatalog.GetGpuOptions(selected, out var index);
        GpuCombo.SelectedIndex = index;
    }

    void FillRefreshCombo(int current)
    {
        RefreshCombo.ItemsSource = SettingsDeviceCatalog.GetRefreshOptions(current, out var index);
        RefreshCombo.SelectedIndex = index;
    }

    void FillNvidiaCombo(int current)
    {
        NvidiaIntervalCombo.ItemsSource = SettingsDeviceCatalog.GetNvidiaOptions(current, out var index);
        NvidiaIntervalCombo.SelectedIndex = index;
    }

    void FillAdapterCombo(string current)
    {
        AdapterCombo.ItemsSource = SettingsDeviceCatalog.GetAdapterOptions(current, out var index);
        AdapterCombo.SelectedIndex = index;
    }

    void FillDrives(List<string> whitelist)
    {
        _deviceSnapshotGeneration++;
        _deviceDriveWhitelist = whitelist is null ? null : new List<string>(whitelist);
        FillDrivesCore(_deviceDriveWhitelist, null);
        // 冷缓存 / 本轮枚举还没完成：先摆占位项，后台快照到位后再回填一次（P0-01）。
        HookDeviceSnapshotOnLoaded();
        RetryDeviceSnapshot(_deviceSnapshotGeneration, 0);
    }

    /// <summary>
    /// 窗口首次 Loaded 时再补一次回填：`--screenshot-settings` 与立即模式会在 `Show()` 之后
    /// 立刻 Measure/Arrange/Render，不等 DispatcherTimer 的 120ms 间隔 —— 只靠定时回填，
    /// 第一页可能把「正在检测」占位文案拍进截图。Loaded 时后台枚举通常已完成（PDH 约 130ms，
    /// 而构造 + 布局已过去数百毫秒），这里同步换成真实列表。
    /// </summary>
    void HookDeviceSnapshotOnLoaded()
    {
        if (_deviceSnapshotLoadedHooked) return;
        _deviceSnapshotLoadedHooked = true;
        Loaded += (sender, e) => RetryDeviceSnapshot(_deviceSnapshotGeneration, 1);
    }

    /// <summary>
    /// 按快照填充磁盘勾选框。<paramref name="previous"/> 是回填前面板上的勾选状态
    /// （用户可能已经改过），存在的磁盘优先沿用；新出现的磁盘按白名单规则：全选或包含即勾选。
    /// </summary>
    void FillDrivesCore(List<string> whitelist, Dictionary<string, bool> previous)
    {
        DrivesPanel.Children.Clear();

        string[] drives = SettingsDeviceCatalog.GetFixedDrives(out bool snapshotAvailable);
        bool all = whitelist is null || whitelist.Count == 0;

        if (drives.Length == 0)
        {
            if (snapshotAvailable)
            {
                DrivesPanel.Children.Add(new TextBlock { Text = "未检测到固定磁盘" });
                return;
            }

            // 快照还没到位：不能显示「未检测到固定磁盘」（那是假结论），也不能把用户的磁盘
            // 白名单弄丢 —— ReadUi 用「选中数 == 总数」判定「全部磁盘」（空列表），所以这里
            // 必须放一个未勾选、Tag 为空的占位项，让 selected < all，保存时原样写回白名单。
            for (int i = 0; whitelist is not null && i < whitelist.Count; i++)
            {
                DrivesPanel.Children.Add(new CheckBox
                {
                    Content = whitelist[i],
                    Tag = whitelist[i],
                    Margin = new Thickness(0, 0, 20, 8),
                    IsChecked = true,
                    IsEnabled = false
                });
            }

            DrivesPanel.Children.Add(new CheckBox
            {
                Content = "固定磁盘正在检测…",
                Tag = "",
                Margin = new Thickness(0, 0, 20, 8),
                IsChecked = false,
                IsEnabled = false
            });
            return;
        }

        foreach (string drive in drives)
        {
            bool isChecked = all || whitelist.Contains(drive);
            if (previous is not null && previous.TryGetValue(drive, out bool state)) isChecked = state;
            DrivesPanel.Children.Add(new CheckBox
            {
                Content = drive,
                Tag = drive,
                Margin = new Thickness(0, 0, 20, 8),
                IsChecked = isChecked
            });
        }
    }

    void FillMonitors(int current)
    {
        MonitorCombo.ItemsSource = SettingsDeviceCatalog.GetMonitorOptions(current, out var index);
        MonitorCombo.SelectedIndex = index;
    }

    void RefreshAdaptersClick(object sender, RoutedEventArgs e)
    {
        string current = AdapterCombo.SelectedIndex > 0 ? AdapterCombo.SelectedItem as string : "";
        // P0-01：重查网卡要走 PDH（Collect×2 + 120ms），不能在 UI 线程上同步做：
        // 先按现有快照填，后台完成后再回填一次（回填会保留用户当前选中项）。
        SettingsDeviceCatalog.RequestAdapterRefresh();
        FillAdapterCombo(current);
        RetryDeviceSnapshot(_deviceSnapshotGeneration, 0);
    }

    // ==================== 后台快照回填（P0-01） ====================

    /// <summary>
    /// 后台设备枚举可能比 LoadUi 慢（PDH 每次 120ms+，冷缓存更久），冷缓存时先摆占位项，
    /// 这里做一次性的延时轮询回填（最多约 2 秒）。不用静态事件：设置窗是长生命周期对象，
    /// 静态事件订阅会带来未注销时的泄漏；代次判断已经足够让换主题 / Reload 的晚到回调作废。
    /// </summary>
    void RetryDeviceSnapshot(int generation, int attempt)
    {
        if (generation != _deviceSnapshotGeneration || Dispatcher.HasShutdownStarted) return;

        if (!SettingsDeviceCatalog.IsDeviceSnapshotPending)
        {
            // attempt == 0 是装载期刚填完快照（本来就没有 pending），无须回填。
            if (attempt > 0) ApplyDeviceSnapshots();
            return;
        }

        if (attempt >= DeviceSnapshotRetryLimit)
        {
            Log.Warn($"设备快照 {DeviceSnapshotRetryLimit * DeviceSnapshotRetryIntervalMs}ms 内仍未就绪，保留占位项（下次装载会重新请求）");
            return;
        }

        var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(DeviceSnapshotRetryIntervalMs)
        };
        timer.Tick += (sender, e) =>
        {
            timer.Stop();
            RetryDeviceSnapshot(generation, attempt + 1);
        };
        timer.Start();
    }

    /// <summary>后台快照到位：把占位项换成真实列表，并补上「装载后才落定」的失败提示。</summary>
    void ApplyDeviceSnapshots()
    {
        // 先读控件当前值：这几百毫秒里用户可能已经改过选择，回填不能覆盖它。
        int gpu = Math.Max(0, GpuCombo.SelectedIndex) - 1;
        string adapter = AdapterCombo.SelectedIndex > 0 ? AdapterCombo.SelectedItem as string : "";
        int monitor = Math.Max(0, MonitorCombo.SelectedIndex);
        Dictionary<string, bool> driveStates = ReadDrivePanelState();

        // 回填不是用户操作：即使以后给这几个控件挂上 UiChanged，也不能标脏 / 重建预览。
        bool wasSuppressed = _suppress;
        _suppress = true;
        try
        {
            FillGpuCombo(gpu);
            FillAdapterCombo(adapter);
            FillDrivesCore(_deviceDriveWhitelist, driveStates);
            FillMonitors(monitor);
        }
        finally
        {
            _suppress = wasSuppressed;
        }

        // 失败位可能在装载之后才落定（本轮 PDH / 磁盘枚举刚报错）：补上保存保护与状态行提示，
        // 否则占位项会被当成用户选择写回设置（S-05）。
        if (SettingsDeviceCatalog.DeviceEnumerationFailed && !_devicesUnreliable)
        {
            _devicesUnreliable = true;
            _deviceGpuIndex = gpu;
            _deviceAdapter = adapter;
            if (string.IsNullOrEmpty(StatusText.Text))
                StatusText.Text = "设备列表暂不可用：本次保存会保留原来的 GPU / 网卡选择。";
        }
    }

    /// <summary>读面板上真实的磁盘勾选（忽略占位项：Tag 不是有效磁盘名）。</summary>
    Dictionary<string, bool> ReadDrivePanelState()
    {
        Dictionary<string, bool> states = new(StringComparer.OrdinalIgnoreCase);
        foreach (object child in DrivesPanel.Children)
        {
            if (child is CheckBox box && box.Tag is string name && name.Length > 0)
                states[name] = box.IsChecked == true;
        }
        return states;
    }
}
