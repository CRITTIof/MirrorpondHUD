using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页分区注册表（设计 §5.3 / §6.3）。显式列出每个页的分区工厂，不从反射扫描：
/// 反射会让「新增模块忘了注册」变成静默不可见，而显式列表在编译期就能发现类型被删 / 改名。
///
/// 当前注册行为页（M1 试点）、热键页（M2）与数据源页（M3）；外观 / 内容页在各自里程碑追加，
/// 未迁的页继续走 legacy XAML + <see cref="SettingsLegacySections"/>。
/// </summary>
internal static class SettingsSectionCatalog
{
    /// <summary>行为页标识；窗口据此取页定义。</summary>
    public const string BehaviorPageId = "behavior";

    /// <summary>数据源页标识；窗口据此取页定义。</summary>
    public const string DataPageId = "data";

    /// <summary>热键页标识；窗口据此取页定义。</summary>
    public const string HotkeysPageId = "hotkeys";

    static readonly SettingsPageDefinition[] PageList =
    {
        CreateBehaviorPage(),
        CreateDataPage(),
        CreateHotkeysPage(),
    };

    /// <summary>全部已注册页面（只读；顺序即导航扩展顺序）。</summary>
    public static IReadOnlyList<SettingsPageDefinition> Pages { get; } = Array.AsReadOnly(PageList);

    /// <summary>按页标识查定义；未注册返回 null（调用方必须保留旧页，不能拿默认值顶上）。</summary>
    public static SettingsPageDefinition Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (SettingsPageDefinition page in PageList)
            if (string.Equals(page.Id, id, StringComparison.Ordinal)) return page;
        return null;
    }

    static SettingsPageDefinition CreateBehaviorPage() => new(
        BehaviorPageId,
        "行为",
        "\uE29A",
        // 顺序与迁移前 XAML 一致；Order 留出 10 的间隔，将来插分区不必重排全部数字。
        _ => new BehaviorWindowSection(),
        _ => new BehaviorStartupSection(),
        _ => new BehaviorDiagnosticsSection(),
        _ => new BehaviorFilesSection());

    /// <summary>
    /// 数据源页七个分区：刷新、设备数据、GPU 选择、磁盘分区、网卡、键盘输入、NVIDIA 显卡。
    /// 顺序与迁移前 XAML 一致；GPU / 磁盘 / 网卡三个分区的整段显隐由「设备数据」里的开关决定，
    /// 键盘 / NVIDIA 的子选项在各自开关下显示（分区模块自己维护，宿主只管可见性契约）。
    /// </summary>
    static SettingsPageDefinition CreateDataPage() => new(
        DataPageId,
        "数据源",
        "\uE0AD",
        _ => new DataRefreshSection(),
        _ => new DataDevicesSection(),
        _ => new DataGpuSection(),
        _ => new DataDrivesSection(),
        _ => new DataNetworkSection(),
        _ => new DataKeyboardSection(),
        _ => new DataNvidiaSection());

    /// <summary>
    /// 热键页两个分区：`hotkeys.global` 只保留三行全局热键 + 底部提示（Order 10，普通 Expander）；
    /// `hotkeys.cards` 是扁平分区（Order 20，无外壳），卡片分组直接平铺在
    /// 「全局」Expander 之后——恢复迁移前「卡片面板是页面级同级节点」的语义，
    /// 折叠「全局」不会连带收起卡片热键（阶段 2 修复 round 1，I-1）。
    /// 页顶提示（“点击输入框后按组合键…”）不属于分区，由窗口作为 legacy 内容传给页宿主，
    /// 保持它永远在折叠组之外。
    /// </summary>
    static SettingsPageDefinition CreateHotkeysPage() => new(
        HotkeysPageId,
        "热键",
        "\uE284",
        _ => new HotkeysGlobalSection(),
        _ => new HotkeysCardsSection());
}
