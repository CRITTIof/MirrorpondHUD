using System;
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

    /// <summary>状态行文案；模块不要把错误吞进日志。</summary>
    public Action<string> SetStatus { get; init; }

    /// <summary>「应用位置」：把锚点交给控制器立即移动叠层。</summary>
    public Action<double, double, int> OnPosition { get; init; }

    /// <summary>设备快照读取；首次展开直接用当前快照，不在展开时重新枚举。</summary>
    public ISettingsDeviceSource Devices { get; init; }
}
