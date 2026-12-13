using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MirrorpondHUD.Core;

/// <summary>后台采样线程：CPU / GPU / 内存 / 磁盘 / 网络 / 分区 / NVIDIA。</summary>
public sealed class MetricEngine : IDisposable
{
    public const string CpuPath = @"\Processor Information(_Total)\% Processor Time";
    public const string GpuPath = @"\GPU Engine(*engtype_3D)\Utilization Percentage";
    public const string DiskTimePath = @"\PhysicalDisk(_Total)\% Disk Time";
    public const string DiskReadPath = @"\PhysicalDisk(_Total)\Disk Read Bytes/sec";
    public const string DiskWritePath = @"\PhysicalDisk(_Total)\Disk Write Bytes/sec";
    public const string NetRxPath = @"\Network Interface(*)\Bytes Received/sec";
    public const string NetTxPath = @"\Network Interface(*)\Bytes Sent/sec";

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    static readonly string[] AdapterExcludes =
    {
        "loopback", "isatap", "teredo", "pseudo", "wan miniport", "bluetooth", "6to4", "ip-tunnel", "tunnel"
    };

    readonly PdhQuery _pdh;
    readonly NvidiaSmi _nvidia = new();

    // P1-9：
    //  · _pdhGate 保护 PDH 句柄 —— 采样线程和 UI 线程（设置变更后重新解析适配器）都可能碰；
    //  · 不再有共享的 _buffer：每次读计数器都用局部 List，UI/采样不会并发 Clear/Add 同一个 List；
    //  · _settings 用 volatile：UI 线程只换引用，采样线程每轮读一次；
    //  · _adapterDirty 是 UI → 采样线程的唯一信号：UI 不碰 PDH，只置脏标志。
    readonly object _pdhGate = new();

    volatile Settings _settings;
    Thread _thread;
    volatile bool _running;
    volatile string _resolvedAdapter = "";
    volatile bool _adapterDirty;
    DateTime _nextAdapterCheckUtc = DateTime.MinValue;

    // W2-06 + P0-01/P0-03（2026-11-21 设置窗卡顿诊断 §3）：
    //  · 剩余空间是分钟级变化量，采样默认 500ms 一轮，逐分区查询是纯设备 IO，按 5s 刷新；
    //  · 旧实现把枚举放在调用方线程上：设置窗 FillDrives（UI 线程）与采样线程缓存过期时各跑一遍
    //    卷查询；遇到断开的映射网络盘，单次 DriveInfo.IsReady 实测 7.4 秒 —— 开窗 / Reload /
    //    换主题整窗冻结，采样也出现「5 秒采样、8 秒不采样」的锯齿；
    //  · 新实现：调用方只读已发布的不可变快照，缓存过期只请求一次后台枚举（单飞，等待方复用
    //    同一个 Task）；枚举失败保留上一份快照并 Log.Warn，UI 与采样线程永远不等卷查询。
    //  · 已发布的 List 绝不原地 Clear/Add：旧快照可能正被 UI 线程/卡片读（P1-9 的同一类问题）。
    const int DriveCacheMs = 5000;

    /// <summary>单盘卷查询（IsReady + 容量）的超时上限；SMB 不可达时 IsReady 会等 7s 以上。</summary>
    internal const int DriveProbeTimeoutMs = 300;

    /// <summary>整轮固定盘枚举的时间上限；超出的盘本轮放弃，留给下一轮刷新。</summary>
    internal const int DriveEnumerationBudgetMs = 1000;

    static readonly BackgroundSnapshot<List<DriveSample>> DriveSnapshots =
        new(EnumerateFixedDrives, DriveCacheMs, "固定磁盘枚举", new LogThrottle("固定磁盘枚举", 60000));

    /// <summary>没有快照时的只读占位（采样侧过滤前先用它，避免每轮 new）。</summary>
    static readonly List<DriveSample> NoDriveSnapshot = new();

    readonly List<DriveSample> _driveScratch = new();
    List<DriveSample> _drivePublished;

    public event Action<MetricsSnapshot> Updated;

    public string ResolvedAdapter => _resolvedAdapter;

    public MetricEngine(Settings settings)
    {
        _settings = settings;
        _pdh = new PdhQuery();
    }

