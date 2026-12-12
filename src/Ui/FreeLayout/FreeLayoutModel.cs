using System;
using System.Collections.Generic;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// C6.2 自由布局纯函数层：坐标系换算、屏归属、网格度量、吸附、间距校验、回收可见性、拖动采样。
///
/// 为什么全部是无状态静态函数：这些规则是数据模型（设计 §7），必须能在没有 WPF 窗口、没有
/// 真实显示器的单测里逐条验证；窗口 / 协调器只负责取参数、写字段、调 SetWindowPos。
/// 坐标口径见设计 D1：位置是虚拟桌面**物理像素**、卡片本体（不含投影留白）左上角，允许负值。
/// </summary>
internal static class FreeLayoutModel
{
    /// <summary>C6.2 卡片尺寸下限 / 上限（DIP），与 CardSettings 覆盖值同一口径。</summary>
    internal const double MinWidthDip = 120;
    internal const double MinHeightDip = 40;
    internal const double MaxWidthDip = 4000;
    internal const double MaxHeightDip = 4000;

    /// <summary>回收阈值：可见面积占比低于 8% 或可见宽 / 高不足 16px 就回收（设计 §5.3）。</summary>
    internal const double ReclaimVisibleRatio = 0.08;
    internal const int ReclaimMinPixels = 16;

    /// <summary>播种 / 新卡默认落点相对工作区左上角的内缩（DIP）。</summary>
    internal const double SeedInsetDip = 16;

    /// <summary>屏解析结果：归属屏 + 该屏 DPI 下的本体物理尺寸。</summary>
    internal readonly struct ResolvedCard
    {
        internal readonly ScreenInfo Screen;
        internal readonly int BodyWidth;
        internal readonly int BodyHeight;

        internal ResolvedCard(ScreenInfo screen, int bodyWidth, int bodyHeight)
        {
            Screen = screen;
            BodyWidth = bodyWidth;
            BodyHeight = bodyHeight;
        }
    }

    /// <summary>一张卡片的本体矩形（物理像素，跨屏 / 校验间距用）。</summary>
    internal readonly struct CardRect
    {
        internal readonly string CardId;
        internal readonly int X;
        internal readonly int Y;
        internal readonly int W;
        internal readonly int H;

        internal CardRect(string cardId, int x, int y, int w, int h)
        {
            CardId = cardId ?? "";
            X = x;
            Y = y;
            W = w;
            H = h;
        }
    }

    /// <summary>网格度量：原点 = 工作区左上，step = 工作区宽 / 列数（允许小数，1366/80 = 17.075）。</summary>
    internal readonly struct GridMetrics
    {
        internal readonly int OriginX;
        internal readonly int OriginY;
        internal readonly double Step;
        internal readonly int Columns;
        internal readonly int Rows;
        internal readonly int BodyWidth;
        internal readonly int BodyHeight;

        internal GridMetrics(int originX, int originY, double step, int columns, int rows, int bodyWidth, int bodyHeight)
        {
            OriginX = originX;
            OriginY = originY;
            Step = step;
            Columns = columns;
            Rows = rows;
            BodyWidth = bodyWidth;
            BodyHeight = bodyHeight;
        }

        /// <summary>按屏 + 密度现算：列数只由密度决定，行数按工作区高 / 格宽向下取整（格是正方形）。</summary>
        internal static GridMetrics For(ScreenInfo screen, string density, int bodyWidth, int bodyHeight)
        {
            if (screen is null) return default;

            int columns = string.Equals(Settings.NormalizeGridDensity(density), Settings.GridDensityDense,
                StringComparison.Ordinal) ? 160 : 80;
            double step = screen.WorkWidth / (double)columns;
            if (step < 1) step = 1;
            int rows = Math.Max(1, (int)Math.Floor(screen.WorkHeight / step));
            return new GridMetrics(screen.WorkLeft, screen.WorkTop, step, columns, rows, bodyWidth, bodyHeight);
        }
    }

