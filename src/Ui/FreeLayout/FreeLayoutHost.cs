using System;
using System.Collections.Generic;
using System.Windows;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// C6.2 自由布局的运行时侧：播种、应用、落位提交、回收、Z 序。
///
/// 所有几何计算都在 <see cref="FreeLayoutModel"/>；这里只做「读窗口 / 写字段 / 调 SetWindowPos / 落日志」。
/// 单向数据流（设计 D3）：CardSettings.Placement 是唯一真值，窗口位置由它算出，
/// 只有用户松手（<see cref="CommitFreePlacement"/>）与回收（<see cref="ReclaimPlacements"/>）会写回它。
/// </summary>
internal sealed class FreeLayoutHost
{
    readonly CardLayoutCoordinator _layout;
    readonly Func<Settings> _settings;
    readonly IList<CardSlot> _cards;
    readonly LogThrottle _zLog = new("自由布局 Z 序应用失败", 30000);
    string _zSignature = "";

    internal FreeLayoutHost(CardLayoutCoordinator layout, Func<Settings> settings, IList<CardSlot> cards)
    {
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _cards = cards ?? throw new ArgumentNullException(nameof(cards));
    }

    internal CardLayoutCoordinator Layout => _layout;

    /// <summary>本次进程累计播种的张数；宿主启动结束后据此决定是否把播种结果写盘一次。</summary>
    internal int SeededCount { get; private set; }

    /// <summary>
    /// 播种来源：只有「运行中从非自由切到自由」才按当前窗口位置播种（此时窗口已被上一轮布局
    /// 摆好，视觉零位移）；冷启动（<paramref name="lastLayoutMode"/> 为空）与自由内部重排都按
    /// 卡片显示顺序叠放，避免所有卡被记到同一个锚点（P1）。纯判定，便于自检覆盖。
    /// </summary>
    internal static bool SeedFromWindows(bool wasFree, string lastLayoutMode) =>
        !wasFree && lastLayoutMode is not null;

    // ==================== 播种 ====================

    /// <summary>
    /// 首次进入自由布局（设计 D5 / §5.1）：按每张卡**当前窗口**的物理矩形记录本体位置。
    /// 不吸附、不夹取——视觉零位移，用户不该因为点了「自由布局」就看到卡片跳一下。
    /// 隐藏卡片没有有效窗口时用 <see cref="CardLayoutCoordinator.PreviewPositionOf"/> 的推算位置兜底。
    /// <paramref name="fromCurrentWindows"/> 只给「运行中从纵向 / 横向切到自由」用：那时窗口已被
    /// 上一轮布局摆好，按实际位置播种才是视觉零位移。冷启动时所有窗口还停在默认位置（P1：
    /// 相同锚点），必须等卡片显示后按 <see cref="CardLayoutCoordinator.PreviewPositionOf"/> 逐张
    /// 叠放播种，否则两张卡会记录成同一坐标。
    /// 幂等：已有 Placement 的卡片直接跳过；返回本次新播种的张数。
    /// </summary>
    internal int SeedFreeLayout(Settings settings, bool fromCurrentWindows = true)
    {
        if (settings is null) return 0;

        ScreenInfo primary = ScreenGeometry.Primary();
        int seeded = 0;
        int index = 0;
        foreach (CardSlot slot in _cards)
        {
            CardSettings config = slot?.Config;
            if (config is null) continue;
            int order = index++;
            if (config.Placement is not null) continue;

            var placement = new CardPlacement
            {
                EdgeBarSide = Settings.EdgeBarSideAuto,
                Z = order
            };

            var (marginX, marginY) = Margins(slot);
            ScreenInfo screen;
            int bodyX;
            int bodyY;

            if (fromCurrentWindows && slot.Window is not null && slot.Shown
                && slot.Window.TryGetPhysicalPosition(out int windowX, out int windowY))
            {
                // D5：先按窗口左上角找起点屏，再用窗口中心（按起点屏 DPI 估算）确认归属，
                // 与 ResolveCardScreen 使用同一「中心点」口径，避免跨屏边缘的卡片归属不一致。
                ScreenInfo start = ScreenGeometry.ForPoint(windowX, windowY) ?? primary;
                if (start is null) continue;
                int centerX = windowX + (int)Math.Round(slot.Window.ActualWidth * FreeLayoutModel.ScaleOf(start.ScaleX) / 2);
                int centerY = windowY + (int)Math.Round(slot.Window.ActualHeight * FreeLayoutModel.ScaleOf(start.ScaleY) / 2);
                screen = ScreenGeometry.ForPoint(centerX, centerY) ?? start;
                bodyX = windowX + FreeLayoutModel.DipToPhysicalRaw(marginX, screen.ScaleX);
                bodyY = windowY + FreeLayoutModel.DipToPhysicalRaw(marginY, screen.ScaleY);
            }
            else
            {
                // 冷启动的卡片是逐张 Show 出来的：未显示的卡先不播种，等它显示后按 shown 顺序
                // 取叠放位置，才能得到互相错开的坐标（P1 根因之一）。
                if (!slot.Shown) continue;
                screen = ScreenGeometry.Get(settings.Overlay.Monitor, settings.Overlay.MonitorDevice) ?? primary;
                if (screen is null) continue;
                Point preview = _layout.PreviewPositionOf(slot, settings);
                bodyX = screen.WorkLeft + FreeLayoutModel.DipToPhysicalRaw(preview.X, screen.ScaleX)
                        + FreeLayoutModel.DipToPhysicalRaw(marginX, screen.ScaleX);
                bodyY = screen.WorkTop + FreeLayoutModel.DipToPhysicalRaw(preview.Y, screen.ScaleY)
                        + FreeLayoutModel.DipToPhysicalRaw(marginY, screen.ScaleY);
            }

            placement.MonitorDevice = screen.DeviceName ?? "";
            placement.X = bodyX;
            placement.Y = bodyY;
            config.Placement = placement;
            seeded++;
        }

        if (seeded > 0)
        {
            SeededCount += seeded;
            Log.Info($"自由布局：已为 {seeded} 张卡片记录当前位置（视觉零位移）");
        }
        return seeded;
    }