    public bool Start()
    {
        if (_thread is not null) return true;

        bool any = false;
        // P1-9：PDH 句柄统一在 _pdhGate 里访问。
        lock (_pdhGate)
        {
            any |= _pdh.TryAdd(CpuPath);
            any |= _pdh.TryAdd(GpuPath);
            any |= _pdh.TryAdd(DiskTimePath);
            any |= _pdh.TryAdd(DiskReadPath);
            any |= _pdh.TryAdd(DiskWritePath);
            any |= _pdh.TryAdd(NetRxPath);
            any |= _pdh.TryAdd(NetTxPath);

            // 预热：第一次 collect 只是建立基线；第二次移到采样线程，UI 线程不再 Sleep（P-12）。
            _pdh.Collect();
        }
        Interlocked.Exchange(ref _warmupPending, 1);

        // UI 线程不解析适配器：只置脏标志，交给采样线程在第一轮里做（P1-9）。
        _adapterDirty = true;

        // P0-01：启动时预热一次固定盘快照（后台线程，不阻塞）。设置窗通常在几秒后才打开，
        // 届时已有可用快照，不必先摆「正在检测」的占位项。
        RequestDriveRefresh();

        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "MirrorpondHUD.Metrics" };
        _thread.Start();
        Log.Info($"采样线程已启动，计数器 {(any ? "正常" : "全部失败")}");
        return any;
    }

    public void UpdateSettings(Settings settings)
    {
        _settings = settings;
        // P-18：多卡时把设置里的 GPU 选择交给 nvidia-smi 解析。
        _nvidia.GpuIndex = settings is null ? -1 : settings.Data.GpuIndex;

        // P1-9：UI 线程（OverlayController 应用设置）只投递「配置已变」标志。
        // 适配器解析、PDH 读取全部留在采样线程，避免 UI 与采样线程并发碰同一份
        // PDH 状态 / 同一个 List。
        _adapterDirty = true;
    }

    public void Stop()
    {
        _running = false;
        Thread t = _thread;
        _thread = null;
        if (t is not null && t.IsAlive)
        {
            try { t.Join(1500); } catch { }
        }
    }

    void Loop()
    {
        while (_running)
        {
            // 首轮预热：PDH 需要两次 collect 才有速率值；放在采样线程，UI 线程不阻塞。
            if (Interlocked.Exchange(ref _warmupPending, 0) == 1)
            {
                Thread.Sleep(250);
                lock (_pdhGate) { _pdh.Collect(); }
            }

            try
            {
                MetricsSnapshot snapshot = Sample();
                _loopFailure.Success();
                Action<MetricsSnapshot> handler = Updated;
                if (handler is not null) handler(snapshot);
            }
            catch (Exception ex)
            {
                // 正常退出时 PDH 句柄可能已释放，不必当成错误刷日志。
                if (_running) _loopFailure.Failure($"采样循环异常: {ex.Message}");
            }

            int interval = 500;
            Settings current = _settings;
            if (current is not null) interval = Math.Max(100, current.Behavior.RefreshMs);

            for (int slept = 0; slept < interval && _running; slept += 50)
                Thread.Sleep(50);
        }
    }

    int _sampleCount;

    // §6：PDH 采集失败的节流日志（状态转移 + 60s 最小间隔，不随采样节奏刷屏）。
    readonly LogThrottle _pdhFailure = new("PDH 采样", 60000);
    // P-13：采样线程整体异常同样节流，避免持续坏掉时每 100–500ms 一条 Error。
    readonly LogThrottle _loopFailure = new("采样循环", 60000);
    // P-12：首轮预热标记（1 = 采样线程需要再做一次 collect + 等待）。
    int _warmupPending;

    public MetricsSnapshot Sample()
    {
        Settings s = _settings;
        var snap = new MetricsSnapshot { Timestamp = DateTime.Now };
        snap.Warmup = Interlocked.Increment(ref _sampleCount) == 1;

        bool collected;
        lock (_pdhGate) { collected = _pdh.Collect(); }
        if (collected)
        {
            snap.Error = null;
            // §6：PDH 恢复打点（失败→恢复记一条 Info，平时无输出）。
            _pdhFailure.Success();
        }
        else
        {
            // §6：以前只在快照里塞 Error 字符串；持续性失败只在日志里也留痕（节流）。
            _pdhFailure.Failure("PDH 收集失败（计数器路径或权限问题，UI 显示「数据不可用」）");
            snap.Error = "PDH 采集失败";
        }

        if (s.Data.ShowCpu) snap.CpuPercent = Clamp01(ReadSum(CpuPath));
        if (s.Data.ShowGpu) SampleGpu(snap, s);
        if (s.Data.ShowDisk) SampleDisk(snap);
        if (s.Data.ShowNetwork) SampleNetwork(snap);

        SampleMemory(snap);

        if (s.Data.ShowDisk) SampleDrives(snap, s);
        if (s.Data.ShowNvidia)
        {
            _nvidia.Sample(s.Data.NvidiaIntervalMs);
            snap.Nvidia = _nvidia.Current;
        }

        return snap;
    }

    void SampleGpu(MetricsSnapshot snap, Settings s)
    {
        // 局部 List：原来用共享 _buffer，UI 线程保存设置时可能和采样线程同时
        // Clear/Add 同一个 List（P1-7..P1-9 里的 P1-9）。
        var instances = new List<InstanceValue>(64);
        lock (_pdhGate)
        {
            if (!_pdh.TryRead(GpuPath, instances)) return;
        }

        var byLuid = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var keys = new List<string>();
        double total = 0;

        for (int i = 0; i < instances.Count; i++)
        {
            InstanceValue item = instances[i];
            string luid = ExtractLuid(item.Name);
            if (!byLuid.TryGetValue(luid, out var acc))
            {
                acc = 0;
                keys.Add(luid);
            }
            acc += item.Value;
            byLuid[luid] = acc;
            total += item.Value;
        }

        total = Clamp01(total);
        snap.GpuAvailable = instances.Count > 0;

        // A4-04：序号必须走 GpuIdentity，和设置页 / 自检的「GPU 数量」同一口径；
        // 排序放在这里做会漏掉「枚举顺序」这个隐藏语义，后续再改就没人知道哪里才是唯一定义。
        int index = s.Data.GpuIndex;
        List<string> ordered = GpuIdentity.OrderedLuids(keys);
        if (index >= 0 && index < ordered.Count)
            snap.GpuPercent = Clamp01(byLuid[ordered[index]]);
        else
            snap.GpuPercent = total;
    }

    static string ExtractLuid(string instanceName)
    {
        if (string.IsNullOrEmpty(instanceName)) return "";
        int start = instanceName.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return instanceName;

        int end = instanceName.IndexOf("_phys", start, StringComparison.OrdinalIgnoreCase);
        if (end < 0) return instanceName.Substring(start);
        return instanceName.Substring(start, end - start);
    }

    void SampleDisk(MetricsSnapshot snap)
    {
        snap.DiskPercent = Clamp01(ReadSum(DiskTimePath));
        snap.DiskReadBps = Math.Max(0, ReadSum(DiskReadPath));
        snap.DiskWriteBps = Math.Max(0, ReadSum(DiskWritePath));
    }

    /// <summary>加锁读一次计数器总和（P1-9：PDH 句柄只在 _pdhGate 里访问）。</summary>
    double ReadSum(string path)
    {
        lock (_pdhGate) { return _pdh.ReadSum(path); }
    }

    void SampleNetwork(MetricsSnapshot snap)
    {
        // UI 线程只置 _adapterDirty，适配器解析在采样线程这里做（P1-9）。
        bool dirty = _adapterDirty;
        if (dirty) _adapterDirty = false;
        EnsureAdapter(dirty);

        string adapter = _resolvedAdapter;
        snap.NetAdapter = adapter;
        if (string.IsNullOrEmpty(adapter)) return;

        // 每次都用局部 List，绝不共享（P1-9）。
        var rx = new List<InstanceValue>(32);
        lock (_pdhGate) { _pdh.TryRead(NetRxPath, rx); }
        if (rx.Count > 0) snap.NetDownBps = Math.Max(0, FindValue(rx, adapter));

        var tx = new List<InstanceValue>(32);
        lock (_pdhGate) { _pdh.TryRead(NetTxPath, tx); }
        if (tx.Count > 0) snap.NetUpBps = Math.Max(0, FindValue(tx, adapter));
    }

    static double FindValue(List<InstanceValue> list, string name)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return list[i].Value;
        }
        return 0;
    }

    void EnsureAdapter(bool force)
    {
        if (!force && !string.IsNullOrEmpty(_resolvedAdapter))
        {
            if (DateTime.UtcNow < _nextAdapterCheckUtc) return;
            _nextAdapterCheckUtc = DateTime.UtcNow.AddSeconds(5);
        }
        else
        {
            _nextAdapterCheckUtc = DateTime.UtcNow.AddSeconds(5);
        }

        Settings current = _settings;
        string wanted = current is null ? "" : current.Data.NetworkAdapter;

        // 局部 List（P1-9）：原来传共享 _buffer，UI/采样并发时会与 Clear/Add 撞车。
        var instances = new List<InstanceValue>(32);
        lock (_pdhGate) { _pdh.TryRead(NetRxPath, instances); }

        if (instances.Count == 0)
        {
            _resolvedAdapter = wanted ?? "";
            return;
        }

        if (!string.IsNullOrEmpty(wanted) && HasName(instances, wanted))
        {
            _resolvedAdapter = wanted;
            return;
        }

        string best = "";
        double bestValue = -1;
        for (int i = 0; i < instances.Count; i++)
        {
            InstanceValue item = instances[i];
            if (!IsRealAdapter(item.Name)) continue;
            if (item.Value > bestValue)
            {
                bestValue = item.Value;
                best = item.Name;
            }
        }

        _resolvedAdapter = best;
        if (!string.IsNullOrEmpty(wanted) && !string.Equals(wanted, best, StringComparison.OrdinalIgnoreCase))
        {
            // W2-07：配置的网卡不在实例列表里 = 实例集合可能变了（拔插 / 换 USB 网卡），
            // 让设置页下次枚举丢掉缓存重查，不必干等 60s 兜底过期。
            PdhQuery.InvalidateInstanceCache();
            Log.Warn($"配置的网卡未找到: {wanted}，自动改用: {best}");
        }
    }

    static bool HasName(List<InstanceValue> list, string name)
    {
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static bool IsRealAdapter(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string lower = name.ToLowerInvariant();
        for (int i = 0; i < AdapterExcludes.Length; i++)
            if (lower.Contains(AdapterExcludes[i])) return false;
        return true;
    }

    void SampleMemory(MetricsSnapshot snap)
    {
        var status = new MemoryStatusEx();
        status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
        if (!GlobalMemoryStatusEx(ref status)) return;

        const double gb = 1024.0 * 1024.0 * 1024.0;
        snap.MemTotalGb = status.TotalPhys / gb;
        snap.MemUsedGb = (status.TotalPhys - status.AvailPhys) / gb;
        snap.MemPercent = status.MemoryLoad;
    }

    /// <summary>
    /// 当前固定分区的快照（按白名单过滤）；快照由后台单飞枚举维护，见 <see cref="DriveSnapshots"/>。
    /// 返回的 List 是本次调用私有的，调用方可以持有/改写。
    /// </summary>
    public static List<DriveSample> ReadDrives(List<string> whitelist)
    {
        // P0-01：任何调用方（设置窗 UI 线程 / 采样线程）都不再同步枚举，只读快照 + 请求后台刷新。
        RequestDriveRefresh();
        List<DriveSample> all = CurrentDriveSnapshot;
        if (all is null) return new List<DriveSample>();
        if (whitelist is null || whitelist.Count == 0) return new List<DriveSample>(all);

        var result = new List<DriveSample>(all.Count);
        for (int i = 0; i < all.Count; i++)
            if (whitelist.Contains(all[i].Name)) result.Add(all[i]);
        return result;
    }

    /// <summary>
    /// 最近一份成功枚举的固定分区快照（只读，调用方不得原地改）。null = 还没有成功过
    /// （冷缓存或枚举一直失败）：此时界面只能摆「保留原选择」的占位项，不能报「未检测到磁盘」。
    /// </summary>
    internal static List<DriveSample> CurrentDriveSnapshot =>
        DriveSnapshots.TryGet(out List<DriveSample> drives) ? drives : null;

    /// <summary>后台固定盘枚举是否还在跑（设置窗据此决定「稍后回填」）。</summary>
    internal static bool IsDriveRefreshPending => DriveSnapshots.IsRefreshing;

    /// <summary>最近一轮固定盘枚举失败的原因；null = 最近一轮成功（或还没跑过）。</summary>
    internal static string LastDriveWarning => DriveSnapshots.LastWarning;

    /// <summary>请求一轮后台固定盘枚举（非阻塞 + 单飞）；返回本轮 Task，null = 快照还新鲜。</summary>
    internal static Task RequestDriveRefresh() => DriveSnapshots.EnsureFresh();

    /// <summary>
    /// 固定盘枚举（后台线程执行，P0-01）：
    ///  · 先读 DriveType，只把 Fixed 交给 IsReady（顺序是根因修复，见 <see cref="SelectFixedDrives"/>）；
    ///  · 单盘 300ms、整轮 1000ms 超时；失败返回 HasValue=false，调用方保留上一份快照。
    /// </summary>
    static SnapshotResult<List<DriveSample>> EnumerateFixedDrives()
    {
        var candidates = new List<DriveCandidate>();
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    // 顺序即修复：DriveType 只查设备类型，IsReady 才会去碰卷（网络盘会走 SMB 超时）。
                    candidates.Add(new DriveCandidate(drive.Name, drive.DriveType));
                }
                catch (Exception ex)
                {
                    // X-9：单个分区的类型查询失败不能让整段磁盘采样静默变空。
                    Log.Warn($"读取分区 {drive?.Name} 的类型失败: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            return SnapshotResult<List<DriveSample>>.Fail($"读取分区列表失败: {ex.Message}");
        }

        var watch = Stopwatch.StartNew();
        DriveProbeBatch batch = ProbeFixedDrives(SelectFixedDrives(candidates), ProbeFixedDrive,
                                                DriveProbeTimeoutMs, DriveEnumerationBudgetMs);
        if (batch.Drives is null) return SnapshotResult<List<DriveSample>>.Fail(batch.Warning);

        // P0-01 验收证据：慢盘（断开的网络盘已被类型过滤，剩下的是休眠 / 加密固定盘）只在后台
        // 线程上等，且整轮 ≤1s。超过 100ms 才记 Info，正常机器保持安静。
        if (watch.ElapsedMilliseconds > 100)
            Log.Info($"固定磁盘枚举耗时 {watch.ElapsedMilliseconds}ms（{batch.Drives.Count} 块）：后台线程完成，UI 线程未等待");
        return SnapshotResult<List<DriveSample>>.Ok(batch.Drives);
    }

    /// <summary>
    /// 纯逻辑：按 DriveType 过滤出固定盘（保持枚举顺序）。
    /// 抽成独立方法是为了离线单测「网络盘 / 光驱 / 可移动盘绝不进入 IsReady 探测」。
    /// </summary>
    internal static List<string> SelectFixedDrives(IReadOnlyList<DriveCandidate> all)
    {
        var names = new List<string>(all is null ? 0 : all.Count);
        if (all is null) return names;
        for (int i = 0; i < all.Count; i++)
            if (all[i].Type == DriveType.Fixed) names.Add(all[i].Name);
        return names;
    }

    /// <summary>磁盘类型快照（纯数据，便于离线单测：DriveInfo 在测试里造不出假盘）。</summary>
    internal readonly struct DriveCandidate
    {
        public DriveCandidate(string name, DriveType type)
        {
            Name = name;
            Type = type;
        }

        public string Name { get; }

        public DriveType Type { get; }
    }

    /// <summary>
    /// 一轮固定盘探测的结果：<see cref="Drives"/> 为 null 表示本轮失败（调用方保留上一份快照）；
    /// 非 null 时即使为空列表也是「确实没有固定盘」的有效结果。
    /// </summary>
    internal readonly struct DriveProbeBatch
    {
        public DriveProbeBatch(List<DriveSample> drives, string warning)
        {
            Drives = drives;
            Warning = warning;
        }

        public List<DriveSample> Drives { get; }

        public string Warning { get; }
    }

    /// <summary>
    /// 对候选盘并行做卷查询，按单盘 / 整轮超时收口（可离线单测：probe 注入）。
    /// 超时的盘会被放弃等待，其后台上仍在跑的查询结果被丢弃 —— 这是有意的：
    /// 断开的网络盘 IsReady 要等 7s 以上，等它等于把 UI / 采样线程再堵一次。
    /// </summary>
    internal static DriveProbeBatch ProbeFixedDrives(IReadOnlyList<string> names,
        Func<string, SnapshotResult<DriveSample>> probe, int perDriveTimeoutMs, int budgetMs)
    {
        if (names is null || names.Count == 0) return new DriveProbeBatch(new List<DriveSample>(), null);

        var tasks = new Task<SnapshotResult<DriveSample>>[names.Count];
        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            tasks[i] = Task.Run(() => SafeProbe(probe, name));
        }

        var drives = new List<DriveSample>(names.Count);
        string warning = null;
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < tasks.Length; i++)
        {
            int budgetLeft = budgetMs - (int)watch.ElapsedMilliseconds;
            if (budgetLeft <= 0)
            {
                warning = $"枚举固定磁盘超过 {budgetMs}ms 上限，本轮放弃 {names[i]} 及其后 {tasks.Length - i} 个盘";
                break;
            }

            int waitMs = Math.Min(perDriveTimeoutMs, budgetLeft);
            if (!tasks[i].Wait(waitMs))
            {
                warning = $"查询磁盘 {names[i]} 超过 {waitMs}ms（断开的网络盘 / 休眠磁盘），本轮跳过";
                continue;
            }

            SnapshotResult<DriveSample> result = tasks[i].Result;
            if (!result.HasValue)
            {
                warning = result.Warning;
                continue;
            }

            // Value == null：这块固定盘当前未就绪（加密未解锁 / 刚拔出），跳过但不算本轮失败。
            if (result.Value is not null) drives.Add(result.Value);
        }

        return new DriveProbeBatch(warning is null ? drives : null, warning);
    }

    /// <summary>probe 里的异常不能让 Task 变 Faulted（否则 <see cref="Task.Wait(int)"/> 会抛 AggregateException）。</summary>
    static SnapshotResult<DriveSample> SafeProbe(Func<string, SnapshotResult<DriveSample>> probe, string name)
    {
        try
        {
            return probe(name);
        }
        catch (Exception ex)
        {
            return SnapshotResult<DriveSample>.Fail($"查询磁盘 {name} 失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 单块固定盘的卷查询。只会收到 <see cref="SelectFixedDrives"/> 过滤后的名字，
    /// 所以这里的 IsReady 不会再碰网络盘 / 光驱 / 可移动盘。
    /// </summary>
    static SnapshotResult<DriveSample> ProbeFixedDrive(string name)
    {
        const double gb = 1024.0 * 1024.0 * 1024.0;
        try
        {
            var drive = new DriveInfo(name);
            if (!drive.IsReady) return SnapshotResult<DriveSample>.Ok(null);
            return SnapshotResult<DriveSample>.Ok(new DriveSample
            {
                Name = drive.Name,
                FreeGb = drive.AvailableFreeSpace / gb,
                TotalGb = drive.TotalSize / gb
            });
        }
        catch (Exception ex)
        {
            // X-9：单个分区枚举失败不能让整段磁盘采样静默变空。
            return SnapshotResult<DriveSample>.Fail($"枚举分区 {name} 失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 采样侧填充分区：只触发后台刷新 + 读快照，内容与上一轮相同就复用上一次发布的 List
    /// （采样线程单线程，但已发布的快照会被 UI 线程读，所以绝不能原地 Clear/Add）。
    /// P0-03：采样线程绝不在这里等卷查询 —— 旧实现缓存过期时同步枚举，断网盘下每 5 秒
    /// 卡 8 秒，期间 CPU/GPU/内存/网络也一起停更（5s/8s 锯齿）。
    /// </summary>
    void SampleDrives(MetricsSnapshot snap, Settings s)
    {
        RequestDriveRefresh();
        List<DriveSample> all = CurrentDriveSnapshot ?? NoDriveSnapshot;
        List<string> whitelist = s.Data.DiskDrives;
        bool filtered = whitelist is not null && whitelist.Count > 0;

        _driveScratch.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            DriveSample drive = all[i];
            if (filtered && !whitelist.Contains(drive.Name)) continue;
            _driveScratch.Add(drive);
        }

        if (_drivePublished is null || !SameDrives(_drivePublished, _driveScratch))
            _drivePublished = new List<DriveSample>(_driveScratch);

        snap.Drives = _drivePublished;
    }

    static bool SameDrives(List<DriveSample> a, List<DriveSample> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i].Name, b[i].Name, StringComparison.Ordinal)) return false;
            if (a[i].FreeGb != b[i].FreeGb) return false;
            if (a[i].TotalGb != b[i].TotalGb) return false;
        }
        return true;
    }

    public static string[] GetFixedDrives()
    {
        List<DriveSample> drives = ReadDrives(null);
        var names = new string[drives.Count];
        for (int i = 0; i < drives.Count; i++) names[i] = drives[i].Name;
        return names;
    }

    public static string[] GetNetworkAdapters()
    {
        string[] raw = PdhQuery.EnumerateInstances(NetRxPath);
        var list = new List<string>(raw.Length);
        for (int i = 0; i < raw.Length; i++)
            if (IsRealAdapter(raw[i])) list.Add(raw[i]);
        return list.ToArray();
    }

    public static int GetGpuCount()
    {
        // A4-04：与利用率共用 GpuIdentity 的 LUID 去重/排序口径，数量就是序号上界；
        // 以前这里自己攒 HashSet，排序在 SampleGpu 里另写一份，两处随时可能漂移。
        string[] raw = PdhQuery.EnumerateInstances(GpuPath);
        var luids = new List<string>(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            string luid = ExtractLuid(raw[i]);
            if (luid.Length > 0) luids.Add(luid);
        }
        return GpuIdentity.OrderedLuids(luids).Count;
    }

    static double Clamp01(double percent)
    {
        if (double.IsNaN(percent)) return 0;
        if (percent < 0) return 0;
        if (percent > 100) return 100;
        return percent;
    }

    public void Dispose()
    {
        // 不要用 Stop()：它会把 _thread 清空，这里需要知道线程是否真的退出了。
        _running = false;
        Thread t = _thread;
        _thread = null;
        bool stopped = true;
        if (t is not null && t.IsAlive)
        {
            try { stopped = t.Join(2000); } catch { stopped = false; }
        }

        // 采样线程还在 nvidia-smi 里时关闭 PDH 句柄会抛 NullReferenceException，
        // 交给进程退出回收即可；确认线程退出后也要在锁里关（P1-9）。
        if (stopped)
        {
            lock (_pdhGate) { _pdh.Dispose(); }
        }
    }
}

