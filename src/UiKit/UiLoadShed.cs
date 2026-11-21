using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 前台模式的降载档位（2.53.0 批次 D）。
///
/// 三档而不是两档，是因为「设置窗开着」和「本卡片被设置窗盖住」对帧预算的含义完全不同：
/// 露在外面的卡片必须继续动（用户看得见，冻结会被当成新 bug），被盖住的卡片则可以一格都不画。
/// </summary>
public enum UiLoadShedLevel
{
    /// <summary>没有前台界面占用 UI 线程：全速运行。</summary>
    None = 0,

    /// <summary>有前台界面（设置窗 / 命令行 / 弹窗），但本元素仍露在它外面：降频，不冻结。</summary>
    Foreground = 1,

    /// <summary>本元素已被前台窗口完全盖住：这一帧可以什么都不做。</summary>
    Occluded = 2
}

/// <summary>
/// 屏幕矩形（物理像素，左上右下），用于「卡片是否被前台窗口完全盖住」的判定。
///
/// 为什么不用 <see cref="System.Windows.Rect"/>：<c>Rect.Empty</c> 是无穷大的特殊值，
/// 而这里的「空」只表示宽或高不为正；用自己的一层语义更不容易在边界上判错。
/// 坐标统一取物理像素（<c>GetWindowRect</c> / <c>PointToScreen</c> 的口径一致），
/// 避免多显示器不同 DPI 下按 DIP 比较时出现跨屏错位。
/// </summary>
public readonly record struct ScreenRect(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;

    public double Height => Bottom - Top;

    /// <summary>宽或高不为正：空矩形永远不可能遮住任何东西。</summary>
    public bool IsEmpty => !(Width > 0) || !(Height > 0);

    /// <summary><paramref name="other"/> 是否完全落在本矩形内（贴边也算遮住）。</summary>
    public bool Contains(ScreenRect other) =>
        !other.IsEmpty &&
        other.Left >= Left && other.Top >= Top &&
        other.Right <= Right && other.Bottom <= Bottom;

    public override string ToString() => $"({Left:0.#},{Top:0.#})-({Right:0.#},{Bottom:0.#})";
}

/// <summary>
/// 全局 UI 帧预算闸门：把「哪些前台界面正在占用 UI 线程」和「哪些卡片被它完全盖住」
/// 统一成一份状态，让所有每帧消费者按同一口径降载（2.52.0 引入，2.53.0 批次 D 扩展）。
///
/// 为什么需要：设置窗是 1120×820 的逐像素 alpha 分层窗，它自己每次滚动 / 悬停 / 切页
/// 都要整窗重新合成；同一时刻后台还有玻璃取样泵、音频可视化（<c>CompositionTarget.Rendering</c>）、
/// 粒子层（Render 优先级定时器）、等高线（33ms）、渲染调度（120ms）在抢同一个 UI 线程。
/// 叠加起来就是用户看到的掉帧。这些动画大多在设置窗后面不可见，属于纯浪费的帧预算。
///
/// 为什么用「原因集合」而不是计数：调用方是 <c>IsVisibleChanged</c> 这类可能重复触发的事件，
/// 用计数一旦多进一次就再也回不到 0（泵会永久停在降载档）。按原因去重后重复 Enter 无副作用，
/// 谁的原因谁负责退出。遮挡矩形也按原因登记：原因退出时一起丢掉，不可能留下「幽灵遮挡」。
///
/// 线程约定：Enter / Exit / SetOccluder / ClearOccluder 只在 UI 线程调用（都是窗口可见性、
/// 移动这类 UI 事件的直接后果）；<see cref="Active"/> / <see cref="LevelFor"/> 允许在 UI 线程
/// 的任何 tick 里读，内部加锁，将来被采样线程读也不会撕裂状态。
/// </summary>
public static class UiLoadShed
{
    static readonly object Sync = new();
    static readonly HashSet<string> Reasons = new(StringComparer.Ordinal);

    /// <summary>按原因登记的遮挡矩形；只有「正在前台」的原因才允许留在这里。</summary>
    static readonly Dictionary<string, ScreenRect> Occluders = new(StringComparer.Ordinal);

    /// <summary>
    /// 遮挡矩形属于哪个前台窗口。用于豁免「前台窗口内部的元素」：
    /// 设置窗里的主题预览 <c>OverlaySurface</c> 自己就落在设置窗矩形内，
    /// 若不做这个豁免，用户正在看的预览会被判成"被遮住"而冻住——那是明确的功能倒退。
    /// </summary>
    static readonly Dictionary<string, Window> OccluderOwners = new(StringComparer.Ordinal);

