using System;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class CardSourceStateTests
{
    [Fact]
    public void FailedRefreshRetainsTimestampAndMarksOldResult()
    {
        var time = new DateTime(2026, 11, 29, 8, 9, 10, DateTimeKind.Utc);
        var state = new CardSourceState();
        state.Succeed(time);
        state.Fail("网络不可用");
        Assert.Equal(time, state.UpdatedUtc);
        Assert.Contains("旧数据", state.Describe(time, TimeSpan.FromMinutes(5)));
        Assert.Contains("网络不可用", state.Describe(time, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void LoadingAndStalenessNeverEraseLastSuccess()
    {
        var time = DateTime.UtcNow;
        var state = new CardSourceState();
        Assert.Contains("等待", state.Describe(time, TimeSpan.FromSeconds(5)));
        state.Begin();
        Assert.Contains("加载中", state.Describe(time, TimeSpan.FromSeconds(5)));
        state.Succeed(time);
        Assert.Contains("有效", state.Describe(time, TimeSpan.FromSeconds(5)));
        Assert.Contains("旧数据", state.Describe(time.AddSeconds(6), TimeSpan.FromSeconds(5)));
        state.Begin();
        Assert.Equal(time, state.UpdatedUtc);
    }

    [Fact]
    public void ValidityToggleHidesFreshnessButKeepsFailuresAndLineHeight()
    {
        var time = new DateTime(2026, 11, 29, 8, 9, 10, DateTimeKind.Utc);
        var state = new CardSourceState();
        state.Succeed(time);
        bool original = CardSourceState.ShowValidityMark;
        try
        {
            CardSourceState.ShowValidityMark = false;

            // 关闭后仍返回占位行（不换行空格），卡片底栏高度不塌。
            string hidden = state.Describe(time, TimeSpan.FromMinutes(5));
            Assert.Equal("\u00A0", hidden);
            Assert.Equal("每 5 分钟刷新", CardSourceState.Combine(hidden, "每 5 分钟刷新"));

            // 失败必须可见：可以隐藏时间戳，但不能把原因一起藏掉。
            state.Fail("网络不可用");
            string failed = state.Describe(time, TimeSpan.FromMinutes(5));
            Assert.Contains("网络不可用", failed);
            Assert.DoesNotContain("更新于", failed);

            state.Clear();
            Assert.Equal("\u00A0", state.Describe(time, TimeSpan.FromMinutes(5)));
        }
        finally
        {
            CardSourceState.ShowValidityMark = original;
        }
    }

    [Fact]
    public void RetryReportsActualAvailabilityAndClearDropsPreviousSongTimestamp()
    {
        var state = new CardSourceState();
        string id = Guid.NewGuid().ToString();
        bool active = false;
        state.RegisterRetry(id, () => active);
        Assert.False(CardSourceState.RequestRetry(id));
        active = true;
        Assert.True(CardSourceState.RequestRetry(id));
        state.Succeed(DateTime.UtcNow);
        state.Clear();
        Assert.False(state.HasResult);
        Assert.Contains("等待", state.Describe(DateTime.UtcNow, TimeSpan.FromSeconds(5)));
        GC.KeepAlive(state);
    }

    [Fact]
    public void CancellingRefreshRestoresLastResultInsteadOfLeavingLoadingState()
    {
        var time = DateTime.UtcNow;
        var state = new CardSourceState();
        state.Succeed(time);
        state.Begin();
        Assert.True(state.CancelLoading());
        Assert.Equal(time, state.UpdatedUtc);
        Assert.Contains("有效", state.Describe(time, TimeSpan.FromMinutes(5)));
        Assert.DoesNotContain("加载中", state.Describe(time, TimeSpan.FromMinutes(5)));
        Assert.False(state.CancelLoading());
        state.Clear();
        state.Begin();
        state.CancelLoading();
        Assert.Contains("等待", state.Describe(time, TimeSpan.FromMinutes(5)));
    }
}