    // ==================== 应用 ====================

    /// <summary>
    /// 按 placement 摆所有卡片（设计 §4）：归属屏 → 尺寸上限 → 夹进工作区 → 本体转窗口 → SetWindowPos
    /// → 回写设备名（仅变化时）→ 逐卡边缘条 → Z 序。此方法不写盘。
    /// </summary>
    internal void ApplyAll(Settings settings, bool animate)
    {
        if (settings is null) return;

        OverlaySettings overlay = settings.Overlay;
        foreach (CardSlot slot in _cards)
        {
            CardSettings config = slot?.Config;
            CardPlacement placement = config?.Placement;
            if (placement is null) continue;

            var (marginX, marginY) = Margins(slot);
            var (widthDip, heightDip) = CardSizeDip(slot, settings);
            FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(placement, widthDip, heightDip);
            ScreenInfo screen = resolved.Screen;
            if (screen is null) continue;

            // 尺寸上限受所在屏工作区约束（设计 §3.2）；夹完尺寸归属可能变，再做一次解析。
            (widthDip, heightDip) = ClampSizeToScreen(widthDip, heightDip, screen, marginX, marginY);
            resolved = FreeLayoutModel.ResolveCardScreen(placement, widthDip, heightDip);
            screen = resolved.Screen ?? screen;

            var (bodyX, bodyY) = FreeLayoutModel.ClampIntoWorkArea(placement.X, placement.Y,
                resolved.BodyWidth, resolved.BodyHeight, screen, 0);
            var (windowX, windowY) = FreeLayoutModel.BodyToWindow(new CardPlacement { X = bodyX, Y = bodyY },
                screen, marginX, marginY);
            ApplyWindowPosition(slot, windowX, windowY, animate);

            if (!string.Equals(placement.MonitorDevice, screen.DeviceName, StringComparison.Ordinal))
                placement.MonitorDevice = screen.DeviceName ?? "";

            if (settings.Style.EdgeBar)
            {
                double centerX = bodyX + resolved.BodyWidth / 2.0;
                double centerY = bodyY + resolved.BodyHeight / 2.0;
                string side = Settings.ResolveFreeEdgeBarSide(settings.Style.EdgeBarSide, placement.EdgeBarSide,
                    centerX, centerY, screen.WorkLeft, screen.WorkTop, screen.WorkWidth, screen.WorkHeight);
                slot.Window?.SetResolvedEdgeBarSide(side);
            }
            else
            {
                slot.Window?.SetResolvedEdgeBarSide(null);
            }
        }

        ApplyZOrder(settings);
    }

