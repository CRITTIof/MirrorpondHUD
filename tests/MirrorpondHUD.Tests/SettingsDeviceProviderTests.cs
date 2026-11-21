using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 批次 A（P0-01/P0-03，2026-11-21 设置窗卡顿诊断 §3）的离线纯逻辑约束。
///
/// 这里不碰真实磁盘 / PDH：<see cref="MetricEngine"/> 把「按 DriveType 过滤」与「单盘探测」
/// 拆成了可注入 probe 的纯函数，<see cref="BackgroundSnapshot{T}"/> 的单飞 / 失败保留语义
/// 也可以完全在进程内构造。四条断言分别对应报告的三处根因：
///  · 顺序：网络盘 / 光驱 / 可移动盘绝不进入 IsReady 探测（否则断开的 Z: 单次等 7.4 秒）；
///  · 单飞：缓存过期时并发调用方只跑一轮枚举，等待方复用同一个 Task；
///  · 失败保留：单盘超时 / 枚举异常都不能把上一份快照清空，原因要能被界面读到；
///  · 超时收口：慢盘探测在毫秒级放弃等待，绝不陪等 SMB 的 7 秒。
/// </summary>
public sealed class SettingsDeviceProviderTests
{
    [Fact]
    public void NonFixedDrivesAreNeverProbed()
    {
        var all = new[]
        {
            new MetricEngine.DriveCandidate(@"Z:\", DriveType.Network),
            new MetricEngine.DriveCandidate(@"E:\", DriveType.Removable),
            new MetricEngine.DriveCandidate(@"D:\", DriveType.Fixed),
            new MetricEngine.DriveCandidate(@"F:\", DriveType.CDRom),
            new MetricEngine.DriveCandidate(@"G:\", DriveType.NoRootDirectory)
        };

        // 第一步：先按 DriveType 过滤，只有固定盘进入候选（顺序保持枚举顺序）。
        List<string> candidates = MetricEngine.SelectFixedDrives(all);
        Assert.Equal(new[] { @"D:\" }, candidates);

        Assert.Equal(new[] { @"C:\", @"D:\" }, MetricEngine.SelectFixedDrives(new[]
        {
            new MetricEngine.DriveCandidate(@"C:\", DriveType.Fixed),
            new MetricEngine.DriveCandidate(@"D:\", DriveType.Fixed)
        }));

        // 第二步：只对候选做卷查询。probe 就是生产代码里 IsReady + 容量的替身：
        // 只要实现把 IsReady 放回 DriveType 之前，Z: / E: / F: 就会出现在 probed 里。
        var probed = new List<string>();
        MetricEngine.DriveProbeBatch batch = MetricEngine.ProbeFixedDrives(candidates, name =>
        {
            probed.Add(name);
            return SnapshotResult<DriveSample>.Ok(new DriveSample { Name = name, FreeGb = 10, TotalGb = 100 });
        }, MetricEngine.DriveProbeTimeoutMs, MetricEngine.DriveEnumerationBudgetMs);

        Assert.Equal(new[] { @"D:\" }, probed);
        Assert.NotNull(batch.Drives);
        DriveSample sample = Assert.Single(batch.Drives);
        Assert.Equal(@"D:\", sample.Name);
        Assert.Null(batch.Warning);
    }

    [Fact]
    public async Task ConcurrentCallersShareOneEnumerationRound()
    {
        int calls = 0;
        using var started = new ManualResetEventSlim(false);
        using var gate = new ManualResetEventSlim(false);
        var snapshot = new BackgroundSnapshot<string>(() =>
        {
            Interlocked.Increment(ref calls);
            started.Set();                     // 让测试等到「第一轮已经开始」，避免抢先读计数
            // 卡住第一轮：模拟“枚举还在跑”的那段窗口，此时任何调用方都必须复用它。
            gate.Wait(TimeSpan.FromSeconds(5));
            return SnapshotResult<string>.Ok("就绪");
        }, 0, "单飞测试");

        Task first = snapshot.EnsureFresh();
        Task second = snapshot.EnsureFresh();

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, Volatile.Read(ref calls));         // 同一时刻只跑一轮
        Assert.True(snapshot.IsRefreshing);

        gate.Set();
        await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(snapshot.TryGet(out string value));
        Assert.Equal("就绪", value);
        Assert.Equal(1, Volatile.Read(ref calls));
        Assert.Equal(1L, snapshot.CompletedRounds);
        Assert.False(snapshot.IsRefreshing);
    }

    [Fact]
    public async Task FreshSnapshotIsReusedWithinTtl()
    {
        int calls = 0;
        var snapshot = new BackgroundSnapshot<string>(() =>
        {
            Interlocked.Increment(ref calls);
            return SnapshotResult<string>.Ok("值");
        }, 60000, "TTL 测试");

        Task first = snapshot.EnsureFresh();
        Assert.NotNull(first);
        await first.WaitAsync(TimeSpan.FromSeconds(5));

        // 60s TTL 内不再枚举：返回 null 表示“快照还新鲜，不用等”。
        Assert.Null(snapshot.EnsureFresh());
        Assert.Equal(1, Volatile.Read(ref calls));
    }

    [Fact]
    public async Task FailedRoundKeepsPreviousValueAndExposesWarning()
    {
        int round = 0;
        var snapshot = new BackgroundSnapshot<string>(() =>
        {
            if (Interlocked.Increment(ref round) == 1) return SnapshotResult<string>.Ok("旧值");
            return SnapshotResult<string>.Fail("SMB 超时 7400ms");
        }, 0, "失败保留测试");

        Task happy = snapshot.EnsureFresh();
        Assert.NotNull(happy);
        await happy.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(snapshot.TryGet(out string before));
        Assert.Equal("旧值", before);

        Task failing = snapshot.EnsureFresh();
        Assert.NotNull(failing);
        await failing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(snapshot.TryGet(out string after));
        Assert.Equal("旧值", after);                       // 失败没有覆盖上一份成功值
        Assert.Equal("SMB 超时 7400ms", snapshot.LastWarning);
        Assert.Equal(2L, snapshot.CompletedRounds);
    }

    [Fact]
    public async Task EnumeratorExceptionKeepsPreviousValue()
    {
        int round = 0;
        var snapshot = new BackgroundSnapshot<string>(() =>
        {
            if (Interlocked.Increment(ref round) == 1) return SnapshotResult<string>.Ok("可用");
            throw new InvalidOperationException("PDH 不可用");
        }, 0, "异常测试");

        Task happy = snapshot.EnsureFresh();
        Assert.NotNull(happy);
        await happy.WaitAsync(TimeSpan.FromSeconds(5));
        Task failing = snapshot.EnsureFresh();
        Assert.NotNull(failing);
        await failing.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(snapshot.TryGet(out string value));
        Assert.Equal("可用", value);
        Assert.Contains("PDH 不可用", snapshot.LastWarning);
    }

    [Fact]
    public void SlowDriveProbeTimesOutAndFailsRoundFast()
    {
        using var gate = new ManualResetEventSlim(false);
        var watch = Stopwatch.StartNew();

        MetricEngine.DriveProbeBatch batch = MetricEngine.ProbeFixedDrives(new[] { @"D:\" }, name =>
        {
            // 模拟断开的映射盘：IsReady 要走 SMB 重定向器超时（本机实测 7.4 秒）。
            gate.Wait(TimeSpan.FromSeconds(5));
            return SnapshotResult<DriveSample>.Ok(new DriveSample { Name = name });
        }, 20, 200);
        watch.Stop();

        Assert.Null(batch.Drives);                                        // 本轮失败：调用方保留上一份快照
        Assert.False(string.IsNullOrEmpty(batch.Warning));
        Assert.True(watch.ElapsedMilliseconds < 2000, $"超时收口失效：等了 {watch.ElapsedMilliseconds}ms");
        gate.Set();
    }

    [Fact]
    public void NotReadyFixedDriveIsSkippedWithoutFailingRound()
    {
        MetricEngine.DriveProbeBatch batch = MetricEngine.ProbeFixedDrives(new[] { @"D:\", @"E:\" }, name =>
        {
            if (name == @"D:\") return SnapshotResult<DriveSample>.Ok(new DriveSample { Name = name, FreeGb = 1, TotalGb = 2 });
            return SnapshotResult<DriveSample>.Ok(null);                  // 未就绪：跳过，但不算本轮失败
        }, MetricEngine.DriveProbeTimeoutMs, MetricEngine.DriveEnumerationBudgetMs);

        Assert.NotNull(batch.Drives);
        DriveSample sample = Assert.Single(batch.Drives);
        Assert.Equal(@"D:\", sample.Name);
        Assert.Null(batch.Warning);
    }

    // ==================== 冷缓存：占位项必须保留用户原选择 ====================
    // 下面三条读的是 SettingsDeviceCatalog 的**冷缓存**分支（本测试类不调用
    // BeginDeviceEnumeration，因此静态 provider 一直没预热）。它们守的是 S-05：
    // LoadUi 的 Fill* 在后台快照到位前就要填控件，ReadUi 随后按控件值写回设置，
    // 所以占位项一旦把 selected 洗成 0，用户的独立显卡 / 指定网卡选择就被静默改回默认。

    [Fact]
    public void ColdGpuOptionsPreserveConfiguredIndex()
    {
        List<string> items = SettingsDeviceCatalog.GetGpuOptions(2, out int index);

        // 与真实列表同语义：第 0 项是「汇总」，下拉框下标 = GpuIndex + 1。
        // 冷缓存也必须补齐到这个下标，否则 ReadUi 会把独立显卡选择写回别的 GPU / 汇总。
        Assert.Equal(3, index);
        Assert.Contains("GPU 2", items[index]);
    }

    [Fact]
    public void ColdAdapterOptionsPreserveConfiguredAdapter()
    {
        List<string> items = SettingsDeviceCatalog.GetAdapterOptions("Intel(R) Ethernet", out int index);

        Assert.Equal(1, index);
        Assert.Equal("Intel(R) Ethernet", items[index]);
    }

    [Fact]
    public void ColdDriveSnapshotIsReportedUnavailableInsteadOfEmptyResult()
    {
        string[] drives = SettingsDeviceCatalog.GetFixedDrives(out bool snapshotAvailable);

        // 还没枚举过 ≠ 没有固定磁盘：界面必须摆「保留原选择」的占位项，而不是「未检测到固定磁盘」。
        Assert.Empty(drives);
        Assert.False(snapshotAvailable);
    }
}
