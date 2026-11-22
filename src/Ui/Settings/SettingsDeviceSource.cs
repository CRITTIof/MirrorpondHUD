using System;
using System.Collections.Generic;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区模块可用的设备快照入口（阶段 2 M3：显示器 + GPU / 网卡 / 磁盘 + 采样间隔候选）。
///
/// 为什么不让模块直接调 <see cref="SettingsDeviceCatalog"/>：分区模块只该依赖宿主给它的上下文，
/// 设备枚举策略（后台快照、TTL、占位项、失败位）属于宿主；模块只负责把选项填进控件。
/// 采样间隔 / nvidia-smi 间隔这些「不是设备但同一批下拉数据」的候选也放这里，
/// 是为了让模块只有一个数据入口，保存与界面不会各读一份不同的数组。
/// </summary>
internal interface ISettingsDeviceSource
{
    /// <summary>触发后台预热（非阻塞、单飞 + TTL）；打开设置窗时调一次。</summary>
    void BeginEnumeration();

    /// <summary>
    /// 本轮设备枚举是否失败（全局位）。注意它不区分设备，分区要各自决定回滚范围：
    /// GPU / 网卡失败时保留保护值；磁盘以快照是否可用为准，快照可用时其它设备失败不影响
    /// 磁盘勾选写回（阶段 2 M3 修复 I-1，不能用一个位把所有面板一起回滚）。
    /// </summary>
    bool Failed { get; }

    /// <summary>是否还有后台枚举在跑；宿主据此决定「先摆占位项、稍后回填」。</summary>
    bool IsSnapshotPending { get; }

    /// <summary>
    /// 显示器下拉项与应选中的下标。<paramref name="current"/> 是设置树里的显示器序号；
    /// 冷缓存时由实现补齐占位项，保证下标不会回退成 0 导致保存写错显示器。
    /// </summary>
    (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current);

    /// <summary>GPU 下拉项：第 0 项是「汇总」，下标 - 1 = <c>Data.GpuIndex</c>（-1 表示汇总）。</summary>
    (IReadOnlyList<string> Items, int SelectedIndex) GetGpuOptions(int current);

    /// <summary>网卡下拉项：第 0 项是自动选择，<c>NetworkAdapter=""</c> 表示自动。</summary>
    (IReadOnlyList<string> Items, int SelectedIndex) GetAdapterOptions(string current);

    /// <summary>
    /// 固定磁盘候选。<c>SnapshotAvailable=false</c> 表示还没成功枚举过（后台正在跑），
    /// 界面要摆「固定磁盘正在检测…」占位项，不能显示「未检测到固定磁盘」。
    /// 它同时也是保存保护的分界（I-1）：true 时保存按面板勾选写回，false 才恢复装载白名单。
    /// </summary>
    (IReadOnlyList<string> Items, bool SnapshotAvailable) GetFixedDriveOptions();

    /// <summary>采样间隔候选与下标（毫秒，<c>Behavior.RefreshMs</c>）。</summary>
    (IReadOnlyList<string> Items, int SelectedIndex) GetRefreshOptions(int current);

    /// <summary>nvidia-smi 采样间隔候选与下标（毫秒，<c>Data.NvidiaIntervalMs</c>）。</summary>
    (IReadOnlyList<string> Items, int SelectedIndex) GetNvidiaOptions(int current);

    /// <summary>采样间隔候选的规范值（写回 <c>Behavior.RefreshMs</c> 用，下标与下拉项一一对应）。</summary>
    IReadOnlyList<int> RefreshOptions { get; }

    /// <summary>nvidia-smi 采样间隔候选的规范值（写回 <c>Data.NvidiaIntervalMs</c> 用）。</summary>
    IReadOnlyList<int> NvidiaOptions { get; }

    /// <summary>强制重查网卡（后台、忽略 TTL）；「刷新网卡」按钮用。</summary>
    void RequestAdapterRefresh();
}

/// <summary>
/// 共享设备快照的默认实现：只做转发，枚举真正在 <see cref="SettingsDeviceCatalog"/> /
/// <see cref="SettingsDeviceProvider"/> 里跑（后台、带日志与占位项）。
/// 静态单例没有状态，也就不存在设置窗关闭后的订阅泄漏。
/// </summary>
internal sealed class SettingsDeviceSource : ISettingsDeviceSource
{
    public static SettingsDeviceSource Shared { get; } = new();

    public void BeginEnumeration() => SettingsDeviceCatalog.BeginDeviceEnumeration();

    public bool Failed => SettingsDeviceCatalog.DeviceEnumerationFailed;

    public bool IsSnapshotPending => SettingsDeviceCatalog.IsDeviceSnapshotPending;

    public (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current)
    {
        List<string> items = SettingsDeviceCatalog.GetMonitorOptions(current, out int selectedIndex);
        return (items, selectedIndex);
    }