    // ==================== 换算 ====================

    internal static double ScaleOf(double scale) => scale > 0.1 ? scale : 1.0;

    /// <summary>DIP → 物理像素，不带工作区原点（自由布局坐标本身就是全局物理像素）。</summary>
    internal static int DipToPhysicalRaw(double dip, double scale) =>
        (int)Math.Round(dip * ScaleOf(scale), MidpointRounding.AwayFromZero);

    /// <summary>物理像素 → DIP，不带工作区原点。</summary>
    internal static double PhysicalToDipRaw(int physical, double scale) => physical / ScaleOf(scale);

    /// <summary>卡片本体 DIP 尺寸 → 所在屏物理尺寸（四舍五入到整像素）。</summary>
    internal static (int Width, int Height) BodyPhysical(double widthDip, double heightDip, ScreenInfo screen)
    {
        if (screen is null) return ((int)Math.Round(widthDip), (int)Math.Round(heightDip));
        return (DipToPhysicalRaw(widthDip, screen.ScaleX), DipToPhysicalRaw(heightDip, screen.ScaleY));
    }

    /// <summary>
    /// 本体左上角 → 窗口左上角（设计 §1.5）：窗口比本体多出投影留白（Surface.Margin），
    /// 自由布局只记本体，物理定位时必须扣掉留白，否则卡片会整体偏出一步。
    /// </summary>
    internal static (int X, int Y) BodyToWindow(CardPlacement placement, ScreenInfo screen,
        double marginXDip, double marginYDip)
    {
        if (placement is null || screen is null) return (0, 0);
        return (placement.X - DipToPhysicalRaw(marginXDip, screen.ScaleX),
            placement.Y - DipToPhysicalRaw(marginYDip, screen.ScaleY));
    }

    /// <summary>窗口左上角 → 本体左上角（拖动落点回算用；与 <see cref="BodyToWindow"/> 互为逆运算）。</summary>
    internal static (int X, int Y) WindowToBody(int windowX, int windowY, ScreenInfo screen,
        double marginXDip, double marginYDip)
    {
        if (screen is null) return (windowX, windowY);
        return (windowX + DipToPhysicalRaw(marginXDip, screen.ScaleX),
            windowY + DipToPhysicalRaw(marginYDip, screen.ScaleY));
    }

    // ==================== 屏归属 ====================

