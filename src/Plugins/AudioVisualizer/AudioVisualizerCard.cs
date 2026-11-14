using System;
using System.Windows;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using MirrorpondHUD.Ui.Controls.Audio;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 音频可视化卡：默认采集**系统正在播放的声音**（WASAPI 回环），画成柱状 / 波形 / 环形。
///
/// 行为约定：
///  · 默认 <c>Source=System</c>；采集失败时只把状态写进卡片（无设备 / 独占 / 静音 / 重建中），
///    **绝不自动切到演示信号**冒充系统音频。
///  · <c>Source=Demo</c> 只能由用户在设置里显式选择，状态行固定显示“演示信号 · 非系统音频”。
///  · 卡片是纯展示层（<see cref="NeedsMouseInput"/> = false），不挡鼠标、不抢焦点。
/// </summary>
public sealed class AudioVisualizerCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection,
                                           ICardSummary, ICardStyleAware, ICardSelfTest, ICardModuleLifetime
{
    /// <summary>设置存在 <see cref="CardSettings.Extras"/> 里的键名。</summary>
    public const string SettingsKey = "audio";

    public override string Kind => "audio-visualizer";
    public override string DisplayName => "音频可视化";
    public override string Icon => Icons.Volume;
    public override bool DefaultResident => false;
    public override bool NeedsMouseInput => false;

    /// <summary>「添加卡片」菜单里排在媒体 / 歌词之后。</summary>
    public override int Order => 80;

    // ==================== 内容 ====================

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        var view = new AudioVisualizerView();
        view.SetSettings(SettingsOf(context is null ? null : context.Config));
        view.ApplyStyle(StyleOf(context), CornerOf(context));
        return view;
    }

    public override void UpdateContent(FrameworkElement content, CardRenderContext context)
    {
        var view = content as AudioVisualizerView;
        if (view is null) return;
        view.SetSettings(SettingsOf(context is null ? null : context.Config));
        view.ApplyStyle(StyleOf(context), CornerOf(context));
    }

    public override void OnVisibilityChanged(FrameworkElement content, bool visible)
    {
        var view = content as AudioVisualizerView;
        if (view is null) return;
        if (visible) view.Resume();
        else view.Suspend();
    }

    /// <summary>主题 / 圆角变化：就地换色，不重启采集。</summary>
    public void ApplyStyle(FrameworkElement content, CardRenderContext context)
    {
        var view = content as AudioVisualizerView;
        view?.ApplyStyle(StyleOf(context), CornerOf(context));
    }

    static StyleSettings StyleOf(CardRenderContext context) =>
        context is null || context.Settings is null ? null : context.Settings.Style;

    static double CornerOf(CardRenderContext context) =>
        context is null || context.Settings is null ? 10 : context.Settings.Overlay.CornerRadius;

    // ==================== 设置 ====================

    /// <summary>这张卡片的音频设置；缺省时回落到默认值并写回配置。</summary>
    public static AudioVisualizerSettings SettingsOf(CardSettings config)
    {
        if (config is null) return new AudioVisualizerSettings();

        AudioVisualizerSettings settings = config.ExtrasAs<AudioVisualizerSettings>(SettingsKey);
        settings.Normalize();
        config.SetExtras(SettingsKey, settings);
        return settings;
    }

    public void InitializeCard(CardSettings config) => SettingsOf(config);

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged) =>
        new AudioVisualizerCardSettingsView(config, settings, onChanged);

    public string Summary(CardSettings config) => SettingsOf(config).Describe();

    // ==================== 生命周期 / 自检 ====================

    /// <summary>采集服务随每张卡的 <see cref="AudioVisualizerView.Dispose"/> 停止；这里没有静态资源。</summary>
    public void OnPluginUnloading() =>
        Log.Debug("音频可视化卡：插件卸载（采集线程由各卡片内容自行收尾）");

    /// <summary>
    /// 不依赖真实音频设备：设置归一化、FFT 峰值 / 静音、24-bit 转换、模式映射。
    /// 返回 null = 通过，否则返回给用户看的中文原因（宿主自检会汇总失败数）。
    /// </summary>
    public string RunSelfTest()
    {
        string settingsError = SelfTestSettings();
        if (settingsError is not null) return settingsError;
        string fftError = SelfTestFft();
        if (fftError is not null) return fftError;
        string convertError = SelfTest24Bit();
        if (convertError is not null) return convertError;
        return SelfTestModeMapping();
    }

    static string SelfTestSettings()
    {
        var settings = new AudioVisualizerSettings
        {
            Mode = "环形",
            Source = "demo",
            BarCount = 999,
            Gap = -20,
            MinFreq = 5000,
            MaxFreq = 100,
            Sensitivity = 12,
            Smoothing = 200,
            Round = 3
        };
        settings.Normalize();

        if (settings.Mode != AudioVisualizerSettings.ModeRing ||
            settings.Source != AudioVisualizerSettings.SourceDemo)
            return "音频可视化：模式 / 来源枚举归一化失败";
        if (settings.BarCount != AudioVisualizerSettings.BarCountMax ||
            settings.Gap != AudioVisualizerSettings.GapMin)
            return "音频可视化：柱数 / 间距没有夹紧到边界";
        if (settings.MaxFreq <= settings.MinFreq)
            return "音频可视化：最高频率没有纠正到最低频率之上";
        if (settings.Sensitivity > 3.0 || settings.Smoothing > 95 || settings.Round > 1.0)
            return "音频可视化：灵敏度 / 平滑 / 圆角没有夹紧";

        settings.BarCount = 48;
        settings.Gap = 26;
        settings.MinFreq = 30;
        settings.MaxFreq = 16000;
        settings.Sensitivity = 1.35;
        settings.Smoothing = 55;
        settings.Round = 0.4;
        settings.Normalize();
        if (settings.BarCount != 48 || settings.Round < 0.39 || settings.Round > 0.41)
            return "音频可视化：合法值被错误改写";
        return null;
    }

    static string SelfTestFft()
    {
        var analyzer = new SpectrumAnalyzer();
        analyzer.Configure(48000, SpectrumAnalyzer.DefaultFftSize, 48, 30, 16000, 55, 1.35);

        int band = analyzer.BandIndexForFrequency(1000);
        if (band < 0) return "音频可视化：1 kHz 没有落到任何频段";

        const int chunk = 480;
        double phase = 0;
        double step = 2.0 * Math.PI * 1000.0 / 48000.0;
        var mono = new float[chunk];

        double now = 0;
        for (int round = 0; round < 60; round++)
        {
            for (int i = 0; i < chunk; i++)
            {
                mono[i] = (float)(0.5 * Math.Sin(phase));
                phase += step;
            }

            analyzer.Push(mono, chunk);
            now += chunk / 48000.0;
            analyzer.Analyze(now);
        }

        AudioFrameSnapshot snapshot = analyzer.Latest;
        if (snapshot is null) return "音频可视化：正弦输入没有产出频谱帧";
        if (!snapshot.HasSignal) return "音频可视化：正弦输入被判定为无信号";
        if (snapshot.Bands[band] < 0.5f) return "音频可视化：1 kHz 频段幅度过低（FFT 或窗函数错误）";

        int loudest = 0;
        for (int i = 1; i < snapshot.Bands.Length; i++)
            if (snapshot.Bands[i] > snapshot.Bands[loudest]) loudest = i;
        if (loudest != band) return "音频可视化：1 kHz 没有成为最强频段";

        // 静音注入后必须衰减到接近 0，而不是保留最后一帧。
        for (int round = 0; round < 160; round++)
        {
            analyzer.PushSilence(chunk);
            now += chunk / 48000.0;
            analyzer.Analyze(now);
        }

        AudioFrameSnapshot quiet = analyzer.Latest;
        if (quiet is null) return "音频可视化：静音后没有频谱帧";
        for (int i = 0; i < quiet.Bands.Length; i++)
            if (quiet.Bands[i] > 0.02f) return "音频可视化：静音后频谱没有衰减到 0";
        if (quiet.HasSignal) return "音频可视化：静音后仍被判定为有信号";
        return null;
    }

    static string SelfTest24Bit()
    {
        var format = new AudioFormatInfo
        {
            FormatTag = 1,
            Channels = 2,
            SampleRate = 48000,
            BitsPerSample = 24,
            ValidBits = 24,
            BlockAlign = 6,
            IsFloat = false
        };

        // 两帧：左 +0.5 / 右 +0.5，然后左 -0.5 / 右 0（混音后分别是 +0.5 与 -0.25）。
        var source = new byte[12];
        Write24(source, 0, 0x400000);
        Write24(source, 3, 0x400000);
        Write24(source, 6, -0x400000);
        Write24(source, 9, 0);

        var destination = new float[2];
        int written = AudioFormatConverter.ConvertPacket(source, 2, format, destination);
        if (written != 2) return "音频可视化：24-bit 转换没有写入全部帧";
        if (Math.Abs(destination[0] - 0.5f) > 0.001f) return "音频可视化：24-bit 正样本转换错误";
        if (Math.Abs(destination[1] + 0.25f) > 0.001f) return "音频可视化：24-bit 负样本 / 双声道混音错误";
        return null;
    }

    static void Write24(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value & 0xFF);
        target[offset + 1] = (byte)((value >> 8) & 0xFF);
        target[offset + 2] = (byte)((value >> 16) & 0xFF);
    }

    static string SelfTestModeMapping()
    {
        if (AudioVisualizerSettings.NormalizeMode("wave") != AudioVisualizerSettings.ModeWaveform)
            return "音频可视化：波形别名归一化失败";
        if (AudioVisualizerSettings.NormalizeMode("圆环") != AudioVisualizerSettings.ModeRing)
            return "音频可视化：环形别名归一化失败";
        if (AudioVisualizerSettings.ModeFromIndex(2) != AudioVisualizerSettings.ModeRing)
            return "音频可视化：模式索引映射失败";
        if (AudioVisualizerSettings.NormalizeSource("") != AudioVisualizerSettings.SourceSystem)
            return "音频可视化：来源默认值不是系统音频";
        if (AudioVisualizerSettings.SourceToIndex("demo") != 1)
            return "音频可视化：演示来源索引失败";
        return null;
    }
}
