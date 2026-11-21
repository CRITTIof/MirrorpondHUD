using System;
using System.Collections.Generic;
using System.Linq;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「数据源 / 行为」两页用到的设备与候选项枚举。
///
/// 只负责拿纯数据：不接触任何 WPF 控件，也不决定界面上怎么摆；
/// 设置窗（SettingsWindow.Sources.cs）负责把返回的列表塞进 ComboBox / 生成磁盘勾选框。
///
/// P0-01/P0-03（2026-11-21 设置窗卡顿诊断 §3）：枚举全部改由
/// <see cref="SettingsDeviceProvider"/> 在后台做，这里只读快照 —— 本类的任何方法都不再阻塞
/// UI 线程。冷缓存 / 枚举失败时返回「保留用户原选择」的占位项而不是空列表：
/// ReadUi 会把下拉框选中项与磁盘勾选写回设置，空列表会静默把用户的选择改回默认。
///
/// 失败可见：以前这几处是 <c>catch { }</c> 静默吞掉（GPU / 网卡 / 磁盘 / 显示器），
/// 现在统一 Log.Warn/Debug 后返回占位项，界面侧的可见占位文案保持不变
/// （例如磁盘为空时仍显示「未检测到固定磁盘」—— 只在快照可信时才这么说）。
/// </summary>
internal static class SettingsDeviceCatalog
{
    /// <summary>
    /// S-05：本轮设备枚举是否失败。失败时设置窗保留原选择，不能用回退项覆盖配置。
    /// 由 SettingsWindow.LoadUi 在 Fill* 之前清零、之后读取。
    /// </summary>
    internal static bool DeviceEnumerationFailed;

    /// <summary>LoadUi 进入设备枚举阶段：清失败位 + 触发后台预热（非阻塞，单飞 + TTL）。</summary>
    internal static void BeginDeviceEnumeration()
    {
        DeviceEnumerationFailed = false;
        SettingsDeviceProvider.BeginEnumeration();
    }

    /// <summary>是否还有设备枚举在后台跑；设置窗据此决定「先摆占位项、稍后回填」。</summary>
    internal static bool IsDeviceSnapshotPending => SettingsDeviceProvider.IsRefreshing;

    /// <summary>强制重查网卡（后台，忽略 TTL）；「刷新网卡」按钮用。</summary>
    internal static void RequestAdapterRefresh() => SettingsDeviceProvider.RequestAdapterRefresh();

    /// <summary>采样间隔候选（毫秒）；「行为」页下拉框与 ReadUi 的下标映射共用这一份。</summary>
    internal static readonly int[] RefreshOptions = { 200, 300, 500, 800, 1000, 2000 };

    /// <summary>nvidia-smi 采样间隔候选（毫秒）；「数据源」页下拉框与 ReadUi 的下标映射共用。</summary>
    internal static readonly int[] NvidiaOptions = { 1000, 2000, 3000, 5000 };

    /// <summary>
    /// GPU 下拉项：第 0 项是「汇总」。selected 是设置里的 GpuIndex（-1 = 汇总），
    /// comboIndex 可直接给 ComboBox.SelectedIndex；越界时退回汇总。
    /// 冷缓存 / 枚举失败时多摆一个「正在检测」占位项并仍然选中 selected：
    /// 否则 ReadUi 会把用户的独立显卡选择静默改回汇总。
    /// </summary>
    internal static List<string> GetGpuOptions(int selected, out int comboIndex)
    {
        var items = new List<string> { "汇总（所有 GPU）" };

        if (!SettingsDeviceProvider.TryGetGpuCount(out int count, out string warning))
        {
            NotePending("GPU", warning);
            return GpuPlaceholder(items, selected, out comboIndex);
        }

        // 0 张 GPU 在正常桌面上极罕见；按「枚举不可信」处理，避免把用户的独立显卡选择改回汇总。
        if (count <= 0)
        {
            DeviceEnumerationFailed = true;
            Log.Warn("GPU 枚举返回 0，GPU 下拉框按不可信处理并保留原选择");
            return GpuPlaceholder(items, selected, out comboIndex);
        }

        for (int i = 0; i < count; i++) items.Add($"GPU {i}（独立统计）");

        comboIndex = selected + 1;
        if (comboIndex < 0 || comboIndex >= items.Count) comboIndex = 0;
        return items;
    }

    /// <summary>
    /// GPU 占位项：按设置里的下标**补齐**占位项，保证 ComboBox 下标与真实列表同语义
    /// （idx - 1 = GpuIndex）。只加一项会让下标错位 —— 回填时读回 0 号、保存时把用户的
    /// 独立显卡选择改成别的 GPU（用户原选择被覆盖）。
    /// </summary>
    static List<string> GpuPlaceholder(List<string> items, int selected, out int comboIndex)
    {
        if (selected < 0)
        {
            comboIndex = 0;
            return items;
        }

        for (int i = 0; i <= selected; i++) items.Add($"GPU {i}（独立统计，正在检测）");
        comboIndex = selected + 1;
        return items;
    }

