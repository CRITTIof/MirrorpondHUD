using System;

namespace MirrorpondHUD.Ui.Controls.Audio;

/// <summary>
/// 音频可视化卡的精简设置（存在 <c>CardSettings.Extras["audio"]</c>）。
///
/// 只保留「影响观感」的 11 个字段；布局 / 背景 / 不透明度 / 彩虹 / 旋转 / 填充
/// 这些示例工程里的字段一律不复制——它们要么由卡片尺寸与 <c>StyleSettings</c> 决定，
/// 要么属于内部固定参数（对数频段、噪声门、峰值回落、环形转速）。
/// </summary>
public sealed class AudioVisualizerSettings
{
    public const string ModeBars = "Bars";
    public const string ModeWaveform = "Waveform";
    public const string ModeRing = "Ring";

    public const string SourceSystem = "System";
    public const string SourceDemo = "Demo";

    public const int BarCountMin = 24;
    public const int BarCountMax = 128;
    public const int GapMin = 0;
    public const int GapMax = 60;

    /// <summary>三种模式：Bars（柱状）/ Waveform（波形）/ Ring（环形）。</summary>
    public string Mode = ModeBars;

    /// <summary>System = 真实系统回环；Demo = 仅用于无音频时预览的演示信号。</summary>
    public string Source = SourceSystem;

    /// <summary>柱数 / 频段数（环形模式同用）。</summary>
    public int BarCount = 48;

    /// <summary>柱间距百分比（0–60）。</summary>
    public int Gap = 26;

    public int MinFreq = 30;
    public int MaxFreq = 16000;

    /// <summary>显示增益（0.5–3）。</summary>
    public double Sensitivity = 1.35;

    /// <summary>平滑（0–95）：越大攻击越慢、回落越长。</summary>
    public int Smoothing = 55;

    /// <summary>左右镜像（柱状模式）。</summary>
    public bool Mirror;

    /// <summary>峰值帽。</summary>
    public bool PeakCaps = true;

    /// <summary>柱 / 线的圆角比例（0–1，按柱宽与柱高的较小值取半径）。</summary>
    public double Round = 0.4;

    public AudioVisualizerSettings Clone() => (AudioVisualizerSettings)MemberwiseClone();

    /// <summary>归一化：枚举回落到合法值，数值夹紧；不覆盖用户已填的合法值。</summary>
    public void Normalize()
    {
        Mode = NormalizeMode(Mode);
        Source = NormalizeSource(Source);
        BarCount = (int)Math.Round(Clamp(BarCount, BarCountMin, BarCountMax));
        Gap = (int)Math.Round(Clamp(Gap, GapMin, GapMax));
        MinFreq = (int)Math.Round(Clamp(MinFreq, 20, 2000));
        MaxFreq = (int)Math.Round(Clamp(MaxFreq, 200, 20000));
        if (MaxFreq <= MinFreq * 1.1)
            MaxFreq = (int)Math.Round(Clamp(Math.Max(MinFreq + 100, MinFreq * 2.0), MinFreq + 100, 20000));
        Sensitivity = Clamp(Sensitivity, 0.5, 3.0);
        Smoothing = (int)Math.Round(Clamp(Smoothing, 0, 95));
        Round = Clamp(Round, 0.0, 1.0);
    }

    public static string NormalizeMode(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "bars":
            case "bar":
            case "柱状":
            case "柱":
                return ModeBars;
            case "waveform":
            case "wave":
            case "波形":
                return ModeWaveform;
            case "ring":
            case "radial":
            case "环形":
            case "圆环":
                return ModeRing;
            default:
                return ModeBars;
        }
    }

    public static string NormalizeSource(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "demo":
            case "演示":
            case "演示信号":
                return SourceDemo;
            default:
                return SourceSystem;
        }
    }

    /// <summary>0 = 柱状，1 = 波形，2 = 环形（设置页分段控件用）。</summary>
    public static int ModeToIndex(string mode)
    {
        switch (NormalizeMode(mode))
        {
            case ModeWaveform: return 1;
            case ModeRing: return 2;
            default: return 0;
        }
    }

    public static string ModeFromIndex(int index)
    {
        switch (index)
        {
            case 1: return ModeWaveform;
            case 2: return ModeRing;
            default: return ModeBars;
        }
    }

    public static int SourceToIndex(string source) => NormalizeSource(source) == SourceDemo ? 1 : 0;

    public static string SourceFromIndex(int index) => index == 1 ? SourceDemo : SourceSystem;

    /// <summary>设置页摘要：模式 + 来源（演示信号必须写明，不能让人误以为是系统音频）。</summary>
    public string Describe()
    {
        string mode = NormalizeMode(Mode) switch
        {
            ModeWaveform => "波形",
            ModeRing => "环形",
            _ => "柱状"
        };
        string source = NormalizeSource(Source) == SourceDemo ? "演示信号" : "系统音频";
        return mode + " · " + source;
    }

    static double Clamp(double value, double minimum, double maximum)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return minimum;
        return Math.Max(minimum, Math.Min(maximum, value));
    }
}
