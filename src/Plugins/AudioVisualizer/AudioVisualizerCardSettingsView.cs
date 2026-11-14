using System;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using MirrorpondHUD.Ui.Controls.Audio;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 音频可视化卡的设置区块：模式 / 来源 / 柱数 / 间距 / 频率范围 / 灵敏度 / 平滑 / 圆角 / 镜像 / 峰值帽。
///
/// 全部走 <see cref="CardSettingsForm"/> 的现成控件（滑杆 / 分段 / 数字 / 开关），不手摆 Grid，
/// 也不复制示例工程的布局类字段。改动直接写进这张卡片的 <c>Extras["audio"]</c>。
/// </summary>
public sealed class AudioVisualizerCardSettingsView : UserControl
{
    readonly AudioVisualizerSettings _settings;
    readonly Action _onChanged;

    public AudioVisualizerCardSettingsView(CardSettings config, Settings host, Action onChanged)
    {
        _settings = AudioVisualizerCard.SettingsOf(config);
        _onChanged = onChanged;

        var form = new CardSettingsForm();
        Content = form;
        Build(form);
        form.ApplyStyle(host is null ? null : host.Style, host is null ? 8 : host.Overlay.CornerRadius);
    }

    void Build(CardSettingsForm form)
    {
        CardSegmentedControl mode = form.AddSegmented("模式", "柱状", "波形", "环形");
        mode.SelectedIndex = AudioVisualizerSettings.ModeToIndex(_settings.Mode);
        mode.SelectionChanged += (index, _) =>
        {
            string value = AudioVisualizerSettings.ModeFromIndex(index);
            if (string.Equals(_settings.Mode, value, StringComparison.Ordinal)) return;
            _settings.Mode = value;
            Changed();
        };

        CardSegmentedControl source = form.AddSegmented("来源", "系统音频", "演示信号");
        source.SelectedIndex = AudioVisualizerSettings.SourceToIndex(_settings.Source);
        source.SelectionChanged += (index, _) =>
        {
            string value = AudioVisualizerSettings.SourceFromIndex(index);
            if (string.Equals(_settings.Source, value, StringComparison.Ordinal)) return;
            _settings.Source = value;
            Changed();
        };

        form.AddDescription("系统音频通过 WASAPI 回环采集默认播放设备；演示信号只用于预览，卡片会明确标注“非系统音频”。");

        CardSlider bars = form.AddSlider("柱数", AudioVisualizerSettings.BarCountMin,
                                         AudioVisualizerSettings.BarCountMax, _settings.BarCount);
        bars.Step = 1;
        bars.ValueFormat = "0";
        bars.ValueChanged += value =>
        {
            int count = (int)Math.Round(value);
            if (_settings.BarCount == count) return;
            _settings.BarCount = count;
            Changed();
        };

        CardSlider gap = form.AddSlider("间距", AudioVisualizerSettings.GapMin,
                                        AudioVisualizerSettings.GapMax, _settings.Gap);
        gap.Step = 1;
        gap.ValueFormat = "0";
        gap.ValueChanged += value =>
        {
            int spacing = (int)Math.Round(value);
            if (_settings.Gap == spacing) return;
            _settings.Gap = spacing;
            Changed();
        };

        CardNumberInput maximum = form.AddNumber("最高频率", _settings.MaxFreq, 200, 20000);
        maximum.ValueChanged += value =>
        {
            int frequency = (int)Math.Round(value);
            if (_settings.MaxFreq == frequency) return;
            _settings.MaxFreq = frequency;
            Changed();
        };

        CardNumberInput minimum = form.AddNumber("最低频率", _settings.MinFreq, 20, 2000);
        minimum.ValueChanged += value =>
        {
            int frequency = (int)Math.Round(value);
            if (_settings.MinFreq == frequency) return;
            _settings.MinFreq = frequency;
            maximum.Minimum = Math.Min(20000, frequency + 100);
            Changed();
        };
        maximum.Minimum = Math.Min(20000, _settings.MinFreq + 100);

        CardSlider sensitivity = form.AddSlider("灵敏度", 0.5, 3.0, _settings.Sensitivity);
        sensitivity.Step = 0.05;
        sensitivity.ValueFormat = "0.00";
        sensitivity.ValueChanged += value =>
        {
            if (Math.Abs(_settings.Sensitivity - value) < 0.0001) return;
            _settings.Sensitivity = value;
            Changed();
        };

        CardSlider smoothing = form.AddSlider("平滑", 0, 95, _settings.Smoothing);
        smoothing.Step = 1;
        smoothing.ValueFormat = "0";
        smoothing.ValueChanged += value =>
        {
            int level = (int)Math.Round(value);
            if (_settings.Smoothing == level) return;
            _settings.Smoothing = level;
            Changed();
        };

        CardSlider round = form.AddSlider("圆角", 0, 1, _settings.Round);
        round.Step = 0.05;
        round.ValueFormat = "0.00";
        round.ValueChanged += value =>
        {
            if (Math.Abs(_settings.Round - value) < 0.0001) return;
            _settings.Round = value;
            Changed();
        };

        CardToggle mirror = form.AddToggle("左右镜像", _settings.Mirror);
        mirror.Checked += (s, e) =>
        {
            if (_settings.Mirror) return;
            _settings.Mirror = true;
            Changed();
        };
        mirror.Unchecked += (s, e) =>
        {
            if (!_settings.Mirror) return;
            _settings.Mirror = false;
            Changed();
        };

        CardToggle peaks = form.AddToggle("峰值帽", _settings.PeakCaps);
        peaks.Checked += (s, e) =>
        {
            if (_settings.PeakCaps) return;
            _settings.PeakCaps = true;
            Changed();
        };
        peaks.Unchecked += (s, e) =>
        {
            if (!_settings.PeakCaps) return;
            _settings.PeakCaps = false;
            Changed();
        };

        form.AddDescription("没有音频、设备被独占或正在重建时，卡片只显示状态文字，不绘制假频谱。");
    }

    void Changed() => _onChanged?.Invoke();
}