    /// <summary>
    /// 松手落位（设计 §8.6）：窗口物理位置 → 本体坐标 → 最近交点吸附 → 1 格间距校验 →
    /// 非法则推出到最近空位 → 写回 placement 并做 180ms 落位动画。
    /// </summary>
    internal bool CommitFreePlacement(CardSlot slot, Settings settings)
    {
        CardSettings config = slot?.Config;
        if (config is null || slot.Window is null || settings is null) return false;
        if (!slot.Window.TryGetPhysicalPosition(out int windowX, out int windowY)) return false;

        // 归属屏必须和播种、ApplyAll 用同一口径：先按窗口左上角找起点屏，
        // 再用「起点屏 DPI 估算的窗口中心」确认归属。卡片压在两屏交界时左上角可能还在旧屏，
        // 若直接拿旧屏 Scale 换算 Surface 外边距，跨 DPI 的落点会偏几像素（Lead 复核 C6.4）。
        ScreenInfo primary = ScreenGeometry.Primary();
        ScreenInfo start = ScreenGeometry.ForPoint(windowX, windowY) ?? primary;
        if (start is null) return false;
        int centerX = windowX + (int)Math.Round(slot.Window.ActualWidth * FreeLayoutModel.ScaleOf(start.ScaleX) / 2);
        int centerY = windowY + (int)Math.Round(slot.Window.ActualHeight * FreeLayoutModel.ScaleOf(start.ScaleY) / 2);
        ScreenInfo screen = ScreenGeometry.ForPoint(centerX, centerY) ?? start;

        var (marginX, marginY) = Margins(slot);
        var (bodyX, bodyY) = FreeLayoutModel.WindowToBody(windowX, windowY, screen, marginX, marginY);

        var (widthDip, heightDip) = CardSizeDip(slot, settings);
        (widthDip, heightDip) = ClampSizeToScreen(widthDip, heightDip, screen, marginX, marginY);

        var probe = new CardPlacement { X = bodyX, Y = bodyY, MonitorDevice = screen.DeviceName ?? "" };
        FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(probe, widthDip, heightDip);
        if (resolved.Screen is not null && !ReferenceEquals(resolved.Screen, screen))
        {
            // 尺寸夹取后本体中心换屏了：按最终屏重新换算一次本体，再吸附。
            screen = resolved.Screen;
            (bodyX, bodyY) = FreeLayoutModel.WindowToBody(windowX, windowY, screen, marginX, marginY);
            probe.X = bodyX;
            probe.Y = bodyY;
            probe.MonitorDevice = screen.DeviceName ?? "";
            resolved = FreeLayoutModel.ResolveCardScreen(probe, widthDip, heightDip);
            screen = resolved.Screen ?? screen;
        }

        FreeLayoutModel.GridMetrics metrics = FreeLayoutModel.GridMetrics.For(screen,
            settings.Overlay.GridDensity, resolved.BodyWidth, resolved.BodyHeight);
        (int k, int i) = FreeLayoutModel.SnapToGrid(bodyX, bodyY, metrics);
        int x = FreeLayoutModel.GridToPhysical(k, metrics.OriginX, metrics.Step);
        int y = FreeLayoutModel.GridToPhysical(i, metrics.OriginY, metrics.Step);

        List<FreeLayoutModel.CardRect> others = SnapshotRects(settings, config.Id);
        int step = (int)Math.Round(metrics.Step);
        if (!FreeLayoutModel.CanPlace(x, y, resolved.BodyWidth, resolved.BodyHeight, others, config.Id, step))
        {
            var (ok, freeX, freeY) = FreeLayoutModel.FindNearestFreeSlot(metrics, x, y, others, config.Id);
            if (ok)
            {
                x = freeX;
                y = freeY;
            }
            else
            {
                Log.Warn($"自由布局：显示器 {screen.DeviceName} 已无 1 格空位，卡片 {config.Name} 与其他卡片重叠");
            }
        }

        CardPlacement placement = config.Placement ?? (config.Placement = new CardPlacement());
        placement.X = x;
        placement.Y = y;
        placement.MonitorDevice = screen.DeviceName ?? "";
        if (string.IsNullOrEmpty(placement.EdgeBarSide)) placement.EdgeBarSide = Settings.EdgeBarSideAuto;

        var (targetX, targetY) = FreeLayoutModel.BodyToWindow(placement, screen, marginX, marginY);
        ApplyWindowPosition(slot, targetX, targetY, true);
        return true;
    }

