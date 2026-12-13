using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace MirrorpondHUD.Core;

/// <summary>通过 nvidia-smi 读取温度 / 显存 / 功耗。没有 N 卡时静默降级。</summary>
internal sealed class NvidiaSmi
{
    static readonly string[] QueryArgs =
    {
        // A4-04：带上 index，用它而不是「第几行」选卡；name 紧随其后，便于日志核对。
        "--query-gpu=index,name,utilization.gpu,memory.used,memory.total,temperature.gpu,power.draw",
        "--format=csv,noheader,nounits"
    };

    // nvidia-smi 冷启动要几百毫秒到几秒；整体超时 2.5s，到点 Kill(true)。
    const int ProbeTimeoutMs = 2500;

    readonly object _gate = new();
    string _exe;
    bool _searched;
    bool _reportedMissing;
    // 第一次调用 nvidia-smi 常见的要好几秒（冷启动 + 驱动初始化）。
    // 放到启动 6 秒后再跑，避免把采样线程的首帧拖住，CPU / 内存 / GPU 先出数据。
    DateTime _nextTryUtc = DateTime.UtcNow.AddSeconds(6);
    NvidiaSample _current = new();
    Task _probe;
    // P-18：多卡时按设置里的 GpuIndex 选行；-1 = 汇总（保持旧行为，取第一张）。
    int _gpuIndex = -1;
    bool _indexWarned;

    // §6：失败日志节流（状态转移记一条 + 60s 最小间隔的「仍失败」，恢复时记一条）。
    readonly LogThrottle _probeThrottle = new("nvidia-smi 采样", 60000);

    public int GpuIndex
    {
        get { lock (_gate) { return _gpuIndex; } }
        set { lock (_gate) { _gpuIndex = value; _indexWarned = false; } }
    }

    public NvidiaSample Current
    {
        get { lock (_gate) { return _current; } }
    }