    /// <summary>
    /// 量不到元素矩形时按「没被遮住」继续：宁可多画一帧，也不要错误冻结卡片。
    /// 这是降级路径，必须能在日志里看见（AGENTS §5），但它在每帧路径上，所以按 30 秒节流。
    /// </summary>
    static readonly LogThrottle BoundsFailure = new("降载遮挡判定", 30000);

    /// <summary>当前是否有界面在要求降载（前台模式）。</summary>
    public static bool Active
    {
        get
        {
            lock (Sync) return Reasons.Count > 0;
        }
    }

    /// <summary>正在要求降载的原因个数。</summary>
    public static int ReasonCount
    {
        get
        {
            lock (Sync) return Reasons.Count;
        }
    }

    /// <summary>正在要求降载的原因（逗号分隔，仅用于日志 / 排查）。</summary>
    public static string Current
    {
        get
        {
            lock (Sync) return JoinReasons();
        }
    }

    /// <summary>原因集合的快照（顺序不保证）；只给诊断 / 单测用，别在热路径里反复取。</summary>
    public static IReadOnlyList<string> ReasonsSnapshot()
    {
        lock (Sync) return new List<string>(Reasons);
    }

    /// <summary>这个原因当前是否已经登记（用于确认 Enter / Exit 是否配对）。</summary>
    public static bool IsRaised(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return false;
        lock (Sync) return Reasons.Contains(reason);
    }

    /// <summary>请求降载；同一原因重复调用无副作用。只在 UI 线程调用。</summary>
    public static void Enter(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return;

        string message;
        lock (Sync)
        {
            // 已经在集合里就什么都不做，也不打日志：设置窗一次开合会触发多次 IsVisibleChanged，
            // 每条都记会把日志淹掉，而重复 Enter 本来就不改变任何泵的行为。
            if (!Reasons.Add(reason)) return;
            message = $"UI 降载 +{reason}（原因：{JoinReasons()}）";
        }

        // 用 Info 而不是 Debug：日志文件里 DEBUG 一条都不写（默认最小等级就是 Info），
        // 降载属于「行为变化」，必须能在默认日志里看见，否则现场排查根本不知道泵被降频了。
        Log.Info(message);
    }

    /// <summary>释放自己那份降载请求；没有登记过时静默忽略。只在 UI 线程调用。</summary>
    public static void Exit(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return;

        string message;
        lock (Sync)
        {
            bool removed = Reasons.Remove(reason);
            // 遮挡矩形必须在原因退出时一起丢掉：否则设置窗关掉之后，那块「幽灵矩形」
            // 还会把卡片判成被遮住，动画看起来"死"了，而日志里降载已经结束。
            Occluders.Remove(reason);
            OccluderOwners.Remove(reason);
            if (!removed) return;

            message = Reasons.Count == 0
                ? $"UI 降载 -{reason}（没有前台界面了，后台泵按错峰恢复）"
                : $"UI 降载 -{reason}（仍在前台：{JoinReasons()}）";
        }

        Log.Info(message);
    }

    /// <summary>
    /// 登记某个前台原因的屏幕矩形（物理像素）。多条原因各登记一份，
    /// 判定时「任一矩形完全盖住卡片」即算被遮住（保守：不做多矩形联合求覆盖）。
    ///
    /// 只接受已经 <see cref="Enter"/> 过的原因：遮挡矩形必须挂在「正在前台」的原因上，
    /// 否则一个没配对的 SetOccluder 会变成永久幽灵矩形，把卡片永远判成被遮住。
    ///
    /// <paramref name="owner"/> 是这个矩形对应的前台窗口；该窗口内部的元素永远不算被遮住
    /// （设置窗里的主题 / 音频预览就在自己窗口里）。
    /// </summary>
    public static void SetOccluder(string reason, ScreenRect bounds, Window owner = null)
    {
        if (string.IsNullOrWhiteSpace(reason) || bounds.IsEmpty) return;
        lock (Sync)
        {
            if (!Reasons.Contains(reason)) return;
            Occluders[reason] = bounds;
            if (owner is null) OccluderOwners.Remove(reason);
            else OccluderOwners[reason] = owner;
        }
    }

    /// <summary>撤销某个原因的遮挡矩形；原因不存在时静默忽略。</summary>
    public static void ClearOccluder(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return;
        lock (Sync)
        {
            Occluders.Remove(reason);
            OccluderOwners.Remove(reason);
        }
    }

