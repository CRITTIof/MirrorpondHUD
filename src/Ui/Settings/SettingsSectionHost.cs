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
/// </summary>
internal sealed class SettingsSectionHost : Expander
{
    readonly ISettingsSection _section;
    readonly SettingsSectionContext _context;
    bool _created;

    /// <summary>创建容器；<paramref name="expanded"/> 默认 true，与迁移前全部分区展开一致。</summary>
    public SettingsSectionHost(ISettingsSection section, SettingsSectionContext context, bool expanded = true)
    {
        _section = section ?? throw new ArgumentNullException(nameof(section));
        _context = context ?? throw new ArgumentNullException(nameof(context));

        Header = section.Title;
        Tag = section.Id;

        // 样式从应用资源取（Theme.xaml 的 SettingsSection）；单元测试无 Application 时
        // 保持 null，由 WPF 默认 Expander 外观兜底，不把测试环境变成运行时失败。
        if (TryFindResource(SettingsControlStyles.Section) is Style style) Style = style;

        Expanded += OnExpanded;
        Collapsed += OnCollapsed;

        // 本地赋值而不是只依赖样式的 IsExpanded setter：样式缺失/被外观包替换时首帧也必须展开。
        IsExpanded = expanded;
        if (expanded) EnsureBody();
    }

    /// <summary>当前分区模块（页宿主按它识别可选扩展接口）。</summary>
    public ISettingsSection Section => _section;

    /// <summary>主体是否已经创建；未创建的分区不参与 Reload / Commit / Validate。</summary>
    public bool IsBodyCreated => _created;

    /// <summary>设置被替换后的刷新；未创建时只更新上下文，等首次展开自然读取新值。</summary>
    public void Reload(Settings settings)
    {
        if (settings is null) return;

        // 保存成功后宿主会用新克隆替换工作副本，这里同步上下文，否则模块后续编辑写进旧树。
        _context.Settings = settings;
        _context.Style = settings.Style;

        if (!_created) return;
        try
        {
            _section.Reload(settings);
        }
        catch (Exception ex)
        {
            // 单个分区的刷新失败不能拖垮整页（LoadUi 恢复默认 / 导入主题都会走到这里）：
            // 记日志 + 状态行，其余分区照常刷新。
            Log.Error($"设置分区「{_section.Id}」刷新失败", ex);
            _context.SetStatus?.Invoke($"设置分区「{_section.Title}」刷新失败：{ex.Message}");
        }
    }

    /// <summary>外观令牌变化的轻量刷新；未创建时只同步上下文，等首次展开自然读取新值。</summary>
    public void RefreshAppearance(StyleSettings style)
    {
        if (style is not null) _context.Style = style;
        if (!_created || style is null) return;
        try
        {
            _section.RefreshAppearance(style);
        }
        catch (Exception ex)
        {
            // 与 Reload 同一口径：单分区刷新失败只记日志 + 状态行，其余分区照常。
            Log.Error($"设置分区「{_section.Id}」外观刷新失败", ex);
            _context.SetStatus?.Invoke($"设置分区「{_section.Title}」外观刷新失败：{ex.Message}");
        }
    }

    /// <summary>保存前提交；未创建时不调用（用户没打开过，设置树保持原值）。</summary>
    public void CommitPendingEdits()
    {
        if (_created) _section.CommitPendingEdits();
    }

    /// <summary>保存前校验；未创建时视为通过。</summary>
    public string Validate(Settings settings)
    {
        if (!_created) return null;
        try
        {
            return _section.Validate(settings);
        }
        catch (Exception ex)
        {
            // 校验抛异常必须变成用户可见的失败，而不是让保存按钮静默失效。
            Log.Error($"设置分区「{_section.Id}」校验失败", ex);
            return $"设置分区「{_section.Title}」校验失败：{ex.Message}";
        }
    }

    void OnExpanded(object sender, RoutedEventArgs e)
    {
        EnsureBody();
        AnimateSectionBody(true);
    }

    void OnCollapsed(object sender, RoutedEventArgs e) => AnimateSectionBody(false);

    /// <summary>
    /// 第一次展开才实化主体。创建失败不能把异常甩给打开设置窗的调用方：
    /// 记 Error 并给一个用户可见的占位文字，其余分区照常可用。
    /// </summary>
    void EnsureBody()
    {
        if (_created) return;
        _created = true;

        FrameworkElement view;
        try
        {
            view = _section.CreateView(_context);
        }
        catch (Exception ex)
        {
            Log.Error($"设置分区「{_section.Id}」创建失败", ex);
            view = FailureText();
        }

        if (view is null)
        {
            Log.Warn($"设置分区「{_section.Id}」没有返回内容，已显示占位文字");
            view = FailureText();
        }

        Content = view;
    }

    static TextBlock FailureText() => new() { Text = "分区内容加载失败，详情见日志", TextWrapping = TextWrapping.Wrap };

    void AnimateSectionBody(bool expand)
    {
        if (Template?.FindName("Body", this) is not ContentPresenter body) return;
        SettingsMotion.AnimateSection(this, body, expand);
    }
}
