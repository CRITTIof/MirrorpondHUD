using System;
using System.Runtime.InteropServices;

namespace MirrorpondHUD.Ui.Controls.Audio;

/// <summary>
/// 解析后的 WASAPI 采样格式。回环数据是**设备格式**（可能是 <c>WAVE_FORMAT_EXTENSIBLE</c> 的
/// float32 / PCM16 / PCM24 / PCM32），所以不能假设固定 16 位双声道。
/// </summary>
public sealed class AudioFormatInfo
{
    public int FormatTag;
    public int Channels;
    public int SampleRate;
    /// <summary>容器位深（每声道占多少位，决定步长）。</summary>
    public int BitsPerSample;
    /// <summary>有效位深（WAVEFORMATEXTENSIBLE.ValidBitsPerSample；非扩展格式 = 容器位深）。</summary>
    public int ValidBits;
    public int BlockAlign;
    public bool IsFloat;

    public bool IsSupported =>
        Channels > 0 && SampleRate > 0 && BlockAlign > 0 &&
        (IsFloat ? BitsPerSample == 32 : BitsPerSample == 16 || BitsPerSample == 24 || BitsPerSample == 32);

    static readonly Guid SubTypePcm = new("00000001-0000-0010-8000-00AA00389B71");
    static readonly Guid SubTypeFloat = new("00000003-0000-0010-8000-00AA00389B71");

    /// <summary>
    /// 从 <c>GetMixFormat</c> 返回的 <c>WAVEFORMATEX*</c> 读取；失败时给出中文原因。
    /// 只读字段，不接管指针所有权（释放仍由调用方 <c>CoTaskMemFree</c>）。
    /// </summary>
    public static bool TryRead(IntPtr format, out AudioFormatInfo info, out string error)
    {
        info = null;
        if (format == IntPtr.Zero)
        {
            error = "音频格式指针为空";
            return false;
        }

        WasapiInterop.WaveFormatEx wfx;
        try
        {
            wfx = Marshal.PtrToStructure<WasapiInterop.WaveFormatEx>(format);
        }
        catch (ArgumentException ex)
        {
            error = "读取音频格式失败：" + ex.Message;
            return false;
        }

        int tag = wfx.FormatTag;
        int validBits = wfx.BitsPerSample;
        if (tag == WasapiInterop.WaveFormatExtensibleTag)
        {
            WasapiInterop.WaveFormatExtensible ext;
            try
            {
                ext = Marshal.PtrToStructure<WasapiInterop.WaveFormatExtensible>(format);
            }
            catch (ArgumentException ex)
            {
                error = "读取扩展音频格式失败：" + ex.Message;
                return false;
            }

            if (ext.ValidBitsPerSample > 0)
                validBits = Math.Min(ext.ValidBitsPerSample, wfx.BitsPerSample);
            tag = SubFormatTag(ext.SubFormat);
        }

        if (tag != WasapiInterop.WaveFormatPcm && tag != WasapiInterop.WaveFormatIeeeFloat)
        {
            error = $"不支持的采样格式（FormatTag=0x{tag:X4}）";
            return false;
        }

        if (wfx.Channels == 0 || wfx.SamplesPerSec == 0 || wfx.BlockAlign == 0)
        {
            error = "音频格式缺少声道 / 采样率 / 步长";
            return false;
        }

        int bytesPerSample = wfx.BitsPerSample / 8;
        if (bytesPerSample <= 0 || bytesPerSample * wfx.Channels > wfx.BlockAlign)
        {
            error = $"音频格式自相矛盾（{wfx.BitsPerSample} 位 × {wfx.Channels} 声道 vs 步长 {wfx.BlockAlign}）";
            return false;
        }

        var parsed = new AudioFormatInfo
        {
            FormatTag = tag,
            Channels = wfx.Channels,
            SampleRate = (int)wfx.SamplesPerSec,
            BitsPerSample = wfx.BitsPerSample,
            ValidBits = Math.Max(1, validBits),
            BlockAlign = wfx.BlockAlign,
            IsFloat = tag == WasapiInterop.WaveFormatIeeeFloat
        };

        if (!parsed.IsSupported)
        {
            error = $"不支持的位深 / 类型（{parsed.BitsPerSample} 位，float={parsed.IsFloat}）";
            return false;
        }

        info = parsed;
        error = "";
        return true;
    }

