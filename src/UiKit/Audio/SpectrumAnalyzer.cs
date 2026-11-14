using System;
using System.Threading;

namespace MirrorpondHUD.Ui.Controls.Audio;

/// <summary>
/// 一帧已归一化的可视化数据。**不可变**：采集线程发布新实例，UI 线程只读引用，
/// 这样跨线程不需要锁，也不会读到写了一半的数组。
/// </summary>
public sealed class AudioFrameSnapshot
{
    public readonly float[] Bands;
    public readonly float[] Peaks;
    public readonly float[] Wave;
    public readonly float Rms;
    public readonly long Sequence;
    public readonly double TimestampSeconds;
    /// <summary>这一帧是否有真实信号（false = 静音 / 等待音频；不要画假频谱）。</summary>
    public readonly bool HasSignal;

    public AudioFrameSnapshot(float[] bands, float[] peaks, float[] wave,
                              float rms, long sequence, double timestampSeconds, bool hasSignal)
    {
        Bands = bands;
        Peaks = peaks;
        Wave = wave;
        Rms = rms;
        Sequence = sequence;
        TimestampSeconds = timestampSeconds;
        HasSignal = hasSignal;
    }
}

/// <summary>
/// 手写频谱分析：Hann 窗 + radix-2 FFT + 对数频段 + 攻击/释放平滑 + 峰值保持。
///
/// 纯托管、无静态状态、时间由调用方传入（<c>Analyze(nowSeconds)</c>），所以 <c>RunSelfTest</c>
/// 可以不碰真实音频设备、用确定性时间戳验证「1 kHz 正弦落在正确频段」「静音衰减到 0」。
///
/// 线程纪律：<see cref="Configure"/> / <see cref="Push"/> / <see cref="Analyze"/> 只在采集线程调用；
/// UI 线程只读 <see cref="Latest"/>（不可变快照）。
/// </summary>
public sealed class SpectrumAnalyzer
{
    public const int DefaultFftSize = 2048;
    public const int WavePoints = 256;

    // ---- 分析参数（调研文档里的固定默认值，不作为用户设置暴露）----
    const double DbFloor = -90.0;
    const double DbCeil = -20.0;
    const double NoiseFloor = 0.04;
    const double Tilt = 0.18;
    const double PeakFallPerSecond = 0.16;
    const double AnalyzeIntervalSeconds = 0.03;
    const double MinSignalRms = 0.0005;

    float[] _ring = Array.Empty<float>();
    int _ringWrite;
    int _ringCount;

    double[] _re = Array.Empty<double>();
    double[] _im = Array.Empty<double>();
    double[] _window = Array.Empty<double>();
    double[] _cosTable = Array.Empty<double>();
    double[] _sinTable = Array.Empty<double>();
    int[] _bitReverse = Array.Empty<int>();
    int[] _bandStart = Array.Empty<int>();
    int[] _bandEnd = Array.Empty<int>();

    float[] _values = Array.Empty<float>();
    float[] _peaks = Array.Empty<float>();
    float[] _wave = Array.Empty<float>();

    AudioFrameSnapshot _latest;

    int _sampleRate = 48000;
    int _fftSize = DefaultFftSize;
    int _bandCount = 48;
    int _minFreq = 30;
    int _maxFreq = 16000;
    int _smoothing = 55;
    double _sensitivity = 1.35;
    double _fftScale;
    double _lastAnalyzeSeconds;
    double _lastPublishSeconds;
    bool _hasAnalyzed;
    long _sequence;

    /// <summary>最近一帧（可能为 null：还没攒够样本）。</summary>
    public AudioFrameSnapshot Latest => Volatile.Read(ref _latest);

    public int BandCount => _bandCount;

    public int FftSize => _fftSize;

    /// <summary>
    /// 设置采样率与频段映射。参数变化会重建窗表 / 频段表并清掉平滑状态。
    /// 只在采集线程（或自检）调用。
    /// </summary>
    public void Configure(int sampleRate, int fftSize, int bandCount, int minFreq, int maxFreq,
                          int smoothing, double sensitivity)
    {
        int rate = Math.Max(8000, sampleRate);
        int size = NormalizeFftSize(fftSize);
        int bands = Math.Max(8, Math.Min(128, bandCount));
        int low = Math.Max(10, Math.Min(minFreq, rate / 2));
        int high = Math.Max(low + 10, Math.Min(maxFreq, rate / 2));

        bool structureChanged = _fftSize != size || _bandCount != bands;
        _sampleRate = rate;
        _fftSize = size;
        _bandCount = bands;
        _minFreq = low;
        _maxFreq = high;
        _smoothing = Math.Max(0, Math.Min(95, smoothing));
        _sensitivity = Math.Max(0.2, Math.Min(5.0, sensitivity));

        int capacity = Math.Max(16384, size * 4);
        if (_ring.Length != capacity)
        {
            _ring = new float[capacity];
            _ringWrite = 0;
            _ringCount = 0;
        }

        if (structureChanged || _re.Length != size)
        {
            BuildFftTables(size);
            _values = new float[bands];
            _peaks = new float[bands];
            _wave = new float[WavePoints];
            _latest = null;
            _sequence = 0;
        }

        BuildBandRanges();
        _fftScale = 2.0 / WindowSum();
        _hasAnalyzed = false;
    }

