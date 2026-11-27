using System;
using System.Windows;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页分区契约（设计 §5.1，宿主内部类型，不进 Contracts、不动插件 ABI）。
///
/// 为什么是「分区」而不是「页」：一个设置页由若干可独立创建 / 提交 / 校验的 Expander 分区组成，
/// 新增设置项只加一个模块或模块内一行，不再往 <c>SettingsWindow.xaml</c> 复制控件。
/// 模块只拿得到 <see cref="SettingsSectionContext"/>，不直接摸 <c>SettingsWindow</c>；
/// 控件改动直接写回 <c>context.Settings</c> 并调 <c>context.Changed()</c>，宿主不再逐控件 ReadUi。
/// </summary>
internal interface ISettingsSection
{
    /// <summary>稳定标识，例如 <c>behavior.window</c>；用于转发锚点 / 设备刷新与测试定位。</summary>
    string Id { get; }

    /// <summary>分区标题，直接作为 <see cref="SettingsSectionHost"/> 的 Header。</summary>
    string Title { get; }

    /// <summary>同页排序（升序）；页宿主用稳定排序保证相同 Order 时仍按注册顺序。</summary>
    int Order { get; }

    /// <summary>
    /// 扁平分区：没有 Expander 外壳，<see cref="CreateView"/> 返回的主体由页宿主直接插进页
    /// StackPanel，与普通分区按 <see cref="Order"/> 排在一起（阶段 2 修复 round 1 的热键卡片面板）。
    /// 生命周期（Create / Reload / Commit / Refresh / Validate）与普通分区完全一致；因为不存在
    /// 「折叠起来不创建」的状态，页宿主构造时就会实化主体。
    /// </summary>
    bool IsFlat { get; }

    /// <summary>
    /// 首次展开时才调用；返回分区主体（通常由 <c>CardSettingsForm</c> 构建）。
    /// 实现必须自己持有控件引用，不把控件塞进契约。
    /// </summary>
    FrameworkElement CreateView(SettingsSectionContext context);

    /// <summary>设置被外部替换（导入主题 / 恢复默认 / Reload / 保存后刷新副本）时刷新已创建视图。</summary>
    void Reload(Settings settings);

    /// <summary>保存前的最终提交（文本框失焦 / 回车等延迟提交），与 <c>ICardEditorCommit</c> 同语义。</summary>
    void CommitPendingEdits();

    /// <summary>
    /// 外观令牌变化（导入主题 / 换外观包 / 切明暗）时的轻量刷新：只同步与外观相关的显示。
    /// 不得整页重读（会覆盖用户尚未失焦的输入）、不得重跑设备枚举；多数分区走 DynamicResource
    /// 自动跟色，用基类空实现即可。
    /// </summary>
    void RefreshAppearance(StyleSettings style);

    /// <summary>返回 null = 通过；否则给用户看的错误说明。</summary>
    string Validate(Settings settings);
}

/// <summary>
/// 分区实现的空操作基类：多数分区只有 <see cref="CreateView"/> 与 <see cref="Reload"/>，
/// 提交 / 校验没有特殊规则。集中在这里可以避免每个模块重复写四个空方法
/// （也避免以后加契约成员时逐个模块补桩）。
/// </summary>
internal abstract class SettingsSectionBase : ISettingsSection
{
    public abstract string Id { get; }

    public abstract string Title { get; }

    public abstract int Order { get; }

    /// <summary>默认是带外壳的 Expander 分区；只有「全局之后的同级卡片组」这类续接内容才覆写为 true。</summary>
    public virtual bool IsFlat => false;

    public abstract FrameworkElement CreateView(SettingsSectionContext context);

    public virtual void Reload(Settings settings)
    {
    }

    public virtual void CommitPendingEdits()
    {
    }

    /// <summary>默认什么都不做：控件颜色走 DynamicResource / 具名样式，资源换了会自动跟色。</summary>
    public virtual void RefreshAppearance(StyleSettings style)
    {
    }

