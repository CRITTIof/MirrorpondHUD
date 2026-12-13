using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls.Audio;

/// <summary>采集状态；界面只按这个状态决定显示什么，不去猜“有没有数据”。</summary>
public enum AudioCaptureState
{
    /// <summary>未启动 / 已停止。</summary>
    Stopped,
    /// <summary>正在建立音频流。</summary>
    Starting,
    /// <summary>流已跑起来，但最近 1.5 秒没有数据（没在播放 / 独占模式 / 静音）。</summary>
    WaitingForAudio,
    /// <summary>正在收数据。</summary>
    Running,
    /// <summary>设备失效 / 切换中，正在退避重建。</summary>
    Recovering,
    /// <summary>没有默认播放设备。</summary>
    NoDevice,
    /// <summary>设备被独占模式占用（回环拿不到数据）。</summary>
    DeviceBusy,
    /// <summary>采样格式不支持。</summary>
    UnsupportedFormat,
    /// <summary>没有访问系统音频的权限。</summary>
    AccessDenied,
    /// <summary>其它失败（保留 HRESULT 便于排查）。</summary>
    Failed
}

/// <summary>不可变状态快照：采集线程发布、UI 线程只读，跨线程不需要锁。</summary>
public sealed class AudioCaptureStatus
{
    public readonly AudioCaptureState State;
    public readonly string Message;
    public readonly int HResult;
    public readonly bool Muted;
    public readonly int Attempts;

    public AudioCaptureStatus(AudioCaptureState state, string message, int hresult, bool muted, int attempts)
    {
        State = state;
        Message = message ?? "";
        HResult = hresult;
        Muted = muted;
        Attempts = attempts;
    }

    /// <summary>流是否已经建立（Running / WaitingForAudio）。界面据此决定要不要画频谱。</summary>
    public bool IsStreaming => State == AudioCaptureState.Running || State == AudioCaptureState.WaitingForAudio;

    public bool IsFailure =>
        State == AudioCaptureState.NoDevice ||
        State == AudioCaptureState.DeviceBusy ||
        State == AudioCaptureState.UnsupportedFormat ||
        State == AudioCaptureState.AccessDenied ||
        State == AudioCaptureState.Failed;
}

/// <summary>
/// 系统音频回环采集（WASAPI loopback）。
///
/// 线程模型：
///  · 一条 **专用 STA 后台线程** 负责全部 COM（IMMDeviceEnumerator / IMMDevice / IAudioClient /
///    IAudioCaptureClient / IAudioEndpointVolume）与 FFT；UI 线程只读不可变快照，不碰原生。
///  · <c>IAudioCaptureClient.GetBuffer</c> / <c>ReleaseBuffer</c> 严格在同一线程交替。
///  · 代次计数 + <c>_stop</c>：旧代晚归一律作废；<see cref="Stop"/> 只在 UI 线程有界等待 600 ms，
///    超时把收尾留给采集线程自己（绝不双重释放 COM）。
///
/// 边界处理（对应 docs/research/audio-visualizer-wpf-WPF音频可视化.md §3.2）：
///  · 无音频播放：事件驱动回环不会触发事件 → 100 ms 超时轮询 + 静音注入，状态转 WaitingForAudio。
///  · 系统静音：轮询 IAudioEndpointVolume.GetMute，状态里带 Muted（界面显示“系统已静音”）。
///  · 独占模式：Initialize 返回 AUDCLNT_E_DEVICE_IN_USE → DeviceBusy，不静默退回演示。
///  · 热插拔 / 默认设备切换：轮询设备状态与默认设备 Id，DEVICE_INVALIDATED 立即重建，1s→10s 退避。
/// </summary>
public sealed class AudioCaptureService : IDisposable
{
    /// <summary>事件等待上限；超时后注入静音，避免“没有事件就永远不分析”。</summary>
    public const int WaitTimeoutMs = 100;

    const int MaxBackoffMs = 10000;
    const double WaitingThresholdSeconds = 1.5;
    const double SilenceInjectInterval = 0.1;
    const int MaxPacketsPerDrain = 128;
    const int MaxFramesPerPacket = 1 << 20;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly SpectrumAnalyzer _analyzer = new();
    readonly LogThrottle _openThrottle = new("音频回环打开", 30000);
    readonly LogThrottle _runtimeThrottle = new("音频回环读取", 30000);

