using System;
using System.Collections.Generic;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区模块能看到的全部宿主能力（设计 §5.1）。刻意只放「数据 + 回调」：
/// 模块不持有 <c>SettingsWindow</c>，换壳 / 拆窗都不用改 23 个分区。
///
/// <see cref="Settings"/> 是可写的：保存成功后宿主会用一份新克隆替换工作副本，
/// 页宿主必须把这里重新指向新副本，否则模块之后的编辑会写进已被丢弃的旧树。
/// </summary>
internal sealed class SettingsSectionContext
{
    /// <summary>外观包一次操作实际写入的字段，用于修改页折叠；不把无关编辑混入分组。</summary>
    public Action<IReadOnlyList<string>> AppearancePackApplied { get; init; }

    /// <summary>当前工作副本；模块直接写回，不经过宿主 ReadUi。</summary>
    public Settings Settings { get; set; }

    /// <summary>设置窗当前明暗；取色类控件 / 颜色行用它决定弹层皮肤。</summary>
    public bool Dark { get; set; }

    /// <summary>当前外观令牌；模块需要派生颜色或字体时读它。</summary>
    public StyleSettings Style { get; set; }

    /// <summary>
    /// 只标脏（标题星号 + 关闭前提示），不清主题名 / 外观包身份、不重建预览。
    /// 行为、数据源这类与外观身份无关的字段一律走这里：旧页这些控件从不触发 <c>UiChanged</c>，
    /// 若接到它会把用户的 <c>Style.ThemeName</c> / <c>Style.AppearanceId</c> 清空并随保存落盘（阶段 2 修复 C-1）。
    /// </summary>
    public Action Changed { get; init; }

    /// <summary>
    /// 外观字段改动才走这里：语义等于宿主 <c>UiChanged</c>（标脏 + 清主题身份 + 重建主题预览）。
    /// 与 <see cref="Changed"/> 分开是硬约束——把非外观字段接到这里会静默清掉用户的主题 / 外观包身份。
    /// </summary>
    public Action AppearanceChanged { get; init; }

    /// <summary>
    /// 后台字体表回填完成后的轻量预览刷新（阶段 2 M4d）。
    ///
    /// 旧实现里把字体列表装进下拉会触发一次选中同步 → <c>UiChanged</c> → 防抖重绘；
    /// 迁移后选择事件不再误写设置树，但预览缩略图仍需在字体 / 等高线等异步内容就绪后补一帧，
    /// 否则会停在窗口构造时的首帧（装饰层还没生成，缩略图与卡片实际观感不符）。
    /// 只重绘预览：不标脏、不清主题身份、不写设置树。
    /// </summary>
    public Action RefreshPreview { get; init; }

    /// <summary>
    /// 读「当前实际玻璃实现」（旧「高级」分区末尾的「当前实际：…」）；无头截图等没有宿主的场景为 null。
    /// </summary>
    public Func<GlassRuntimeState> GlassState { get; init; }

    /// <summary>状态行文案；模块不要把错误吞进日志。</summary>
    public Action<string> SetStatus { get; init; }

    /// <summary>「应用位置」：把锚点交给控制器立即移动叠层。</summary>
    public Action<double, double, int> OnPosition { get; init; }

    /// <summary>设备快照读取；首次展开直接用当前快照，不在展开时重新枚举。</summary>
    public ISettingsDeviceSource Devices { get; init; }

    /// <summary>
    /// 数据源页「清空记录」按钮：把宿主持有的按键记录清掉（旧页由 <c>SettingsWindow._onClearKeys</c>
    /// 转给控制器）。找不到宿主实现时为 null，模块据此禁用按钮而不是假装清空成功。
    /// </summary>
    public Action ClearKeys { get; init; }

    /// <summary>
    /// 通知宿主安排一次后台设备快照回填（网卡「刷新」按钮用）。真正的 PDH 重查由
    /// <see cref="ISettingsDeviceSource.RequestAdapterRefresh"/> 触发；这里只让宿主把
    /// 「稍后重新填选项、但不覆盖用户当前选择」的轮询挂上，模块不自己开定时器。
    /// </summary>
    public Action ScheduleDeviceSnapshot { get; init; }

