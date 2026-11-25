using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 等高线 ====================

/// <summary>
/// 外观 ·「等高线」分区（阶段 2 M4c）：级数、疏密均衡、地形起伏、平滑轮数、最小闭合环。
/// 变化速度仍在「动效」分区的「循环效果 → 等高线变化」下（M4b），这里不重复。
///
/// 几何：五行「滑块 + 数字框（+ px²）」，前四行下边距 6、末行 10，与迁移前
/// <c>ContourOptionsPanel</c> 里的五行一致。迁移前该分组嵌在「装饰」折叠组里（SectionTitle
/// 自动包裹的嵌套 Expander）；迁成分区后靠 <see cref="ISettingsSectionHostMargin"/> 把
/// 嵌套时多出的 8px 内容缩进和组间距补回来：上 -12（抵掉父分组 12px 下间距），
/// 下 24（父分组 12 + 自身 12），保证与「装饰」和后面的「动效」像素位置不变。
///
/// 显隐保持旧 <c>UpdateDecorationUiState</c> 语义：只有「装饰纹样」选「等高线」才显示整段，
/// 否则连同其它纹样密度一起切换。分区自己求值，装饰分区通过页内枢纽通知。
/// </summary>
internal sealed class AppearanceContourSection : SettingsSectionBase, ISettingsSectionVisibility,
                                                   ISettingsSectionHostMargin
{
    SettingsSectionContext _context;

    AppearanceNumberRow _levels;
    AppearanceNumberRow _evening;
    AppearanceNumberRow _relief;
    AppearanceNumberRow _smooth;
    AppearanceNumberRow _minLoop;

    public override string Id => "appearance.contour";

    public override string Title => "等高线";

    /// <summary>接在「装饰」（40）之后、「动效」（60）之前，与迁移前页面顺序一致。</summary>
    public override int Order => 50;

    public bool IsVisible => _context?.Settings?.Style is null
                             || string.Equals(Settings.NormalizeDecoration(_context.Settings.Style.Decoration),
                                              "Contour", StringComparison.OrdinalIgnoreCase);

    public event EventHandler VisibilityChanged;

    /// <summary>
    /// 迁移前「等高线」是「装饰」组里的嵌套 Expander：父组内容整体缩进 8px，
    /// 且自身 12px 下间距之后再叠父组 12px 下间距。换成同级分区后这些外层间距消失，
    /// 这里用外边距补回，页顶 / 中段 / 页底截图才与迁移前逐字节一致。
    /// </summary>
    public Thickness? HostMargin => new Thickness(0, -12, 0, 24);

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _levels = AppearanceNumberRow.Add(
            form, "级数", null, 0, 3, 48, 0, "0",
            (value, notify) => WriteStyle(style => style.ContourLevels = (int)Math.Round(value), notify),
            new Thickness(0, 0, 0, 6));

        _evening = AppearanceNumberRow.Add(
            form, "疏密均衡", null, 0, 0, 1, 0, "0.00",
            (value, notify) => WriteStyle(style => style.ContourEvening = Math.Round(value, 2), notify),
            new Thickness(0, 0, 0, 6));

        _relief = AppearanceNumberRow.Add(
            form, "地形起伏", null, 0, 0.2, 4.0, 0, "0.00",
            (value, notify) => WriteStyle(style => style.ContourRelief = Math.Round(value, 2), notify),
            new Thickness(0, 0, 0, 6));

        _smooth = AppearanceNumberRow.Add(
            form, "平滑轮数", null, 0, 0, 6, 1, "0",
            (value, notify) => WriteStyle(style => style.ContourSmooth = (int)Math.Round(value), notify),
            new Thickness(0, 0, 0, 6));

        _minLoop = AppearanceNumberRow.Add(
            form, "最小闭合环", "px²", 6, 0, 5000, 0, "0",
            (value, notify) => WriteStyle(style => style.ContourMinLoopArea = Math.Round(value), notify),
            new Thickness(0, 0, 0, 10));

        // 「装饰纹样」切换后由页内枢纽广播；本分区只重算自己的可见性。
        SettingsSectionVisibilityHub hub = context.VisibilityHub;
        if (hub is not null) hub.Changed += OnPageVisibilityChanged;

        Reload(context.Settings);
        return form;
    }

    // ==================== 写回 ====================

    void WriteStyle(Action<StyleSettings> write, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        write(style);
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    // ==================== 联动 / 回填 ====================

    void OnPageVisibilityChanged(object sender, EventArgs e) => RaiseVisibilityChanged();

    void RaiseVisibilityChanged() => VisibilityChanged?.Invoke(this, EventArgs.Empty);

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _levels is null) return;

        // AppearanceNumberRow.SetValue 自带程序化标记：只套值，不写树、不标脏。
        _levels.SetValue(style.ContourLevels);
        _evening.SetValue(style.ContourEvening);
        _relief.SetValue(style.ContourRelief);
        _smooth.SetValue(style.ContourSmooth);
        _minLoop.SetValue(style.ContourMinLoopArea);

        RaiseVisibilityChanged();
    }

    public override void CommitPendingEdits()
    {
        _levels?.CommitPendingEdits();
        _evening?.CommitPendingEdits();
        _relief?.CommitPendingEdits();
        _smooth?.CommitPendingEdits();
        _minLoop?.CommitPendingEdits();
    }
}