    public virtual string Validate(Settings settings) => null;
}

/// <summary>
/// 可选扩展：分区声明自己关心「叠层实时锚点」。页宿主只转发给已创建的分区，
/// 未创建时直接忽略（设计 §5.2：没打开过的分区不参与 Load/Read）。
/// 单独一个小接口而不是加进 <see cref="ISettingsSection"/>，避免每个分区都为页面专属行为背一个空实现。
/// </summary>
internal interface ISettingsAnchorSync
{
    void SyncAnchor(double x, double y, int monitor);
}

/// <summary>
/// 可选扩展：后台设备快照到位后只重填下拉选项、不重读用户输入。
/// 行为页的显示器列表与数据源页的 GPU / 磁盘 / 网卡都来自共享快照；设置窗首帧可能先摆占位项，
/// 稍后需要无副作用地补一次。
/// </summary>
internal interface ISettingsDeviceOptionsReceiver
{
    void RefreshDeviceOptions();
}

/// <summary>
/// 可选扩展：分区自己声明是否可见，容器据此整段收起（数据源页的 GPU / 磁盘 / 网卡分区
/// 只在「设备数据」里对应开关打开时显示）。
///
/// 为什么让分区自己算而不是宿主替它算：可见性条件属于分区的业务语义（GPU 分区看 ShowGpu），
/// 宿主只负责把 <c>IsVisible</c> 映射到自身 <c>Visibility</c>，不需要认识 <c>Data.Show*</c> 字段；
/// 以后任何页有同类联动都能直接用这个契约。
/// </summary>
internal interface ISettingsSectionVisibility
{
    /// <summary>当前是否应显示；宿主在创建、Reload 与 <see cref="VisibilityChanged"/> 时重新求值。</summary>
    bool IsVisible { get; }

    /// <summary>可见性条件变化（父开关切换 / Reload 换树）时触发；宿主据此重算自身 Visibility。</summary>
    event EventHandler VisibilityChanged;
}

/// <summary>
/// 可选扩展：磁盘分区向宿主报告「本次保存是否会保留装载白名单」（阶段 2 M3 修复 I-1）。
///
/// 为什么需要：设备枚举失败是全局位，但磁盘快照可用时磁盘勾选仍然可信、保存要照常写回；
/// 状态行只有在磁盘确实被回滚时才提磁盘，不能把「保留 GPU / 网卡选择」扩写成连磁盘一起保留。
/// 只有已创建的分区参与判定（未创建 = 不提交 = 不涉及回滚）。
/// </summary>
internal interface ISettingsDriveSaveState
{
    /// <summary>true = 保存前会恢复装载时的磁盘白名单（快照不可用，面板值不可信）。</summary>
    bool PreservesDriveWhitelistOnSave { get; }
}

/// <summary>
/// 可选扩展：分区覆盖容器（Expander）的外边距。
///
/// 为什么需要（阶段 2 M3 数据源页）：迁移前「GPU 选择 / 磁盘分区 / 网卡」三个分组是嵌在
/// 「设备数据」折叠组里的（旧 <c>SectionTitle</c> 自动包裹把嵌套 StackPanel 一起收了进去），
/// 所以「设备数据」的 12px 下间距落在整个设备组之后，而不是落在 GPU 分区之前。
/// 迁成 7 个同级分区后，要复刻这个像素位置只能把那段间距挪到「键盘输入」的上边距：
/// 「设备数据」下边距 0 + 「键盘输入」上边距 12，与旧页在任意设备开关组合下都保持同样距离。
/// 这是纯几何覆盖，不改变分区的创建 / 提交 / 校验语义。
/// </summary>
internal interface ISettingsSectionHostMargin
{
    /// <summary>容器外边距；null = 沿用 <c>SettingsSection</c> 样式的默认值。</summary>
    Thickness? HostMargin { get; }
}