    // ==================== 回收 ====================

    /// <summary>
    /// 拔屏 / 改分辨率后的回收（设计 §5.3）：可见面积占比 &lt; 8% 或可见宽 / 高 &lt; 16px 的卡片
    /// 搬到最近工作区并夹进去。幂等——第二次调用不会产生新的修改；返回改动张数，由调用方统一落盘一次。
    /// </summary>
    internal int ReclaimPlacements(Settings settings)
    {
        if (settings is null) return 0;

        int changed = 0;
        foreach (CardSlot slot in _cards)
        {
            CardSettings config = slot?.Config;
            CardPlacement placement = config?.Placement;
            if (placement is null) continue;

            var (marginX, marginY) = Margins(slot);
            var (widthDip, heightDip) = CardSizeDip(slot, settings);
            FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(placement, widthDip, heightDip);
            ScreenInfo screen = resolved.Screen;
            if (screen is null) continue;
            if (!FreeLayoutModel.ShouldReclaim(placement.X, placement.Y, resolved.BodyWidth, resolved.BodyHeight,
                    screen, out double ratio)) continue;

            ScreenInfo target = ScreenGeometry.NearestWorkArea(placement.X + resolved.BodyWidth / 2,
                                   placement.Y + resolved.BodyHeight / 2)
                               ?? ScreenGeometry.Primary() ?? screen;

            (widthDip, heightDip) = ClampSizeToScreen(widthDip, heightDip, target, marginX, marginY);
            var (bodyW, bodyH) = FreeLayoutModel.BodyPhysical(widthDip, heightDip, target);
            var (newX, newY) = FreeLayoutModel.ClampIntoWorkArea(placement.X, placement.Y, bodyW, bodyH, target, 0);

            string device = target.DeviceName ?? "";
            if (newX == placement.X && newY == placement.Y
                && string.Equals(placement.MonitorDevice, device, StringComparison.Ordinal)) continue;

            string reason = ratio <= 0 ? "完全离开原屏" : $"可见比例 {ratio:P0}";
            Log.Warn($"自由布局回收：卡片 {config.Id} 原位置 ({placement.X},{placement.Y})，原因={reason}，"
                     + $"回收到 {device} ({newX},{newY})");
            placement.X = newX;
            placement.Y = newY;
            placement.MonitorDevice = device;
            changed++;
        }
        return changed;
    }

    // ==================== Z 序 ====================

    /// <summary>
    /// Z 序（设计 O7）：placement.Z 只用于排序，不提供 UI。默认全 0 时保持 Settings.Cards 顺序，
    /// 签名不变直接返回；手工改过 Z 才真正逐窗抬升（升序抬升，最后一个在最上）。
    /// </summary>
    internal void ApplyZOrder(Settings settings)
    {
        if (settings is null) return;

        var ordered = new List<CardSlot>();
        var values = new List<int>();
        foreach (CardSlot slot in _cards)
        {
            if (slot?.Config?.Placement is null || !slot.Shown) continue;
            ordered.Add(slot);
            values.Add(slot.Config.Placement.Z);
        }
        if (ordered.Count == 0)
        {
            _zSignature = "";
            return;
        }

        var indices = new int[ordered.Count];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        Array.Sort(indices, (a, b) =>
        {
            int byZ = values[a].CompareTo(values[b]);
            return byZ != 0 ? byZ : a.CompareTo(b);
        });

        var signature = new System.Text.StringBuilder();
        foreach (int i in indices) signature.Append(values[i]).Append(':').Append(ordered[i].Config.Id).Append(';');
        string text = signature.ToString();
        if (string.Equals(text, _zSignature, StringComparison.Ordinal)) return;
        _zSignature = text;

        try
        {
            foreach (int i in indices) ordered[i].Window?.RaiseToTop();
        }
        catch (Exception ex)
        {
            _zLog.Failure($"Z 序应用失败: {ex.Message}");
        }
    }

