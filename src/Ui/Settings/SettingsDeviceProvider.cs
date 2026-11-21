using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗设备枚举的后台 provider（P0-01/P0-03，2026-11-21 设置窗卡顿诊断 §3）。
///
/// 旧实现：<c>LoadUi</c> 在 UI 线程同步调用 <c>MetricEngine.GetGpuCount</c> /
/// <c>GetNetworkAdapters</c> / <c>GetFixedDrives</c>。GPU 与网卡的 PDH 实例枚举自带
/// <c>Thread.Sleep(120)</c>，磁盘枚举遇到断开的映射网络盘要等 7.4 秒 —— 打开设置、Reload、
/// 换主题都会整窗冻结，采样线程也会跟着停下。
///
/// 新实现：<see cref="BeginEnumeration"/> 只触发后台预热（单飞 + TTL），读取全部走
/// <see cref="BackgroundSnapshot{T}"/> 快照；冷缓存时 <see cref="SettingsDeviceCatalog"/> 摆
/// 「保留原选择」的占位项，后台枚举完成后由设置窗回填（SettingsWindow.Sources）。
/// 磁盘与采样线程共用 MetricEngine 的同一份快照，不在这里另开一套。
/// </summary>
internal static class SettingsDeviceProvider
{
    /// <summary>GPU / 网卡的枚举结果与 PdhQuery 的实例缓存同档（60s），换主题不会重复枚举。</summary>
    const int PdhDeviceCacheMs = 60000;

    /// <summary>显示器拓扑变化不频繁，5s 足够；枚举本身只是读 Screen.AllScreens。</summary>
    const int MonitorCacheMs = 5000;

    static readonly BackgroundSnapshot<int> GpuCounts =
        new(EnumerateGpuCount, PdhDeviceCacheMs, "GPU 枚举", new LogThrottle("GPU 枚举", 60000));

    static readonly BackgroundSnapshot<string[]> Adapters =
        new(EnumerateAdapters, PdhDeviceCacheMs, "网卡枚举", new LogThrottle("网卡枚举", 60000));

    static readonly BackgroundSnapshot<MonitorMetrics[]> Monitors =
        new(EnumerateMonitors, MonitorCacheMs, "显示器枚举", new LogThrottle("显示器枚举", 60000));

    /// <summary>显示器尺寸（只留界面要展示的宽高，不把 WinForms 类型漏出 provider）。</summary>
    internal readonly struct MonitorMetrics
    {
        public MonitorMetrics(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public int Width { get; }

        public int Height { get; }
    }

    /// <summary>
    /// 触发后台预热（非阻塞，单飞 + TTL）：LoadUi 进入设备枚举阶段时调用一次。
    /// 磁盘走 MetricEngine 的快照，与采样线程共用同一份。
    /// </summary>
    internal static void BeginEnumeration()
    {
        MetricEngine.RequestDriveRefresh();
        GpuCounts.EnsureFresh();
        Adapters.EnsureFresh();
        Monitors.EnsureFresh();
    }

    /// <summary>是否还有设备枚举在后台跑（设置窗据此决定「稍后回填」）。</summary>
    internal static bool IsRefreshing =>
        MetricEngine.IsDriveRefreshPending || GpuCounts.IsRefreshing || Adapters.IsRefreshing || Monitors.IsRefreshing;

    /// <summary>GPU 数量；返回 false = 还没有可信值（冷缓存 / 枚举失败），界面只能摆占位项。</summary>
    internal static bool TryGetGpuCount(out int count, out string warning)
    {
        warning = GpuCounts.LastWarning;
        return GpuCounts.TryGet(out count);
    }

    /// <summary>网卡实例名列表；返回 false = 还没有可信值。</summary>
    internal static bool TryGetAdapters(out string[] adapters, out string warning)
    {
        warning = Adapters.LastWarning;
        return Adapters.TryGet(out adapters);
    }

    /// <summary>显示器尺寸列表；返回 false = 还没有可信值。</summary>
    internal static bool TryGetMonitors(out MonitorMetrics[] monitors, out string warning)
    {
        warning = Monitors.LastWarning;
        return Monitors.TryGet(out monitors);
    }

    /// <summary>固定磁盘快照（与采样侧同一份）；返回 false = 还没有成功枚举过。</summary>
    internal static bool TryGetDrives(out List<DriveSample> drives, out string warning)
    {
        warning = MetricEngine.LastDriveWarning;
        drives = MetricEngine.CurrentDriveSnapshot;
        return drives is not null;
    }

    /// <summary>强制重查网卡（后台，忽略 TTL）；「刷新网卡」按钮用。</summary>
    internal static void RequestAdapterRefresh() => Adapters.RefreshNow();

    static SnapshotResult<int> EnumerateGpuCount()
    {
        try
        {
            return SnapshotResult<int>.Ok(MetricEngine.GetGpuCount());
        }
        catch (Exception ex)
        {
            return SnapshotResult<int>.Fail($"枚举 GPU 数量失败: {ex.Message}");
        }
    }

    static SnapshotResult<string[]> EnumerateAdapters()
    {
        try
        {
            return SnapshotResult<string[]>.Ok(MetricEngine.GetNetworkAdapters());
        }
        catch (Exception ex)
        {
            return SnapshotResult<string[]>.Fail($"枚举网卡失败: {ex.Message}");
        }
    }

    static SnapshotResult<MonitorMetrics[]> EnumerateMonitors()
    {
        try
        {
            Screen[] screens = Screen.AllScreens;
            var monitors = new MonitorMetrics[screens.Length];
            for (int i = 0; i < screens.Length; i++)
                monitors[i] = new MonitorMetrics(screens[i].Bounds.Width, screens[i].Bounds.Height);
            return SnapshotResult<MonitorMetrics[]>.Ok(monitors);
        }
        catch (Exception ex)
        {
            return SnapshotResult<MonitorMetrics[]>.Fail($"枚举显示器失败: {ex.Message}");
        }
    }
}
