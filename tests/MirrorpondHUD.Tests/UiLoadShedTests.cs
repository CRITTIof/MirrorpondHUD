using System;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// UI 帧预算闸门（<see cref="UiLoadShed"/>）的纯逻辑约束。
///
/// 这些断言保护的是两个现场问题：
/// ① 泵会不会被永久卡在低频档 —— 调用方是窗口可见性 / 位置事件，重复触发很常见；
/// ② 卡片会不会被错误冻结 —— 遮挡判定必须是「完全盖住才算」，露在外面的卡片继续动画。
/// </summary>
public sealed class UiLoadShedTests
{
    /// <summary>
    /// 静态闸门是进程级状态：每个用例先清空，避免用例之间互相污染
    /// （xunit 对同一个测试类内的用例是顺序执行的）。
    /// </summary>
    static void Reset()
    {
        foreach (string reason in UiLoadShed.ReasonsSnapshot()) UiLoadShed.Exit(reason);

        // Exit 会带走同原因的遮挡矩形；这里再按用例出现过的原因兜底清一次，
        // 保证任何一个用例的 finally 漏掉也不会把幽灵矩形带进下一个用例。
        UiLoadShed.ClearOccluder("设置窗口");
        UiLoadShed.ClearOccluder("命令行");
        UiLoadShed.ClearOccluder("没有登记过的原因");
    }

    public UiLoadShedTests() => Reset();

    [Fact]
    public void RepeatedEnterIsIdempotentAndSingleExitClears()
    {
        try
        {
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.Enter("设置窗口");
            Assert.True(UiLoadShed.Active);
            Assert.Equal(1, UiLoadShed.ReasonCount);

            // 三次 Enter 只登记一次：一次 Exit 就必须回到未降载。
            UiLoadShed.Exit("设置窗口");
            Assert.False(UiLoadShed.Active);
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
        }
    }

    [Fact]
    public void DifferentReasonsKeepShedActiveUntilAllReleased()
    {
        try
        {
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.Enter("命令行");
            Assert.Equal(2, UiLoadShed.ReasonCount);
            Assert.True(UiLoadShed.IsRaised("设置窗口"));
            Assert.True(UiLoadShed.IsRaised("命令行"));

            UiLoadShed.Exit("设置窗口");
            Assert.True(UiLoadShed.Active);
            Assert.False(UiLoadShed.IsRaised("设置窗口"));
            Assert.True(UiLoadShed.IsRaised("命令行"));

            UiLoadShed.Exit("命令行");
            Assert.False(UiLoadShed.Active);
            Assert.Equal(0, UiLoadShed.ReasonCount);
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
            UiLoadShed.Exit("命令行");
        }
    }

    [Fact]
    public void ExitOfUnknownReasonDoesNotReleaseOthers()
    {
        try
        {
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.Exit("没有登记过的原因");
            Assert.True(UiLoadShed.Active);
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
        }
    }

    [Fact]
    public void RepeatedExitIsIdempotent()
    {
        UiLoadShed.Enter("设置窗口");
        UiLoadShed.Exit("设置窗口");
        UiLoadShed.Exit("设置窗口");
        UiLoadShed.Exit("设置窗口");
        Assert.False(UiLoadShed.Active);
        Assert.Equal(0, UiLoadShed.ReasonCount);
    }

    [Fact]
    public void EnterAfterExitReactivates()
    {
        UiLoadShed.Enter("设置窗口");
        UiLoadShed.Exit("设置窗口");
        Assert.False(UiLoadShed.Active);

        UiLoadShed.Enter("设置窗口");
        Assert.True(UiLoadShed.Active);
        UiLoadShed.Exit("设置窗口");
    }

    [Fact]
    public void BlankReasonIsIgnored()
    {
        UiLoadShed.Enter("");
        UiLoadShed.Enter("   ");
        UiLoadShed.Enter(null);
        Assert.False(UiLoadShed.Active);
        Assert.Equal("", UiLoadShed.Current);
    }

    [Fact]
    public void CurrentListsRegisteredReasons()
    {
        try
        {
            UiLoadShed.Enter("设置窗口");
            Assert.Contains("设置窗口", UiLoadShed.Current, StringComparison.Ordinal);

            UiLoadShed.Enter("命令行");
            string current = UiLoadShed.Current;
            Assert.Contains("设置窗口", current, StringComparison.Ordinal);
            Assert.Contains("命令行", current, StringComparison.Ordinal);
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
            UiLoadShed.Exit("命令行");
        }

        Assert.Equal("", UiLoadShed.Current);
    }

    // ==================== 遮挡 ====================