    static int SubFormatTag(Guid subFormat)
    {
        if (subFormat == SubTypeFloat) return WasapiInterop.WaveFormatIeeeFloat;
        if (subFormat == SubTypePcm) return WasapiInterop.WaveFormatPcm;
        return 0;
    }

    public string Describe() =>
        $"{SampleRate} Hz · {(IsFloat ? "float" : "PCM")} {ValidBits} bit · {Channels} 声道";
}

/// <summary>
/// 把一包设备格式的采样转成单声道 float（-1…1）。
///
/// 规则（与调研文档一致）：浮点 / PCM16 / PCM24 / PCM32 都支持，>2 声道只取前两声道求平均。
/// 这里不申请任何非托管内存：调用方把一包字节 <c>Marshal.Copy</c> 进复用缓冲后再解析，
/// 采集线程每包只做一次拷贝。
/// </summary>
public sealed class AudioFormatConverter
{
    byte[] _packet = Array.Empty<byte>();

    /// <summary>从原生缓冲读一包，转成单声道；返回写入的帧数（0 = 本包无效）。</summary>
    public int Read(IntPtr source, int frames, AudioFormatInfo format, float[] destination)
    {
        if (source == IntPtr.Zero || frames <= 0 || format is null || destination is null) return 0;

        int bytes = frames * format.BlockAlign;
        if (bytes <= 0 || destination.Length < frames) return 0;

        if (_packet.Length < bytes) _packet = new byte[bytes];
        Marshal.Copy(source, _packet, 0, bytes);
        return ConvertPacket(_packet, frames, format, destination);
    }

    /// <summary>
    /// 纯托管转换（自检直接喂字节，不依赖音频设备）。
    /// <paramref name="source"/> 必须至少包含 <c>frames * format.BlockAlign</c> 字节。
    /// </summary>
    public static int ConvertPacket(byte[] source, int frames, AudioFormatInfo format, float[] destination)
    {
        if (source is null || format is null || destination is null) return 0;
        if (frames <= 0 || destination.Length < frames) return 0;
        if (frames * format.BlockAlign > source.Length) return 0;

        int channels = Math.Max(1, Math.Min(2, format.Channels));
        int bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
        int block = format.BlockAlign;

        for (int frame = 0; frame < frames; frame++)
        {
            int offset = frame * block;
            float sum = 0;
            for (int channel = 0; channel < channels; channel++)
                sum += ReadSample(source, offset + channel * bytesPerSample, format);
            destination[frame] = sum / channels;
        }

        return frames;
    }

    /// <summary>把静音写进目标缓冲（设备静音 / 无音频时的静音注入）。</summary>
    public static void FillSilence(float[] destination, int count)
    {
        if (destination is null || count <= 0) return;
        Array.Clear(destination, 0, Math.Min(count, destination.Length));
    }

    static float ReadSample(byte[] data, int offset, AudioFormatInfo format)
    {
        if (format.IsFloat)
        {
            int bits = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
            float value = BitConverter.Int32BitsToSingle(bits);
            if (float.IsNaN(value) || float.IsInfinity(value)) return 0;
            return Math.Max(-1f, Math.Min(1f, value));
        }

        int raw;
        switch (format.BitsPerSample)
        {
            case 16:
                raw = (short)(data[offset] | (data[offset + 1] << 8));
                break;

            case 24:
                raw = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
                if ((raw & 0x800000) != 0) raw |= unchecked((int)0xFF000000);
                break;

            default:
                raw = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
                break;
        }

        int valid = Math.Max(1, Math.Min(format.BitsPerSample, format.ValidBits));
        int shift = format.BitsPerSample - valid;
        if (shift > 0) raw >>= shift;

        double scale = Math.Pow(2.0, valid - 1);
        double normalized = raw / scale;
        if (normalized > 1.0) normalized = 1.0;
        else if (normalized < -1.0) normalized = -1.0;
        return (float)normalized;
    }
}
