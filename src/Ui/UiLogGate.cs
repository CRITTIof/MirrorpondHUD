using System.Diagnostics;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 良性降级日志的窗口节流：同一个「每帧都可能触发一次」的说明，窗口内只放行一条。
///
/// 为什么不复用 <c>LogThrottle</c>（src/Contracts/Core/LogThrottle.cs）：那是「失败 / 恢复」状态机，
/// 失败一律 Warn 并追加「仍失败（已连续 N 个周期）」，恢复再记一条 Info。这里收敛的几处
/// （遮罩下标失效、采样区域退回整卡、文本被裁剪）都是「正确性优先」的正常降级，没有「恢复正常」
/// 这个终态；套用状态机既会把日志抬成警告，又会伪造一次并不存在的恢复。
/// 所以这里只抽「30s 一条」的窗口本身，日志级别与文案仍由调用点决定。
///
/// 旧写法是每个站点各自维护一个 long 时间戳再做 Stopwatch.GetElapsedTime 比较（src/Ui 共 5 处），
/// 语义完全一致却要各抄一遍，改窗口还得逐处对；收敛到一处后行为不变，也不会漏改某一份。
/// </summary>
internal sealed class UiLogGate
{
    readonly object _sync = new();
    readonly double _intervalMs;
    long _lastTimestamp;

    internal UiLogGate(double intervalMs) => _intervalMs = intervalMs;

    /// <summary>
    /// 距上次放行不足一个窗口时返回 false，调用方只在 true 时写日志。
    /// 放行即记账，等价于旧写法的「先写时间戳再 Log」；并发调用时也只会有一次落笔。
    /// </summary>
    internal bool TryPass()
    {
        long now = Stopwatch.GetTimestamp();
        lock (_sync)
        {
            if (_lastTimestamp != 0
                && Stopwatch.GetElapsedTime(_lastTimestamp, now).TotalMilliseconds < _intervalMs)
            {
                return false;
            }

            _lastTimestamp = now;
            return true;
        }
    }
}
