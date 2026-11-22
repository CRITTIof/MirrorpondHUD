using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区生命周期：懒创建 + Reload / 外观刷新 / 提交 / 校验的公共实现。
///
/// 为什么抽成组合而不是基类：普通分区必须保持 <c>Expander</c> 外壳（截图逐字节一致的像素基线），
/// 扁平分区则必须是 <c>ContentControl</c> 直接平铺；C# 单继承下两者无法共享同一个基类。
/// 把状态与转发收进这里，两个容器只负责「视图往哪儿放」，生命周期语义不会各写一份后漂移。
/// </summary>
internal sealed class SettingsSectionLifecycle
{
    readonly ISettingsSection _section;
    readonly SettingsSectionContext _context;
    readonly Action<FrameworkElement> _setView;
    bool _created;
    UIElement _visibilityHost;

    public SettingsSectionLifecycle(ISettingsSection section, SettingsSectionContext context,
                                    Action<FrameworkElement> setView)
    {
        _section = section ?? throw new ArgumentNullException(nameof(section));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _setView = setView ?? throw new ArgumentNullException(nameof(setView));
    }

    public ISettingsSection Section => _section;

    public bool IsBodyCreated => _created;

    /// <summary>
    /// 第一次展开（普通分区）或页宿主构造（扁平分区）时实化主体。创建失败不能把异常甩给
    /// 打开设置窗的调用方：记 Error 并给一个用户可见的占位文字，其余分区照常可用。
    /// </summary>
    public void EnsureBody()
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

        _setView(view);
        // 主体建好之后分区才拿得到上下文；这里再求一次可见性，避免「启动时父开关关着、
        // 分区在创建前按 true 兜底」把整段错误地显示出来。
        ApplyVisibility();
    }

    /// <summary>
    /// 可选可见性契约（数据源页 GPU / 磁盘 / 网卡分区）：把 <see cref="ISettingsSectionVisibility.IsVisible"/>
    /// 映射到容器自身的 <see cref="UIElement.Visibility"/>，并在分区报告变化时重新求值。
    /// 容器与分区同生共死，事件订阅不需要注销。
    /// </summary>
    public void AttachVisibility(UIElement host)
    {
        if (host is null || _section is not ISettingsSectionVisibility visibility) return;
        _visibilityHost = host;
        visibility.VisibilityChanged += OnVisibilityChanged;
        ApplyVisibility();
    }

    void OnVisibilityChanged(object sender, EventArgs e) => ApplyVisibility();

    void ApplyVisibility()
    {
        if (_visibilityHost is null || _section is not ISettingsSectionVisibility visibility) return;
        _visibilityHost.Visibility = visibility.IsVisible ? Visibility.Visible : Visibility.Collapsed;
    }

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

    static TextBlock FailureText() => new()
    {
        Text = "分区内容加载失败，详情见日志",
        TextWrapping = TextWrapping.Wrap,
    };
}