    public (IReadOnlyList<string> Items, int SelectedIndex) GetGpuOptions(int current)
    {
        List<string> items = SettingsDeviceCatalog.GetGpuOptions(current, out int selectedIndex);
        return (items, selectedIndex);
    }

    public (IReadOnlyList<string> Items, int SelectedIndex) GetAdapterOptions(string current)
    {
        List<string> items = SettingsDeviceCatalog.GetAdapterOptions(current, out int selectedIndex);
        return (items, selectedIndex);
    }

    public (IReadOnlyList<string> Items, bool SnapshotAvailable) GetFixedDriveOptions()
    {
        string[] drives = SettingsDeviceCatalog.GetFixedDrives(out bool snapshotAvailable);
        return (drives, snapshotAvailable);
    }

    public (IReadOnlyList<string> Items, int SelectedIndex) GetRefreshOptions(int current)
    {
        List<string> items = SettingsDeviceCatalog.GetRefreshOptions(current, out int selectedIndex);
        return (items, selectedIndex);
    }

    public (IReadOnlyList<string> Items, int SelectedIndex) GetNvidiaOptions(int current)
    {
        List<string> items = SettingsDeviceCatalog.GetNvidiaOptions(current, out int selectedIndex);
        return (items, selectedIndex);
    }

    public IReadOnlyList<int> RefreshOptions => SettingsDeviceCatalog.RefreshOptions;

    public IReadOnlyList<int> NvidiaOptions => SettingsDeviceCatalog.NvidiaOptions;

    public void RequestAdapterRefresh() => SettingsDeviceCatalog.RequestAdapterRefresh();
}

/// <summary>
/// 后台设备快照的「稍后回填」泵（从 <c>SettingsWindow.Sources.cs</c> 的 Fill / Retry / Apply 逻辑迁出，
/// 阶段 2 M3）。设置窗只在 UI 线程调用；泵只负责「枚举还没完成就隔 120ms 再看一眼，最多约 2 秒」，
/// 真正做到位的回填由宿主传入的 <c>apply</c> 完成（只重填选项，不覆盖用户输入）。
///
/// 为什么不用静态事件：设置窗是长生命周期对象，静态事件订阅会留下未注销的泄漏；
/// 代次判断已经足够让 LoadUi / 恢复默认换树后的晚到回调作废。
/// </summary>
internal sealed class SettingsDeviceSnapshotPump
{
    /// <summary>轮询间隔与上限（120ms × 16 ≈ 2 秒）；超时保留占位项，下次装载重新请求。</summary>
    const int RetryIntervalMs = 120;
    const int RetryLimit = 16;

    readonly Dispatcher _dispatcher;
    readonly Action _apply;
    int _generation;

    public SettingsDeviceSnapshotPump(Dispatcher dispatcher, Action apply)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _apply = apply;
    }

    /// <summary>
    /// 开始（或重新开始）一轮回填：作废旧代次后按当前快照状态安排轮询。
    /// 装载 / 页宿主创建 / 网卡「刷新」按钮各自调用一次；代次保证旧定时器不会覆盖新树。
    /// </summary>
    public void Begin()
    {
        _generation++;
        Retry(_generation, 0);
    }

    /// <summary>
    /// 窗口首次 Loaded 时再补一次检查：<c>--screenshot-settings</c> 与立即模式会在 Show 之后
    /// 立刻 Measure/Arrange/Render，不等 DispatcherTimer 的 120ms 间隔 —— 只靠定时回填，
    /// 第一页可能把「正在检测」占位文案拍进截图。Loaded 时后台枚举通常已完成，这里同步换真实列表。
    /// </summary>
    public void RetryAfterLoaded() => Retry(_generation, 1);

    /// <summary>
    /// 后台快照到位后的回填：分区重填选项 / 宿主补失败状态行。回填异常不能逸出 DispatcherTimer
    /// 回调（会变成未处理异常），也不能静默吞掉，记 Error 后保留占位项等下次装载再试。
    /// </summary>
    void ApplySnapshot()
    {
        try
        {
            _apply?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("设备快照回填失败，保留当前占位项", ex);
        }
    }

    void Retry(int generation, int attempt)
    {
        if (generation != _generation || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return;

        if (!SettingsDeviceCatalog.IsDeviceSnapshotPending)
        {
            // attempt == 0 是装载期刚填完快照（本来就没有 pending），无须回填。
            if (attempt > 0) ApplySnapshot();
            return;
        }

        if (attempt >= RetryLimit)
        {
            Log.Warn($"设备快照 {RetryLimit * RetryIntervalMs}ms 内仍未就绪，保留占位项（下次装载会重新请求）");
            return;
        }

        var timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(RetryIntervalMs)
        };
        timer.Tick += (sender, e) =>
        {
            timer.Stop();
            Retry(generation, attempt + 1);
        };
        timer.Start();
    }
}