    // ==================== 供拖动 / 网格用 ====================

    /// <summary>当前所有已播种卡片的物理本体矩形（排除指定卡片），供最小间距校验。</summary>
    internal List<FreeLayoutModel.CardRect> SnapshotRects(Settings settings, string excludeCardId)
    {
        var rects = new List<FreeLayoutModel.CardRect>();
        if (settings is null) return rects;

        foreach (CardSlot slot in _cards)
        {
            CardSettings config = slot?.Config;
            CardPlacement placement = config?.Placement;
            if (placement is null) continue;
            if (!string.IsNullOrEmpty(excludeCardId)
                && string.Equals(config.Id, excludeCardId, StringComparison.OrdinalIgnoreCase)) continue;

            var (widthDip, heightDip) = CardSizeDip(slot, settings);
            FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(placement, widthDip, heightDip);
            rects.Add(new FreeLayoutModel.CardRect(config.Id, placement.X, placement.Y,
                resolved.BodyWidth, resolved.BodyHeight));
        }
        return rects;
    }

    /// <summary>卡片当前窗口实际占据的本体物理矩形（跟随遮罩用，不吸附、不看 placement）。</summary>
    internal bool TryGetLiveBodyRect(CardSlot slot, out Rect rect, out ScreenInfo screen)
    {
        rect = default;
        screen = null;
        if (slot?.Window is null) return false;
        if (!slot.Window.TryGetPhysicalPosition(out int windowX, out int windowY)) return false;

        screen = ScreenGeometry.Get(slot.Window.DetectMonitorAt(windowX, windowY)) ?? ScreenGeometry.Primary();
        if (screen is null) return false;
        var (marginX, marginY) = Margins(slot);
        var (bodyX, bodyY) = FreeLayoutModel.WindowToBody(windowX, windowY, screen, marginX, marginY);
        var (widthDip, heightDip) = CardSizeDip(slot, _settings());
        FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(
            new CardPlacement { X = bodyX, Y = bodyY, MonitorDevice = screen.DeviceName ?? "" }, widthDip, heightDip);
        rect = new Rect(bodyX, bodyY, resolved.BodyWidth, resolved.BodyHeight);
        return true;
    }

    /// <summary>一张卡片当前的本体物理矩形（被拖卡片自己的候选位用）。</summary>
    internal bool TryGetCardRect(CardSlot slot, Settings settings, out FreeLayoutModel.CardRect rect)
    {
        rect = default;
        CardSettings config = slot?.Config;
        CardPlacement placement = config?.Placement;
        if (placement is null || settings is null) return false;

        var (widthDip, heightDip) = CardSizeDip(slot, settings);
        FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(placement, widthDip, heightDip);
        rect = new FreeLayoutModel.CardRect(config.Id, placement.X, placement.Y,
            resolved.BodyWidth, resolved.BodyHeight);
        return true;
    }

    /// <summary>
    /// 被拖卡片按当前窗口位置算出的候选落点（吸附后），网格层高亮用。
    /// 尺寸与间距校验都复用落位（<see cref="CommitFreePlacement"/>）的同一套口径，
    /// 否则会出现“高亮合法、松手却被推出”的两套判定。
    /// </summary>
    internal bool TryPreviewSnap(CardSlot slot, Settings settings, out int x, out int y, out int width, out int height)
        => TryPreviewSnap(slot, settings, out x, out y, out width, out height, out _, out _);

