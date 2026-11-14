using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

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

    // W2-06：分区快照缓存 + 采样线程私有缓冲。
    //  · 剩余空间是分钟级变化量，采样默认 500ms 一轮，每轮 DriveInfo.GetDrives() 再加
    //    逐分区 AvailableFreeSpace/TotalSize 是纯设备 IO（2–10 次/秒），按 5s 缓存；
    //  · 已发布的 List 绝不原地 Clear/Add：旧快照可能正被 UI 线程/卡片读（P1-9 的同一类问题）。
    //    内容没变就沿用上一次发布的实例，变了才换新 List。
    const int DriveCacheMs = 5000;
    static readonly object DriveCacheLock = new();
    static List<DriveSample> _driveCache = new();
    static DateTime _driveCacheNextUtc = DateTime.MinValue;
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

        int index = s.Data.GpuIndex;
        if (index >= 0 && index < keys.Count)
        {
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            snap.GpuPercent = Clamp01(byLuid[keys[index]]);
        }
        else
        {
            snap.GpuPercent = total;
        }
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
    /// 当前固定分区的快照（按白名单过滤）；缓存见 <see cref="GetDriveSnapshot"/>。
    /// 返回的 List 是本次调用私有的，调用方可以持有/改写。
    /// </summary>
    public static List<DriveSample> ReadDrives(List<string> whitelist)
    {
        List<DriveSample> all = GetDriveSnapshot();
        if (whitelist is null || whitelist.Count == 0) return new List<DriveSample>(all);

        var result = new List<DriveSample>(all.Count);
        for (int i = 0; i < all.Count; i++)
            if (whitelist.Contains(all[i].Name)) result.Add(all[i]);
        return result;
    }

    /// <summary>
    /// W2-06：分区快照缓存。返回的 List 构建后不再改动，可以安全发布给 MetricsSnapshot。
    /// 枚举在锁外做（单次卷查询可能几十毫秒，UI 线程的设置页不能陪着等），锁里只换引用。
    /// </summary>
    static List<DriveSample> GetDriveSnapshot()
    {
        lock (DriveCacheLock)
        {
            if (DateTime.UtcNow < _driveCacheNextUtc) return _driveCache;
        }

        List<DriveSample> fresh = EnumerateFixedDrives();
        lock (DriveCacheLock)
        {
            _driveCache = fresh;
            _driveCacheNextUtc = DateTime.UtcNow.AddMilliseconds(DriveCacheMs);
        }
        return fresh;
    }

    static List<DriveSample> EnumerateFixedDrives()
    {
        var result = new List<DriveSample>();
        const double gb = 1024.0 * 1024.0 * 1024.0;

        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;

                    result.Add(new DriveSample
                    {
                        Name = drive.Name,
                        FreeGb = drive.AvailableFreeSpace / gb,
                        TotalGb = drive.TotalSize / gb
                    });
                }
                catch (Exception ex)
                {
                    // X-9：单个分区枚举失败不能让整段磁盘采样静默变空。
                    Log.Warn($"枚举分区 {drive?.Name} 失败: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"读取分区失败: {ex.Message}");
        }

        return result;
    }

    /// <summary>
    /// 采样侧填充分区：从缓存快照过滤到私有缓冲，内容与上一轮相同就复用上一次发布的 List
    /// （采样线程单线程，但已发布的快照会被 UI 线程读，所以绝不能原地 Clear/Add）。
    /// </summary>
    void SampleDrives(MetricsSnapshot snap, Settings s)
    {
        List<DriveSample> all = GetDriveSnapshot();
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
        string[] raw = PdhQuery.EnumerateInstances(GpuPath);
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < raw.Length; i++)
        {
            string luid = ExtractLuid(raw[i]);
            if (luid.Length > 0) set.Add(luid);
        }
        return set.Count;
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