/// <summary>
/// 一次后台设备枚举的结果：<see cref="HasValue"/> = false 表示本轮没拿到可信值
/// （异常 / 超时 / 枚举器不可用），调用方必须保留上一份快照，只把 <see cref="Warning"/>
/// 交给日志与设置窗状态行。值本身允许为 null（例如「这块固定盘当前未就绪」）。
/// </summary>
internal readonly struct SnapshotResult<T>
{
    SnapshotResult(bool hasValue, T value, string warning)
    {
        HasValue = hasValue;
        Value = value;
        Warning = warning;
    }

    internal bool HasValue { get; }

    internal T Value { get; }

    internal string Warning { get; }

    internal static SnapshotResult<T> Ok(T value) => new(true, value, null);

    internal static SnapshotResult<T> Fail(string warning) => new(false, default, warning);
}

/// <summary>
/// 后台快照 provider 的公共骨架（P0-01/P0-03）。语义对设置窗与采样线程完全一致：
///  · 调用方只读 <see cref="TryGet"/>，永远不阻塞；
///  · 过期时由任意调用方触发一轮枚举；单飞：同一时刻只有一轮，等待方复用同一个 Task；
///  · 本轮失败（工厂返回 HasValue=false 或抛异常）→ 保留上一份成功值，记录 <see cref="LastWarning"/>，
///    日志按传入的 <see cref="LogThrottle"/> 节流（持续失败不刷屏）；
///  · 已发布的值视为不可变（调用方不得原地改），换值只换引用。
/// 放在 Core 而不是设置窗里：MetricEngine（采样）与 SettingsDeviceProvider（设置窗）共用同一套语义，
/// 避免两条链路各写一份单飞 / 超时 / 失败保留逻辑。
/// </summary>
internal sealed class BackgroundSnapshot<T>
{
    readonly Func<SnapshotResult<T>> _factory;
    readonly string _label;
    readonly int _refreshMs;
    readonly LogThrottle _failureLog;
    readonly object _gate = new();

