using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 配色方案 ====================

/// <summary>
/// 外观 ·「配色方案」分区（阶段 2 M4e）：15 行颜色令牌的统一入口。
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
/// 未创建不提交：行只在 <see cref="CreateView"/> 里创建一次；分区没创建就没有行，
/// 保存时也不会把任何镜像值写回（设置树保持装载时的值）。
/// </summary>
internal sealed class AppearancePaletteSection : SettingsSectionBase, ISettingsColorRows
{
    SettingsSectionContext _context;
    WrapPanel _panel;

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
            "颜色设置可在此统一修改。原位置的颜色项保留，两边同步。", new Thickness(0, 0, 0, 10)));

        _panel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 4),
        };
        root.Children.Add(_panel);

        BuildRows(context);
        return root;
    }

    // ==================== 行 ====================

    /// <summary>
    /// 15 行映射。标题 / 空值语义 / 严格模式 / 提示文案逐字照抄迁移前 <c>BuildColorMirrors</c>：
    /// 标题是注册键，改字会让分区登记找不到行。
    /// </summary>
    void BuildRows(SettingsSectionContext context)
    {
        SettingsColorRegistry registry = context.Colors;
        if (registry is null)
        {
            // 上下文没给注册表（只可能出现在测试桩 / 未来换壳）：给可见提示，不假装有行。
            Log.Warn("配色方案分区缺少颜色注册表，本页不显示颜色行");
            _panel.Children.Add(SettingsSectionControls.HostHint(
                "当前宿主不支持颜色设置", new Thickness(0, 0, 0, 8)));
            return;
        }

        // 顺序与迁移前完全一致（三列 WrapPanel 的换行位置也依赖这个顺序）。
        Add(context, "文字颜色", false, "7 位 #RRGGBB",
            s => s.Style.Foreground, (s, v) => s.Style.Foreground = v, ColorTextMode.StrictRgb);
        Add(context, "背景色", false, "7 位 #RRGGBB，透明度用背景不透明度",
            s => s.Style.Background, (s, v) => s.Style.Background = v, ColorTextMode.StrictRgb);
        Add(context, "强调色", false, "#RRGGBB / #AARRGGBB；选中态、主按钮与强调元素",
            s => s.Style.Accent, (s, v) => s.Style.Accent = v);
        Add(context, "危险色", false, "#RRGGBB / #AARRGGBB；错误文字与危险按钮",
            s => s.Style.Danger, (s, v) => s.Style.Danger = v);
        Add(context, "成功色", true, "空 = 沿用强调色",
            s => s.Style.Success, (s, v) => s.Style.Success = v);
        Add(context, "警告色", true, "空 = 前景色 90%",
            s => s.Style.Warning, (s, v) => s.Style.Warning = v);
        Add(context, "进度条颜色", true, "空 = 跟随强调色",
            s => s.Style.Progress, (s, v) => s.Style.Progress = v);
        Add(context, "弱化色", true, "空 = 前景色 45%",
            s => s.Style.Muted, (s, v) => s.Style.Muted = v);
        Add(context, "边框色", true, "空 = 前景色 10%",
            s => s.Style.Border, (s, v) => s.Style.Border = v);
        Add(context, "面板色", true, "空 = 前景色 4.5%",
            s => s.Style.Panel, (s, v) => s.Style.Panel = v);
        Add(context, "滚动条", true, "空 = 前景色 18%",
            s => s.Style.Scrollbar, (s, v) => s.Style.Scrollbar = v);
        Add(context, "滚动条悬停", true, "空 = 前景色 40%",
            s => s.Style.ScrollbarHot, (s, v) => s.Style.ScrollbarHot = v);
        Add(context, "描边颜色", true, "空 = 不描边",
            s => s.Style.OutlineColor, (s, v) => s.Style.OutlineColor = v);
        Add(context, "边缘条颜色", true, "空 = 跟随强调色",
            s => s.Style.EdgeBarColor, (s, v) => s.Style.EdgeBarColor = v);
        // 预览底色不在 Style 上；行没有 Style 读写委托，靠主题分区登记的原控件同步。
        // 如果宿主没有主题分区（理论上不会），行仍可通过委托写 Behavior。
        Add(context, "预览底色", false, "设置窗主题缩略图的衬底色",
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

    /// <summary>建一行并加进 WrapPanel；读写委托与回调原样交给注册表。</summary>
    void Add(SettingsSectionContext context, string label, bool allowEmpty, string hint,
             System.Func<Settings, string> read, System.Action<Settings, string> write,
             ColorTextMode mode = ColorTextMode.Flexible, System.Action<string> changed = null)
    {
        SettingsColorRegistry.Field field = context.Colors.AddRow(
            label, allowEmpty, hint, read, write,
            changed ?? (_ => context.AppearanceChanged?.Invoke()), mode);
        _panel.Children.Add(field.Row);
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
        _context.Colors.SetEmptyPreview("进度条颜色", tokens.Progress);
    }
}