    /// <summary>
    /// 采样线程每轮调用一次，必须立刻返回：这里只做节流和投递，
    /// 真正启动 nvidia-smi 放到后台任务（P1-8：nvidia-smi 卡住不能拖死整个采样线程）。
    /// </summary>
    public void Sample(int intervalMs)
    {
        lock (_gate)
        {
            if (DateTime.UtcNow < _nextTryUtc) return;
            _nextTryUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(500, intervalMs));

            // 上一轮还没回来（进程慢 / 已超时等待 Kill）就不叠加新进程。
            if (_probe is not null && !_probe.IsCompleted) return;
            _probe = Task.Run(ProbeOnce);
        }
    }

    async Task ProbeOnce()
    {
        try
        {
            string exe = FindExe();
            if (exe is null)
            {
                lock (_gate)
                {
                    if (_current.Available)
                    {
                        _current = new NvidiaSample();
                        Log.Info("nvidia-smi 不再可用");
                    }
                }
                return;
            }

            AsyncProcess.Result result =
                await AsyncProcess.RunAsync(exe, QueryArgs, ProbeTimeoutMs).ConfigureAwait(false);

            if (!result.Started)
            {
                // §6：以前完全静默——「为什么 GPU 指标一直是空的」无从排查。
                // 采样每 0.5s+ 一轮，经节流器只记状态转移与低频的「仍失败」。
                _probeThrottle.Failure($"nvidia-smi 没有启动（路径 {exe}）");
                return;
            }
            if (result.TimedOut)
            {
                // W2-08：超时也是「持续失败」的一种，必须走同一个节流器。
                // 直接 Log.Warn 会在驱动挂起 / 安全软件拦截时每 4.5s 刷一条同样的 WARN。
                _probeThrottle.Failure($"nvidia-smi 超时（{ProbeTimeoutMs}ms），已结束进程");
                return;
            }
            if (result.ExitCode != 0)
            {
                _probeThrottle.Failure($"nvidia-smi 退出码 {result.ExitCode}{(string.IsNullOrEmpty(result.StdErr)
                                           ? ""
                                           : $"  stderr={ClipText(result.StdErr, 120)}")}");
                return;
            }

            NvidiaSample sample = Parse(result.StdOutText);
            if (sample is not null)
            {
                lock (_gate) { _current = sample; }
                // 有数据了：正常路径打点（失败→恢复会记一条 Info，平时无输出）。
                _probeThrottle.Success();
            }
            else
            {
                _probeThrottle.Failure($"nvidia-smi 输出无法解析: {ClipText(result.StdOutText, 120)}");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"nvidia-smi 调用失败: {ex.Message}");
        }
    }

    NvidiaSample Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        // A4-04：按 nvidia-smi 返回的 index 列选卡，不再把「第几行」当卡号。行号会被
        // CUDA_VISIBLE_DEVICES / MIG / 驱动重排改变，而设置页的 GPU 序号基于 LUID，是另一套枚举；
        // 静默取错行会让用户看到另一张卡的温度 / 功耗，比没有数据更糟。
        var rows = new List<(int Index, string[] Parts)>();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;     // A4-08：末尾换行不再多算一张卡

            string[] parts = line.Split(',');
            if (parts.Length < 3) continue;
            if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int gpuIndex))
            {
                // index 解析不了 => 输出格式与 QueryArgs 不匹配，整份数据都不可信。
                Log.Warn($"nvidia-smi 输出缺少可解析的 index 列，已忽略本轮数据: {ClipText(line, 80)}");
                return null;
            }
            rows.Add((gpuIndex, parts));
        }

        if (rows.Count == 0) return null;

        // 序号连续性校验：正常情况下 index 是 0..N-1 连续。跳号 / 乱序通常意味着可见集合被
        // CUDA_VISIBLE_DEVICES / MIG 改过，此时「设置页第 i 项」与「nvidia-smi index i」不是
        // 同一张卡，必须留 Warn，而不是假设两边天然对齐。
        bool sequential = true;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Index == i) continue;
            sequential = false;
            break;
        }
        if (!sequential && !_indexWarned)
        {
            _indexWarned = true;
            Log.Warn($"nvidia-smi 的 GPU index 不是 0..N-1 连续（实际 {string.Join(",", rows.ConvertAll(r => r.Index.ToString(CultureInfo.InvariantCulture)).ToArray())}），设置页的 GPU 序号与 nvidia-smi 可能不是同一张卡");
        }

        int wanted = _gpuIndex;
        int rowIndex = 0;
        if (wanted >= 0)
        {
            rowIndex = rows.FindIndex(r => r.Index == wanted);
            if (rowIndex < 0)
            {
                rowIndex = 0;
                if (!_indexWarned)
                {
                    _indexWarned = true;
                    Log.Warn($"nvidia-smi 没有 index={wanted} 的卡（实际 {rows.Count} 张），已回落第一张");
                }
            }
        }

        string[] p = rows[rowIndex].Parts;
        var sample = new NvidiaSample { Available = true, Name = p[1].Trim() };
        if (p.Length > 2) sample.Utilization = Num(p[2]);
        if (p.Length > 3) sample.VramUsedMb = Num(p[3]);
        if (p.Length > 4) sample.VramTotalMb = Num(p[4]);
        if (p.Length > 5) sample.TempC = Num(p[5]);
        if (p.Length > 6) sample.PowerW = Num(p[6]);
        return sample;
    }

    static double Num(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return double.NaN;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return v;
        return double.NaN; // "[N/A]" 之类
    }

    /// <summary>把进程输出压成单行并限长，留日志诊断用。</summary>
    static string ClipText(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string flat = text.Replace("\r", " ").Replace("\n", " ").Trim();
        if (flat.Length <= max) return flat;
        return $"{flat.Substring(0, max)}…";
    }

    string FindExe()
    {
        if (_searched) return _exe;
        _searched = true;

        try
        {
            string system32 = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (File.Exists(system32)) { _exe = system32; return _exe; }

            string pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathVar.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                string candidate = Path.Combine(dir.Trim(), "nvidia-smi.exe");
                if (File.Exists(candidate)) { _exe = candidate; return _exe; }
            }
        }
        catch (Exception ex)
        {
            // PATH 里没有 / 读不了只影响能否自动发现 nvidia-smi，仍要留下原因。
            Log.Warn($"扫描 PATH 查找 nvidia-smi 失败: {ex.Message}");
        }

        if (!_reportedMissing)
        {
            _reportedMissing = true;
            Log.Info("未找到 nvidia-smi，GPU 温度/显存/功耗不可用");
        }
        return null;
    }
}
