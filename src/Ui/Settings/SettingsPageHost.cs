using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页容器（设计 §5.2）：<c>ScrollViewer + StackPanel</c>，按目录顺序创建
/// <see cref="SettingsSectionHost"/>，并支持与迁移期的 legacy XAML 子树混排。
///
/// 混排约定：legacy 内容整体排在前面（页面还没迁的部分），模块分区按 Order 稳定排序接在其后；
/// 页宿主只对 legacy 子树调用 <see cref="SettingsLegacySections.Wrap"/>，不会把模块分区再包一层。
/// 等一个页面全部迁完，构造时传 <c>legacyContent: null</c> 即可。
///
/// 页级 Reload / Commit / Validate 只转发给已创建的分区；未创建的分区保留装载值，
/// 不存在「保存时读不到控件」的问题。
/// </summary>
internal sealed class SettingsPageHost : UserControl
{
    readonly SettingsSectionContext _context;
    readonly StackPanel _panel;
    readonly List<SettingsSectionHost> _sections = new();
    readonly FrameworkElement _legacyContent;
    bool _legacyWrapped;

    public SettingsPageHost(SettingsPageDefinition definition, SettingsSectionContext context,
                            FrameworkElement legacyContent = null)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _legacyContent = legacyContent;

        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        // 几何与迁移前页签里的 ScrollViewer + StackPanel 完全一致（18/16/18/24），
        // 换页壳不能让整个设置页位移。
        _panel = new StackPanel { Margin = new Thickness(18, 16, 18, 24) };
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsDeferredScrollingEnabled = false,
            Content = _panel,
        };

        if (legacyContent is not null) _panel.Children.Add(legacyContent);

        foreach (Func<SettingsSectionContext, ISettingsSection> factory in definition.Sections)
        {
            ISettingsSection section = factory(context);
            if (section is null)
            {
                Log.Warn($"设置页「{definition.Id}」有一个分区工厂返回了 null，已跳过");
                continue;
            }
            _sections.Add(new SettingsSectionHost(section, context));
        }

        // 稳定排序（LINQ OrderBy 稳定）：相同 Order 时保持目录注册顺序。
        List<SettingsSectionHost> ordered = _sections.OrderBy(host => host.Section.Order).ToList();
        _sections.Clear();
        _sections.AddRange(ordered);
        foreach (SettingsSectionHost host in _sections) _panel.Children.Add(host);

        // legacy 子树的样式只能等挂进窗口后才能解析（构造时还没有父级资源）。
        Loaded += (sender, e) => EnsureLegacyWrapped();
    }

    /// <summary>页内分区（测试 / 宿主定位用）。</summary>
    internal IReadOnlyList<SettingsSectionHost> Sections => _sections;

    /// <summary>页内容 StackPanel（测试检查 legacy 与模块的排列顺序）。</summary>
    internal StackPanel Panel => _panel;

    /// <summary>设置替换后的页级刷新：先重绑上下文，再刷新已创建分区。</summary>
    public void Reload(Settings settings)
    {
        if (settings is null) return;
        _context.Settings = settings;
        _context.Style = settings.Style;
        foreach (SettingsSectionHost host in _sections) host.Reload(settings);
    }

    /// <summary>保存前提交所有已创建分区的延迟编辑。</summary>
    public void CommitPendingEdits()
    {
        foreach (SettingsSectionHost host in _sections) host.CommitPendingEdits();
    }

    /// <summary>保存前校验；返回第一个错误，null = 全部通过。</summary>
    public string Validate(Settings settings)
    {
        foreach (SettingsSectionHost host in _sections)
        {
            string error = host.Validate(settings);
            if (!string.IsNullOrEmpty(error)) return error;
        }
        return null;
    }

    /// <summary>明暗 / 外观令牌变化：只更新上下文，控件本身走 DynamicResource / 具名样式自动跟色。</summary>
    public void UpdateAppearance(bool dark, StyleSettings style)
    {
        _context.Dark = dark;
        if (style is not null) _context.Style = style;
    }

    /// <summary>叠层实时锚点转发；只发给已创建且实现 <see cref="ISettingsAnchorSync"/> 的分区。</summary>
    public void SyncAnchor(double x, double y, int monitor)
    {
        foreach (SettingsSectionHost host in _sections)
        {
            if (host.IsBodyCreated && host.Section is ISettingsAnchorSync sync) sync.SyncAnchor(x, y, monitor);
        }
    }

    /// <summary>后台设备快照到位：只重填已创建分区的下拉选项，不重读用户输入。</summary>
    public void RefreshDeviceOptions()
    {
        foreach (SettingsSectionHost host in _sections)
        {
            if (host.IsBodyCreated && host.Section is ISettingsDeviceOptionsReceiver receiver)
                receiver.RefreshDeviceOptions();
        }
    }

    /// <summary>
    /// 首次进入可视树后包裹 legacy 子树。样式仍缺失时记 Warn 并保持原样（与旧页降级一致）。
    /// </summary>
    void EnsureLegacyWrapped()
    {
        if (_legacyWrapped || _legacyContent is null) return;
        _legacyWrapped = true;

        Style titleStyle = TryFindResource("SectionTitle") as Style;
        Style sectionStyle = TryFindResource(SettingsControlStyles.Section) as Style;
        if (titleStyle is null || sectionStyle is null)
        {
            Log.Warn("设置页 legacy 分组样式缺失，本页 legacy 内容不生成可折叠分组");
            return;
        }

        SettingsLegacySections.Wrap(_legacyContent, titleStyle, sectionStyle);
    }
}
