using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页分区容器接线（2.51.1 阶段 2）。
///
/// 两套折叠逻辑共存：
/// · legacy 页（内容 / 外观 / 数据源 / 热键）继续由 <see cref="SettingsLegacySections"/> 把
///   <c>SectionTitle</c> + 后续控件自动包成 Expander；
/// · 已迁页的分区自己就是 <see cref="SettingsSectionHost"/>（Expander），页宿主不会再包它。
/// 每迁完一页，就把该页的 XAML 内容换成 <c>ContentControl</c> 并在 <see cref="CreateSettingsPageHosts"/>
/// 里挂上 <see cref="SettingsPageHost"/>；本文件只处理「哪些子树的折叠由谁负责」。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>行为页宿主；构造完成后才有值（模块的 CreateView 要读 LoadUi 克隆出的 _working）。</summary>
    SettingsPageHost _behaviorPage;

    void BuildCollapsibleSections()
    {
        long perfGroups = SettingsPerf.Begin(SettingsPerf.Stages.Groups);
        Style titleStyle = TryFindResource("SectionTitle") as Style;
        Style sectionStyle = TryFindResource("SettingsSection") as Style;
        if (titleStyle is null || sectionStyle is null)
        {
            Log.Warn("设置分组样式缺失，本轮不生成可折叠分组");
            SettingsPerf.End(SettingsPerf.Stages.Groups, perfGroups);
            return;
        }

        int count = 0;
        foreach (object item in Tabs.Items)
        {
            if (item is not TabItem tab) continue;
            // 页宿主里的模块分区自己就是 Expander；只有 legacy 子树才走自动包裹。
            if (IsSectionPage(tab.Content)) continue;
            if (tab.Content is DependencyObject content)
                count += SettingsLegacySections.Wrap(content, titleStyle, sectionStyle);
        }

        Log.Info($"设置页 legacy 子树已生成 {count} 个可折叠分组");
        SettingsPerf.End(SettingsPerf.Stages.Groups, perfGroups);
    }

    /// <summary>该页是否已经由 <see cref="SettingsPageHost"/> 承载（含 ContentControl 包一层的写法）。</summary>
    static bool IsSectionPage(object content) =>
        content is SettingsPageHost ||
        (content is ContentControl control && control.Content is SettingsPageHost);

    /// <summary>
    /// 创建已迁页的宿主。必须在 <see cref="LoadUi"/> 之后调用：模块首次展开直接读当前工作副本，
    /// 而工作副本是 LoadUi 克隆 / Normalize 出来的，早于它创建会读到 null 或未归一化的值。
    /// </summary>
    void CreateSettingsPageHosts()
    {
        if (_working is null)
        {
            // LoadUi 克隆失败时没有工作副本可读：给一个可见占位，不能让行为页看起来是空白页。
            BehaviorPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，行为页分区内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            return;
        }

        SettingsPageDefinition definition = SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId);
        if (definition is null)
        {
            Log.Warn("行为页分区目录缺失，行为页保持空白容器（未回退到旧 XAML）");
            return;
        }

        _behaviorPage = new SettingsPageHost(definition, CreateSectionContext());
        BehaviorPageContent.Content = _behaviorPage;
    }

    /// <summary>
    /// 分区上下文：宿主只交出数据与回调，模块拿不到 SettingsWindow 本身。
    ///
    /// 两个改动回调刻意分开（阶段 2 修复 C-1）：
    /// · <c>Changed</c> 只标脏，不清主题名 / 外观包身份、不重建预览；
    /// · <c>AppearanceChanged</c> 才走 <see cref="UiChanged"/>（清主题身份 + 重建预览）。
    /// 行为页的开关 / 显示器 / X / Y / 固定宽度在旧页从不触发 UiChanged，把它们接到 UiChanged
    /// 会在保存时静默清掉 <c>Style.ThemeName</c> / <c>Style.AppearanceId</c>。
    /// </summary>
    SettingsSectionContext CreateSectionContext() => new()
    {
        Settings = _working,
        Dark = _settingsDark,
        Style = _working.Style,
        Changed = MarkDirty,
        AppearanceChanged = UiChanged,
        SetStatus = text => StatusText.Text = text,
        OnPosition = (x, y, monitor) =>
        {
            if (_onPosition is not null) _onPosition(x, y, monitor);
        },
        Devices = SettingsDeviceSource.Shared,
    };

    /// <summary>明暗 / 外观令牌变化时同步给页宿主（模块内部控件走 DynamicResource，不重建）。</summary>
    void SyncSectionAppearance() => _behaviorPage?.UpdateAppearance(_settingsDark, _working?.Style);

    /// <summary>叠层实时锚点：页宿主只转发给已创建的行为·窗口分区；未创建时忽略。</summary>
    public void SyncAnchor(double x, double y, int monitor) =>
        _behaviorPage?.SyncAnchor(x, y, monitor);
}