    /// <summary>物理点所在屏；点不在任何屏上时取中心距最近的一台（纯函数版，单测注入假屏）。</summary>
    internal static ScreenInfo ScreenForPoint(IReadOnlyList<ScreenInfo> screens, int x, int y)
    {
        if (screens is null || screens.Count == 0) return null;

        foreach (ScreenInfo screen in screens)
        {
            if (screen is null) continue;
            if (x >= screen.Left && x < screen.Left + screen.Width
                && y >= screen.Top && y < screen.Top + screen.Height) return screen;
        }

        ScreenInfo best = null;
        long bestDistance = long.MaxValue;
        foreach (ScreenInfo screen in screens)
        {
            if (screen is null) continue;
            long cx = screen.Left + screen.Width / 2;
            long cy = screen.Top + screen.Height / 2;
            long dx = x - cx;
            long dy = y - cy;
            long distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = screen;
            }
        }
        return best;
    }

    /// <summary>按设备名找屏（大小写不敏感）；找不到返回 null。</summary>
    internal static ScreenInfo ScreenByDevice(IReadOnlyList<ScreenInfo> screens, string deviceName)
    {
        if (screens is null || string.IsNullOrEmpty(deviceName)) return null;
        foreach (ScreenInfo screen in screens)
        {
            if (screen is null) continue;
            if (string.Equals(screen.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) return screen;
        }
        return null;
    }

    internal static ScreenInfo PrimaryOf(IReadOnlyList<ScreenInfo> screens)
    {
        if (screens is null || screens.Count == 0) return null;
        foreach (ScreenInfo screen in screens)
        {
            if (screen is not null && screen.Primary) return screen;
        }
        return screens[0];
    }

    /// <summary>
    /// 卡片归属屏（设计 §1.4 / D4）：先按记录的设备名或主屏取起点，再用**本体中心点**是否仍在
    /// 该屏上迭代，最多 2 次。跨 DPI 时本体尺寸会变，一次迭代可能把中心推过屏边界，所以需要第二次；
    /// 连续两次都跳变说明卡片正卡在两屏夹缝，按第 2 次的屏处理并留一条 Warn（结果必须是确定的）。
    /// </summary>
    internal static ResolvedCard ResolveCardScreen(CardPlacement placement, double widthDip, double heightDip,
        IReadOnlyList<ScreenInfo> screens, ScreenInfo fallback)
    {
        if (screens is null || screens.Count == 0)
            return new ResolvedCard(fallback, (int)Math.Round(widthDip), (int)Math.Round(heightDip));

        ScreenInfo screen = ScreenByDevice(screens, placement?.MonitorDevice)
                            ?? FallbackScreen(screens, fallback)
                            ?? PrimaryOf(screens);
        if (screen is null) return default;

        int bodyWidth = 0;
        int bodyHeight = 0;
        for (int iteration = 0; iteration < 2; iteration++)
        {
            (bodyWidth, bodyHeight) = BodyPhysical(widthDip, heightDip, screen);
            int x = placement?.X ?? 0;
            int y = placement?.Y ?? 0;
            ScreenInfo next = ScreenForPoint(screens, x + bodyWidth / 2, y + bodyHeight / 2);
            if (next is null || ReferenceEquals(next, screen)) return new ResolvedCard(screen, bodyWidth, bodyHeight);
            screen = next;
        }

        (bodyWidth, bodyHeight) = BodyPhysical(widthDip, heightDip, screen);
        int bodyX = placement?.X ?? 0;
        int bodyY = placement?.Y ?? 0;
        ScreenInfo jumped = ScreenForPoint(screens, bodyX + bodyWidth / 2, bodyY + bodyHeight / 2);
        if (jumped is not null && !ReferenceEquals(jumped, screen))
        {
            Log.Warn($"自由布局：卡片归属在屏间来回跳变，按 {screen.DeviceName} 处理（位置 ({bodyX},{bodyY})）");
        }
        return new ResolvedCard(screen, bodyWidth, bodyHeight);
    }

    /// <summary>生产入口：屏列表来自缓存枚举，只在布局 / 播种 / 回收时调用，不在拖动帧里调。</summary>
    internal static ResolvedCard ResolveCardScreen(CardPlacement placement, double widthDip, double heightDip)
    {
        IList<ScreenInfo> screens = ScreenGeometry.All;
        var list = screens as IReadOnlyList<ScreenInfo> ?? new List<ScreenInfo>(screens);
        return ResolveCardScreen(placement, widthDip, heightDip, list, ScreenGeometry.Primary());
    }

    static ScreenInfo FallbackScreen(IReadOnlyList<ScreenInfo> screens, ScreenInfo fallback)
    {
        if (fallback is null) return null;
        foreach (ScreenInfo screen in screens)
        {
            if (ReferenceEquals(screen, fallback)) return screen;
        }
        return null;
    }

    // ==================== 网格 ====================

    /// <summary>吸附：本体左上角取最近交点，索引夹在「整张卡仍能放进工作区」的范围内。</summary>
    internal static (int K, int I) SnapToGrid(int bodyX, int bodyY, in GridMetrics metrics)
    {
        int maxK = Math.Max(0, metrics.Columns - CeilDiv(metrics.BodyWidth, metrics.Step));
        int maxI = Math.Max(0, metrics.Rows - CeilDiv(metrics.BodyHeight, metrics.Step));
        double step = metrics.Step > 0 ? metrics.Step : 1;

        int k = (int)Math.Round((bodyX - metrics.OriginX) / step, MidpointRounding.AwayFromZero);
        int i = (int)Math.Round((bodyY - metrics.OriginY) / step, MidpointRounding.AwayFromZero);
        return (Math.Max(0, Math.Min(maxK, k)), Math.Max(0, Math.Min(maxI, i)));
    }

    /// <summary>交点索引 → 本体左上角物理像素。</summary>
    internal static int GridToPhysical(int index, int origin, double step) =>
        origin + (int)Math.Round(index * step, MidpointRounding.AwayFromZero);

    /// <summary>一张卡占几格（向上取整：超一格宽度也必须整格对齐）。</summary>
    internal static int CeilDiv(int value, double step) =>
        step <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(value / step));

    /// <summary>
    /// 最小间距（设计 D9）：两张卡的本体各外扩 1 整格后不得相交，即彼此至少隔 1 个格宽。
    /// 只在新落位 / 新播种时校验，不追溯已有卡片——否则改密度会把整屏卡片判成非法。
    /// </summary>
    internal static bool CanPlace(int x, int y, int w, int h, IReadOnlyList<CardRect> others, string selfId, int step)
    {
        if (others is null) return true;
        if (step < 0) step = 0;

        foreach (CardRect other in others)
        {
            if (other.W <= 0 || other.H <= 0) continue;
            if (!string.IsNullOrEmpty(selfId) && string.Equals(other.CardId, selfId, StringComparison.OrdinalIgnoreCase))
                continue;

            bool overlapX = x - step < other.X + other.W && other.X < x + w + step;
            bool overlapY = y - step < other.Y + other.H && other.Y < y + h + step;
            if (overlapX && overlapY) return false;
        }
        return true;
    }

    /// <summary>
    /// 推出到最近空位（设计 §5.4）：以吸附后的格为起点按切比雪夫半径逐环搜索，
    /// 环内顺序固定为「上 → 右 → 下 → 左 → 四角」，保证同一布局每次给出同一答案。
    /// 整屏都放不下时返回 false，调用方保留吸附位置并 Warn。
    /// </summary>
    internal static (bool Ok, int X, int Y) FindNearestFreeSlot(in GridMetrics metrics, int bodyX, int bodyY,
        IReadOnlyList<CardRect> others, string selfId)
    {
        if (metrics.Step <= 0 || metrics.Columns <= 0) return (false, bodyX, bodyY);

        int maxK = Math.Max(0, metrics.Columns - CeilDiv(metrics.BodyWidth, metrics.Step));
        int maxI = Math.Max(0, metrics.Rows - CeilDiv(metrics.BodyHeight, metrics.Step));
        (int k, int i) = SnapToGrid(bodyX, bodyY, metrics);
        int radius = Math.Max(metrics.Columns, metrics.Rows);

        int step = (int)Math.Round(metrics.Step);
        for (int r = 0; r <= radius; r++)
        {
            // 环内顺序写死：先上 / 右 / 下 / 左，再四个角（确定性由这个顺序保证）。
            (int K, int I)[] candidates =
            {
                (k, i - r), (k + r, i), (k, i + r), (k - r, i),
                (k + r, i - r), (k + r, i + r), (k - r, i + r), (k - r, i - r)
            };
            foreach ((int ck, int ci) in candidates)
            {
                if (ck < 0 || ci < 0 || ck > maxK || ci > maxI) continue;
                int x = GridToPhysical(ck, metrics.OriginX, metrics.Step);
                int y = GridToPhysical(ci, metrics.OriginY, metrics.Step);
                if (CanPlace(x, y, metrics.BodyWidth, metrics.BodyHeight, others, selfId, step))
                    return (true, x, y);
            }
        }

        return (false, GridToPhysical(k, metrics.OriginX, metrics.Step), GridToPhysical(i, metrics.OriginY, metrics.Step));
    }

    /// <summary>夹进工作区：卡片比工作区还大时贴左上，保证至少左上角可抓。</summary>
    internal static (int X, int Y) ClampIntoWorkArea(int x, int y, int w, int h, ScreenInfo screen, int padding)
    {
        if (screen is null) return (x, y);
        if (padding < 0) padding = 0;

        int minX = screen.WorkLeft + padding;
        int minY = screen.WorkTop + padding;
        int maxX = screen.WorkLeft + screen.WorkWidth - padding - w;
        int maxY = screen.WorkTop + screen.WorkHeight - padding - h;

        int cx = maxX < minX ? minX : Math.Max(minX, Math.Min(maxX, x));
        int cy = maxY < minY ? minY : Math.Max(minY, Math.Min(maxY, y));
        return (cx, cy);
    }

    // ==================== 回收 ====================

    /// <summary>
    /// 本体与屏工作区的可见交集（物理像素）。
    /// 按工作区而不是整屏取交集：压在任务栏下的部分既点不到也看不到，必须算作不可见，
    /// 否则卡片会永久留在任务栏后面（Lead 裁决，设计 §5.3）。
    /// </summary>
    internal static (int Left, int Top, int Right, int Bottom) Intersect(int x, int y, int w, int h, ScreenInfo screen)
    {
        if (screen is null) return (0, 0, 0, 0);
        int left = Math.Max(x, screen.WorkLeft);
        int top = Math.Max(y, screen.WorkTop);
        int right = Math.Min(x + w, screen.WorkLeft + screen.WorkWidth);
        int bottom = Math.Min(y + h, screen.WorkTop + screen.WorkHeight);
        return (left, top, Math.Max(left, right), Math.Max(top, bottom));
    }

    /// <summary>
    /// 回收判定（设计 §5.3）：可见面积占本体面积 &lt; 8%，或可见宽 / 高不足 16px 就回收。
    /// 可见区域按工作区算：压在任务栏下的卡片不可交互，等同于跑出屏外。
    /// </summary>
    internal static bool ShouldReclaim(int x, int y, int w, int h, ScreenInfo screen, out double ratio)
    {
        ratio = 0;
        if (w <= 0 || h <= 0) return true;
        var (left, top, right, bottom) = Intersect(x, y, w, h, screen);
        int visibleWidth = right - left;
        int visibleHeight = bottom - top;
        ratio = visibleWidth * (double)visibleHeight / (w * (double)h);
        if (visibleWidth < ReclaimMinPixels || visibleHeight < ReclaimMinPixels) return true;
        return ratio < ReclaimVisibleRatio;
    }

    // ==================== 拖动采样 ====================

    /// <summary>
    /// 编辑态拖动采样（设计 §9）：只保留最近 600 帧，松手输出 p50 / p95 / max。
    /// 采样本身不做 I/O、不分配（容量固定），不会把测量变成性能问题。
    /// </summary>
    internal sealed class DragPerfSampler
    {
        const int Capacity = 600;
        readonly List<double> _frames = new(Capacity);

        internal int FrameCount => _frames.Count;

        internal void Reset() => _frames.Clear();

        internal void Add(double milliseconds)
        {
            if (double.IsNaN(milliseconds) || milliseconds < 0) return;
            if (_frames.Count >= Capacity) _frames.RemoveAt(0);
            _frames.Add(milliseconds);
        }

        /// <summary>p95 索引 = ceil(0.95 × n) - 1（设计 §9）；空集合返回全 0，不抛。</summary>
        internal (double P50, double P95, double Max) Summarize()
        {
            if (_frames.Count == 0) return (0, 0, 0);
            double[] sorted = _frames.ToArray();
            Array.Sort(sorted);
            int p50 = IndexOf(sorted.Length, 0.50);
            int p95 = IndexOf(sorted.Length, 0.95);
            return (sorted[p50], sorted[p95], sorted[sorted.Length - 1]);
        }

        internal static int IndexOf(int count, double percentile)
        {
            if (count <= 0) return 0;
            int index = (int)Math.Ceiling(percentile * count) - 1;
            return Math.Max(0, Math.Min(count - 1, index));
        }
    }
}