    /// <summary>
    /// 页内可见性联动枢纽：数据源页「设备数据」开关一变，GPU / 磁盘 / 网卡三个分区的整段显隐
    /// 就要重算；外观页「装饰纹样」切到等高线时，「等高线」分区也要跟着整段显隐。
    /// 分区之间没有直接引用（目录按工厂各自创建），所以由上下文挂一个页面级轻量事件；
    /// 生命周期与窗口一致，不做注销也不会泄漏。
    /// </summary>
    public SettingsSectionVisibilityHub VisibilityHub { get; init; } = new();

    /// <summary>
    /// 页内分区展开态登记（阶段 2 M4c 修复 round 1，I-2）：迁移前「等高线」嵌在「装饰」折叠组里，
    /// 折叠装饰会连带收起等高线；同级化后必须由页宿主把展开态送回来，等高线分区才能恢复旧语义。
    ///
    /// 为什么是共享登记表而不是 context 上的两个标量委托：四个页宿主共用同一份上下文，
    /// 标量会被后创建的页宿主覆盖；按分区 Id 登记后，任意页宿主都能查到自己的分区。
    /// 未登记的分区按「展开」兜底，与页宿主默认全展开一致。
    /// </summary>
    public SettingsSectionExpansionHub ExpansionHub { get; init; } = new();

    /// <summary>
    /// 跳到「关于」页并按关键词定位说明（J2 C12/C13）：参数是预填进关于页搜索框的关键词。
    /// 宿主负责切页 / 展开分区，关于页负责过滤与滚动；无宿主（测试桩 / 无头）为 null，
    /// 调用方据此禁用「到关于查看」按钮，而不是假装跳转成功。
    /// </summary>
    public Action<string> OpenAboutTopic { get; init; }

    /// <summary>
    /// 关于页在 <see cref="ISettingsSection.CreateView"/> 时登记「按关键词定位」入口。
    /// 为什么反向登记：窗口不持有分区实例（分区可换壳 / 未创建），页宿主也不在本轮写域内；
    /// 由分区把能力挂到共享上下文，窗口只负责切页，两边都不需要认识对方的类型。
    /// </summary>
    public Action<string> AboutTopicHandler { get; set; }

    /// <summary>分区是否处于展开态（页宿主登记；未登记按展开兜底）。</summary>
    public Func<string, bool> IsSectionExpanded => ExpansionHub.IsExpanded;

    /// <summary>分区展开态变化（页宿主在 Expander 的 Expanded / Collapsed 上转发）。</summary>
    public event Action<string, bool> SectionExpansionChanged
    {
        add => ExpansionHub.Changed += value;
        remove => ExpansionHub.Changed -= value;
    }

    /// <summary>
    /// 颜色源注册表（阶段 2 M4e）：外观页「配色方案」的 15 行镜像行与各分区里的原位置取色器
    /// 在这里登记并双向同步。迁移前这张表由窗口持有（<c>BuildColorMirrors</c>），
    /// 主题 / 配色迁成模块后窗口不认识颜色控件，改由上下文共享；分区只碰自己的控件。
    /// 未登记原控件时镜像行直接读写设置树（未创建分区不丢设置）。
    /// </summary>
    public SettingsColorRegistry Colors { get; init; } = new();

    /// <summary>
    /// 选背景图片：参数是当前路径（用于初始目录），返回选中的绝对路径；取消 / 失败返回 null。
    /// 文件对话框归宿主（需要 owner 窗口与统一异常处理），模块只拿结果，不直接创建对话框。
    /// </summary>
    public Func<string, string> PickImageFile { get; init; }

    /// <summary>
    /// 主题文件导入对话框（阶段 2 M4e）：返回选中的绝对路径；取消 / 失败返回 null。
    /// 与 <see cref="PickImageFile"/> 同一纪律——对话框需要 owner 窗口与统一异常处理；
    /// 无头 / 离屏宿主没有本回调，主题分区据此禁用「导入主题…」并给可见提示。
    /// </summary>
    public Func<string> PickThemeImportFile { get; init; }

    /// <summary>
    /// 主题文件导出对话框：参数是建议文件名，返回目标绝对路径；取消 / 失败返回 null。
    /// 无宿主时为 null，主题分区禁用「导出当前外观…」。
    /// </summary>
    public Func<string, string> PickThemeExportFile { get; init; }

