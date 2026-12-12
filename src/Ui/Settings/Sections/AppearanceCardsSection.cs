using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 卡片 ====================

/// <summary>
/// 外观 ·「卡片」分区：卡片有效性标记（C20）。
///
/// 原本还挂着「对齐方式」下拉；C3 把它迁到「布局」分区（<see cref="AppearanceLayoutSection"/>）
/// 并改由 <c>Overlay.HorizontalAnchor</c> 表达。这里必须整行删干净：两处同时写对齐会双写，
/// 用户改一处、另一处覆盖，表现为“改了不生效”。
///
/// 写回只走 <see cref="SettingsSectionContext.AppearanceChanged"/>（外观字段：标脏 + 清主题身份 +
/// 重建预览），只碰当前 <c>context.Settings</c>；Reload 回填，未创建分区不提交。
/// </summary>
internal sealed class AppearanceCardsSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    CardToggle _validity;

    /// <summary>正在程序化套值（Reload）：此时 SelectedIndex 变化不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.cards";

    public override string Title => "卡片";

    /// <summary>
    /// 自下而上迁移：接在 legacy 的「配色方案」之后、「文字」（15）之前，与迁移前页面顺序一致。
    /// </summary>
    public override int Order => 12;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // C20：默认开。关闭只隐藏「有效 / 更新于」这类新鲜度文字，加载中与失败原因仍然显示；
        // 状态行保留一行占位，所以卡片高度不会随开关变化。
        _validity = form.AddToggle("有效性标记", true);
        _validity.Click += (sender, e) => WriteValidity();

        Reload(context.Settings);
        return form;
    }

    // ==================== 写回 ====================

    void WriteValidity()
    {
        if (_syncing) return;

        StyleSettings style = _context?.Settings?.Style;
        if (style is null || _validity is null) return;

        style.ShowValidityMark = _validity.IsChecked == true;
        _context.AppearanceChanged?.Invoke();
    }

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _validity is null) return;

        _syncing = true;
        try
        {
            _validity.IsChecked = style.ShowValidityMark;
        }
        finally
        {
            _syncing = false;
        }
    }
}
