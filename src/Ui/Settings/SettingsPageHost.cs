using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页容器（设计 §5.2）：<c>ScrollViewer + StackPanel</c>，按目录顺序创建分区容器，
/// 并支持与迁移期的 legacy XAML 子树混排。
///
/// 混排约定：legacy 内容整体排在前面（页面还没迁的部分），模块分区按 Order 稳定排序接在其后；
/// 页宿主只对 legacy 子树调用 <see cref="SettingsLegacySections.Wrap"/>，不会把模块分区再包一层。
/// 等一个页面全部迁完，构造时传 <c>legacyContent: null</c> 即可。
///
/// 分区容器有两种（阶段 2 修复 round 1，I-1）：
/// · 普通分区 → <see cref="SettingsSectionHost"/>（Expander，折叠时才懒创建）；
/// · 扁平分区（<see cref="ISettingsSection.IsFlat"/>）→ <see cref="SettingsFlatSectionHost"/>，
///   body 直接平铺进页 StackPanel，没有折叠外壳，因此构造时就实化。
/// 两种容器按 Order 排在同一列里，生命周期转发共用 <see cref="SettingsSectionLifecycle"/>。
///
/// 页级 Reload / Commit / Validate 只转发给已创建的分区；未创建的分区保留装载值，
/// 不存在「保存时读不到控件」的问题。
///
/// 内容页（阶段 2 M5）用固定页壳：卡片列表自带固定工具栏与内层滚动，页壳不能再套
/// 页级 ScrollViewer，只接住内容并转发页级生命周期；见第二个构造函数。
/// </summary>
internal sealed class SettingsPageHost : UserControl
{
    readonly SettingsSectionContext _context;
    readonly Panel _panel;
    readonly List<ISettingsSectionHost> _sections = new();
    readonly FrameworkElement _legacyContent;
    bool _legacyWrapped;

    public SettingsPageHost(SettingsPageDefinition definition, SettingsSectionContext context,
                            FrameworkElement legacyContent = null)
        : this(definition, context, legacyContent, scrollable: true)
    {
    }