    internal bool TryPreviewSnap(CardSlot slot, Settings settings, out int x, out int y, out int width, out int height,
                                 out ScreenInfo screen, out bool valid)
    {
        x = 0;
        y = 0;
        width = 0;
        height = 0;
        screen = null;
        valid = true;
        if (slot?.Window is null || settings is null) return false;
        if (!slot.Window.TryGetPhysicalPosition(out int windowX, out int windowY)) return false;

        screen = ScreenGeometry.Get(slot.Window.DetectMonitorAt(windowX, windowY)) ?? ScreenGeometry.Primary();
        if (screen is null) return false;

        var (marginX, marginY) = Margins(slot);
        var (bodyX, bodyY) = FreeLayoutModel.WindowToBody(windowX, windowY, screen, marginX, marginY);
        var (widthDip, heightDip) = CardSizeDip(slot, settings);
        (widthDip, heightDip) = ClampSizeToScreen(widthDip, heightDip, screen, marginX, marginY);
        FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(
            new CardPlacement { X = bodyX, Y = bodyY, MonitorDevice = screen.DeviceName ?? "" }, widthDip, heightDip);
        screen = resolved.Screen ?? screen;
        width = resolved.BodyWidth;
        height = resolved.BodyHeight;

        FreeLayoutModel.GridMetrics metrics = FreeLayoutModel.GridMetrics.For(screen,
            settings.Overlay.GridDensity, width, height);
        (int k, int i) = FreeLayoutModel.SnapToGrid(bodyX, bodyY, metrics);
        x = FreeLayoutModel.GridToPhysical(k, metrics.OriginX, metrics.Step);
        y = FreeLayoutModel.GridToPhysical(i, metrics.OriginY, metrics.Step);

        int step = (int)Math.Round(metrics.Step);
        valid = FreeLayoutModel.CanPlace(x, y, width, height,
            SnapshotRects(settings, slot.Config?.Id), slot.Config?.Id, step);
        return true;
    }

    // ==================== 内部 ====================

    static (double X, double Y) Margins(CardSlot slot)
    {
        OverlaySurface surface = slot?.Window?.Surface;
        if (surface is null) return (0, 0);
        return (surface.Margin.Left, surface.Margin.Top);
    }

    internal static (double Width, double Height) CardSizeDip(CardSlot slot, Settings settings)
    {
        if (settings is null) return (320, 48);
        double measuredWidth = slot?.Window?.CardWidth ?? 0;
        double measuredHeight = slot?.BodyHeight > 0 ? slot.BodyHeight : slot?.Window?.CardHeight ?? 0;
        Settings.EffectiveCardSize(slot?.Config, settings.Style, settings.Overlay.UseGlobalGeometry,
            measuredWidth, measuredHeight, out double width, out double height);
        if (width <= 0) width = settings.Style?.FixedWidth > 0 ? settings.Style.FixedWidth : 320;
        if (height <= 0) height = 48;
        return (width, height);
    }

    /// <summary>
    /// 尺寸上限受所在屏工作区约束（设计 §3.2）：卡片本体必须能完整放进工作区（两侧各留一个投影留白），
    /// 下限仍是 120×40，上限 4000。只在应用 / 落位时夹，不改用户落盘的覆盖值。
    /// </summary>
    internal static (double Width, double Height) ClampSizeToScreen(double width, double height, ScreenInfo screen,
        double marginXDip, double marginYDip)
    {
        if (screen is null) return (width, height);
        double scaleX = FreeLayoutModel.ScaleOf(screen.ScaleX);
        double scaleY = FreeLayoutModel.ScaleOf(screen.ScaleY);
        double maxWidth = screen.WorkWidth / scaleX - 2 * marginXDip;
        double maxHeight = screen.WorkHeight / scaleY - 2 * marginYDip;
        double upperWidth = Math.Min(FreeLayoutModel.MaxWidthDip, Math.Max(FreeLayoutModel.MinWidthDip, maxWidth));
        double upperHeight = Math.Min(FreeLayoutModel.MaxHeightDip, Math.Max(FreeLayoutModel.MinHeightDip, maxHeight));
        return (Math.Clamp(width, FreeLayoutModel.MinWidthDip, upperWidth),
            Math.Clamp(height, FreeLayoutModel.MinHeightDip, upperHeight));
    }

    static void ApplyWindowPosition(CardSlot slot, int x, int y, bool animate)
    {
        OverlayWindow window = slot?.Window;
        if (window is null) return;

        if (!window.TryGetPhysicalPosition(out int currentX, out int currentY))
        {
            window.MoveToPhysical(x, y);
            return;
        }
        if (currentX == x && currentY == y) return;

        if (animate) window.AnimateTo(x, y, CardMotion.LayoutDurationMs);
        else window.MoveToPhysical(x, y);
    }
}
