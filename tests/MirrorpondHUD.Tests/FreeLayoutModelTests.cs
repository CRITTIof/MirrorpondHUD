using System;
using System.Collections.Generic;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// C6.2 自由布局数据模型（设计 §7.6 T1–T13）：换算、屏归属、网格吸附、最小间距、
/// 回收可见性、边缘条解析、归一化与拖动采样。全部是纯函数，屏用假数据注入，
/// 不建窗口、不依赖真实显示器。
/// </summary>
[Collection("布局与热键体验")]
public sealed class FreeLayoutModelTests
{
    // 设计 §5.5 算例：主屏 1920x1080@100%（工作区 0,0,1920,1040），副屏 3840x2160@150%（工作区 1920,0,3840,2080）。
    static ScreenInfo MainScreen() => new()
    {
        Index = 0,
        DeviceName = "\\\\.\\DISPLAY1",
        Primary = true,
        Left = 0,
        Top = 0,
        Width = 1920,
        Height = 1080,
        WorkLeft = 0,
        WorkTop = 0,
        WorkWidth = 1920,
        WorkHeight = 1040,
        DpiX = 96,
        DpiY = 96,
        ScaleX = 1.0,
        ScaleY = 1.0
    };

    static ScreenInfo HugeScreen() => new()
    {
        Index = 1,
        DeviceName = "\\\\.\\DISPLAY2",
        Primary = false,
        Left = 1920,
        Top = 0,
        Width = 3840,
        Height = 2160,
        WorkLeft = 1920,
        WorkTop = 0,
        WorkWidth = 3840,
        WorkHeight = 2080,
        DpiX = 144,
        DpiY = 144,
        ScaleX = 1.5,
        ScaleY = 1.5
    };

    static ScreenInfo[] Screens() => new[] { MainScreen(), HugeScreen() };

    static ScreenInfo ScreenAt(int left, int top, int width, int height, int workHeight = 0, bool primary = false) => new()
    {
        Index = 0,
        DeviceName = "FAKE",
        Primary = primary,
        Left = left,
        Top = top,
        Width = width,
        Height = height,
        WorkLeft = left,
        WorkTop = top,
        WorkWidth = width,
        WorkHeight = workHeight > 0 ? workHeight : height,
        ScaleX = 1.0,
        ScaleY = 1.0
    };

    static FreeLayoutModel.CardRect Rect(string id, int x, int y, int w, int h) => new(id, x, y, w, h);

    // ==================== T1：本体 / 窗口换算往返 ====================

    [Theory]
    [InlineData(1.0, 0, 0, 10)]
    [InlineData(1.0, -320, -200, 10)]
    [InlineData(1.0, 1234, 567, 14)]
    [InlineData(1.5, 2000, 100, 10)]
    [InlineData(1.5, -480, -300, 14)]
    public void T1BodyAndWindowRoundTripWithinOnePixel(double scale, int x, int y, int marginDip)
    {
        ScreenInfo screen = ScreenAt(0, 0, 3840, 2160);
        screen.ScaleX = scale;
        screen.ScaleY = scale;
        var placement = new CardPlacement { MonitorDevice = screen.DeviceName, X = x, Y = y };

        var (windowX, windowY) = FreeLayoutModel.BodyToWindow(placement, screen, marginDip, marginDip);
        var (bodyX, bodyY) = FreeLayoutModel.WindowToBody(windowX, windowY, screen, marginDip, marginDip);

        Assert.InRange(Math.Abs(bodyX - x), 0, 1);
        Assert.InRange(Math.Abs(bodyY - y), 0, 1);
    }

    // ==================== T2：算例 1 全链路 ====================

    [Fact]
    public void T2ExampleOneSnapsBodyAndPlacesWindow()
    {
        ScreenInfo screen = MainScreen();
        var placement = new CardPlacement { MonitorDevice = screen.DeviceName, X = 58, Y = 58 };

        var (windowX, windowY) = FreeLayoutModel.BodyToWindow(placement, screen, 10, 10);
        Assert.Equal(48, windowX);
        Assert.Equal(48, windowY);

        var metrics = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityNormal, 320, 200);
        Assert.Equal(24, metrics.Step, 3);
        Assert.Equal(80, metrics.Columns);