/// <summary>
/// 可选扩展：分区持有「窗口隐藏时就没有理由继续占用」的临时视图状态（阶段 2 M4d）。
///
/// 为什么需要：字体表是进程级静态缓存（不释放），但每个设置窗的字体下拉视图 / 列表引用只服务
/// 当前窗口。迁移前窗口在 <c>ReleaseTransientState</c> 里清掉它们（S-14）；现在视图归
/// <c>appearance.text</c> 分区所有，窗口只能通过这条可选契约转达「已隐藏，可以释放」。
/// 只有已创建分区需要处理；未创建分区本来就没有视图。
/// </summary>
internal interface ISettingsSectionTransientState
{
    /// <summary>释放可从设置树 / 进程缓存重建的临时视图状态；不得清空设置值。</summary>
    void ReleaseTransientState();
}

/// <summary>
/// 可选扩展：分区里有「回车 / 失焦才提交」的延迟输入，窗口判脏时要能知道它。
///
/// 为什么需要：旧 <c>ReadUiCore</c> 判脏时会把 CLI 尺寸框的值读进探测副本，所以半截输入也算
/// 未保存修改；迁进 <c>appearance.cli</c> 后窗口读不到这些框，改由分区直接报告。
/// 只报告「合法且与设置树不同」的输入，非法文本不参与（与旧实现解析失败保持旧值一致）。
/// </summary>
internal interface ISettingsSectionPendingEdits
{
    /// <summary>true = 控件里有尚未写回设置树的合法输入。</summary>
    bool HasPendingEdits { get; }
}

/// <summary>
/// 可选扩展：分区里的「配色方案行」需要把未提交的文本读进指定设置副本（阶段 2 M4e）。
///
/// 为什么需要：迁移前窗口 <c>ReadColorFields</c> 在判脏时把 15 行镜像的 <c>.Text</c>
/// 写进探测副本，这样「刚敲进颜色框但还没失焦」也算有改动。迁成模块后窗口没有这些行，
/// 由配色方案分区直接承担；传入的 <c>Settings</c> 可能是判脏探测副本，不能写工作副本。
/// </summary>
internal interface ISettingsColorRows
{
    /// <summary>把镜像行的当前文本写进 <paramref name="settings"/> 的 Style（只写无原控件的行）。</summary>
    void ReadColorRows(Settings settings);
}

/// <summary>
/// 可选扩展：主题分区对外提供的身份联动（阶段 2 M4e）。
///
/// 迁移前窗口在 <c>UiChanged</c> 里调 <c>ClearThemeName</c>：用户手动改任一外观字段后，
/// 主题名 / 外观包身份要回落到「自定义」，否则界面显示「终末地·墨」而令牌已被改过。
/// 迁成模块后窗口不认识组合框与名称文字，只能通过该契约转达「外观被手动改过」。
/// </summary>
internal interface ISettingsThemeIdentity
{
    /// <summary>把主题名 / 外观包身份清成「自定义」；主题套用 / 程序化回填期间自行忽略。</summary>
    void ClearThemeIdentity();
}

/// <summary>
/// 可选扩展：主题分区的缩略预览（阶段 2 M4e）。
///
/// 预览的离屏表面 / 位图缓存 / 签名 / 防抖全部随主题分区迁进模块（旧 <c>SettingsWindow.Theme.cs</c>
/// 的 <c>RenderThemePreview</c> / <c>RequestThemePreview</c> / <c>ReleaseThemePreviewCache</c>）。
/// 窗口仍在「装载完成 / 判脏 / 隐藏释放」这几个时机驱动它，所以通过契约转发，而不是把预览
/// 拆成窗口与模块各持一半。
/// </summary>
internal interface ISettingsAppearancePreview
{
    /// <summary>防抖重绘（160ms 合并；不标脏、不写树）。</summary>
    void RequestPreview();

    /// <summary>立即重绘（装载完成 / 套用主题后调用，保证第一帧同步就位）。</summary>
    void RenderPreviewNow();

    /// <summary>隐藏窗口时释放位图与离屏 surface；下次重绘重建。</summary>
    void ReleasePreviewCache();
}
