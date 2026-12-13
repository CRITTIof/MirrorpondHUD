using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 配色方案 ====================

/// <summary>
/// 外观 ·「配色方案」分区（阶段 2 M4e；J2 C13 起按使用频率分组）：15 行颜色令牌的统一入口。
///
/// 迁移前这一组由窗口在 <c>BuildColorMirrors</c> 里手工创建并分散到 <c>SettingsWindow.Load.cs</c>；
/// 迁成模块后，行本身归配色方案分区，与原位置取色器的双向同步归
/// <see cref="SettingsColorRegistry"/>（挂在 <see cref="SettingsSectionContext.Colors"/>）。
/// 分区只负责摆行、回填、提交、判脏回收与皮肤，不再认识窗口字段。
///
/// 15 行与设置树一一对应：文字 / 背景 / 强调 / 危险 / 成功 / 警告 / 进度 / 弱化 / 边框 / 面板 /
/// 滚动条 / 滚动条悬停 / 描边 / 边缘条 / 预览底色。其中文字 / 背景 / 成功 / 警告 / 进度 / 描边 /
/// 边缘条 / 预览底色共 8 行在其它分区有原位置取色器，行只做视图；强调 / 危险 / 弱化 / 边框 /
/// 面板 / 滚动条 / 滚动条悬停原本没有 UI，行是唯一入口（直接读写 Style）。
/// 预览底色存在 <c>Behavior.SettingsPreviewBg</c>（不是 Style），由主题分区的取色器提供原控件。
///
/// C13 分组：把同一批行按使用频率拆成「常用」7 行与「高级」8 行两段，每段自带标题与
/// 「说明」按钮（展开本段说明并滚到它）。分组只改**摆放**：行仍由
/// <see cref="SettingsColorRegistry"/> 创建一次，登记键是设置字段路径（标题只用于显示），不新增第二套颜色控件，
/// 也不改读写委托——所以颜色同步、判脏回收与外观包皮肤都沿用原路径。
///
/// 未创建不提交：行只在 <see cref="CreateView"/> 里创建一次；分区没创建就没有行，
/// 保存时也不会把任何镜像值写回（设置树保持装载时的值）。
/// </summary>
internal sealed class AppearancePaletteSection : SettingsSectionBase, ISettingsColorRows
{
    /// <summary>「常用」段说明：日常只需要前 7 行，改这里就能换整窗基调。</summary>
    const string CommonNote =
        "文字与底板定基调；强调色驱动选中态、主按钮与进度条；成功 / 警告 / 危险只用于状态提示。日常改这 7 行就够。";

    /// <summary>「高级」段说明：多用于逐项微调皮肤，留空即按前景色派生。</summary>
    const string AdvancedNote =
        "逐项微调皮肤：弱化色、边框色与面板色决定层级，滚动条 / 描边 / 边缘条定细节。留空 = 按前景色派生，改前先确认常用色。";

    SettingsSectionContext _context;
    WrapPanel _commonPanel;
    WrapPanel _advancedPanel;
    StackPanel _commonNote;
    StackPanel _advancedNote;
    Button _commonToggle;
    Button _advancedToggle;

    public override string Id => "appearance.palette";

    public override string Title => "配色方案";

    /// <summary>
    /// 页面顺序：紧跟「主题」（10）之后、「卡片」（12）之前，与迁移前 SectionTitle 顺序一致。
    /// </summary>
    public override int Order => 11;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;

        var root = new StackPanel { Orientation = Orientation.Vertical };
        root.Children.Add(SettingsSectionControls.HostHint(
            "与各分区内的颜色项同步。", new Thickness(0, 0, 0, 10)));

        _commonPanel = NewPanel();
        _advancedPanel = NewPanel();

        // 组标题行 →（折叠的）说明块 → 行；说明块默认收起，点标题右侧按钮才展开，
        // 这样默认高度只比迁移前多两条组标题，不会把 15 行推得太远。
        // 标题行还有一个「关于」：真跳到关于页并按关键词定位说明（J2 C13），
        // 不再是「就地展开一段字」的假跳转；原地说明保留，只是不再是唯一出口。
        _commonNote = BuildNote(CommonNote);
        root.Children.Add(BuildGroupHeader("常用",
            () => ToggleNote(_commonNote, _commonToggle), CreateAboutJump("配色"),
            new Thickness(0, 0, 0, 8), out _commonToggle));
        root.Children.Add(_commonNote);
        root.Children.Add(_commonPanel);