    T _value;
    bool _hasValue;
    DateTime _nextRefreshUtc = DateTime.MinValue;
    Task _inFlight;
    string _lastWarning;
    long _rounds;

    internal BackgroundSnapshot(Func<SnapshotResult<T>> factory, int refreshMs, string label,
        LogThrottle failureLog = null)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _refreshMs = Math.Max(0, refreshMs);
        _label = string.IsNullOrEmpty(label) ? "设备枚举" : label;
        _failureLog = failureLog;
    }

    /// <summary>最近一份成功值；返回 false 表示还没有成功过（冷缓存或一直失败）。</summary>
    internal bool TryGet(out T value)
    {
        lock (_gate)
        {
            value = _value;
            return _hasValue;
        }
    }

    /// <summary>最近一轮失败原因；null = 最近一轮成功，或还没跑过。</summary>
    internal string LastWarning
    {
        get { lock (_gate) { return _lastWarning; } }
    }

    /// <summary>已完成的枚举轮数（诊断 / 单测用）。</summary>
    internal long CompletedRounds
    {
        get { lock (_gate) { return _rounds; } }
    }

    /// <summary>是否有一轮枚举在飞。</summary>
    internal bool IsRefreshing
    {
        get { lock (_gate) { return _inFlight is not null; } }
    }

    /// <summary>在飞的那一轮（没有则 null），设置窗用它挂「快照到位后回填」。</summary>
    internal Task InFlight
    {
        get { lock (_gate) { return _inFlight; } }
    }

    /// <summary>
    /// 触发一轮刷新（非阻塞）：TTL 内不重复枚举；已有一轮在飞时返回同一个 Task（单飞）。
    /// 返回 null 表示快照还新鲜、无需等待。
    /// </summary>
    internal Task EnsureFresh() => Start(false);

    /// <summary>忽略 TTL 强制刷新（「刷新网卡」按钮）。</summary>
    internal Task RefreshNow() => Start(true);

    Task Start(bool force)
    {
        TaskCompletionSource pending;
        Task result;
        lock (_gate)
        {
            if (_inFlight is not null) return _inFlight;
            if (!force && DateTime.UtcNow < _nextRefreshUtc) return null;

            // 先把 Task 句柄发布出去，再在锁外启动：RunOnce 结束时会清 _inFlight，
            // 若在锁内 Task.Run 就可能被它抢先清空（赋值与完成乱序）。
            pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            result = pending.Task;
            _inFlight = result;
        }

        _ = Task.Run(() => RunOnce(pending));
        return result;
    }

    void RunOnce(TaskCompletionSource pending)
    {
        SnapshotResult<T> result;
        try
        {
            result = _factory();
        }
        catch (Exception ex)
        {
            // 枚举器抛异常不能带走上一份快照，也不能让异常逃到线程池（App 会当成未处理异常）。
            result = SnapshotResult<T>.Fail(ex.Message);
        }

        string warning;
        lock (_gate)
        {
            _rounds++;
            _nextRefreshUtc = DateTime.UtcNow.AddMilliseconds(_refreshMs);
            if (result.HasValue)
            {
                _value = result.Value;
                _hasValue = true;
                _lastWarning = null;
                warning = null;
            }
            else
            {
                _lastWarning = string.IsNullOrEmpty(result.Warning) ? $"{_label}失败" : result.Warning;
                warning = _lastWarning;
            }

            _inFlight = null;
        }

        // 失败必须可见（AGENTS §5）；持续失败由 LogThrottle 收口，恢复时补一条 Info。
        if (warning is null)
            _failureLog?.Success();
        else if (_failureLog is null)
            Log.Warn($"{_label}失败，保留上一份快照: {warning}");
        else
            _failureLog.Failure(warning);

        pending.TrySetResult();
    }
}
