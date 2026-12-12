using System;
using System.Collections.Generic;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页分区注册表（设计 §5.3 / §6.3）。显式列出每个页的分区工厂，不从反射扫描：
/// 反射会让「新增模块忘了注册」变成静默不可见，而显式列表在编译期就能发现类型被删 / 改名。
///
/// 导航按内容、外观、动效、数据源、行为、热键、关于排列。动效独立成页；外观页含 Markdown 十一个分区。
/// 内容页是零分区固定页壳，卡片列表与编辑器仍由 XAML 承载。
/// 「关于」自 J2 C12 返工起是独立顶层页（只含一个分区）：设置项说明需要自己的搜索，
/// 且其内容刻意不被全局设置搜索索引（见 <c>AboutSection</c> 的隔离契约）。
/// </summary>
internal static class SettingsSectionCatalog
{
    /// <summary>内容页标识；窗口据此取零分区定义与固定页壳。</summary>
    public const string ContentPageId = "content";

    /// <summary>行为页标识；窗口据此取页定义。</summary>
    public const string BehaviorPageId = "behavior";

    /// <summary>数据源页标识；窗口据此取页定义。</summary>
    public const string DataPageId = "data";

    /// <summary>热键页标识；窗口据此取页定义。</summary>
    public const string HotkeysPageId = "hotkeys";

    /// <summary>外观页标识；窗口据此取页定义。</summary>
    public const string AppearancePageId = "appearance";
    public const string MotionPageId = "motion";

    /// <summary>关于页标识；窗口据此取页定义并挂进 <c>AboutPageContent</c>。</summary>
    public const string AboutPageId = "about";

    static readonly SettingsPageDefinition[] PageList =
    {
        // 顺序即导航扩展顺序，与标签页一致（内容 / 外观 / 动效 / 数据源 / 行为 / 热键 / 关于）。
        CreateContentPage(),
        CreateAppearancePage(),
        CreateMotionPage(),
        CreateDataPage(),
        CreateBehaviorPage(),
        CreateHotkeysPage(),
        CreateAboutPage(),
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

    /// <summary>
    /// 内容页（阶段 2 M5）：卡片列表 / <c>CardEditor</c> 已经是模块化列表，
    /// 本轮只把页壳换成 <see cref="SettingsPageHost"/>，所以目录项**没有分区**。
    /// 页面仍由固定页壳承载（见 <see cref="SettingsPageHost"/> 第二个构造函数）：
    /// 卡片列表自带固定工具栏与内层 <c>CardScroll</c>，不能套页级滚动。
    /// 图标统一走 <see cref="Icons"/>：左栏导航、<c>TabItem.Tag</c> 与本表三处必须是同一码位，
    /// 改一处就要三处同改（C22 去重时正是靠这条对应关系找回重复的）。
    /// </summary>
    static SettingsPageDefinition CreateContentPage() => new(
        ContentPageId,
        "内容",
        Icons.TabContent);

    /// <summary>
    /// 外观页：Markdown 在文字之后独立成区，Order 之间留出插槽。
    /// 「主题」10 /「配色方案」11 是最后迁的两个，迁完后页 XAML 不再有 legacy 子树，
    /// 页宿主构造时只按本列表创建分区。
    /// </summary>
    static SettingsPageDefinition CreateAppearancePage() => new(
        AppearancePageId,
        "外观",
        Icons.TabAppearance,
        _ => new AppearanceThemeSection(),
        _ => new AppearancePaletteSection(),
        _ => new AppearanceCardsSection(),
        _ => new AppearanceLayoutSection(),
        _ => new AppearanceTextSection(),
        _ => new AppearanceMarkdownSection(),
        _ => new AppearanceCliSection(),
        _ => new AppearanceBackgroundSection(),
        _ => new AppearanceDecorationSection(),
        _ => new AppearanceContourSection(),
        _ => new AppearanceCardDetailSection(),
        _ => new AppearanceAdvancedSection());

    /// <summary>
    /// 动效用波形图标：它和「行为」同属调节类页面，旧版共用滑杆图标，并排放在导航里无法区分。
    /// 波形表达运动 / 过渡，滑杆留给行为页。
    /// </summary>
    static SettingsPageDefinition CreateMotionPage() => new(
        MotionPageId,
        "动效",
        Icons.TabMotion,
        _ => new AppearanceMotionSection());

    static SettingsPageDefinition CreateBehaviorPage() => new(
        BehaviorPageId,
        "行为",
        Icons.TabBehavior,
        // 顺序与迁移前 XAML 一致；Order 留出 10 的间隔，将来插分区不必重排全部数字。
        // J2 C12 返工：关于已提升为独立顶层页（见 CreateAboutPage），这里不再注册，避免同一分区出现两次。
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
        Icons.TabDataSource,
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
        Icons.TabHotkey,
        _ => new HotkeysGlobalSection(),
        _ => new HotkeysCardsSection());

    /// <summary>
    /// 关于页（J2 C12）：单分区页，产品简介 / 版本 / 项目地址 / 设置项说明 / 许可证。
    /// 分区自带搜索框，只过滤本页条目；页内条目刻意不用 <c>CardFormRow</c>，
    /// 因此全局设置搜索（只索引 CardFormRow 与旧式 Grid 行）搜不到这里——见 <see cref="AboutSection"/>。
    /// </summary>
    static SettingsPageDefinition CreateAboutPage() => new(
        AboutPageId,
        "关于",
        Icons.TabAbout,
        _ => new AboutSection());
}
