using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// UiKit 侧的动效闸门与时长令牌（C15 / motion-audit §5）。
///
/// UiKit 不能引用宿主（Contracts / 宿主动效状态），所以沿用
/// <see cref="CliCaretLayer.MotionAllowed"/> 已经跑通的范式：宿主启动时把
/// 「卡片动效是否可用」注入进来，UiKit 只读。未注入时退回系统「显示动画」，
/// 保证宿主之外的离屏使用（测试、示例）也有确定行为。
///
/// 只有一个开关来源：宿主的 <c>CardMotion.Enabled</c>。它已经把
/// 「减少动效 / 动效档位=无 / 截图与自检静音」全部折进去了，
/// 因此这里不再新增第二套全局布尔（AGENTS §12）。
/// </summary>
internal static class UiKitMotion
{
    /// <summary>悬停 / 按下换色时长：与设置窗导航悬停同档（SettingsMotion.NavMs），全站统一一个数。</summary>
    internal const int FastMs = 140;

    /// <summary>数值（进度条 / 圆环）过渡时长；设计令牌「状态记号 200ms」。</summary>
    internal const int MeterMs = 200;

    /// <summary>弹窗入场位移 6px：小于卡片 8px，弹窗面积小，位移只需提示方向。</summary>
    internal const double RevealOffset = 6;

    /// <summary>弹窗入场时长，与设置窗 Reveal 同档。</summary>
    internal const int RevealMs = 120;

    /// <summary>宿主注入的开关；默认读系统「显示动画」，与 WPF 自身的降级口径一致。</summary>
    internal static Func<bool> Allowed { get; set; } = () => SystemParameters.ClientAreaAnimation;

    /// <summary>本次是否可以播动效。每次现算，不缓存：开关是 UI 线程随时改的。</summary>
    internal static bool Play => Allowed();

    /// <summary>
    /// 共享缓动：三次 EaseOut。与 SettingsMotion 同曲线，避免同一界面出现两种收尾手感。
    /// 已 Freeze，可被多个动画并发引用。
    /// </summary>
    internal static IEasingFunction Ease { get; } = CreateEase();

    static IEasingFunction CreateEase()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }
}