    AudioVisualizerSettings _settings = new();
    AudioCaptureStatus _status = new(AudioCaptureState.Stopped, "未启动", 0, false, 0);
    Thread _thread;
    IntPtr _stopEvent;
    volatile bool _stop;
    int _generation;
    int _settingsVersion;
    int _appliedSettingsVersion = -1;
    int _attempts;
    double _lastDataSeconds = double.NegativeInfinity;
    bool _disposed;

    public AudioCaptureService()
    {
        _settings.Normalize();
    }

    /// <summary>最近一帧可视化数据（可能为 null：还没攒够样本）。</summary>
    public AudioFrameSnapshot Latest => _analyzer.Latest;

    /// <summary>当前状态（不可变快照，UI 线程直接读）。</summary>
    public AudioCaptureStatus Status => Volatile.Read(ref _status);

    /// <summary>更新分析参数。运行中调用只影响后续分析，不重建音频流。</summary>
    public void Configure(AudioVisualizerSettings settings)
    {
        if (settings is null) return;
        AudioVisualizerSettings copy = settings.Clone();
        copy.Normalize();
        Volatile.Write(ref _settings, copy);
        Interlocked.Increment(ref _settingsVersion);
    }

    /// <summary>启动采集线程；重复调用无副作用。</summary>
    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (_disposed) return;
            if (_thread is not null && _thread.IsAlive) return;

            if (_stopEvent == IntPtr.Zero)
            {
                _stopEvent = WasapiInterop.CreateEvent(IntPtr.Zero, false, false, null);
                if (_stopEvent == IntPtr.Zero)
                {
                    Publish(AudioCaptureState.Failed, "创建音频停止事件失败", Marshal.GetLastWin32Error(), false);
                    Log.Error("音频回环：CreateEvent 失败");
                    return;
                }
            }

            _stop = false;
            _attempts = 0;
            _lastDataSeconds = double.NegativeInfinity;
            int generation = Interlocked.Increment(ref _generation);
            Publish(AudioCaptureState.Starting, "正在连接系统音频…", 0, false);