    /// <summary>追加一包单声道采样；超出环形缓冲的旧数据自然被覆盖。</summary>
    public void Push(float[] mono, int count)
    {
        if (mono is null || count <= 0 || _ring.Length == 0) return;

        int start = count > mono.Length ? mono.Length : count;
        if (start > _ring.Length) start = _ring.Length;

        for (int i = 0; i < start; i++)
        {
            _ring[_ringWrite] = mono[start - 1 - i];
            _ringWrite++;
            if (_ringWrite >= _ring.Length) _ringWrite = 0;
        }

        _ringCount = Math.Min(_ring.Length, _ringCount + start);
    }

    /// <summary>注入静音（无音频 / 设备静音时推进平滑与峰值回落，但不伪造频谱）。</summary>
    public void PushSilence(int frames)
    {
        if (frames <= 0 || _ring.Length == 0) return;

        int count = Math.Min(frames, _ring.Length);
        for (int i = 0; i < count; i++)
        {
            _ring[_ringWrite] = 0;
            _ringWrite++;
            if (_ringWrite >= _ring.Length) _ringWrite = 0;
        }

        _ringCount = Math.Min(_ring.Length, _ringCount + count);
    }

    /// <summary>
    /// 按真实经过时间做一次分析并发布快照。返回 false = 样本不够 / 距上次分析太近。
    /// <paramref name="nowSeconds"/> 必须是单调递增的秒数（生产用 Stopwatch，自检用固定步进）。
    /// </summary>
    public bool Analyze(double nowSeconds)
    {
        if (_ringCount < _fftSize) return false;
        if (_hasAnalyzed && nowSeconds - _lastAnalyzeSeconds < AnalyzeIntervalSeconds) return false;

        double dt = _hasAnalyzed ? nowSeconds - _lastAnalyzeSeconds : AnalyzeIntervalSeconds;
        if (dt <= 0 || dt > 0.5) dt = AnalyzeIntervalSeconds;
        _lastAnalyzeSeconds = nowSeconds;
        _hasAnalyzed = true;

        int size = _fftSize;
        int start = _ringWrite - size;
        if (start < 0) start += _ring.Length;

        double sumSquares = 0;
        for (int i = 0; i < size; i++)
        {
            float sample = _ring[(start + i) % _ring.Length];
            _re[i] = sample * _window[i];
            _im[i] = 0;
            sumSquares += sample * (double)sample;
        }

        Fft();

        double smoothing = _smoothing / 95.0;
        double attackTau = 0.004 + smoothing * 0.02;
        double releaseTau = 0.025 + smoothing * 0.38;

        bool hasSignal = Math.Sqrt(sumSquares / size) > MinSignalRms;
        int bins = size / 2;
        double dbRange = DbCeil - DbFloor;

        for (int band = 0; band < _bandCount; band++)
        {
            int from = _bandStart[band];
            int to = _bandEnd[band];
            double peakMagnitude = 0;
            for (int bin = from; bin <= to && bin < bins; bin++)
            {
                double magnitude = Math.Sqrt(_re[bin] * _re[bin] + _im[bin] * _im[bin]) * _fftScale;
                if (magnitude > peakMagnitude) peakMagnitude = magnitude;
            }

            double db = 20.0 * Math.Log10(Math.Max(1e-7, peakMagnitude));
            double target = Math.Max(0.0, Math.Min(1.0, (db - DbFloor) / dbRange));

            // 噪声门 + 灵敏度 + 高频倾斜（与示例 web 实现的语义一致，参数固定）
            target = Math.Max(0.0, (target - NoiseFloor) / (1.0 - NoiseFloor));
            target *= _sensitivity;
            target *= 1.0 + Tilt * (band / (double)Math.Max(1, _bandCount - 1));
            if (target > 1.0) target = 1.0;
            if (target < 0.0) target = 0.0;

            double current = _values[band];
            double tau = target > current ? attackTau : releaseTau;
            double alpha = 1.0 - Math.Exp(-dt / tau);
            current += (target - current) * alpha;
            if (current < 0.0004) current = 0;
            _values[band] = (float)current;

            if (current >= _peaks[band]) _peaks[band] = (float)current;
            else
            {
                float fall = (float)(PeakFallPerSecond * dt);
                _peaks[band] = Math.Max(0f, _peaks[band] - fall);
            }

            if (current > 0.01) hasSignal = true;
        }

        // 波形：从同一窗口重采样到固定点数，再做同样的平滑。
        double waveTau = 0.015 + smoothing * 0.1;
        double waveAlpha = 1.0 - Math.Exp(-dt / waveTau);
        for (int i = 0; i < WavePoints; i++)
        {
            double position = size <= 1 ? 0 : i * (size - 1.0) / (WavePoints - 1);
            int left = (int)position;
            int right = Math.Min(size - 1, left + 1);
            double fraction = position - left;
            float a = _ring[(start + left) % _ring.Length];
            float b = _ring[(start + right) % _ring.Length];
            float targetWave = (float)(a + (b - a) * fraction);
            _wave[i] += (float)((targetWave - _wave[i]) * waveAlpha);
        }

        float rms = (float)Math.Sqrt(sumSquares / size);
        var bandsCopy = new float[_bandCount];
        var peaksCopy = new float[_bandCount];
        var waveCopy = new float[WavePoints];
        Array.Copy(_values, bandsCopy, _bandCount);
        Array.Copy(_peaks, peaksCopy, _bandCount);
        Array.Copy(_wave, waveCopy, WavePoints);

        var snapshot = new AudioFrameSnapshot(bandsCopy, peaksCopy, waveCopy, rms,
                                              ++_sequence, nowSeconds, hasSignal);
        Volatile.Write(ref _latest, snapshot);
        _lastPublishSeconds = nowSeconds;
        return true;
    }

