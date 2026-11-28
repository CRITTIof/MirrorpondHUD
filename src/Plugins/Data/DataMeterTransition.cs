using System;

namespace MirrorpondHUD.Cards;

/// <summary>按实际经过时间插值，采样晚到时从当前显示值接续，不能从旧目标跳回。</summary>
internal sealed class DataMeterTransition
{
    double _from;
    double _started;
    double _duration;
    bool _initialized;
    public double Value { get; private set; }
    public double Target { get; private set; }
    public bool Active { get; private set; }

    public void SetTarget(double value, double now, int duration, bool animate)
    {
        if (!double.IsFinite(value)) value = 0;
        Sample(now);
        if (!_initialized || !animate || duration <= 0)
        {
            _initialized = true;
            Value = Target = value;
            Active = false;
            return;
        }
        if (Target == value) return;
        _from = Value;
        Target = value;
        _started = now;
        _duration = duration;
        Active = Value != Target;
    }

    public double Sample(double now)
    {
        if (!Active) return Value;
        double t = Math.Clamp((now - _started) / _duration, 0, 1);
        Value = _from + (Target - _from) * (1 - Math.Pow(1 - t, 3));
        if (t >= 1) Finish();
        return Value;
    }

    public void Finish()
    {
        Value = Target;
        Active = false;
    }
}
