using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace MirrorpondHUD.Core;

internal struct InstanceValue
{
    public string Name;
    public double Value;
}

/// <summary>PDH 性能计数器封装。全部使用英文计数器名，中文系统同样可用。</summary>
internal sealed class PdhQuery : IDisposable
{
    const uint PDH_FMT_DOUBLE = 0x00000200;
    const uint PDH_MORE_DATA = 0x800007D2;
    // W2-03：按 pdhmsg.h，PDH_NO_DATA = 0x800007D5，0x800007D6 是 PDH_CALC_NEGATIVE_DENOMINATOR。
    // 原来把后者当成「暂无数据」，两个分支的语义正好互换：真正没数据时被判成读取失败，
    // 真正「负分母」时反而静默通过。
    const uint PDH_NO_DATA = 0x800007D5;
    const uint PDH_CALC_NEGATIVE_DENOMINATOR = 0x800007D6;
    const uint PDH_INVALID_DATA = 0xC0000BC6;

    [StructLayout(LayoutKind.Sequential)]
    struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PdhFmtCounterValueItemW
    {
        public IntPtr SzName;
        public PdhFmtCounterValue FmtValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhOpenQueryW(string dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr query);

    IntPtr _query = IntPtr.Zero;
    readonly Dictionary<string, IntPtr> _counters = new(StringComparer.OrdinalIgnoreCase);

    // W2-07：实例名枚举结果缓存。
    // 枚举一次要 Collect()×2 + Sleep(120)。旧实现由设置页「数据源」页在 UI 线程同步调用
    // MetricEngine.GetNetworkAdapters / GetGpuCount，每次打开都白卡 120ms（AGENTS §6.3）；
    // 2026-11-21 设置窗卡顿重构（P0-01）后调用方改成后台设备 provider（SettingsDeviceProvider），
    // 缓存仍然保留：它摊薄的是「打开设置 / 换主题 / 刷新按钮」的重复枚举与 PDH 抖动。
    // 结果按计数器路径缓存，另有两点保新鲜：60s 兜底过期（PDH 实例要首批采样后才稳定），
    // 以及采样侧的显式 InvalidateInstanceCache()（网卡热插拔 / 配置的适配器找不到）。
    const int InstanceCacheMs = 60000;
    static readonly object InstanceCacheLock = new();
    static readonly Dictionary<string, InstanceCacheEntry> InstanceCache =
        new(StringComparer.OrdinalIgnoreCase);

    sealed class InstanceCacheEntry
    {
        public string[] Names;
        public DateTime ExpiresUtc;
    }

    // P1-9：调用方可能来自采样线程（Sample）和 UI 线程（设置变更后需要重新解析适配器），
    // 句柄 / 计数器字典必须串行访问。锁粒度只包住 PDH 调用本身，里面不做耗时逻辑。
    readonly object _sync = new();

    public PdhQuery()
    {
        uint rc = PdhOpenQueryW(null, IntPtr.Zero, out _query);
        if (rc != 0)
        {
            // PDH 打不开（计数器库损坏 / perfmon 被禁用 / 受限账户）是可降级条件，
            // 不能抛异常把整个宿主升级成“启动失败”。所有 Try* 在 _query == 0 时返回 false。
            _query = IntPtr.Zero;
            Log.Warn($"PDH 打开失败（0x{rc:X8}），指标卡将降级为「数据不可用」");
        }
    }

    public bool IsOpen
    {
        get { lock (_sync) { return _query != IntPtr.Zero; } }
    }

    public bool TryAdd(string path)
    {
        lock (_sync)
        {
            if (_query == IntPtr.Zero) return false;
            if (_counters.ContainsKey(path)) return true;

            uint rc = PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out var handle);
            if (rc != 0)
            {
                Log.Warn($"添加计数器失败 0x{rc:X8} : {path}");
                return false;
            }
            _counters[path] = handle;
            return true;
        }
    }

    public bool Collect()
    {
        lock (_sync)
        {
            if (_query == IntPtr.Zero) return false;
            return PdhCollectQueryData(_query) == 0;
        }
    }

    /// <summary>读取一次计数器数组（通配实例）。成功返回 true。</summary>
    public bool TryRead(string path, List<InstanceValue> output)
    {
        output.Clear();

        lock (_sync)
        {
            if (_query == IntPtr.Zero) return false;
            if (!_counters.TryGetValue(path, out var counter)) return false;

            uint size = 0;
            uint count = 0;
            uint rc = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, ref count, IntPtr.Zero);
            if (rc == 0 && count == 0) return true;           // 没有实例
            // W2-03：两种「这轮没有可比值」都不能判死——
            //  · PDH_NO_DATA：首次采样还没有基线（GPU Engine 实例刚出现也这样）；
            //  · PDH_CALC_NEGATIVE_DENOMINATOR：速率计数器首样本算不出差值（负分母），
            //    下一轮 Collect 后自然恢复。
            // 都返回 true 让调用方按「暂无数据」处理，避免把 GPU / 磁盘速率永久标成不可用。
            if (rc == PDH_NO_DATA || rc == PDH_CALC_NEGATIVE_DENOMINATOR) return true;
            if (rc == PDH_INVALID_DATA) return true;          // 个别计数器（如无活动的 GPU）暂时无效
            if (rc != PDH_MORE_DATA)
            {
                Log.Warn($"读取计数器失败 0x{rc:X8} : {path}");
                return false;
            }

            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                rc = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, ref count, buffer);
                // W2-03：同上，负分母与暂无数据都只是「这轮没有可比值」，不降级。
                if (rc == PDH_NO_DATA || rc == PDH_CALC_NEGATIVE_DENOMINATOR || rc == PDH_INVALID_DATA) return true;
                if (rc != 0)
                {
                    Log.Warn($"读取计数器数据失败 0x{rc:X8} : {path}");
                    return false;
                }