    [Fact]
    public void OcclusionRequiresFullCoverage()
    {
        var occluder = new ScreenRect(0, 0, 100, 100);
        try
        {
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.SetOccluder("设置窗口", occluder);

            // 完全盖住（含贴边）才算遮挡。
            Assert.True(UiLoadShed.IsOccluded(new ScreenRect(20, 20, 80, 80)));
            Assert.True(UiLoadShed.IsOccluded(occluder));

            // 露出一条边就必须继续动画：用户看得见冻结的画面。
            Assert.False(UiLoadShed.IsOccluded(new ScreenRect(20, 20, 120, 80)));
            Assert.False(UiLoadShed.IsOccluded(new ScreenRect(-10, 20, 60, 80)));

            // 空矩形不可能被遮住。
            Assert.False(UiLoadShed.IsOccluded(default(ScreenRect)));
            Assert.False(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 10, 50)));
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
        }
    }

    [Fact]
    public void OcclusionIsIgnoredWithoutForegroundReason()
    {
        // 没有登记原因时，即使有人误设了遮挡矩形也不能冻结卡片：
        // 宁可全速运行，也不要停在错误的低频档。
        UiLoadShed.SetOccluder("没有登记过的原因", new ScreenRect(0, 0, 100, 100));
        Assert.False(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 20, 20)));

        UiLoadShed.Enter("设置窗口");
        UiLoadShed.SetOccluder("设置窗口", new ScreenRect(0, 0, 100, 100));
        Assert.True(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 20, 20)));

        UiLoadShed.Exit("设置窗口");
        Assert.False(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 20, 20)));
    }

    [Fact]
    public void OccluderForUnregisteredReasonIsIgnored()
    {
        try
        {
            UiLoadShed.Enter("设置窗口");

            // 没 Enter 过的原因留下矩形不能生效：漏配对的 SetOccluder 会变成永久幽灵遮挡，
            // 而它对应的窗口可能根本没在前台。
            UiLoadShed.SetOccluder("没有登记过的原因", new ScreenRect(0, 0, 100, 100));
            Assert.False(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 20, 20)));

            UiLoadShed.SetOccluder("设置窗口", new ScreenRect(0, 0, 100, 100));
            Assert.True(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 20, 20)));
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
        }
    }

    [Fact]
    public void ExitDropsItsOccluderSoCardsCannotStayFrozen()
    {
        UiLoadShed.Enter("设置窗口");
        UiLoadShed.SetOccluder("设置窗口", new ScreenRect(0, 0, 400, 400));
        Assert.True(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 100, 100)));

        // 设置窗关掉：原因和矩形必须一起走，否则卡片会永久停在冻结状态。
        UiLoadShed.Exit("设置窗口");
        Assert.False(UiLoadShed.Active);
        Assert.Equal(default(ScreenRect), UiLoadShed.OccluderBounds);
        Assert.False(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 100, 100)));
    }

    [Fact]
    public void EachReasonKeepsItsOwnOccluder()
    {
        try
        {
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.Enter("命令行");
            UiLoadShed.SetOccluder("设置窗口", new ScreenRect(0, 0, 100, 100));
            UiLoadShed.SetOccluder("命令行", new ScreenRect(300, 300, 400, 400));

            // 并集：两个原因各覆盖一块区域。
            Assert.True(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 50, 50)));
            Assert.True(UiLoadShed.IsOccluded(new ScreenRect(310, 310, 350, 350)));

            // 退出一个原因只丢它自己的矩形。
            UiLoadShed.Exit("命令行");
            Assert.False(UiLoadShed.IsOccluded(new ScreenRect(310, 310, 350, 350)));
            Assert.True(UiLoadShed.IsOccluded(new ScreenRect(10, 10, 50, 50)));
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
            UiLoadShed.Exit("命令行");
        }
    }

    [Fact]
    public void LevelForFallsBackToForegroundWhenBoundsCannotBeMeasured()
    {
        // 未降载时任何元素都是全速。
        Assert.Equal(UiLoadShedLevel.None, UiLoadShed.LevelFor(null));

        try
        {
            UiLoadShed.Enter("设置窗口");
            UiLoadShed.SetOccluder("设置窗口", new ScreenRect(0, 0, 100, 100));

            // 量不到矩形（离屏 / 未挂载 / null）时只能降频，不能判定遮挡：
            // 错误冻结一张露在外面的卡片比多画一帧严重得多。
            Assert.Equal(UiLoadShedLevel.Foreground, UiLoadShed.LevelFor(null));
        }
        finally
        {
            UiLoadShed.Exit("设置窗口");
        }
    }

    [Fact]
    public void ScreenRectContainsOnlyWhenFullyInside()
    {
        var outer = new ScreenRect(0, 0, 200, 100);

        Assert.True(outer.Contains(new ScreenRect(0, 0, 200, 100)));   // 同尺寸
        Assert.True(outer.Contains(new ScreenRect(50, 25, 150, 75)));  // 内部
        Assert.True(outer.Contains(new ScreenRect(0, 0, 100, 100)));   // 贴左边
        Assert.False(outer.Contains(new ScreenRect(0, 0, 201, 100)));  // 右侧多 1px
        Assert.False(outer.Contains(new ScreenRect(-1, 0, 100, 100))); // 左侧多 1px
        Assert.False(outer.Contains(default));                          // 空矩形
        Assert.False(default(ScreenRect).Contains(new ScreenRect(0, 0, 10, 10)));
    }
}