        _advancedNote = BuildNote(AdvancedNote);
        root.Children.Add(BuildGroupHeader("高级",
            () => ToggleNote(_advancedNote, _advancedToggle), CreateAboutJump("高级配色"),
            new Thickness(0, 16, 0, 8), out _advancedToggle));
        root.Children.Add(_advancedNote);
        root.Children.Add(_advancedPanel);

        BuildRows(context);
        return root;
    }

    // ==================== 行 ====================

    /// <summary>
    /// 15 行映射。标题 / 空值语义 / 严格模式 / 提示文案逐字照抄迁移前 <c>BuildColorMirrors</c>。
    /// A6-12：标题只用于显示，登记键改成设置字段路径（<c>Style.Foreground</c> 等）；
    /// 这样调整文案不会让分区登记的原控件静默接不上镜像行。
    ///
    /// 调用顺序仍是迁移前的固定顺序，只是把前 7 行路由到「常用」、后 8 行路由到「高级」；
    /// 行在注册表里的插入顺序因此保持不变（<see cref="SettingsColorRegistry.Reload"/> /
    /// <c>ReadInto</c> 的遍历口径不受分组影响）。
    /// </summary>
    void BuildRows(SettingsSectionContext context)
    {
        SettingsColorRegistry registry = context.Colors;
        if (registry is null)
        {
            // 上下文没给注册表（只可能出现在测试桩 / 未来换壳）：给可见提示，不假装有行。
            Log.Warn("配色方案分区缺少颜色注册表，本页不显示颜色行");
            _commonPanel.Children.Add(SettingsSectionControls.HostHint(
                "当前宿主不支持颜色设置", new Thickness(0, 0, 0, 8)));
            return;
        }

        // ---- 常用：定基调的 7 行 ----
        Add(context, _commonPanel, "Style.Foreground", "文字颜色", false, "7 位 #RRGGBB",
            s => s.Style.Foreground, (s, v) => s.Style.Foreground = v, ColorTextMode.StrictRgb);
        Add(context, _commonPanel, "Style.Background", "背景色", false, "7 位 #RRGGBB，透明度用背景不透明度",
            s => s.Style.Background, (s, v) => s.Style.Background = v, ColorTextMode.StrictRgb);
        Add(context, _commonPanel, "Style.Accent", "强调色", false, "#RRGGBB / #AARRGGBB；选中态、主按钮与强调元素",
            s => s.Style.Accent, (s, v) => s.Style.Accent = v);
        Add(context, _commonPanel, "Style.Danger", "危险色", false, "#RRGGBB / #AARRGGBB；错误文字与危险按钮",
            s => s.Style.Danger, (s, v) => s.Style.Danger = v);
        Add(context, _commonPanel, "Style.Success", "成功色", true, "空 = 沿用强调色",
            s => s.Style.Success, (s, v) => s.Style.Success = v);
        Add(context, _commonPanel, "Style.Warning", "警告色", true, "空 = 前景色 90%",
            s => s.Style.Warning, (s, v) => s.Style.Warning = v);
        Add(context, _commonPanel, "Style.Progress", "进度色", true, "空 = 跟随强调色",
            s => s.Style.Progress, (s, v) => s.Style.Progress = v);

        // ---- 高级：逐项微调的 8 行 ----
        Add(context, _advancedPanel, "Style.Muted", "弱化色", true, "空 = 前景色 45%",
            s => s.Style.Muted, (s, v) => s.Style.Muted = v);
        Add(context, _advancedPanel, "Style.Border", "边框色", true, "空 = 前景色 10%",
            s => s.Style.Border, (s, v) => s.Style.Border = v);
        Add(context, _advancedPanel, "Style.Panel", "面板色", true, "空 = 前景色 4.5%",
            s => s.Style.Panel, (s, v) => s.Style.Panel = v);
        Add(context, _advancedPanel, "Style.Scrollbar", "滚动条", true, "空 = 前景色 18%",
            s => s.Style.Scrollbar, (s, v) => s.Style.Scrollbar = v);
        Add(context, _advancedPanel, "Style.ScrollbarHot", "悬停色", true, "空 = 前景色 40%",
            s => s.Style.ScrollbarHot, (s, v) => s.Style.ScrollbarHot = v);
        Add(context, _advancedPanel, "Style.OutlineColor", "描边颜色", true, "空 = 不描边",
            s => s.Style.OutlineColor, (s, v) => s.Style.OutlineColor = v);
        Add(context, _advancedPanel, "Style.EdgeBarColor", "边缘色", true, "空 = 跟随强调色",
            s => s.Style.EdgeBarColor, (s, v) => s.Style.EdgeBarColor = v);
        // 预览底色不在 Style 上；行没有 Style 读写委托，靠主题分区登记的原控件同步。
        // 如果宿主没有主题分区（理论上不会），行仍可通过委托写 Behavior。
        Add(context, _advancedPanel, "Behavior.SettingsPreviewBg", "预览底色", false, "设置窗主题缩略图的衬底色",
            s => s.Behavior?.SettingsPreviewBg,
            (s, v) =>
            {
                if (s.Behavior is not null) s.Behavior.SettingsPreviewBg = v;
            },
            ColorTextMode.StrictRgb,
            // 预览底色改的是设置页资源，不走「标脏 + 清主题身份 + 重画缩略图」，
            // 仍按迁移前的 250ms 防抖只重写 PreviewBg 一个资源键。
            changed: context.PreviewBackgroundChanged);

        registry.ApplySkin(context.Dark, context.Settings?.Style);
        Reload(context.Settings);
        ApplyDerivedColorPreviews();
    }

    /// <summary>
    /// 建一行并加进指定分组的面板；<paramref name="key"/> 是稳定登记键（设置字段路径），
    /// <paramref name="label"/> 只用于显示。读写委托与回调原样交给注册表。
    /// </summary>
    void Add(SettingsSectionContext context, WrapPanel panel, string key, string label, bool allowEmpty, string hint,
             Func<Settings, string> read, Action<Settings, string> write,
             ColorTextMode mode = ColorTextMode.Flexible, Action<string> changed = null)
    {
        SettingsColorRegistry.Field field = context.Colors.AddRow(
            label, allowEmpty, hint, read, write,
            changed ?? (_ => context.AppearanceChanged?.Invoke()), mode, key);
        // 同一键复用的已有行可能已经挂在别的面板上：直接 Add 会把它从原面板搬走。
        if (!panel.Children.Contains(field.Row)) panel.Children.Add(field.Row);
    }

    // ==================== 分组外壳 ====================

    static WrapPanel NewPanel() => new()
    {
        Orientation = Orientation.Horizontal,
        Margin = new Thickness(0, 0, 0, 4),
    };

    /// <summary>
    /// 组标题 + 「关于」+「说明」。标题复用宿主 <c>SectionTitle</c> 资源（12px 半粗次级色），
    /// 不新增 UiKit 类型，也不新增 <c>Settings*</c> 样式 key——组标题不是被外观包替换的控件，
    /// 加 key 反而要同步五处 + 测试。
    ///
    /// 两个按钮语义不同：<paramref name="openAbout"/> 由宿主切到「关于」页并预填搜索（跨页），
    /// <paramref name="reveal"/> 只展开本页这一段说明（原地）。宿主没给导航回调时
    /// 「关于」置灰并说明原因，绝不假装点得动。
    /// </summary>
    static StackPanel BuildGroupHeader(string title, Action reveal, Action openAbout,
                                       Thickness margin, out Button toggle)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = margin };

        var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
        if (label.TryFindResource("SectionTitle") is Style titleStyle)
        {
            label.Style = titleStyle;
            // 样式自带 0,14,0,6 上间距；组间距由本行 Margin 决定，这里清零。
            label.Margin = new Thickness(0);
        }
        else
        {
            // 资源缺失（测试环境没有 Application）按同一口径兜底，不静默变成默认大字。
            label.FontSize = 12;
            label.FontWeight = FontWeights.SemiBold;
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        }

        toggle = new Button
        {
            Content = "说明",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(8, 1, 8, 1),
        };
        toggle.Click += (sender, e) => reveal();

        var about = new Button
        {
            Content = "关于",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(8, 1, 8, 1),
        };
        about.ToolTip = "切到「关于」页，展开并定位配色说明";
        if (openAbout is null)
        {
            about.IsEnabled = false;
            about.ToolTip = "当前宿主不支持跨页跳转";
        }
        else
        {
            about.Click += (sender, e) => openAbout();
        }

        row.Children.Add(label);
        row.Children.Add(about);
        row.Children.Add(toggle);
        return row;
    }

    /// <summary>
    /// 生成「关于」的点击动作；本分区不知道自己是不是当前页，也不直接切 Tabs——
    /// 切页归宿主（<see cref="SettingsSectionContext.OpenAboutTopic"/>），本分区只交关键词。
    /// </summary>
    Action CreateAboutJump(string query)
    {
        Action<string> open = _context?.OpenAboutTopic;
        return open is null ? null : () => open(query);
    }

    static StackPanel BuildNote(string text)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 0, 10),
            Visibility = Visibility.Collapsed,
        };

        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        // 与旧页行内说明同口径：12 号 + 次级前景，不抢颜色行的视觉重量。
        block.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        panel.Children.Add(block);
        return panel;
    }

    /// <summary>
    /// 展开 / 收起本段说明。展开后滚到说明块：说明块刚刚由折叠转可见，还没参与布局，
    /// 所以排到 <see cref="DispatcherPriority.Loaded"/> 再 <c>BringIntoView</c>，
    /// 用户看到的是展开后的位置，而不是旧位置。
    /// </summary>
    static void ToggleNote(StackPanel note, Button toggle)
    {
        if (note is null || toggle is null) return;

        bool show = note.Visibility != Visibility.Visible;
        note.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        toggle.Content = show ? "收起" : "说明";

        if (show)
            note.Dispatcher.BeginInvoke(new Action(() => note.BringIntoView()), DispatcherPriority.Loaded);
    }

    // ==================== 生命周期 ====================

    public override void Reload(Settings settings)
    {
        SettingsColorRegistry registry = _context?.Colors;
        if (registry is null || settings is null) return;

        registry.Settings = settings;
        registry.Reload(settings);
        ApplyDerivedColorPreviews();
    }

    public override void RefreshAppearance(StyleSettings style)
    {
        if (_context?.Colors is null || style is null) return;

        _context.Colors.ApplySkin(_context.Dark, style);
        ApplyDerivedColorPreviews();
    }

    public override void CommitPendingEdits() => _context?.Colors?.CommitPendingEdits();

    /// <summary>
    /// 窗口判脏时把 15 行的当前文本（含还没失焦的输入）读进探测副本（阶段 2 M4e 修复 round 1）。
    /// 只回收没有原控件的行：有原控件的颜色仍以原控件为准，与迁移前 <c>ReadColorFields</c> 一致。
    /// 分区未创建时没有 _context / 行，天然什么都不写。
    /// </summary>
    public void ReadColorRows(Settings settings) => _context?.Colors?.ReadInto(settings);

    /// <summary>
    /// 状态色允许留空表示「沿用派生值」，空值预览必须走 ThemeResolver，不能直接解析空串
    /// （那会显示成白色，与卡片实际颜色不符）。迁移前由窗口 <c>UpdateSwatches</c> 逐行刷；
    /// 现在归分区自己算，页宿主的外观刷新会转发到这里。
    /// </summary>
    void ApplyDerivedColorPreviews()
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null || _context?.Colors is null) return;

        ThemeTokens tokens = ThemeResolver.Resolve(style);
        _context.Colors.SetEmptyPreview("成功色", tokens.Success);
        _context.Colors.SetEmptyPreview("警告色", tokens.Warning);
        _context.Colors.SetEmptyPreview("进度色", tokens.Progress);
    }
}