                int stride = Marshal.SizeOf(typeof(PdhFmtCounterValueItemW));
                for (int i = 0; i < count; i++)
                {
                    IntPtr ptr = new(buffer.ToInt64() + i * stride);
                    PdhFmtCounterValueItemW item = (PdhFmtCounterValueItemW)Marshal.PtrToStructure(ptr, typeof(PdhFmtCounterValueItemW));
                    // PDH_CSTATUS_VALID_DATA=0、PDH_CSTATUS_NEW_DATA=1 都是可用样本；
                    // 其它状态（无数据 / 无效）才跳过（P2-17）。
                    if (item.FmtValue.CStatus != 0 && item.FmtValue.CStatus != 1) continue;

                    string name = item.SzName == IntPtr.Zero ? "" : Marshal.PtrToStringUni(item.SzName);
                    output.Add(new InstanceValue { Name = name ?? "", Value = item.FmtValue.DoubleValue });
                }
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    /// <summary>读取单个值时用得着的便捷方法。</summary>
    public double ReadSum(string path)
    {
        var list = new List<InstanceValue>(32);
        if (!TryRead(path, list)) return 0;
        double sum = 0;
        for (int i = 0; i < list.Count; i++) sum += list[i].Value;
        return sum;
    }

    /// <summary>临时查询一次实例名列表（用于界面里选择网卡）。</summary>
    public static string[] EnumerateInstances(string counterPath)
    {
        if (string.IsNullOrEmpty(counterPath)) return new string[0];

        lock (InstanceCacheLock)
        {
            if (InstanceCache.TryGetValue(counterPath, out InstanceCacheEntry hit)
                && DateTime.UtcNow < hit.ExpiresUtc)
            {
                // 返回副本：缓存数组是私有的，调用方（GPU / 网卡下拉）拿到的对象不能改到缓存。
                return (string[])hit.Names.Clone();
            }
        }

        string[] fresh = EnumerateInstancesCore(counterPath);
        // 空结果不缓存：PDH 计数器库刚起来、实例还没出现时会枚举到空数组，
        // 缓存住会让设置页的下拉框一直空着（SettingsDeviceCatalog 会把它当枚举失败）。
        if (fresh.Length > 0)
        {
            lock (InstanceCacheLock)
            {
                InstanceCache[counterPath] = new InstanceCacheEntry
                {
                    Names = fresh,
                    ExpiresUtc = DateTime.UtcNow.AddMilliseconds(InstanceCacheMs)
                };
            }
        }
        return (string[])fresh.Clone();
    }

    /// <summary>
    /// W2-07：丢掉实例名缓存。网卡热插拔 / 配置的适配器找不到时由采样线程调用，
    /// 让设置页下一次枚举重新走 PDH（语义等同 P1-9 的 _adapterDirty，只是不跨线程共享状态）。
    /// </summary>
    public static void InvalidateInstanceCache()
    {
        lock (InstanceCacheLock) { InstanceCache.Clear(); }
    }

    /// <summary>
    /// 真正跑 PDH 的枚举：速率计数器要先 Collect 两次、中间等一个采样周期才有实例值，
    /// 所以固定阻塞 120ms。2026-11-21 设置窗卡顿重构（P0-01）后调用方是后台设备 provider
    /// （<c>SettingsDeviceProvider</c>），这 120ms 不再落在 UI 线程上；缓存继续摊薄重复枚举。
    /// 不要在 UI 线程直接调用它。
    /// </summary>
    static string[] EnumerateInstancesCore(string counterPath)
    {
        try
        {
            using (var q = new PdhQuery())
            {
                if (!q.TryAdd(counterPath)) return new string[0];
                q.Collect();
                Thread.Sleep(120);
                q.Collect();

                var list = new List<InstanceValue>(32);
                q.TryRead(counterPath, list);

                var names = new List<string>(list.Count);
                for (int i = 0; i < list.Count; i++) names.Add(list[i].Name);
                return names.ToArray();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"枚举计数器实例失败: {ex.Message}");
            return new string[0];
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_query != IntPtr.Zero)
            {
                try { PdhCloseQuery(_query); } catch { }
                _query = IntPtr.Zero;
            }
            _counters.Clear();
        }
    }
}