    /// <summary>当前登记的遮挡矩形（多原因取并集）；没有时返回空矩形。诊断 / 单测用。</summary>
    public static ScreenRect OccluderBounds
    {
        get
        {
            lock (Sync)
            {
                if (Occluders.Count == 0) return default;

                double left = double.MaxValue, top = double.MaxValue;
                double right = double.MinValue, bottom = double.MinValue;
                foreach (KeyValuePair<string, ScreenRect> pair in Occluders)
                {
                    ScreenRect rect = pair.Value;
                    if (rect.Left < left) left = rect.Left;
                    if (rect.Top < top) top = rect.Top;
                    if (rect.Right > right) right = rect.Right;
                    if (rect.Bottom > bottom) bottom = rect.Bottom;
                }
                return new ScreenRect(left, top, right, bottom);
            }
        }
    }

    /// <summary>给定屏幕矩形是否被某个已登记的前台窗口完全盖住。</summary>
    public static bool IsOccluded(ScreenRect bounds)
    {
        if (bounds.IsEmpty) return false;

        lock (Sync)
        {
            // 没有前台原因时任何遮挡都无效：宁可全速运行，也不要停在错误的低频档。
            if (Reasons.Count == 0) return false;
            foreach (KeyValuePair<string, ScreenRect> pair in Occluders)
            {
                if (pair.Value.Contains(bounds)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 这个元素此刻该按哪一档跑。每帧消费者只要问这一句，不需要自己拼遮挡判断。
    /// </summary>
    public static UiLoadShedLevel LevelFor(FrameworkElement element)
    {
        if (!Active) return UiLoadShedLevel.None;

        // 元素本身就在前台窗口里（设置窗里的主题预览 / 音频预览）：它没被遮住，
        // 而且正是用户此刻在看的画面 —— 必须全速，连降频都不做。
        if (IsInsideForegroundWindow(element)) return UiLoadShedLevel.None;

        // 量不到矩形（离屏截图 / 尚未挂载 / 正在拆视觉树）时按"露在外面"处理：
        // 降频总比错误冻结安全。
        return TryGetScreenBounds(element, out ScreenRect bounds) && IsOccluded(bounds)
            ? UiLoadShedLevel.Occluded
            : UiLoadShedLevel.Foreground;
    }

    /// <summary>这个元素是否已被前台窗口完全盖住（未降载 / 就在前台窗口内部时恒为 false）。</summary>
    public static bool IsOccluded(FrameworkElement element) =>
        Active &&
        !IsInsideForegroundWindow(element) &&
        TryGetScreenBounds(element, out ScreenRect bounds) &&
        IsOccluded(bounds);

    /// <summary>
    /// 元素是否位于某个已登记的「前台窗口」内部。这类元素不但没被遮住，
    /// 还是用户正在交互的画面，任何降载都不该作用到它身上。
    /// </summary>
    static bool IsInsideForegroundWindow(FrameworkElement element)
    {
        if (element is null) return false;

        Window window = Window.GetWindow(element);
        if (window is null) return false;

        lock (Sync)
        {
            foreach (KeyValuePair<string, Window> pair in OccluderOwners)
            {
                if (ReferenceEquals(pair.Value, window)) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 元素当前的屏幕矩形（物理像素）。没上屏、尺寸为零、视觉树正在拆时返回 false，
    /// 调用方按「没被遮住」处理。口径与 <c>GlassFeed</c> / <c>GlassBackdrop</c> 一致：
    /// <c>PointToScreen</c> 给物理像素，尺寸另乘 DPI 缩放。
    /// </summary>
    public static bool TryGetScreenBounds(FrameworkElement element, out ScreenRect bounds)
    {
        bounds = default;
        if (element is null || element.ActualWidth < 1 || element.ActualHeight < 1) return false;

        // 没有 PresentationSource = 没挂在任何窗口上（离屏 RTB、截图、构造期）。
        // 这时 PointToScreen 没有意义，直接按"没被遮住"返回，不要走到异常路径上。
        if (PresentationSource.FromVisual(element) is null) return false;

        try
        {
            Point origin = element.PointToScreen(new Point(0, 0));
            DpiScale dpi = VisualTreeHelper.GetDpi(element);
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

            bounds = new ScreenRect(
                origin.X,
                origin.Y,
                origin.X + element.ActualWidth * scaleX,
                origin.Y + element.ActualHeight * scaleY);
            return !bounds.IsEmpty;
        }
        catch (InvalidOperationException ex)
        {
            // 视觉树正在拆 / 窗口正在销毁：本帧不判遮挡，按"露在外面"继续。
            // 这是降级不是失败，但必须留痕，否则"某张卡为什么不降载"没法排查。
            BoundsFailure.Failure($"量不到元素矩形（按未遮挡继续）: {ex.Message}");
            return false;
        }
    }

    static string JoinReasons()
    {
        if (Reasons.Count == 0) return "";
        var names = new string[Reasons.Count];
        Reasons.CopyTo(names);
        return string.Join(",", names);
    }
}
