using System;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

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
    /// 外观字段里的玻璃实现变化后，让窗口重算跨控件的显示态（系统亚克力 → 禁用「圆角」行）。
    /// 圆角行仍是外观页 legacy 控件，分区不能直接摸；窗口按设置树重算，模块只喊一声。
    /// 只刷新显示，不回读、不写设置树。
    /// </summary>
    public Action RefreshContextUiState { get; init; }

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
    /// 分区里的「原位置颜色框」登记：外观页「配色方案」还有一组同名镜像行，需要双向同步。
    /// 模块在 <c>CreateView</c> 末尾把控件交给窗口（按镜像行标题匹配），窗口负责接线、
    /// 应用当前取色器皮肤并同步初值；未登记时镜像行直接读写设置树（未创建分区不丢设置）。
    /// </summary>
    public Action<string, CardColorPicker> RegisterColorSource { get; init; }

    /// <summary>
    /// 选背景图片：参数是当前路径（用于初始目录），返回选中的绝对路径；取消 / 失败返回 null。
    /// 文件对话框归宿主（需要 owner 窗口与统一异常处理），模块只拿结果，不直接创建对话框。
    /// </summary>
    public Func<string, string> PickImageFile { get; init; }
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