    /// <summary>
    /// 固定页壳（阶段 2 M5，内容页专用）：内容自己管滚动时，页壳不再套
    /// <c>ScrollViewer + StackPanel</c>，而是把可用高度原样交给 legacy 内容。
    ///
    /// 为什么不能沿用可滚动页壳：页级 StackPanel 沿竖直方向以无限高度测量子元素，
    /// 卡片列表 Grid 的星号行会退化成 Auto——整张列表一次性展开、内层 <c>CardScroll</c>
    /// 失去滚动，工具栏也跟着页一起滚走。固定页壳用一层 <see cref="Grid"/> 承接内容，
    /// 让星号行继续拿到有界高度，内容页的滚动 / 工具栏位置才算“行为不变”。
    /// 该模式只接受零分区页：有分区的页仍必须用可滚动页壳按 Order 混排。
    /// </summary>
    public SettingsPageHost(SettingsPageDefinition definition, SettingsSectionContext context,
                            FrameworkElement legacyContent, bool scrollable)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (!scrollable && definition.Sections.Count > 0)
            throw new ArgumentException("固定页壳只用于零分区页；有分区的页必须使用可滚动页壳。", nameof(definition));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _legacyContent = legacyContent;

        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        if (scrollable)
        {
            // 尾部留白可滚动到渐变上方，最后一个设置不再停在半透明遮罩里。
            _panel = new StackPanel { Margin = new Thickness(18, 16, 18, 124) };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                IsDeferredScrollingEnabled = false,
                Content = _panel,
            };
            scroll.SetResourceReference(StyleProperty, "SettingsPageScroll");
            Content = scroll;
        }
        else
        {
            // 单层 Grid：只做高度配平，不加页级边距、不包滚动（边距属于 legacy Grid 自己）。
            _panel = new Grid();
            Content = _panel;
        }

        if (legacyContent is not null) _panel.Children.Add(legacyContent);

        // 分区工厂失败不能把整个设置窗构造拖死：记日志 + 页内占位，其余分区照常创建
        // （与 SettingsSectionHost 的「单分区失败给占位」同一纪律；这里失败在工厂 / 容器层）。
        var failures = new List<FrameworkElement>();
        foreach (Func<SettingsSectionContext, ISettingsSection> factory in definition.Sections)
        {
            ISettingsSection section;
            try
            {
                section = factory(context);
            }
            catch (Exception ex)
            {
                Log.Error($"设置页「{definition.Id}」有分区工厂失败，已跳过", ex);
                // A6-02：页定义不再带标题（导航归 XAML），状态行只说「有一个分区失败」；
                // 具体页 / 分区已由上面的 Log.Error 带 Id 记全，页内还会出现失败占位。
                _context.SetStatus?.Invoke("设置页有一个分区加载失败，详情见日志");
                failures.Add(FailureText("设置分区加载失败，详情见日志"));
                continue;
            }

            if (section is null)
            {
                Log.Warn($"设置页「{definition.Id}」有一个分区工厂返回了 null，已跳过");
                continue;
            }

            try
            {
                // 扁平分区没有 Expander 外壳，body 直接进页；普通分区仍由 SettingsSectionHost 包。
                ISettingsSectionHost host = section.IsFlat
                    ? new SettingsFlatSectionHost(section, context)
                    : new SettingsSectionHost(section, context);
                _sections.Add(host);
                // 展开态要立刻可查：后面的分区（等高线）在 CreateView / 首次 Reload 里就会问
                // 「装饰分区是否展开」，不能等全部建完再登记。
                AttachExpansion(host);
            }
            catch (Exception ex)
            {
                Log.Error($"设置页「{definition.Id}」分区「{section.Id}」容器创建失败，已跳过", ex);
                _context.SetStatus?.Invoke($"设置分区「{section.Title}」加载失败，详情见日志");
                failures.Add(FailureText($"分区「{section.Title}」加载失败，详情见日志"));
            }
        }

        // 稳定排序（LINQ OrderBy 稳定）：相同 Order 时保持目录注册顺序。
        List<ISettingsSectionHost> ordered = _sections.OrderBy(host => host.Section.Order).ToList();
        _sections.Clear();
        _sections.AddRange(ordered);
        ValidateOrder(definition);
        foreach (ISettingsSectionHost host in _sections) _panel.Children.Add((FrameworkElement)host);
        // 失败占位排在模块分区之后：不参与 Order 排序，也不冒充可交互分区。
        foreach (FrameworkElement failure in failures) _panel.Children.Add(failure);

        // legacy 子树的样式只能等挂进窗口后才能解析（构造时还没有父级资源）。
        // 固定页壳的内容是卡片列表 Grid（没有 SectionTitle 分组），不需要自动包裹。
        if (scrollable) Loaded += (sender, e) => EnsureLegacyWrapped();
    }

    /// <summary>页内分区容器（测试 / 宿主定位用；普通与扁平分区按 Order 混排）。</summary>
    internal IReadOnlyList<ISettingsSectionHost> Sections => _sections;

    /// <summary>
    /// 分区 Order 自检（A6-10）：Order 是 12 个分区文件各自写的常量，页壳只做稳定排序。
    /// 重复时后一个会静默退回注册顺序，未声明（≤ 0）时会静默排到页首——两种都不产生编译错误，
    /// 只能在这里一次性告警，日志带页 Id 与冲突分区的 Id / Order。
    ///
    /// 不检查 Order 之间的空档：页目录刻意按 10 的间隔留插槽（见 SettingsSectionCatalog），
    /// 空档是设计而不是缺陷，逐页告警只会淹没真正的问题。
    /// 不抛异常：单个页面的排序问题不能挡住整个设置窗启动。
    /// </summary>
    void ValidateOrder(SettingsPageDefinition definition)
    {
        var byOrder = new Dictionary<int, string>();
        var problems = new List<string>();
        foreach (ISettingsSectionHost host in _sections)
        {
            int order = host.Section.Order;
            if (order <= 0)
            {
                problems.Add($"「{host.Section.Id}」未声明 Order（{order}）");
                continue;
            }

            if (byOrder.TryGetValue(order, out string first))
                problems.Add($"Order {order} 重复：「{first}」与「{host.Section.Id}」");
            else
                byOrder.Add(order, host.Section.Id);
        }

        if (problems.Count > 0)
            Log.Warn($"设置页「{definition.Id}」分区 Order 有重复或未声明：{string.Join("；", problems)}");
    }

    /// <summary>
    /// 页内容面板（测试检查 legacy 与模块的排列顺序）：可滚动页壳是
    /// <see cref="StackPanel"/>，固定页壳是承接高度的 <see cref="Grid"/>。
    /// </summary>
    internal Panel Panel => _panel;

    /// <summary>设置替换后的页级刷新：先重绑上下文，再刷新已创建分区。</summary>
    public void Reload(Settings settings)
    {
        if (settings is null) return;
        _context.Settings = settings;
        _context.Style = settings.Style;
        foreach (ISettingsSectionHost host in _sections) host.Reload(settings);
    }

    /// <summary>保存前提交所有已创建分区的延迟编辑。</summary>
    public void CommitPendingEdits()
    {
        foreach (ISettingsSectionHost host in _sections) host.CommitPendingEdits();
    }

    /// <summary>
    /// 外观令牌变化的页级刷新：只转发给已创建分区，不整页 <see cref="Reload"/>。
    /// 旧实现走 Reload 会把用户尚未失焦的 X/Y、固定宽度输入用旧值覆盖，并重跑显示器枚举
    /// （阶段 2 修复 I-2：外观刷新只允许动外观，不许碰行为输入）。
    /// </summary>
    public void RefreshAppearance(StyleSettings style)
    {
        if (style is not null) _context.Style = style;
        foreach (ISettingsSectionHost host in _sections) host.RefreshAppearance(style);
    }

    /// <summary>保存前校验；返回第一个错误，null = 全部通过。</summary>
    public string Validate(Settings settings)
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            string error = host.Validate(settings);
            if (!string.IsNullOrEmpty(error)) return error;
        }
        return null;
    }

    /// <summary>
    /// 窗口判脏（关闭前提示）：已创建分区里是否还有「回车 / 失焦才提交」的合法输入没进设置树。
    /// 只查实现了 <see cref="ISettingsSectionPendingEdits"/> 的分区；未创建分区没有控件，自然没有草稿。
    /// </summary>
    internal bool HasPendingEdits
    {
        get
        {
            foreach (ISettingsSectionHost host in _sections)
            {
                if (!host.IsBodyCreated) continue;
                if (host.Section is ISettingsSectionPendingEdits pending && pending.HasPendingEdits) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 判脏时把「配色方案」镜像行的当前文本读进探测副本（阶段 2 M4e）。
    /// 只有已创建分区有行；未创建分区保留树里的值，不写任何东西。
    /// </summary>
    internal void ReadColorRows(Settings settings)
    {
        if (settings is null) return;
        foreach (ISettingsSectionHost host in _sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsColorRows rows) rows.ReadColorRows(settings);
        }
    }

    /// <summary>用户手动改外观后清除主题身份（主题分区未创建时天然无事可做）。</summary>
    internal void ClearThemeIdentity()
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsThemeIdentity identity) identity.ClearThemeIdentity();
        }
    }

    /// <summary>防抖重绘主题缩略图（模块事件只标脏，绘制由页级时机统一驱动）。</summary>
    internal void RequestThemePreview()
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsAppearancePreview preview) preview.RequestPreview();
        }
    }

    /// <summary>立即重绘主题缩略图（装载完成 / 换主题后保证第一帧就位）。</summary>
    internal void RenderThemePreview()
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsAppearancePreview preview) preview.RenderPreviewNow();
        }
    }

    /// <summary>隐藏窗口时释放预览缓存（位图 + 离屏 surface）。</summary>
    internal void ReleaseThemePreviewCache()
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsAppearancePreview preview) preview.ReleasePreviewCache();
        }
    }

    /// <summary>
    /// 窗口隐藏时的临时状态释放（S-14）：只转发给实现了
    /// <see cref="ISettingsSectionTransientState"/> 的已创建分区，不清设置值。
    /// </summary>
    internal void ReleaseTransientState()
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsSectionTransientState transient) transient.ReleaseTransientState();
        }
    }

    /// <summary>
    /// 明暗 / 外观令牌变化：同步上下文并让已创建分区轻量刷新。
    ///
    /// 明暗切换不走 <see cref="Reload"/>（那会用磁盘值覆盖未提交输入），但取色器的明暗皮肤
    /// 只在 <see cref="RefreshAppearance"/> 里更新；不转发的话浅色下取色器仍停在暗色模板
    /// （阶段 2 M4c 修复 round 1，M-1）。未创建分区由生命周期自行跳过。
    /// </summary>
    public void UpdateAppearance(bool dark, StyleSettings style)
    {
        _context.Dark = dark;
        if (style is null) return;
        RefreshAppearance(style);
    }

    /// <summary>
    /// 普通分区容器的展开态登记：等高线要像迁移前那样随「装饰」折叠一起收起（阶段 2 M4c
    /// 修复 round 1，I-2）。扁平分区没有外壳，按展开兜底，不登记。
    /// </summary>
    void AttachExpansion(ISettingsSectionHost host)
    {
        if (host is not SettingsSectionHost expander) return;

        string sectionId = host.Section.Id;
        _context.ExpansionHub.Register(sectionId, () => expander.IsExpanded);
        expander.Expanded += (sender, e) => _context.ExpansionHub.Notify(sectionId);
        expander.Collapsed += (sender, e) => _context.ExpansionHub.Notify(sectionId);
    }

    /// <summary>叠层实时锚点转发；只发给已创建且实现 <see cref="ISettingsAnchorSync"/> 的分区。</summary>
    public void SyncAnchor(double x, double y, int monitor)
    {
        foreach (ISettingsSectionHost host in _sections)
        {
            if (host.IsBodyCreated && host.Section is ISettingsAnchorSync sync) sync.SyncAnchor(x, y, monitor);
        }
    }

    /// <summary>后台设备快照到位：只重填已创建分区的下拉选项，不重读用户输入。</summary>
    public void RefreshDeviceOptions()
    {
        foreach (ISettingsSectionHost host in _sections)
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

    /// <summary>工厂 / 容器失败时的页内占位：用户看得到，且与 <see cref="SettingsSectionHost"/> 的占位同文案口径。</summary>
    static TextBlock FailureText(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 8),
    };
}