            var thread = new Thread(CaptureThread)
            {
                IsBackground = true,
                Name = "MirrorpondHUD.AudioCapture"
            };
            thread.SetApartmentState(ApartmentState.STA);
            _thread = thread;
            thread.Start(generation);
        }
    }

    /// <summary>停止采集；有界等待 600 ms，绝不从 UI 线程无限等。</summary>
    public void Stop()
    {
        Thread thread;
        lock (_lifecycleLock)
        {
            _stop = true;
            Interlocked.Increment(ref _generation);   // 让任何在途旧代立刻作废
            thread = _thread;
            _thread = null;
        }

        IntPtr handle = _stopEvent;
        if (handle != IntPtr.Zero) WasapiInterop.SetEvent(handle);

        if (thread is not null && thread != Thread.CurrentThread)
        {
            bool exited = thread.Join(600);
            if (!exited)
                Log.Warn("音频回环：采集线程未在 600 ms 内退出，收尾交给它自己完成（不重复释放）");
        }

        Publish(AudioCaptureState.Stopped, "已停止", 0, false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Stop();

        lock (_lifecycleLock)
        {
            Thread thread = _thread;
            bool alive = thread is not null && thread.IsAlive;
            if (!alive && _stopEvent != IntPtr.Zero)
            {
                IntPtr handle = _stopEvent;
                _stopEvent = IntPtr.Zero;
                SafeRelease.Run(() => WasapiInterop.CloseHandle(handle), "音频停止事件");
            }
        }
    }

    readonly object _lifecycleLock = new();

    // ==================== 采集线程 ====================

    void CaptureThread(object state)
    {
        int generation = (int)state;
        int comResult = WasapiInterop.CoInitializeEx(IntPtr.Zero, WasapiInterop.CoInitApartmentThreaded);
        bool comInitialized = comResult >= 0 || comResult == WasapiInterop.RpcChangedMode;
        if (!comInitialized)
        {
            Publish(AudioCaptureState.Failed,
                    "COM 初始化失败（0x" + comResult.ToString("X8") + "）", comResult, false);
            Log.Error("音频回环：CoInitializeEx 失败，0x" + comResult.ToString("X8"));
            return;
        }

        var session = new Session();
        session.SampleSink = (samples, count, nowSeconds) =>
        {
            if (!IsCurrent(generation)) return;   // 旧代晚归：不得写入共享分析器
            OnSamples(samples, count, nowSeconds);
        };
        try
        {
            while (IsCurrent(generation))
            {
                if (!session.Ready)
                {
                    int open = session.Open();
                    if (open != 0)
                    {
                        PublishForOpenFailure(session, open);
                        if (!WaitBackoff(generation)) break;
                        continue;
                    }

                    _attempts = 0;
                    _lastDataSeconds = double.NegativeInfinity;
                    ApplyAnalyzerSettings(session.Format, true);
                    _openThrottle.Success();
                    Log.Info("音频回环已建立：" + session.Format.Describe());
                }

                ApplyAnalyzerSettings(session.Format, false);
                uint wait = WasapiInterop.WaitForSingleObject(session.DataEvent, WaitTimeoutMs);
                if (!IsCurrent(generation)) break;

                if (wait == WasapiInterop.WaitObject0)
                {
                    int drain = session.Drain(_clock.Elapsed.TotalSeconds);
                    if (drain < 0)
                    {
                        _runtimeThrottle.Failure("读取音频包失败，0x" + drain.ToString("X8"));
                        session.Reset();
                        Publish(AudioCaptureState.Recovering, "音频读取失败，正在重建音频流…", drain, false);
                        if (!WaitBackoff(generation)) break;
                        continue;
                    }
                }
                else
                {
                    session.InjectSilence(_clock.Elapsed.TotalSeconds);
                }

                int poll = session.Poll(_clock.Elapsed.TotalSeconds, out string pollReason);
                if (poll < 0)
                {
                    session.Reset();
                    Publish(AudioCaptureState.Recovering, pollReason + "，正在重建音频流…", poll, false);
                    Log.Info("音频回环：" + pollReason + "，重建音频流");
                    if (!WaitBackoff(generation)) break;
                    continue;
                }

                PublishStreaming(session.Muted);
            }
        }
        finally
        {
            session.Dispose();
            if (comInitialized) WasapiInterop.CoUninitialize();

            // 只有仍是当前代才覆盖状态；否则会把新一次 Start 的状态改回“已停止”。
            if (IsCurrent(generation)) Publish(AudioCaptureState.Stopped, "已停止", 0, false);
        }
    }

    /// <summary>采集线程的样本出口：null 样本 = 静音注入；非空 = 真实数据。</summary>
    void OnSamples(float[] samples, int count, double nowSeconds)
    {
        if (count <= 0) return;
        if (samples is null)
        {
            _analyzer.PushSilence(count);
            return;
        }

        _analyzer.Push(samples, count);
        _lastDataSeconds = nowSeconds;
    }

    void PublishStreaming(bool muted)
    {
        if (_disposed) return;   // 已 Dispose：不再发布状态（volatile 字段不能按 ref 读）
        double now = _clock.Elapsed.TotalSeconds;
        _analyzer.Analyze(now);              // 自身按 30 ms 节流；返回 false 只表示这次没到出帧时间
        AudioCaptureState state = now - _lastDataSeconds <= WaitingThresholdSeconds
            ? AudioCaptureState.Running
            : AudioCaptureState.WaitingForAudio;

        Publish(state, "", 0, muted);
    }

    void ApplyAnalyzerSettings(AudioFormatInfo format, bool force)
    {
        if (format is null) return;
        AudioVisualizerSettings settings = Volatile.Read(ref _settings);
        int version = Volatile.Read(ref _settingsVersion);
        if (!force && version == _appliedSettingsVersion) return;

        _appliedSettingsVersion = version;
        _analyzer.Configure(format.SampleRate, SpectrumAnalyzer.DefaultFftSize,
                            settings.BarCount, settings.MinFreq, settings.MaxFreq,
                            settings.Smoothing, settings.Sensitivity);
    }

    bool IsCurrent(int generation) =>
        !_stop && !_disposed && Volatile.Read(ref _generation) == generation;

    bool WaitBackoff(int generation)
    {
        int attempt = Math.Min(++_attempts, 8);
        int delay = attempt switch
        {
            1 => 1000,
            2 => 2000,
            3 => 5000,
            _ => MaxBackoffMs
        };

        AudioCaptureStatus current = Volatile.Read(ref _status);
        Publish(current.State, current.Message, current.HResult, current.Muted);

        int waited = 0;
        while (waited < delay)
        {
            if (!IsCurrent(generation)) return false;
            if (_stopEvent != IntPtr.Zero) WasapiInterop.WaitForSingleObject(_stopEvent, 100);
            else Thread.Sleep(100);
            waited += 100;
        }

        return IsCurrent(generation);
    }

    // ==================== 状态发布 ====================

    void PublishForOpenFailure(Session session, int hresult)
    {
        string reason = session.OpenErrorMessage;
        if (string.IsNullOrEmpty(reason)) reason = WasapiInterop.Describe(hresult);
        _openThrottle.Failure(reason + "（0x" + hresult.ToString("X8") + "）");

        AudioCaptureState state;
        switch (hresult)
        {
            case WasapiInterop.ErrorNotFound:
                state = AudioCaptureState.NoDevice;
                reason = "没有可用的播放设备";
                break;
            case WasapiInterop.AudioDeviceInUse:
                state = AudioCaptureState.DeviceBusy;
                reason = "播放设备被独占模式占用（独占模式下无法回环）";
                break;
            case WasapiInterop.AudioUnsupportedFormat:
                state = AudioCaptureState.UnsupportedFormat;
                break;
            case WasapiInterop.ErrorAccessDenied:
                state = AudioCaptureState.AccessDenied;
                break;
            case WasapiInterop.AudioServiceNotRunning:
                state = AudioCaptureState.Failed;
                reason = "Windows 音频服务未运行";
                break;
            default:
                state = AudioCaptureState.Failed;
                break;
        }

        Publish(state, reason, hresult, false);
    }

    void Publish(AudioCaptureState state, string message, int hresult, bool muted)
    {
        string text = message ?? "";
        AudioCaptureStatus current = Volatile.Read(ref _status);
        if (current is not null &&
            current.State == state &&
            string.Equals(current.Message, text, StringComparison.Ordinal) &&
            current.HResult == hresult &&
            current.Muted == muted &&
            current.Attempts == _attempts)
        {
            return;
        }

        Volatile.Write(ref _status, new AudioCaptureStatus(state, text, hresult, muted, _attempts));
    }

    // ==================== 一次会话（只活在采集线程） ====================

    /// <summary>
    /// 一次成功建立的音频流及其全部 COM 引用。**只由采集线程创建 / 使用 / 释放**，
    /// 因此不存在跨线程 Release 或双重释放。
    /// </summary>
    sealed class Session : IDisposable
    {
        public WasapiInterop.IMMDeviceEnumerator Enumerator;
        public WasapiInterop.IMMDevice Device;
        public WasapiInterop.IAudioClient Client;
        public WasapiInterop.IAudioCaptureClient Capture;
        public WasapiInterop.IAudioEndpointVolume Volume;
        public IntPtr DataEvent;
        public AudioFormatInfo Format;
        public string DeviceId = "";
        public string OpenErrorMessage = "";
        public bool Muted;
        public Action<float[], int, double> SampleSink;

        readonly AudioFormatConverter _converter = new();
        /// <summary>
        /// 帧数异常包（0 帧之外的上限溢出）属于设备/驱动异常，按 30s 节流留证据（A5-03）；
        /// 采集线程里频繁打日志会比丢包更伤性能。
        /// </summary>
        static readonly LogThrottle OversizeThrottle = new("音频回环帧数异常", 30000);
        float[] _mono = new float[32768];
        bool _started;
        double _lastPollSeconds;
        double _lastSilenceSeconds;

        public bool Ready => Client is not null && Capture is not null;

        /// <summary>打开默认播放设备上的共享模式回环流；0 = 成功，否则返回 HRESULT。</summary>
        public int Open()
        {
            Reset();
            OpenErrorMessage = "";

            DataEvent = WasapiInterop.CreateEvent(IntPtr.Zero, false, false, null);
            if (DataEvent == IntPtr.Zero)
            {
                OpenErrorMessage = "创建音频事件失败";
                return Fail(unchecked((int)0x80004005));
            }

            try
            {
                Enumerator = WasapiInterop.CreateDeviceEnumerator();
            }
            catch (COMException ex)
            {
                OpenErrorMessage = "创建音频设备枚举器失败：" + ex.Message;
                return Fail(ex.HResult);
            }

            int hr = Enumerator.GetDefaultAudioEndpoint(WasapiInterop.DataFlowRender,
                                                        WasapiInterop.RoleConsole, out Device);
            if (hr < 0 || Device is null)
            {
                OpenErrorMessage = "没有可用的播放设备";
                return Fail(hr < 0 ? hr : WasapiInterop.ErrorNotFound);
            }

            if (ReadDeviceId(Device, out string id) >= 0) DeviceId = id;

            Guid iidClient = WasapiInterop.IidAudioClient;
            hr = Device.Activate(ref iidClient, WasapiInterop.ClsCtxAll, IntPtr.Zero, out object clientObject);
            if (hr < 0 || clientObject is not WasapiInterop.IAudioClient client)
            {
                OpenErrorMessage = "无法激活 IAudioClient（0x" + hr.ToString("X8") + "）";
                return Fail(hr < 0 ? hr : unchecked((int)0x80004005));
            }

            Client = client;

            hr = Client.GetMixFormat(out IntPtr formatPtr);
            if (hr < 0)
            {
                OpenErrorMessage = "读取音频设备格式失败";
                return Fail(hr);
            }

            try
            {
                if (!AudioFormatInfo.TryRead(formatPtr, out AudioFormatInfo format, out string formatError))
                {
                    OpenErrorMessage = formatError;
                    return Fail(WasapiInterop.AudioUnsupportedFormat);
                }

                Format = format;
                uint flags = WasapiInterop.StreamFlagsLoopback | WasapiInterop.StreamFlagsEventCallback;
                // 共享模式 + 事件驱动：hnsBufferDuration 与 hnsPeriodicity 必须都为 0。
                hr = Client.Initialize(WasapiInterop.ShareModeShared, flags, 0, 0, formatPtr, IntPtr.Zero);
            }
            finally
            {
                WasapiInterop.CoTaskMemFree(formatPtr);
            }

            if (hr < 0)
            {
                OpenErrorMessage = DescribeInitializeFailure(hr);
                return Fail(hr);
            }

            Guid iidCapture = WasapiInterop.IidAudioCaptureClient;
            hr = Client.GetService(ref iidCapture, out object captureObject);
            if (hr < 0 || captureObject is not WasapiInterop.IAudioCaptureClient capture)
            {
                OpenErrorMessage = "无法获取 IAudioCaptureClient";
                return Fail(hr < 0 ? hr : unchecked((int)0x80004005));
            }

            Capture = capture;

            hr = Client.SetEventHandle(DataEvent);
            if (hr < 0)
            {
                OpenErrorMessage = "SetEventHandle 失败";
                return Fail(hr);
            }

            hr = Client.Start();
            if (hr < 0)
            {
                OpenErrorMessage = "启动音频流失败";
                return Fail(hr);
            }

            _started = true;
            TryOpenVolume();

            _lastPollSeconds = 0;
            _lastSilenceSeconds = 0;
            return 0;
        }

        static string DescribeInitializeFailure(int hr)
        {
            switch (hr)
            {
                case WasapiInterop.AudioDeviceInUse:
                    return "播放设备被独占模式占用（独占模式下无法回环）";
                case WasapiInterop.AudioUnsupportedFormat:
                    return "音频引擎不支持回环采样格式";
                case WasapiInterop.AudioWrongEndpointType:
                    return "端点类型不对（回环必须用播放设备）";
                case WasapiInterop.ErrorAccessDenied:
                    return "无权访问系统音频";
                case WasapiInterop.AudioServiceNotRunning:
                    return "Windows 音频服务未运行";
                default:
                    return "初始化音频流失败（0x" + hr.ToString("X8") + "）";
            }
        }

        int Fail(int hresult)
        {
            Reset();
            return hresult < 0 ? hresult : unchecked((int)0x80004005);
        }

        void TryOpenVolume()
        {
            if (Device is null) return;
            try
            {
                Guid iidVolume = WasapiInterop.IidAudioEndpointVolume;
                int hr = Device.Activate(ref iidVolume, WasapiInterop.ClsCtxAll, IntPtr.Zero, out object volumeObject);
                if (hr >= 0 && volumeObject is WasapiInterop.IAudioEndpointVolume volume)
                {
                    Volume = volume;
                    if (volume.GetMute(out int muted) >= 0) Muted = muted != 0;
                }
            }
            catch (COMException ex)
            {
                Log.Debug("音频回环：端点音量不可用，静音状态未知（" + ex.Message + "）");
            }
        }

        public int Drain(double nowSeconds)
        {
            for (int guard = 0; guard < MaxPacketsPerDrain; guard++)
            {
                int hr = Capture.GetNextPacketSize(out uint pending);
                if (hr < 0) return hr;
                if (pending == 0) return 0;

                hr = Capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _);
                if (hr == WasapiInterop.AudioBufferEmpty) return 0;
                if (hr < 0) return hr;

                // A5-03：GetBuffer 成功后就已经欠一次 ReleaseBuffer，任何提前 return 都会让
                // 后续 GetBuffer 恒返回 AUDCLNT_E_OUT_OF_ORDER（音频永久静默）。所以上限判断、
                // 0 帧判断全部放进 try，释放只留 finally 这一个出口。
                bool oversized = frames > MaxFramesPerPacket;
                try
                {
                    if (frames == 0) return 0;
                    if (oversized)
                    {
                        OversizeThrottle.Failure($"单包 {frames} 帧超过上限 {MaxFramesPerPacket}，已丢弃本包");
                        continue;
                    }

                    int count = (int)frames;
                    if (_mono.Length < count) _mono = new float[count];

                    int read;
                    if ((flags & WasapiInterop.BufferFlagSilent) != 0)
                    {
                        AudioFormatConverter.FillSilence(_mono, count);
                        read = count;
                    }
                    else
                    {
                        read = _converter.Read(data, count, Format, _mono);
                    }

                    if (read > 0) SampleSink?.Invoke(_mono, read, nowSeconds);
                }
                finally
                {
                    Capture.ReleaseBuffer(frames);
                }
            }

            return 0;
        }

        public void InjectSilence(double nowSeconds)
        {
            if (nowSeconds - _lastSilenceSeconds < SilenceInjectInterval) return;
            _lastSilenceSeconds = nowSeconds;
            if (Format is null) return;

            int frames = Math.Max(1, Format.SampleRate / 10);
            SampleSink?.Invoke(null, frames, nowSeconds);
        }

        /// <summary>每秒轮询一次：静音、设备状态、默认设备是否切换。返回负值 = 需要重建。</summary>
        public int Poll(double nowSeconds, out string reason)
        {
            reason = "";
            if (nowSeconds - _lastPollSeconds < 1.0) return 0;
            _lastPollSeconds = nowSeconds;

            if (Volume is not null && Volume.GetMute(out int muted) >= 0) Muted = muted != 0;

            if (Device is not null)
            {
                int stateHr = Device.GetState(out int state);
                if (stateHr < 0 || (state & WasapiInterop.DeviceStateActive) == 0)
                {
                    reason = "播放设备已移除";
                    return WasapiInterop.AudioDeviceInvalidated;
                }
            }

            if (Enumerator is not null)
            {
                int hr = Enumerator.GetDefaultAudioEndpoint(WasapiInterop.DataFlowRender,
                                                            WasapiInterop.RoleConsole, out WasapiInterop.IMMDevice current);
                if (hr >= 0 && current is not null)
                {
                    try
                    {
                        if (ReadDeviceId(current, out string id) >= 0 &&
                            !string.IsNullOrEmpty(id) &&
                            !string.Equals(id, DeviceId, StringComparison.OrdinalIgnoreCase))
                        {
                            reason = "默认播放设备已切换";
                            return WasapiInterop.AudioDeviceInvalidated;
                        }
                    }
                    finally
                    {
                        ReleaseObject(current);
                    }
                }
            }

            return 0;
        }

        static int ReadDeviceId(WasapiInterop.IMMDevice device, out string id)
        {
            id = "";
            int hr = device.GetId(out IntPtr pointer);
            if (hr < 0 || pointer == IntPtr.Zero) return hr;
            try
            {
                id = Marshal.PtrToStringUni(pointer) ?? "";
            }
            finally
            {
                WasapiInterop.CoTaskMemFree(pointer);
            }

            return 0;
        }

        public void Reset()
        {
            if (_started && Client is not null)
                SafeRelease.Run(() => Client.Stop(), "IAudioClient.Stop");
            _started = false;

            ReleaseObject(Capture);
            ReleaseObject(Volume);
            ReleaseObject(Client);
            ReleaseObject(Device);
            ReleaseObject(Enumerator);
            Capture = null;
            Volume = null;
            Client = null;
            Device = null;
            Enumerator = null;
            DeviceId = "";
            Format = null;

            if (DataEvent != IntPtr.Zero)
            {
                IntPtr handle = DataEvent;
                DataEvent = IntPtr.Zero;
                SafeRelease.Run(() => WasapiInterop.CloseHandle(handle), "音频数据事件");
            }
        }

        static void ReleaseObject(object instance)
        {
            if (instance is null) return;
            SafeRelease.Run(() => Marshal.FinalReleaseComObject(instance), "WASAPI 接口");
        }

        public void Dispose() => Reset();
    }
}
