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
/// 行为页的显示器列表来自共享快照；设置窗首帧可能先摆占位项，稍后需要无副作用地补一次。
/// </summary>
internal interface ISettingsDeviceOptionsReceiver
{
    void RefreshDeviceOptions();
}
