using System;
using System.Runtime.InteropServices;

namespace MirrorpondHUD.Ui.Controls.Audio;

/// <summary>
/// WASAPI 回环所需的最小 COM / Win32 声明（零第三方依赖）。
///
/// 关键约束（来自 Microsoft Learn，见 docs/research/audio-visualizer-wpf-WPF音频可视化.md）：
///  · 回环只能对 **render 端点** 用 **共享模式** + <c>AUDCLNT_STREAMFLAGS_LOOPBACK</c> 打开，
///    独占模式流无法回环；用到捕获端点上会返回 <c>AUDCLNT_E_WRONG_ENDPOINT_TYPE</c>。
///  · 共享模式 + 事件驱动时 <c>hnsBufferDuration</c> 与 <c>hnsPeriodicity</c> 必须都为 0。
///  · <c>IAudioClient</c> 首次使用应在 **STA** 线程（Windows 8 起的文档备注），
///    所以这里所有接口都只允许在 AudioCaptureService 的专用 STA 线程上创建 / 使用 / 释放。
///  · <c>IAudioCaptureClient.GetBuffer</c> / <c>ReleaseBuffer</c> 必须同线程严格交替。
///
/// 所有方法都用 <c>[PreserveSig]</c> 返回 HRESULT 而不是抛异常，便于把失败原因
/// （设备被独占 / 格式不支持 / 设备失效）写进用户可见状态。
/// </summary>
internal static class WasapiInterop
{
    // ---- 数据流 / 角色 ----
    internal const int DataFlowRender = 0;
    internal const int DataFlowCapture = 1;
    internal const int RoleConsole = 0;

    // ---- 共享模式 / 流标志 ----
    internal const int ShareModeShared = 0;
    internal const uint StreamFlagsLoopback = 0x00020000;
    internal const uint StreamFlagsEventCallback = 0x00040000;

    // ---- 设备状态 ----
    internal const int DeviceStateActive = 0x00000001;

    // ---- 采样格式 ----
    internal const int WaveFormatPcm = 1;
    internal const int WaveFormatIeeeFloat = 3;
    internal const int WaveFormatExtensibleTag = 0xFFFE;

    // ---- 缓冲区标志 ----
    internal const uint BufferFlagSilent = 0x00000002;

    // ---- HRESULT ----
    internal const int SOk = 0;
    internal const int SFalse = 1;
    internal const int AudioBufferEmpty = 0x08890001;
    internal const int AudioNotInitialized = unchecked((int)0x88890001);
    internal const int AudioWrongEndpointType = unchecked((int)0x88890003);
    internal const int AudioDeviceInvalidated = unchecked((int)0x88890004);
    internal const int AudioOutOfOrder = unchecked((int)0x88890007);
    internal const int AudioUnsupportedFormat = unchecked((int)0x88890008);
    internal const int AudioDeviceInUse = unchecked((int)0x8889000A);
    internal const int AudioServiceNotRunning = unchecked((int)0x88890010);
    internal const int AudioBufferError = unchecked((int)0x88890018);
    internal const int AudioResourcesInvalidated = unchecked((int)0x88890026);
    internal const int ErrorNotFound = unchecked((int)0x80070490);
    internal const int ErrorAccessDenied = unchecked((int)0x80070005);
    internal const int RpcChangedMode = unchecked((int)0x80010106);

    // ---- 常量 ----
    internal const uint ClsCtxAll = 23;
    internal const uint CoInitApartmentThreaded = 0x00000002;
    internal const uint Infinite = 0xFFFFFFFF;
    internal const uint WaitObject0 = 0;
    internal const uint WaitTimeout = 258;

    internal static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    internal static readonly Guid IidMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    internal static readonly Guid IidAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
    internal static readonly Guid IidAudioCaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
    internal static readonly Guid IidAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    internal static bool Succeeded(int hr) => hr >= 0;

    /// <summary>创建设备枚举器；失败时抛 <see cref="COMException"/>（由调用方转成可见状态）。</summary>
    internal static IMMDeviceEnumerator CreateDeviceEnumerator()
    {
        Guid clsid = ClsidMMDeviceEnumerator;
        Guid iid = IidMMDeviceEnumerator;
        CoCreateInstance(ref clsid, null, ClsCtxAll, ref iid, out IMMDeviceEnumerator enumerator);
        return enumerator;
    }

    /// <summary>把 HRESULT 变成一句能写进状态行的中文；未知码保留十六进制便于排查。</summary>
    internal static string Describe(int hr)
    {
        switch (hr)
        {
            case ErrorNotFound: return "没有可用的播放设备";
            case AudioDeviceInUse: return "播放设备被独占模式占用";
            case AudioUnsupportedFormat: return "音频引擎不支持该采样格式";
            case AudioWrongEndpointType: return "端点类型不对（回环必须用播放设备）";
            case ErrorAccessDenied: return "无权访问系统音频";
            case AudioServiceNotRunning: return "Windows 音频服务未运行";
            case AudioDeviceInvalidated:
            case AudioResourcesInvalidated: return "音频设备已失效";
            case AudioNotInitialized: return "音频流未初始化";
            case AudioBufferError: return "音频缓冲区读取失败";
            case AudioOutOfOrder: return "音频缓冲区调用顺序错误";
            default: return $"音频采集失败（0x{hr:X8}）";
        }
    }

    // ==================== COM ====================

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct WaveFormatEx
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSec;
        public uint AvgBytesPerSec;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort ExtraSize;
    }

    /// <summary>WAVEFORMATEXTENSIBLE：WAVEFORMATEX + 有效位深 + 声道掩码 + 子格式 GUID（共 40 字节）。</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct WaveFormatExtensible
    {
        public WaveFormatEx Format;
        public ushort ValidBitsPerSample;
        public uint ChannelMask;
        public Guid SubFormat;
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
                                   [MarshalAs(UnmanagedType.Interface)] out object instance);
        [PreserveSig] int OpenPropertyStore(uint storageAccess, out IntPtr properties);
        [PreserveSig] int GetId(out IntPtr id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity,
                                     IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr eventHandle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object service);
    }

    [ComImport]
    [Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags,
                                    out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint framesRead);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    /// <summary>
    /// 端点音量：只用到 <see cref="GetMute"/>（“系统已静音”必须可见）。
    /// 其余方法只为保持 vtable 顺序而声明，不调用。
    /// </summary>
    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float level, IntPtr eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, IntPtr eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute(int mute, IntPtr eventContext);
        [PreserveSig] int GetMute(out int mute);
    }

    // ==================== Win32 ====================

    [DllImport("ole32.dll", ExactSpelling = true)]
    internal static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    [DllImport("ole32.dll", ExactSpelling = true)]
    internal static extern void CoUninitialize();

    [DllImport("ole32.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void CoCreateInstance(ref Guid clsid, [MarshalAs(UnmanagedType.IUnknown)] object outer,
                                       uint clsCtx, ref Guid iid,
                                       [MarshalAs(UnmanagedType.Interface)] out IMMDeviceEnumerator instance);

    [DllImport("ole32.dll", ExactSpelling = true)]
    internal static extern void CoTaskMemFree(IntPtr ptr);

    [DllImport("kernel32.dll", EntryPoint = "CreateEventW", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr CreateEvent(IntPtr attributes, bool manualReset, bool initialState, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool SetEvent(IntPtr handle);
}
