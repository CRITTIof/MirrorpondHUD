using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>设置草稿的固定演示，不写配置；不可见时停止粒子和帧时钟。</summary>
internal sealed class CardMotionPreview : StackPanel
{
    readonly Border _card;
    readonly TextBlock _text;
    readonly TextBlock _value;
    readonly TextBlock _hint;
    readonly CardParticleText _particle;
    readonly CardProgressBar _bar;
    readonly CardButton _replay;
    readonly Border _scanline;
    readonly DispatcherTimer _timer;
    readonly Stopwatch _clock = new();
    Settings _settings;
    double _target = 76;
    double _from = 24;

    internal static bool CanAnimate(Settings settings) => settings?.Behavior?.ReduceMotion != true
        && Settings.NormalizeMotionProfile(settings?.Style?.MotionProfile) != "Off";

    public CardMotionPreview()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        var body = new StackPanel { Margin = new Thickness(16) };
        var textHost = new Grid { Height = 38 };
        _text = new TextBlock { Text = "镜潭一览 · 动效预览", VerticalAlignment = VerticalAlignment.Center };
        _particle = new CardParticleText { VerticalAlignment = VerticalAlignment.Stretch };
        _particle.Settled += () => _text.Visibility = Visibility.Visible;
        textHost.Children.Add(_text);
        textHost.Children.Add(_particle);
        body.Children.Add(textHost);
        _value = new TextBlock { Text = "76%", Margin = new Thickness(0, 4, 0, 6) };
        body.Children.Add(_value);
        _bar = new CardProgressBar { Value = 0.76 };
        body.Children.Add(_bar);
        var cardLayers = new Grid();
        cardLayers.Children.Add(body);
        _scanline = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Visibility = Visibility.Collapsed, RenderTransform = new TranslateTransform() };
        cardLayers.Children.Add(_scanline);
        _card = new Border { Width = 300, MinHeight = 130, Child = cardLayers, BorderThickness = new Thickness(1), ClipToBounds = true };
        Children.Add(_card);
        _replay = new CardButton("重播演示") { Margin = new Thickness(0, 8, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
        _replay.Click += (sender, e) => Replay();
        Children.Add(_replay);
        _hint = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
        Children.Add(_hint);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (sender, e) => Tick();
        Loaded += (sender, e) => Replay();
        Unloaded += (sender, e) => Stop();
        IsVisibleChanged += (sender, e) => { if (IsVisible && IsLoaded) Replay(); else Stop(); };
    }

    public void Update(Settings settings)
    {
        _settings = settings;
        StyleSettings style = settings?.Style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(style);
        Color foreground = CardPalette.TryColor(style.Foreground, CardPalette.FallbackForeground);
        _card.Background = CardPalette.Brush(CardPalette.TryColor(style.Background, tokens.Panel));
        _card.BorderBrush = CardPalette.Brush(tokens.Accent, 0.65);
        _scanline.Background = CardPalette.Brush(tokens.Accent);
        _text.Foreground = _value.Foreground = CardPalette.Brush(foreground);
        _hint.Foreground = CardPalette.Brush(tokens.Muted);
        _text.FontFamily = _value.FontFamily = _hint.FontFamily = CardPalette.ResolveFont(style.FontFamily);
        _text.FontSize = style.FontSize;
        _value.FontSize = style.FontSize + 4;
        _hint.FontSize = Math.Max(10, style.FontSize - 3);
        _bar.ApplyStyle(style);
        _replay.ApplyStyle(style, settings?.Overlay?.CornerRadius ?? 10);
        _particle.TextFont = CardPalette.ResolveFont(style.FontFamily);
        _particle.TextSize = style.FontSize;
        _particle.ParticleSize = style.TextParticleSize;
        _particle.ParticleCount = style.TextParticleCount;
        _particle.Speed = style.TextParticleSpeed;
        Replay();
    }

    public void Replay()
    {
        Stop();
        bool motion = CanAnimate(_settings);
        _hint.Text = motion ? "当前草稿即时演示 · 数值过渡 " + (_settings?.Behavior?.DataMeterDurationMs ?? 220)
            + " ms · 粒子速度 " + (_settings?.Style?.TextParticleSpeed ?? 1).ToString("0.0") + "×"
            : "减少动效或动效档位为无：演示保持静止。";
        if (!IsLoaded || !IsVisible || !motion) { WriteValue(_target); return; }
        _from = _target;
        _target = _target > 50 ? 24 : 76;
        _text.Text = _target > 50 ? "镜潭一览 · 动效预览" : "镜潭一览 · 草稿演示";
        WriteValue(_settings?.Behavior?.DataMeterMotion == true ? _from : _target);
        if (Settings.NormalizeTextEffect(_settings?.Style?.TextEffect) == "Particle")
        {
            Color color = CardPalette.TryColor(_settings?.Style?.Foreground, CardPalette.FallbackForeground);
            if (_particle.Play(_text.Text, color) == ParticlePlayResult.Animated) _text.Visibility = Visibility.Hidden;
        }
        _clock.Restart();
        _timer.Start();
    }

    void Tick()
    {
        if (!IsVisible || !IsLoaded || !CanAnimate(_settings)) { Stop(); WriteValue(_target); return; }
        StyleSettings style = _settings?.Style;
        double elapsed = _clock.Elapsed.TotalMilliseconds;
        double duration = Math.Clamp(_settings?.Behavior?.DataMeterDurationMs ?? 220, 80, 1000);
        double t = Math.Clamp(elapsed / duration, 0, 1);
        WriteValue(_settings?.Behavior?.DataMeterMotion == true ? _from + (_target - _from) * (1 - Math.Pow(1 - t, 3)) : _target);
        string loop = Settings.NormalizeLoopEffect(style?.LoopEffect, false);
        double phase = elapsed / Math.Clamp(style?.LoopDurationMs ?? 3000, 600, 20000) * Math.PI * 2;
        if (loop == "Breath") _card.Opacity = 1 - Math.Clamp(style?.LoopAmplitude ?? 0.15, 0.02, 0.8) * (0.5 - 0.5 * Math.Cos(phase));
        else if (loop == "Pulse")
        {
            _card.BorderThickness = new Thickness(Math.Clamp(style?.LoopPulseThickness ?? 2, 1, 8));
            _card.BorderBrush = CardPalette.Brush(ThemeResolver.Resolve(style).Accent, 0.35 + 0.65 * (0.5 + 0.5 * Math.Cos(phase)));
        }
        else if (loop == "Scanline")
        {
            _scanline.Visibility = Visibility.Visible;
            _scanline.Height = Math.Clamp(style?.LoopScanlineThickness ?? 2, 1, 10);
            _scanline.Opacity = Math.Clamp(style?.LoopAmplitude ?? 0.15, 0.02, 0.8);
            ((TranslateTransform)_scanline.RenderTransform).Y = (phase / (Math.PI * 2) % 1) * (_card.ActualHeight + 4) - 2;
        }
        if (t >= 1 && !_particle.IsPlaying && loop != "Breath" && loop != "Pulse" && loop != "Scanline") _timer.Stop();
    }

    void WriteValue(double value) { _value.Text = value.ToString("0") + "%"; _bar.Value = value / 100; }

    void Stop()
    {
        _timer.Stop();
        _clock.Stop();
        _particle.Stop();
        _text.Visibility = Visibility.Visible;
        _card.Opacity = 1;
        _card.BorderThickness = new Thickness(1);
        _scanline.Visibility = Visibility.Collapsed;
    }
}