        var (k, i) = FreeLayoutModel.SnapToGrid(70, 90, metrics);
        Assert.Equal(3, k);
        Assert.Equal(4, i);

        int bodyX = FreeLayoutModel.GridToPhysical(k, metrics.OriginX, metrics.Step);
        int bodyY = FreeLayoutModel.GridToPhysical(i, metrics.OriginY, metrics.Step);
        Assert.Equal(72, bodyX);
        Assert.Equal(96, bodyY);

        var snapped = new CardPlacement { MonitorDevice = screen.DeviceName, X = bodyX, Y = bodyY };
        var (snapWindowX, snapWindowY) = FreeLayoutModel.BodyToWindow(snapped, screen, 10, 10);
        Assert.Equal(62, snapWindowX);
        Assert.Equal(86, snapWindowY);
    }

    // ==================== T3：算例 2 跨屏归属 ====================

    [Fact]
    public void T3ExampleTwoResolvesBodyOnHugeScreen()
    {
        ScreenInfo[] screens = Screens();
        var placement = new CardPlacement { MonitorDevice = "", X = 2000, Y = 100 };

        var resolved = FreeLayoutModel.ResolveCardScreen(placement, 320, 200, screens, MainScreen());

        Assert.Same(screens[1], resolved.Screen);
        Assert.Equal(480, resolved.BodyWidth);
        Assert.Equal(300, resolved.BodyHeight);

        var (windowX, windowY) = FreeLayoutModel.BodyToWindow(placement, resolved.Screen, 10, 10);
        Assert.Equal(1985, windowX);
        Assert.Equal(85, windowY);
    }

    // ==================== T4：跨边界收敛且与中心点归属一致 ====================

    [Theory]
    [InlineData(1800, 100)]
    [InlineData(1700, 100)]
    [InlineData(1919, 500)]
    public void T4ResolveConvergesWithinTwoIterations(int x, int y)
    {
        ScreenInfo[] screens = Screens();
        var placement = new CardPlacement { X = x, Y = y };

        var resolved = FreeLayoutModel.ResolveCardScreen(placement, 320, 200, screens, MainScreen());

        int centerX = x + resolved.BodyWidth / 2;
        int centerY = y + resolved.BodyHeight / 2;
        Assert.Same(FreeLayoutModel.ScreenForPoint(screens, centerX, centerY), resolved.Screen);
    }

    // ==================== T5：吸附夹取与小数 step ====================

    [Fact]
    public void T5SnapToGridClampsNegativeAndOverflow()
    {
        ScreenInfo screen = MainScreen();
        var metrics = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityNormal, 320, 200);

        var (negativeK, negativeI) = FreeLayoutModel.SnapToGrid(-500, -500, metrics);
        Assert.Equal(0, negativeK);
        Assert.Equal(0, negativeI);

        var (overflowK, overflowI) = FreeLayoutModel.SnapToGrid(999999, 999999, metrics);
        Assert.Equal(metrics.Columns - FreeLayoutModel.CeilDiv(320, metrics.Step), overflowK);
        Assert.Equal(metrics.Rows - FreeLayoutModel.CeilDiv(200, metrics.Step), overflowI);
    }

    [Fact]
    public void T5SnapToGridUsesRoundedFractionalStep()
    {
        // 1366 / 80 = 17.075：半格以上进位、以下退位，并与 GridToPhysical 自洽。
        ScreenInfo screen = ScreenAt(0, 0, 1366, 768);
        var metrics = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityNormal, 200, 120);
        Assert.Equal(17.075, metrics.Step, 3);

        var (k, i) = FreeLayoutModel.SnapToGrid(26, 26, metrics);
        Assert.Equal(2, k);
        Assert.Equal(2, i);
        Assert.Equal(34, FreeLayoutModel.GridToPhysical(k, metrics.OriginX, metrics.Step));
        Assert.Equal(34, FreeLayoutModel.GridToPhysical(i, metrics.OriginY, metrics.Step));
    }

    // ==================== T6：最小间距 1 整格 ====================

    [Fact]
    public void T6CanPlaceRequiresOneFullGridGap()
    {
        var others = new List<FreeLayoutModel.CardRect> { Rect("a", 0, 0, 320, 200) };

        // 垂直方向：正好隔 1 格合法，少 1px 非法，完全重叠非法。
        Assert.True(FreeLayoutModel.CanPlace(0, 224, 320, 200, others, "b", 24));
        Assert.False(FreeLayoutModel.CanPlace(0, 223, 320, 200, others, "b", 24));
        Assert.False(FreeLayoutModel.CanPlace(0, 0, 320, 200, others, "b", 24));
    }

    [Fact]
    public void T6CanPlaceSkipsSelfAndRejectsTouchingEdges()
    {
        var others = new List<FreeLayoutModel.CardRect> { Rect("a", 0, 0, 320, 200) };

        // 自己不算障碍：卡片 a 原位置仍可放。
        Assert.True(FreeLayoutModel.CanPlace(0, 0, 320, 200, others, "a", 24));

        // 边贴边（0 间隙）与只差 23px 都不满足 1 整格 → 非法。
        Assert.False(FreeLayoutModel.CanPlace(320, 200, 320, 200, others, "c", 24));
        Assert.False(FreeLayoutModel.CanPlace(343, 0, 320, 200, others, "c", 24));

        // x / y 各差正好 1 格：外扩矩形仅相切，不相交 → 合法。
        Assert.True(FreeLayoutModel.CanPlace(344, 224, 320, 200, others, "c", 24));
    }

    // ==================== T7：推出空位 ====================

    [Fact]
    public void T7FindNearestFreeSlotPushesByOneGrid()
    {
        ScreenInfo screen = MainScreen();
        // 本体正好 4 格宽：留 1 整格间距时，紧邻的下一格交点就是合法落点。
        var metrics = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityNormal, 96, 96);
        var others = new List<FreeLayoutModel.CardRect> { Rect("a", metrics.OriginX, metrics.OriginY, 96, 96) };

        var (ok, x, y) = FreeLayoutModel.FindNearestFreeSlot(metrics, metrics.OriginX, metrics.OriginY, others, "b");

        Assert.True(ok);
        // 环序「上 → 右 → 下 → 左」：上方越界，右侧是第一个可用候选（第 5 个交点 = 1 格间隙）。
        Assert.Equal(metrics.OriginX + 120, x);
        Assert.Equal(metrics.OriginY, y);
    }

    [Fact]
    public void T7FindNearestFreeSlotFailsWhenFullAndIsDeterministic()
    {
        ScreenInfo tiny = ScreenAt(0, 0, 344, 224);
        var metrics = FreeLayoutModel.GridMetrics.For(tiny, Settings.GridDensityNormal, 320, 200);
        // 一张卡就撑满可用格（1 列 × 1 行），第二张无处可放。
        var others = new List<FreeLayoutModel.CardRect> { Rect("a", 0, 0, 320, 200) };

        var first = FreeLayoutModel.FindNearestFreeSlot(metrics, 0, 0, others, "b");
        var second = FreeLayoutModel.FindNearestFreeSlot(metrics, 0, 0, others, "b");

        Assert.False(first.Ok);
        Assert.Equal(first.X, second.X);
        Assert.Equal(first.Y, second.Y);
    }

    // ==================== T8：密度切换零写入 ====================

    [Fact]
    public void T8DensitySwitchOnlyChangesGridMetrics()
    {
        ScreenInfo screen = MainScreen();
        var normal = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityNormal, 320, 200);
        var dense = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityDense, 320, 200);

        Assert.Equal(80, normal.Columns);
        Assert.Equal(24, normal.Step, 3);
        Assert.Equal(160, dense.Columns);
        Assert.Equal(12, dense.Step, 3);
        Assert.Equal(43, normal.Rows);   // floor(1040 / 24)
        Assert.Equal(86, dense.Rows);    // floor(1040 / 12)

        // placement 是唯一真值：两种密度下只现算吸附结果，实体字段没有任何可写入口。
        var placement = new CardPlacement { X = 72, Y = 96, Z = 0 };
        Assert.Equal(72, placement.X);
        Assert.Equal(96, placement.Y);
        var (k, i) = FreeLayoutModel.SnapToGrid(placement.X, placement.Y, dense);
        Assert.Equal(6, k);
        Assert.Equal(8, i);
    }

    // ==================== T9：回收阈值 ====================

    [Fact]
    public void T9ReclaimThresholdsAndIdempotence()
    {
        ScreenInfo main = MainScreen();
        ScreenInfo huge = HugeScreen();

        // 0%：副屏被拔掉，完全落在主屏外 → 回收。
        Assert.True(FreeLayoutModel.ShouldReclaim(2400, 300, 480, 300, main, out double zero));
        Assert.Equal(0, zero, 3);

        // 4.2%：只露出 20px 宽 → 可见宽 < 16px 的边界之外，但面积低于 8% → 回收。
        Assert.True(FreeLayoutModel.ShouldReclaim(1900, 100, 480, 300, main, out double small));
        Assert.InRange(small, 0.04, 0.05);

        // 21.9%：320x200 露出 70x200 → 保留。
        Assert.False(FreeLayoutModel.ShouldReclaim(1850, 100, 320, 200, main, out double visible));
        Assert.InRange(visible, 0.21, 0.22);

        // 幂等：回收目标位置一定通过同一判定。
        var (x, y) = FreeLayoutModel.ClampIntoWorkArea(2400, 300, 480, 300, main, 0);
        Assert.False(FreeLayoutModel.ShouldReclaim(x, y, 480, 300, main, out _));

        // DPI 变低仍可见：位置保留。
        Assert.False(FreeLayoutModel.ShouldReclaim(2500, 500, 480, 300, huge, out _));
    }

    [Fact]
    public void T9CardFullyBehindTaskbarIsReclaimed()
    {
        ScreenInfo screen = ScreenAt(0, 0, 1920, 1080, workHeight: 1040);

        // 整张卡压在任务栏区域：按工作区取交集为 0 → 必须回收。
        Assert.True(FreeLayoutModel.ShouldReclaim(0, 1040, 320, 40, screen, out double ratio));
        Assert.Equal(0, ratio, 3);

        // 只压住任务栏一半：可见宽高都够，仍保留。
        Assert.False(FreeLayoutModel.ShouldReclaim(0, 1020, 320, 40, screen, out _));
    }

    // ==================== T10：边缘条解析 ====================

    [Fact]
    public void T10ResolveFreeEdgeBarSidePrefersPerCardThenGlobal()
    {
        // 逐卡显式方向优先于全局。
        Assert.Equal(Settings.EdgeBarSideTop, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideRight, Settings.EdgeBarSideTop, 100, 100, 0, 0, 1920, 1040));

        // 逐卡为空 → 全局显式方向。
        Assert.Equal(Settings.EdgeBarSideBottom, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideBottom, "", 100, 100, 0, 0, 1920, 1040));

        // 全局 Auto：靠左取左、靠右取右。
        Assert.Equal(Settings.EdgeBarSideLeft, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideAuto, "", 100, 500, 0, 0, 1920, 1040));
        Assert.Equal(Settings.EdgeBarSideRight, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideAuto, "", 1800, 500, 0, 0, 1920, 1040));

        // 等距取左。
        Assert.Equal(Settings.EdgeBarSideLeft, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideAuto, "", 960, 500, 0, 0, 1920, 1040));
    }

    [Fact]
    public void T10ResolveVerticalAutoOnlyComparesTopAndBottom()
    {
        Assert.Equal(Settings.EdgeBarSideTop, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideAutoVertical, "", 1900, 100, 0, 0, 1920, 1040));
        Assert.Equal(Settings.EdgeBarSideBottom, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideAutoVertical, "", 10, 900, 0, 0, 1920, 1040));
        Assert.Equal(Settings.EdgeBarSideTop, Settings.ResolveFreeEdgeBarSide(
            Settings.EdgeBarSideAutoVertical, "", 10, 520, 0, 0, 1920, 1040));
    }

    // ==================== T11：归一化 ====================

    [Theory]
    [InlineData("", Settings.GridDensityNormal)]
    [InlineData("dense", Settings.GridDensityDense)]
    [InlineData("DENSE", Settings.GridDensityDense)]
    [InlineData("ultra", Settings.GridDensityNormal)]
    [InlineData(null, Settings.GridDensityNormal)]
    public void T11NormalizeGridDensityFallsBackToNormal(string value, string expected) =>
        Assert.Equal(expected, Settings.NormalizeGridDensity(value));

    [Theory]
    [InlineData("", Settings.GridDisplayFollow)]
    [InlineData("off", Settings.GridDisplayOff)]
    [InlineData("FULL", Settings.GridDisplayFull)]
    [InlineData("follow", Settings.GridDisplayFollow)]
    [InlineData("weird", Settings.GridDisplayFollow)]
    public void T11NormalizeGridDisplayFallsBackToFollow(string value, string expected) =>
        Assert.Equal(expected, Settings.NormalizeGridDisplay(value));

    [Theory]
    [InlineData("auto-h", Settings.EdgeBarSideAutoHorizontal)]
    [InlineData("AUTO-V", Settings.EdgeBarSideAutoVertical)]
    [InlineData("", Settings.EdgeBarSideAuto)]
    [InlineData("nonsense", Settings.EdgeBarSideAuto)]
    [InlineData("left", Settings.EdgeBarSideLeft)]
    public void T11NormalizeEdgeBarSideFullKeepsAutoDirections(string value, string expected) =>
        Assert.Equal(expected, Settings.NormalizeEdgeBarSideFull(value));

    [Fact]
    public void T11DescribeEdgeBarSideMatchesFreeLayoutWording()
    {
        Assert.Equal("跟随布局", Settings.DescribeEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeVertical));
        Assert.Equal("自动（左右）", Settings.DescribeEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeFree));
        Assert.Equal("自动（上下）", Settings.DescribeEdgeBarSide(Settings.EdgeBarSideAutoVertical, Settings.LayoutModeFree));
        Assert.Equal("左", Settings.DescribeEdgeBarSide(Settings.EdgeBarSideLeft, Settings.LayoutModeFree));
    }

    // ==================== T12：placement 归一化不创建、不改坐标 ====================

    [Fact]
    public void T12NormalizePlacementLeavesNullAlone()
    {
        var card = new CardSettings { Id = "a", Placement = null };

        Settings.NormalizePlacement(card);

        Assert.Null(card.Placement);
    }

    [Fact]
    public void T12NormalizePlacementKeepsCoordinatesAndCleansSide()
    {
        var card = new CardSettings
        {
            Id = "a",
            Placement = new CardPlacement { MonitorDevice = "  FAKE  ", X = -1234, Y = 900, EdgeBarSide = "AUTO-H", Z = -3 }
        };

        Settings.NormalizePlacement(card);

        Assert.NotNull(card.Placement);
        Assert.Equal("FAKE", card.Placement.MonitorDevice);
        Assert.Equal(-1234, card.Placement.X);
        Assert.Equal(900, card.Placement.Y);
        Assert.Equal(Settings.EdgeBarSideAutoHorizontal, card.Placement.EdgeBarSide);
        Assert.Equal(-3, card.Placement.Z);
    }

    // ==================== T13：拖动采样 ====================

    [Fact]
    public void T13SamplerIndexesP95ByCeiling()
    {
        Assert.Equal(0, FreeLayoutModel.DragPerfSampler.IndexOf(1, 0.95));
        Assert.Equal(18, FreeLayoutModel.DragPerfSampler.IndexOf(20, 0.95));
        Assert.Equal(0, FreeLayoutModel.DragPerfSampler.IndexOf(0, 0.95));
        Assert.Equal(99, FreeLayoutModel.DragPerfSampler.IndexOf(100, 1.0));
    }

    [Fact]
    public void T13SamplerSummarizeHandlesEmptyAndSingleFrame()
    {
        var sampler = new FreeLayoutModel.DragPerfSampler();

        var empty = sampler.Summarize();
        Assert.Equal(0, empty.P50);
        Assert.Equal(0, empty.P95);
        Assert.Equal(0, empty.Max);

        sampler.Add(3.5);
        var single = sampler.Summarize();
        Assert.Equal(3.5, single.P50);
        Assert.Equal(3.5, single.P95);
        Assert.Equal(3.5, single.Max);
    }

    [Fact]
    public void T13SamplerReportsP50P95MaxAndCapsFrames()
    {
        var sampler = new FreeLayoutModel.DragPerfSampler();
        for (int frame = 1; frame <= 100; frame++) sampler.Add(frame);

        var (p50, p95, max) = sampler.Summarize();
        Assert.Equal(50, p50);
        Assert.Equal(95, p95);
        Assert.Equal(100, max);
        Assert.Equal(100, sampler.FrameCount);

        for (int frame = 1; frame <= 700; frame++) sampler.Add(1);
        Assert.Equal(600, sampler.FrameCount);
    }

    // ==================== 跨屏落点：中心点决定归属 ====================

    [Fact]
    public void CrossDpiCenterOfBodyDecidesScreen()
    {
        ScreenInfo[] screens = Screens();

        // 左上角在主屏（100%）、本体宽 320 → 中心 1960 落在副屏：归属副屏，本体按 150% 放大。
        var placement = new CardPlacement { X = 1800, Y = 100 };
        var resolved = FreeLayoutModel.ResolveCardScreen(placement, 320, 200, screens, MainScreen());
        Assert.Same(screens[1], resolved.Screen);
        Assert.Equal(480, resolved.BodyWidth);

        // 左上角 1700 → 中心 1860 仍在主屏：归属主屏，本体保持 100% 尺寸。
        placement.X = 1700;
        resolved = FreeLayoutModel.ResolveCardScreen(placement, 320, 200, screens, MainScreen());
        Assert.Same(screens[0], resolved.Screen);
        Assert.Equal(320, resolved.BodyWidth);

        // 负坐标是合法跨屏位置，不被当成非法值清掉。
        placement.X = -200;
        resolved = FreeLayoutModel.ResolveCardScreen(placement, 320, 200, screens, MainScreen());
        Assert.Same(screens[0], resolved.Screen);
    }

    // ==================== P1：自由布局不得被迟到锚点覆盖 ====================

    [Theory]
    [InlineData(Settings.LayoutModeVertical)]
    [InlineData(Settings.LayoutModeHorizontal)]
    public void AnchorAppliesOutsideFreeLayout(string mode) =>
        Assert.True(OverlayWindow.ShouldApplyAnchor(mode));

    [Fact]
    public void AnchorDoesNotApplyInFreeLayout()
    {
        Assert.False(OverlayWindow.ShouldApplyAnchor(Settings.LayoutModeFree));
        // 空值按默认纵向处理，启动早期必须仍能写锚点。
        Assert.True(OverlayWindow.ShouldApplyAnchor(null));
    }

    [Fact]
    public void ColdStartSeedsByStackInsteadOfWindowPositions()
    {
        // 冷启动（上一轮模式为空）与自由内部重排都按叠放播种。
        Assert.False(FreeLayoutHost.SeedFromWindows(false, null));
        Assert.False(FreeLayoutHost.SeedFromWindows(true, Settings.LayoutModeFree));
        // 运行中从纵向 / 横向切到自由，窗口位置才是上一轮布局结果。
        Assert.True(FreeLayoutHost.SeedFromWindows(false, Settings.LayoutModeVertical));
        Assert.True(FreeLayoutHost.SeedFromWindows(false, Settings.LayoutModeHorizontal));
    }
}
