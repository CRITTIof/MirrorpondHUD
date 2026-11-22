using System.Collections.Generic;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区模块可用的设备快照入口（阶段 2 先只包显示器；M3 数据源页会把它扩成 GPU / 网卡 /
/// 磁盘 / 失败位的完整 <c>ISettingsDeviceSource</c>）。
///
/// 为什么不让模块直接调 <see cref="SettingsDeviceCatalog"/>：分区模块只该依赖宿主给它的上下文，
/// 设备枚举策略（后台快照、TTL、占位项、失败位）属于宿主；模块只负责把选项填进控件。
/// </summary>
internal interface ISettingsDeviceSource
{
    /// <summary>触发后台预热（非阻塞、单飞 + TTL）；打开设置窗时调一次。</summary>
    void BeginEnumeration();

    /// <summary>本轮设备枚举是否失败（占位项 = 保存时保留原选择）。</summary>
    bool Failed { get; }

    /// <summary>
    /// 显示器下拉项与应选中的下标。<paramref name="current"/> 是设置树里的显示器序号；
    /// 冷缓存时由实现补齐占位项，保证下标不会回退成 0 导致保存写错显示器。
    /// </summary>
    (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current);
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

    public (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current)
    {
        List<string> items = SettingsDeviceCatalog.GetMonitorOptions(current, out int selectedIndex);
        return (items, selectedIndex);
    }
}