    /// <summary>
    /// 预览底色变化（阶段 2 M4e）：迁移前它是窗口里的 <c>ThemePreviewBgChanged</c>——
    /// 写树、标脏，再按 250ms 防抖只重写 <c>PreviewBg</c> 一个资源键，不重建缩略图。
    /// 模块只负责写树与通知；资源改写与防抖计时器归宿主（需要全局资源与窗口生命周期）。
    /// </summary>
    public Action<string> PreviewBackgroundChanged { get; init; }

    /// <summary>
    /// 设置页外观包切换后的资源重应用（阶段 2 M4e）：模块已写
    /// <c>Behavior.SettingsAppearanceId</c>，宿主按当前树重建 palette / 字体 / 导航几何。
    /// 与 <see cref="ApplyAppearance"/> 分开：外观包只换设置窗资源，不重读明暗与预览底色
    /// （那会把尚未保存的明暗切换悄悄退回设置树里的旧值）。
    /// </summary>
    public Action ReapplySettingsAppearance { get; init; }

    /// <summary>
    /// 主题 / 内置外观包 / 导入 / 还原默认之后，把新外观落到宿主：
    /// 重写设置页资源、刷新已创建分区、重算边框裁切与卡片编辑器配色。
    /// 模块已经把外观字段写进 <see cref="Settings"/>，这里只做宿主侧收口，不再读控件。
    /// 无头 / 测试宿主可以为 null（模块仍写树，只是没有可视刷新）。
    /// </summary>
    public Action ApplyAppearance { get; init; }

    /// <summary>
    /// 导出前的最终读取：宿主把还没失焦的输入提交进工作副本并返回它（迁移前是 <c>ReadUi()</c>）。
    /// 导出主题必须包含用户刚敲进去还没失焦的颜色 / 数字；无宿主时模块退回当前工作副本。
    /// </summary>
    public Func<Settings> ReadSettings { get; init; }

    /// <summary>
    /// 完整恢复默认设置（2.51.1）：原底栏「恢复默认」的逻辑移到外观 · 主题分区的
    /// 「恢复默认设置…」按钮。重置的是整个工作副本（卡片 / 数据源 / 热键 / 行为都在内），
    /// 只标脏不落盘，点「保存并应用」后才生效；无宿主时为 null，模块据此禁用按钮。
    /// </summary>
    public Action ResetDefaults { get; init; }
}

/// <summary>
/// 页内可见性联动的最小实现（见 <see cref="SettingsSectionContext.VisibilityHub"/>）。
/// 只做「有人改了父开关 → 订阅者重新求值」，不持有任何控件，测试里可以直接手工 <see cref="Notify"/>。
/// </summary>
internal sealed class SettingsSectionVisibilityHub
{
    /// <summary>任意父条件变化；订阅者自己决定是否真的切换状态。</summary>
    public event EventHandler Changed;

    /// <summary>条件已变化，通知所有订阅者重新求值。</summary>
    public void Notify() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// 页内分区展开态登记（见 <see cref="SettingsSectionContext.ExpansionHub"/>）。
///
/// 页宿主在创建 <see cref="SettingsSectionHost"/> 后登记一个「当前是否展开」的探针，并在
/// <c>Expanded</c> / <c>Collapsed</c> 时 <see cref="Notify"/>；分区只查询自己关心的分区 Id，
/// 不持有别的分区实例。登记表与窗口同生命周期，不做注销也不会泄漏。
/// </summary>
internal sealed class SettingsSectionExpansionHub
{
    readonly Dictionary<string, Func<bool>> _probes = new(StringComparer.Ordinal);

    /// <summary>分区展开态变化；参数：分区 Id、变化后的展开态。</summary>
    public event Action<string, bool> Changed;

    /// <summary>页宿主登记探针；同一 Id 重复登记时覆盖（一个 Id 只会有一个容器）。</summary>
    public void Register(string id, Func<bool> isExpanded)
    {
        if (string.IsNullOrEmpty(id) || isExpanded is null) return;
        _probes[id] = isExpanded;
    }

    /// <summary>分区是否展开；未登记（例如扁平分区 / 测试桩）按展开兜底。</summary>
    public bool IsExpanded(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        return !_probes.TryGetValue(id, out Func<bool> probe) || probe();
    }

    /// <summary>展开态已变化，广播给订阅者；值从探针重新读取，避免事件参数与控件状态不同步。</summary>
    public void Notify(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        Changed?.Invoke(id, IsExpanded(id));
    }
}
