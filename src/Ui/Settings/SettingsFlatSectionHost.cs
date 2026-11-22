using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 扁平分区容器：没有 Expander 外壳，主体直接由页宿主插进页面 StackPanel。
///
/// 为什么需要它（阶段 2 修复 round 1，I-1）：迁移前热键页的卡片动作面板在运行时被
/// <c>MoveCardHotkeyPanelOutOfGlobalGroup</c> 提到「全局」折叠组之外的页面级，折叠「全局」
/// 不会连带收起卡片热键。M2 把它塞进单分区 body 后，这层语义丢掉了；扁平分区让卡片组
/// 恢复为「全局」的同级节点，同时仍走同一套 ISettingsSection 懒创建 / Reload / Commit / Validate。
///
/// 与普通容器的差异只有两点：
/// 1. 没有折叠状态，构造时立即实化主体（普通分区在首次展开时实化）；
/// 2. 视觉上不套 <c>SettingsSection</c> 样式，间距由分区 body 自己承担（热键卡片组需要在
///    「全局」Expander 的 12px 下边距之后精确续接，见 <c>HotkeysCardsSection</c> 的注释）。
/// </summary>
internal sealed class SettingsFlatSectionHost : ContentControl, ISettingsSectionHost
{
    readonly SettingsSectionLifecycle _lifecycle;

    public SettingsFlatSectionHost(ISettingsSection section, SettingsSectionContext context)
    {
        if (section is null) throw new ArgumentNullException(nameof(section));
        _lifecycle = new SettingsSectionLifecycle(section, context, view => Content = view);

        Tag = section.Id;
        // 扁平 body 通常由分区自己决定宽度；ContentControl 默认 HorizontalContentAlignment=Left
        // 会让 body 按内容宽度排版，卡片/提示不会像迁移前那样铺满整行。
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        // 扁平分区没有标题可聚焦；键盘 Tab 不该在这里停一帧。
        Focusable = false;
        IsTabStop = false;

        // 没有折叠状态可等：页宿主一构造就实化，生命周期从这一刻开始与普通分区一致。
        _lifecycle.EnsureBody();
        // 扁平分区同样支持可选可见性契约（当前数据源页都是普通分区，这里保持两种容器一致）。
        _lifecycle.AttachVisibility(this);
    }

    public ISettingsSection Section => _lifecycle.Section;

    public bool IsBodyCreated => _lifecycle.IsBodyCreated;

    public void Reload(Settings settings) => _lifecycle.Reload(settings);

    public void RefreshAppearance(StyleSettings style) => _lifecycle.RefreshAppearance(style);

    public void CommitPendingEdits() => _lifecycle.CommitPendingEdits();

    public string Validate(Settings settings) => _lifecycle.Validate(settings);
}
