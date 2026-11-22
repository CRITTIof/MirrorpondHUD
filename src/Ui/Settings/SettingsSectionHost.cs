using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区容器：一个套了 <c>SettingsSection</c> 样式的 Expander，首次展开时调用
/// <see cref="ISettingsSection.CreateView"/> 创建主体，之后复用。
///
/// 懒创建的含义：没有创建过的分区不 Load / 不 Commit / 不 Validate —— 用户没打开过它，
/// 设置树里的值保持装载时的样子，保存时自然不需要「读不到控件」。当前所有分区默认展开
/// （迁移前页面就是这样），因此默认会在构造时创建；<c>expanded:false</c> 留给将来需要
/// 折叠起来的分区与「未创建不提交」的测试。
///
/// 主体创建 / 转发逻辑在 <see cref="SettingsSectionLifecycle"/>，与无外壳的
/// <see cref="SettingsFlatSectionHost"/> 共用同一套生命周期语义（阶段 2 修复 round 1）。
/// </summary>
internal sealed class SettingsSectionHost : Expander, ISettingsSectionHost
{
    readonly SettingsSectionLifecycle _lifecycle;

    /// <summary>创建容器；<paramref name="expanded"/> 默认 true，与迁移前全部分区展开一致。</summary>
    public SettingsSectionHost(ISettingsSection section, SettingsSectionContext context, bool expanded = true)
    {
        if (section is null) throw new ArgumentNullException(nameof(section));
        _lifecycle = new SettingsSectionLifecycle(section, context, view => Content = view);

        Header = section.Title;
        Tag = section.Id;

        // 样式从应用资源取（Theme.xaml 的 SettingsSection）；单元测试无 Application 时
        // 保持 null，由 WPF 默认 Expander 外观兜底，不把测试环境变成运行时失败。
        if (TryFindResource(SettingsControlStyles.Section) is Style style) Style = style;

        // 可选外边距覆盖（数据源页复刻迁移前「设备数据」嵌套分组的组间距，见契约注释）。
        if (section is ISettingsSectionHostMargin margin && margin.HostMargin is Thickness hostMargin)
            Margin = hostMargin;

        Expanded += OnExpanded;
        Collapsed += OnCollapsed;

        // 本地赋值而不是只依赖样式的 IsExpanded setter：样式缺失/被外观包替换时首帧也必须展开。
        IsExpanded = expanded;
        if (expanded) _lifecycle.EnsureBody();
        // 可选可见性契约（数据源页 GPU/磁盘/网卡）：主体可能已在上面同步创建，这里兜住首次求值。
        _lifecycle.AttachVisibility(this);
    }

    /// <summary>当前分区模块（页宿主按它识别可选扩展接口）。</summary>
    public ISettingsSection Section => _lifecycle.Section;

    /// <summary>主体是否已经创建；未创建的分区不参与 Reload / Commit / Validate。</summary>
    public bool IsBodyCreated => _lifecycle.IsBodyCreated;

    public void Reload(Settings settings) => _lifecycle.Reload(settings);

    public void RefreshAppearance(StyleSettings style) => _lifecycle.RefreshAppearance(style);

    public void CommitPendingEdits() => _lifecycle.CommitPendingEdits();

    public string Validate(Settings settings) => _lifecycle.Validate(settings);

    void OnExpanded(object sender, RoutedEventArgs e)
    {
        _lifecycle.EnsureBody();
        AnimateSectionBody(true);
    }

    void OnCollapsed(object sender, RoutedEventArgs e) => AnimateSectionBody(false);

    void AnimateSectionBody(bool expand)
    {
        if (Template?.FindName("Body", this) is not ContentPresenter body) return;
        SettingsMotion.AnimateSection(this, body, expand);
    }
}