    /// <summary>刷新率下拉项（毫秒）；current 不在候选里时退回 500 毫秒。</summary>
    internal static List<string> GetRefreshOptions(int current, out int comboIndex)
    {
        var items = RefreshOptions.Select(ms => $"{ms} 毫秒").ToList();
        int index = Array.IndexOf(RefreshOptions, current);
        comboIndex = index >= 0 ? index : Array.IndexOf(RefreshOptions, 500);
        return items;
    }

    /// <summary>nvidia-smi 采样间隔下拉项（秒）；current 不在候选里时退回第二档（2 秒）。</summary>
    internal static List<string> GetNvidiaOptions(int current, out int comboIndex)
    {
        var items = NvidiaOptions.Select(ms => $"{ms / 1000.0:0.0} 秒").ToList();
        int index = Array.IndexOf(NvidiaOptions, current);
        comboIndex = index >= 0 ? index : 1;
        return items;
    }

    /// <summary>
    /// 网卡下拉项：第 0 项是自动选择；current 不在列表里时退回自动选择。
    /// 冷缓存 / 枚举失败时把 current 原样放进列表并选中，避免 ReadUi 把「指定网卡」写成自动。
    /// </summary>
    internal static List<string> GetAdapterOptions(string current, out int comboIndex)
    {
        var items = new List<string> { "自动选择（流量最大的网卡）" };

        if (!SettingsDeviceProvider.TryGetAdapters(out string[] adapters, out string warning))
        {
            NotePending("网卡", warning);
            comboIndex = 0;
            if (!string.IsNullOrEmpty(current))
            {
                items.Add(current);
                comboIndex = 1;
            }
            return items;
        }

        items.AddRange(adapters);
        // 只剩“自动选择”时同样视为不可信，保留用户原选择。
        if (items.Count <= 1)
        {
            DeviceEnumerationFailed = true;
            Log.Warn("网卡枚举结果为空，网卡下拉框按不可信处理并保留原选择");
        }

        comboIndex = 0;
        if (!string.IsNullOrEmpty(current))
        {
            int found = items.IndexOf(current);
            if (found >= 0) comboIndex = found;
        }
        return items;
    }

    /// <summary>
    /// 固定磁盘分区名（只读后台快照，P0-01：绝不阻塞 UI 线程）。
    /// <paramref name="snapshotAvailable"/> = false 表示还没有成功枚举过，界面应摆
    /// 「保留原选择」的占位项 —— 不能显示「未检测到固定磁盘」，那是还没检测，不是检测结果为空。
    /// </summary>
    internal static string[] GetFixedDrives(out bool snapshotAvailable)
    {
        if (!SettingsDeviceProvider.TryGetDrives(out List<DriveSample> drives, out string warning))
        {
            snapshotAvailable = false;
            // 冷缓存不算失败（后台正在枚举）；只有已经失败过的轮次才置失败位并提示状态行。
            NotePending("固定磁盘", warning);
            return Array.Empty<string>();
        }

        snapshotAvailable = true;
        var names = new string[drives.Count];
        for (int i = 0; i < drives.Count; i++) names[i] = drives[i].Name;
        return names;
    }

    /// <summary>
    /// 显示器下拉项（带分辨率）；枚举失败 / 未就绪时按设置值补齐占位项。
    /// current 是设置里的 Overlay.Monitor，越界时选第 0 项。
    /// </summary>
    internal static List<string> GetMonitorOptions(int current, out int comboIndex)
    {
        var items = new List<string>();
        if (SettingsDeviceProvider.TryGetMonitors(out SettingsDeviceProvider.MonitorMetrics[] monitors,
                                                  out string warning))
        {
            for (int i = 0; i < monitors.Length; i++)
                items.Add($"显示器 {i + 1}（{monitors[i].Width}×{monitors[i].Height}）");
        }
        else
        {
            // 显示器的失败位沿用旧行为（只记日志）：它只影响文案与下标，
            // 但下标会写回 Overlay.Monitor，所以下面必须补齐到 current，避免保存时写成 0。
            NotePending("显示器", warning);
        }

        if (items.Count == 0)
        {
            int count = Math.Max(1, current + 1);
            for (int i = 0; i < count; i++) items.Add($"显示器 {i + 1}");
        }

        comboIndex = current >= 0 && current < items.Count ? current : 0;
        return items;
    }

    /// <summary>
    /// 冷缓存 vs 真实失败：冷缓存（后台还在枚举）只留 Debug 线索，已经失败的轮次才置失败位
    /// 并 Log.Warn —— 否则每次冷启动开窗都会误报「设备列表暂不可用」。
    /// </summary>
    static void NotePending(string device, string warning)
    {
        if (string.IsNullOrEmpty(warning))
        {
            Log.Debug($"{device} 快照尚未就绪，先摆保留原选择的占位项（后台枚举中）");
            return;
        }

        DeviceEnumerationFailed = true;
        Log.Warn($"{device} 枚举失败，保留原选择: {warning}");
    }
}