    /// <summary>最近一次发布的时间（用于「等待音频」判定）；0 = 还没发布过。</summary>
    public double LastPublishSeconds => _lastPublishSeconds;

    /// <summary>包含某个频率的频段序号；-1 = 不在当前频段范围内。自检与排障用。</summary>
    public int BandIndexForFrequency(double hertz)
    {
        if (hertz <= 0 || _ring.Length == 0) return -1;
        double binHz = _sampleRate / (double)_fftSize;
        int bin = (int)Math.Round(hertz / binHz);
        for (int i = 0; i < _bandCount; i++)
            if (bin >= _bandStart[i] && bin <= _bandEnd[i]) return i;
        return -1;
    }

    // ==================== 内部 ====================

    static int NormalizeFftSize(int size)
    {
        int value = Math.Max(256, Math.Min(8192, size));
        int power = 256;
        while (power < value) power <<= 1;
        return power;
    }

    void BuildFftTables(int size)
    {
        int half = size / 2;
        _re = new double[size];
        _im = new double[size];
        _window = new double[size];
        _cosTable = new double[Math.Max(1, half)];
        _sinTable = new double[Math.Max(1, half)];
        _bitReverse = new int[size];

        for (int i = 0; i < size; i++)
        {
            _window[i] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (size - 1));
            _bitReverse[i] = ReverseBits(i, size);
        }

        for (int k = 0; k < half; k++)
        {
            double angle = -2.0 * Math.PI * k / size;
            _cosTable[k] = Math.Cos(angle);
            _sinTable[k] = Math.Sin(angle);
        }
    }

    double WindowSum()
    {
        double sum = 0;
        for (int i = 0; i < _window.Length; i++) sum += _window[i];
        return sum <= 1e-9 ? 1.0 : sum;
    }

    void BuildBandRanges()
    {
        _bandStart = new int[_bandCount];
        _bandEnd = new int[_bandCount];

        double binHz = _sampleRate / (double)_fftSize;
        int lastBin = Math.Max(1, _fftSize / 2 - 1);
        double ratio = _maxFreq / (double)_minFreq;

        for (int i = 0; i < _bandCount; i++)
        {
            double f0 = _minFreq * Math.Pow(ratio, i / (double)_bandCount);
            double f1 = _minFreq * Math.Pow(ratio, (i + 1) / (double)_bandCount);
            int start = Math.Max(1, (int)Math.Floor(f0 / binHz));
            int end = (int)Math.Ceiling(f1 / binHz);
            if (end <= start) end = start;
            end = Math.Min(lastBin, end);
            start = Math.Min(start, end);
            _bandStart[i] = start;
            _bandEnd[i] = end;
        }
    }

    void Fft()
    {
        int n = _fftSize;
        for (int i = 0; i < n; i++)
        {
            int j = _bitReverse[i];
            if (j <= i) continue;
            double re = _re[i];
            _re[i] = _re[j];
            _re[j] = re;
            double im = _im[i];
            _im[i] = _im[j];
            _im[j] = im;
        }

        for (int length = 2; length <= n; length <<= 1)
        {
            int half = length >> 1;
            int step = n / length;
            for (int baseIndex = 0; baseIndex < n; baseIndex += length)
            {
                for (int k = 0; k < half; k++)
                {
                    int twin = k * step;
                    double cos = _cosTable[twin];
                    double sin = _sinTable[twin];
                    int a = baseIndex + k;
                    int b = a + half;
                    double tr = _re[b] * cos - _im[b] * sin;
                    double ti = _re[b] * sin + _im[b] * cos;
                    _re[b] = _re[a] - tr;
                    _im[b] = _im[a] - ti;
                    _re[a] += tr;
                    _im[a] += ti;
                }
            }
        }
    }

    static int ReverseBits(int value, int size)
    {
        int result = 0;
        int bits = 0;
        for (int v = size; v > 1; v >>= 1) bits++;
        for (int i = 0; i < bits; i++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }
        return result;
    }
}
