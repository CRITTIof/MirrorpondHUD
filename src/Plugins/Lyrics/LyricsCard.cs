using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;
using Windows.Media.Control;

namespace MirrorpondHUD.Cards;

/// <summary>歌词卡自己的设置，存在 <c>CardSettings.Extras["lyrics"]</c>。</summary>
public sealed class LyricsExtras
{
    /// <summary>Auto / Local / Lrclib。</summary>
    public string Source = "Auto";
    public string LrcPath = "";
    public int OffsetMs;

    /// <summary>2.47.0：换行时是否播放粒子聚字；只作用于当前歌词，不影响标题 / 时间。</summary>
    public bool Particle = true;

    /// <summary>2.48.1（P1-5）：没有时间轴时是否按每行 4 秒估算滚动；默认只静态显示。</summary>
    public bool EstimatePlainLines;
}

/// <summary>
/// 歌词卡：SMTC 识别当前播放会话，用 Position + 经过时间外推播放时钟；
/// 歌词从本地 LRC 或 LRCLIB 获取，显示当前行 / 下一行 / 进度。
/// </summary>
public sealed class LyricsCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection,
                                  ICardSelfTest, ICardSummary
{
    public const string SettingsKey = "lyrics";

    public override string Kind => "lyrics";
    public override string DisplayName => "歌词";
    public override string Icon => Icons.Play;
    public override int Order => 35;
    public override bool NeedsMouseInput => false;

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        var view = new LyricsView(context is null ? null : context.Settings,
                                  context is null ? null : context.Config);
        view.SetMeta(CardMeta.Header(context is null ? null : context.Settings,
                                     context is null ? null : context.Config),
                     CardMeta.Footer(context is null ? null : context.Settings,
                                     context is null ? null : context.Config));
        return view;
    }

    public override void OnVisibilityChanged(FrameworkElement content, bool visible)
    {
        if (content is LyricsView view) view.SetActive(visible);
    }

    public override void UpdateContent(FrameworkElement content, CardRenderContext context)
    {
        if (content is LyricsView view)
        {
            view.SetMeta(CardMeta.Header(context is null ? null : context.Settings,
                                         context is null ? null : context.Config),
                         CardMeta.Footer(context is null ? null : context.Settings,
                                         context is null ? null : context.Config));
        }
    }

    public void InitializeCard(CardSettings config)
    {
        if (config is null) return;
        LyricsExtras extras = config.ExtrasAs<LyricsExtras>(SettingsKey);
        extras.Source = NormalizeSource(extras.Source);
        extras.LrcPath = (extras.LrcPath ?? "").Trim();
        extras.OffsetMs = Math.Max(-30000, Math.Min(30000, extras.OffsetMs));
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        LyricsExtras extras = config.ExtrasAs<LyricsExtras>(SettingsKey);
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = "跟随系统正在播放的歌曲显示歌词。默认自动：先用本地歌词，没有就联网查找。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.65,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var sourceRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        sourceRow.Children.Add(new TextBlock { Text = "歌词来源", VerticalAlignment = VerticalAlignment.Center, Width = 78 });
        var source = new ComboBox { Width = 150 };
        source.Items.Add("自动（推荐）");
        source.Items.Add("只用本地歌词");
        source.Items.Add("只从网络获取");
        source.SelectedIndex = extras.Source == "Local" ? 1 : extras.Source == "Lrclib" ? 2 : 0;
        sourceRow.Children.Add(source);
        panel.Children.Add(sourceRow);

        var pathRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        pathRow.Children.Add(new TextBlock { Text = "本地歌词", VerticalAlignment = VerticalAlignment.Center, Width = 78 });
        var path = new TextBox { Width = 300, Text = extras.LrcPath ?? "" };
        var browse = new Button { Content = "选择…", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(9, 2, 9, 2) };
        browse.Click += (s, e) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择 LRC 文件",
                Filter = "歌词文件 (*.lrc)|*.lrc|所有文件 (*.*)|*.*"
            };
            if (dialog.ShowDialog() == true) path.Text = dialog.FileName;
        };
        pathRow.Children.Add(path);
        pathRow.Children.Add(browse);
        panel.Children.Add(pathRow);

        var offsetRow = new StackPanel { Orientation = Orientation.Horizontal };
        offsetRow.Children.Add(new TextBlock { Text = "时间偏移", VerticalAlignment = VerticalAlignment.Center, Width = 78 });
        var offset = new TextBox { Width = 80, Text = extras.OffsetMs.ToString(CultureInfo.InvariantCulture) };
        offsetRow.Children.Add(offset);
        offsetRow.Children.Add(new TextBlock
        {
            Text = "歌词比声音快就调大；慢就调小（毫秒）",
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.6
        });
        panel.Children.Add(offsetRow);

        var particleRow = new CheckBox
        {
            Content = "换行时粒子聚字",
            IsChecked = extras.Particle,
            Margin = new Thickness(0, 10, 0, 2)
        };
        panel.Children.Add(particleRow);
        panel.Children.Add(new TextBlock
        {
            Text = "只作用于当前歌词，标题与时间不动；开启「减少动效」时不播放。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.6,
            Margin = new Thickness(22, 0, 0, 0)
        });

        var estimateRow = new CheckBox
        {
            Content = "无时间轴时按 4 秒滚动",
            IsChecked = extras.EstimatePlainLines,
            Margin = new Thickness(0, 8, 0, 0),
            ToolTip = "关闭时整段歌词静态显示，不做假同步滚动"
        };
        panel.Children.Add(estimateRow);

        void Commit()
        {
            extras.Source = source.SelectedIndex == 1 ? "Local" : source.SelectedIndex == 2 ? "Lrclib" : "Auto";
            extras.LrcPath = (path.Text ?? "").Trim();
            extras.OffsetMs = int.TryParse(offset.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ms)
                ? Math.Max(-30000, Math.Min(30000, ms)) : 0;
            extras.Particle = particleRow.IsChecked == true;
            extras.EstimatePlainLines = estimateRow.IsChecked == true;
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        }

        source.SelectionChanged += (s, e) => Commit();
        path.TextChanged += (s, e) => Commit();
        offset.TextChanged += (s, e) => Commit();
        particleRow.Checked += (s, e) => Commit();
        particleRow.Unchecked += (s, e) => Commit();
        estimateRow.Checked += (s, e) => Commit();
        estimateRow.Unchecked += (s, e) => Commit();
        return panel;
    }

    public string Validate(CardSettings config)
    {
        if (config is null) return null;
        LyricsExtras extras = config.ExtrasAs<LyricsExtras>(SettingsKey);
        string source = NormalizeSource(extras.Source);
        string path = (extras.LrcPath ?? "").Trim();
        if (source == "Local" && path.Length == 0) return "选了「只用本地歌词」，但没有选择 LRC 文件";
        if (path.Length > 0)
        {
            if (!path.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase)) return "本地歌词必须是 .lrc 文件";
            if (!System.IO.File.Exists(path)) return "本地歌词文件不存在: " + path;
        }
        if (extras.OffsetMs < -30000 || extras.OffsetMs > 30000) return "时间偏移必须在 -30000 到 30000 毫秒之间";
        return null;
    }

    public string Summary(CardSettings config)
    {
        LyricsExtras extras = config is null ? new LyricsExtras() : config.ExtrasAs<LyricsExtras>(SettingsKey);
        return extras.Source == "Local" ? "本地 LRC" : extras.Source == "Lrclib" ? "LRCLIB" : "自动 · SMTC";
    }

    public string RunSelfTest()
    {
        List<LyricLine> lines = LrcParser.Parse("[00:01.00]a\n[00:02.50][00:03.00]b", out string warning);
        // P0-7：GBK 的「中文」= D6 D0 CE C4，不能被当成非法 UTF-8 丢掉。
        string gbk = LrcFile.DecodeBytes(new byte[] { 0xD6, 0xD0, 0xCE, 0xC4 });
        // P2-3：offset 方向、CRLF、冒号写法、增强标签、无时间轴 warning。
        List<LyricLine> offset = LrcParser.Parse("[offset:+300]\r\n[00:02.00]x", out _);
        List<LyricLine> colon = LrcParser.Parse("[00:01:50]y", out _);
        List<LyricLine> enhanced = LrcParser.Parse("[00:01.00]<00:01.00>逐<00:01.50>字", out _);
        List<LyricLine> none = LrcParser.Parse("没有时间轴", out string noneWarning);
        bool parserOk = lines.Count == 3 && lines[0].Time < lines[1].Time && warning is null
                     && offset.Count == 1 && Math.Abs(offset[0].Time - 1.7) < 0.001
                     && colon.Count == 1 && enhanced.Count == 1 && enhanced[0].Text == "逐字"
                     && none.Count == 0 && noneWarning is not null;
        // 2.49.1：LRCLIB 的《虚拟》全篇是繁体，远端结果必须转成软件 UI 的简体。
        bool scriptOk = ChineseText.ToSimplified("載著我飛呀飛呀飛 越過了意義")
                        == "载着我飞呀飞呀飞 越过了意义";
        return parserOk && gbk == "中文" && scriptOk
            ? null : "LRC 解析器细节、GB18030 回退或繁转简失败";
    }

    static string NormalizeSource(string value) =>
        string.Equals(value, "Local", StringComparison.OrdinalIgnoreCase) ? "Local"
        : string.Equals(value, "Lrclib", StringComparison.OrdinalIgnoreCase) ? "Lrclib"
        : "Auto";
}

/// <summary>歌词界面：只在 UI 线程改控件；网络/SMTC 失败进状态行，不抛到卡片。</summary>
internal sealed class LyricsView : Grid
{
    static readonly HttpClient Http = CreateHttp();

    readonly Settings _settings;
    readonly CardSettings _config;
    readonly LyricsExtras _extras;
    readonly StyleSettings _style;
    readonly TextBlock _title;
    readonly TextBlock _current;
    readonly TextBlock _next;
    readonly TextBlock _status;
    readonly TextBlock _metaFooter;
    string _metaCode = "";
    readonly CardProgressBar _progressBar;
    readonly CardParticleText _particle;
    readonly TextBlock _time;
    readonly DispatcherTimer _timer;

    GlobalSystemMediaTransportControlsSessionManager _manager;
    GlobalSystemMediaTransportControlsSession _session;
    DateTime _nextPropertiesUtc = DateTime.MinValue;
    string _titleText = "";
    string _artistText = "";
    string _lyricsKey = "";
    List<LyricLine> _lines = new();
    bool _busy;
    bool _disposed;
    bool _fallbackActive;
    DateTime _fallbackAnchorUtc = DateTime.UtcNow;
    double _fallbackPosition;
    bool _wasPlaying;
    double _lyricsDuration;
    double _position;
    double _duration;
    int _lineIndex = -2;
    bool _particleEnabled;
    Color _particleColor;

    // P0-5：SMTC 失败节流 + 退避；P0-3/P0-4/P0-6：取词任务代次与失败重试。
    readonly LogThrottle _smtcLog = new("歌词卡 SMTC 读取失败", 30000);
    int _smtcFailures;
    DateTime _smtcRetryUtc = DateTime.MinValue;
    int _lyricsGeneration;
    string _failedKey = "";
    DateTime _loadRetryUtc = DateTime.MinValue;
    int _loadAttempts;
    // P1-6：播放时钟用单调 Stopwatch 推进，避免 NTP / 睡眠唤醒把位置甩飞。
    readonly Stopwatch _playClock = new();
    bool _playClockSet;
    double _playClockPosition;

    public LyricsView(Settings settings, CardSettings config)
    {
        _settings = settings ?? new Settings();
        _config = config;
        _style = _settings.Style ?? new StyleSettings();
        _extras = config is null ? new LyricsExtras() : config.ExtrasAs<LyricsExtras>(LyricsCard.SettingsKey);
        _particleEnabled = _extras.Particle && _settings.Behavior is not null && !_settings.Behavior.ReduceMotion;
        _particleColor = CardPalette.TryColor(_style.Foreground, Colors.White);

        Width = Math.Max(320, Math.Min(520, _style.FixedWidth > 0 ? _style.FixedWidth : 420));
        Background = Brushes.Transparent;
        Margin = new Thickness(Math.Max(12, _style.Padding), 8, Math.Max(12, _style.Padding), 8);

        var panel = new StackPanel();
        _title = MakeText(Math.Max(10, _style.FontSize - 3), 0.62, false);
        _title.Text = "歌词 · 等待播放会话";
        _title.Margin = new Thickness(0, 0, 0, 2);
        panel.Children.Add(_title);

        _current = MakeText(_style.FontSize + 4, 1.0, true);
        _current.Text = "未检测到正在播放";

        // 当前歌词与粒子层同格：粒子收敛前隐藏文字，收敛后由 Settled 恢复。
        _particle = new CardParticleText
        {
            TextFont = HudFont.Resolve(_style.FontFamily),
            TextSize = _style.FontSize + 4,
            TextWeight = FontWeights.SemiBold,
            ParticleSize = _style.TextParticleSize,
            ParticleCount = Math.Min(900, Math.Max(120, _style.TextParticleCount)),
            Speed = _style.TextParticleSpeed
        };
        _particle.Settled += OnParticleSettled;

        var currentHost = new Grid { Margin = new Thickness(0, 4, 0, 2) };
        currentHost.Children.Add(_current);
        currentHost.Children.Add(_particle);
        panel.Children.Add(currentHost);

        _next = MakeText(_style.FontSize, 0.55, false);
        _next.Text = "";
        _next.Margin = new Thickness(0, 0, 0, 6);
        panel.Children.Add(_next);

        // 2.47.0：和媒体卡 / 中转站共用一条进度条（分段开关、进度条颜色都走同一处）。
        _progressBar = new CardProgressBar { Margin = new Thickness(0, 2, 0, 4) };
        _progressBar.ApplyStyle(_style);
        panel.Children.Add(_progressBar);

        var bottom = new Grid();
        _time = MakeText(Math.Max(9, _style.FontSize - 4), 0.48, false);
        _time.HorizontalAlignment = HorizontalAlignment.Left;
        _status = MakeText(Math.Max(9, _style.FontSize - 4), 0.48, false);
        _status.HorizontalAlignment = HorizontalAlignment.Right;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        // P0-10：两列，时间 Auto、状态 *；单格时 TextTrimming 不生效，长错误会压到时间上。
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_time, 0);
        Grid.SetColumn(_status, 1);
        _status.Margin = new Thickness(8, 0, 0, 0);
        bottom.Children.Add(_time);
        bottom.Children.Add(_status);
        panel.Children.Add(bottom);

        _metaFooter = MakeText(Math.Max(9, _style.FontSize - 5), 0.4, false);
        _metaFooter.Visibility = Visibility.Collapsed;
        _metaFooter.Margin = new Thickness(0, 2, 0, 0);
        panel.Children.Add(_metaFooter);

        Children.Add(panel);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (s, e) => Tick();
        Loaded += (s, e) =>
        {
            // P2-8：隐藏不释放、释放即重建；重新上树时恢复可运行状态。
            _disposed = false;
            _timer.Start();
        };
        Unloaded += (s, e) =>
        {
            _timer.Stop();
            _particle.Stop();
            // 动画中途被卸载时文字可能还藏着；恢复可见，重新上树不能缺字。
            _current.Visibility = Visibility.Visible;
            _disposed = true;
        };
    }

    /// <summary>卡片隐藏时停表、停粒子：宿主隐藏只走 OnVisibilityChanged，不会触发 Unloaded。</summary>
    public void SetActive(bool active)
    {
        if (_disposed) return;
        if (active)
        {
            _nextPropertiesUtc = DateTime.MinValue;
            if (!_timer.IsEnabled) _timer.Start();
            return;
        }

        _timer.Stop();
        _particle.Stop();
        _current.Visibility = Visibility.Visible;
    }

    TextBlock MakeText(double size, double alpha, bool bold) => new()
    {
        FontFamily = HudFont.Resolve(_style.FontFamily),
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = CardPalette.Brush(CardPalette.TryColor(_style.Foreground, Colors.White), alpha),
        TextWrapping = TextWrapping.Wrap
    };

    async void Tick()
    {
        if (_busy || _disposed) return;
        _busy = true;
        try
        {
            DateTime now = DateTime.UtcNow;
            // P0-5：失败后退避，不要每 200ms 撞同一个错误。
            if (now < _smtcRetryUtc) return;

            if (_manager is null)
            {
                try
                {
                    _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    if (_disposed || !IsVisible) return;
                    _smtcFailures = 0;
                    _smtcLog.Success();
                }
                catch (Exception ex)
                {
                    _smtcFailures++;
                    _smtcRetryUtc = now.AddSeconds(_smtcFailures <= 1 ? 2 : _smtcFailures == 2 ? 5 : 10);
                    SetStatus("SMTC 不可用", "歌词 · 播放会话读取失败");
                    _smtcLog.Failure(ex.Message);
                    return;
                }
            }

            _session = _manager.GetCurrentSession();
            if (_session is null)
            {
                SetStatus("未检测到正在播放", "歌词 · 无播放会话");
                _smtcLog.Success();
                return;
            }

            // P0-2：标题只由当前会话决定，不随状态文案漂移。
            SetHeader(_titleText, _artistText);

            if (DateTime.UtcNow >= _nextPropertiesUtc)
            {
                _nextPropertiesUtc = DateTime.UtcNow.AddSeconds(3);
                GlobalSystemMediaTransportControlsSessionMediaProperties props =
                    await _session.TryGetMediaPropertiesAsync();
                if (_disposed || !IsVisible) return;
                string title = props?.Title ?? "";
                string artist = props?.Artist ?? "";
                if (!string.Equals(title, _titleText, StringComparison.Ordinal)
                    || !string.Equals(artist, _artistText, StringComparison.Ordinal))
                {
                    _titleText = title;
                    _artistText = artist;
                    _fallbackActive = false;
                    _fallbackPosition = 0;
                    _fallbackAnchorUtc = DateTime.UtcNow;
                    _wasPlaying = false;
                    SetHeader(title, artist);
                    // P0-3：取词不阻塞时钟；失败由退避重试接管（P0-4 / P0-6）。
                    StartLyricsLoad(title, artist);
                }
            }

            GlobalSystemMediaTransportControlsSessionTimelineProperties timeline = _session.GetTimelineProperties();
            GlobalSystemMediaTransportControlsSessionPlaybackInfo playback = _session.GetPlaybackInfo();
            bool playing = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            // 网易云等播放器可能把 Position/EndTime/LastUpdatedTime 全部报成 0 / 1601。
            // 这时不能外推（会得到几百亿秒，永远停在最后一句），改用“LRCLIB 时长 + 本地经过时间”兜底。
            bool timelineValid = timeline.Position > TimeSpan.Zero
                                 || timeline.EndTime > timeline.StartTime
                                 || timeline.LastUpdatedTime.Year >= 2000;
            double duration;
            double position;
            if (timelineValid)
            {
                duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
                double reported = timeline.Position.TotalSeconds;
                if (playing && timeline.LastUpdatedTime.Year >= 2000)
                {
                    // 报告位置变化时重置锚点；两次上报之间用 Stopwatch 单调推进。
                    if (!_playClockSet || Math.Abs(reported - _playClockPosition) > 0.05)
                    {
                        _playClockSet = true;
                        _playClockPosition = reported;
                        _playClock.Restart();
                    }
                    position = _playClockPosition + _playClock.Elapsed.TotalSeconds;
                }
                else
                {
                    _playClockSet = false;
                    _playClock.Stop();
                    position = reported;
                }
                _fallbackActive = false;
            }
            else
            {
                duration = _lyricsDuration;
                DateTime clockNow = DateTime.UtcNow;
                if (!_fallbackActive)
                {
                    _fallbackActive = true;
                    _fallbackAnchorUtc = clockNow;
                    _fallbackPosition = 0;
                    _wasPlaying = playing;
                }
                else
                {
                    if (_wasPlaying) _fallbackPosition += Math.Max(0, (clockNow - _fallbackAnchorUtc).TotalSeconds);
                    _fallbackAnchorUtc = clockNow;
                    _wasPlaying = playing;
                }
                position = _fallbackPosition;
            }
            if (duration <= 0.5) duration = _lyricsDuration;
            position = Math.Max(0, duration > 0 ? Math.Min(duration, position) : position);
            _position = position;
            _duration = duration;
            if (_disposed || !IsVisible) return;
            UpdateLine(position);
            UpdateProgress();
            _smtcLog.Success();
            MaybeRetryLyrics();
        }
        catch (Exception ex)
        {
            // 单次属性 / 时间轴读取失败属良性竞态：不清空 manager，退避 2 秒再试。
            _smtcRetryUtc = DateTime.UtcNow.AddSeconds(2);
            SetStatus("SMTC 读取失败", "");
            _smtcLog.Failure(ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>换歌：立即作废旧代次，清空行与粒子池，然后后台取词。</summary>
    void StartLyricsLoad(string title, string artist)
    {
        string key = (title ?? "") + "\n" + (artist ?? "");
        if (string.Equals(key, _lyricsKey, StringComparison.Ordinal)) return;

        _lyricsKey = key;
        _lyricsGeneration++;
        _lines = new List<LyricLine>();
        _lyricsDuration = 0;
        _loadAttempts = 0;
        _failedKey = "";
        _loadRetryUtc = DateTime.MinValue;
        _particle.Reset();
        _lineIndex = -2;
        _current.Visibility = Visibility.Visible;
        if (string.IsNullOrWhiteSpace(title)) return;

        _ = LoadLyricsAsync(key, title, artist, _lyricsGeneration);
    }

    void MaybeRetryLyrics()
    {
        if (_failedKey.Length == 0 || _loadAttempts >= 3 || DateTime.UtcNow < _loadRetryUtc) return;

        _failedKey = "";
        _ = LoadLyricsAsync(_lyricsKey, _titleText, _artistText, ++_lyricsGeneration);
    }

    bool Stale(int generation) => _disposed || generation != _lyricsGeneration;

    async Task LoadLyricsAsync(string key, string title, string artist, int generation)
    {
        try
        {
            string source = (_extras.Source ?? "Auto").Trim();
            string path = (_extras.LrcPath ?? "").Trim();
            if ((source == "Auto" || source == "Local") && path.Length > 0)
            {
                if (System.IO.File.Exists(path))
                {
                    // P0-7：先 BOM，再严格 UTF-8，最后回退 GB18030（中文歌词站常见）。
                    string text = await LrcFile.ReadAsync(path);
                    if (Stale(generation)) return;

                    List<LyricLine> parsed = LrcParser.Parse(text, out _);
                    if (parsed.Count > 0)
                    {
                        ApplyLines(parsed, parsed[parsed.Count - 1].Time + 4, "本地 LRC");
                        return;
                    }
                    SetStatus("本地 LRC 无时间轴", "");
                }
                else if (source == "Local")
                {
                    SetStatus("未找到本地 LRC", "");
                    return;
                }
            }

            if (source == "Local")
            {
                if (path.Length == 0) SetStatus("未配置本地歌词", "");
                return;
            }

            string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title)
                       + "&artist_name=" + Uri.EscapeDataString(artist ?? "");
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(8));
            using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (Stale(generation)) return;

            int status = (int)response.StatusCode;
            if (status == 404)
            {
                // P1-1：精确匹配 404 时退回 /api/search，兼容 feat. / live / 艺人写法差异。
                if (await TrySearchAsync(title, artist, generation, cts.Token)) return;
                _loadAttempts = 0;
                _failedKey = "";
                SetStatus("LRCLIB 无歌词", "");
                return;
            }
            if (status == 429)
            {
                TimeSpan wait = RetryAfter(response, TimeSpan.FromSeconds(10));
                ScheduleRetry(key, wait);
                SetStatus("请求过于频繁，稍后重试", "");
                return;
            }
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"LRCLIB HTTP {status}");

            string json = await response.Content.ReadAsStringAsync(cts.Token);
            if (Stale(generation)) return;

            using JsonDocument doc = JsonDocument.Parse(json);
            ApplyLrclib(doc.RootElement, "LRCLIB");
        }
        catch (OperationCanceledException)
        {
            if (Stale(generation)) return;
            ScheduleRetry(key, TimeSpan.FromSeconds(10));
            SetStatus("歌词获取超时", "");
            Log.Warn("歌词卡获取歌词超时（8 秒）");
        }
        catch (Exception ex)
        {
            if (Stale(generation)) return;
            ScheduleRetry(key, TimeSpan.FromSeconds(10));
            SetStatus("歌词获取失败", "");
            Log.Warn($"歌词卡获取歌词失败: {ex.Message}");
        }
    }

    async Task<bool> TrySearchAsync(string title, string artist, int generation, CancellationToken token)
    {
        string url = "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title)
                   + "&artist_name=" + Uri.EscapeDataString(artist ?? "");
        using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        if (Stale(generation)) return true;
        if (!response.IsSuccessStatusCode) return false;

        string json = await response.Content.ReadAsStringAsync(token);
        if (Stale(generation)) return true;

        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return false;

        // 先找带时间轴的条目，再退到纯文本 / 纯音乐；第一个可用结果即可，
        // 不再做时长打分（歌词行本身会按播放位置自然对齐）。
        JsonElement[] items = doc.RootElement.EnumerateArray().ToArray();
        foreach (JsonElement item in items)
        {
            if (HasNonEmptyString(item, "syncedLyrics")) { ApplyLrclib(item, "LRCLIB 搜索"); return true; }
        }
        foreach (JsonElement item in items)
        {
            if (HasNonEmptyString(item, "plainLyrics")
                || (item.TryGetProperty("instrumental", out JsonElement inst) && inst.ValueKind == JsonValueKind.True))
            {
                ApplyLrclib(item, "LRCLIB 搜索");
                return true;
            }
        }
        return false;
    }

    static bool HasNonEmptyString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(value.GetString());

    void ApplyLrclib(JsonElement root, string label)
    {
        // P1-9：纯音乐明确标注，不落到“暂无歌词”，也不跑进度。
        if (root.TryGetProperty("instrumental", out JsonElement instrumental)
            && instrumental.ValueKind == JsonValueKind.True)
        {
            ApplyLines(new List<LyricLine> { new() { Time = 0, Text = "♪ 纯音乐" } }, 0, label + " 纯音乐");
            return;
        }

        double lrclibDuration = 0;
        if (root.TryGetProperty("duration", out JsonElement dur)
            && dur.ValueKind == JsonValueKind.Number) lrclibDuration = dur.GetDouble();

        if (root.TryGetProperty("syncedLyrics", out JsonElement sync)
            && sync.ValueKind == JsonValueKind.String)
        {
            List<LyricLine> lines = LrcParser.Parse(sync.GetString(), out string warning);
            double duration = lrclibDuration > 0 ? lrclibDuration
                : (lines.Count > 0 ? lines[lines.Count - 1].Time + 4 : 0);
            if (lines.Count == 0)
            {
                SetStatus(warning ?? "歌词为空", "");
                return;
            }
            // LRCLIB 的中文歌词常是繁体：远端结果统一转简体，本地 LRC 不动。
            foreach (LyricLine line in lines) line.Text = ChineseText.ToSimplified(line.Text);
            ApplyLines(lines, duration, label);
            return;
        }

        if (root.TryGetProperty("plainLyrics", out JsonElement plain)
            && plain.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(plain.GetString()))
        {
            string[] rows = plain.GetString().Replace("\r\n", "\n").Split('\n');
            if (_extras.EstimatePlainLines)
            {
                // P1-5：假同步必须显式开启；默认只静态显示，避免长短句明显错位。
                var estimated = new List<LyricLine>();
                foreach (string row in rows)
                {
                    if (string.IsNullOrWhiteSpace(row)) continue;
                    estimated.Add(new LyricLine
                    {
                        Time = estimated.Count * 4.0,
                        Text = ChineseText.ToSimplified(row.Trim())
                    });
                }
                ApplyLines(estimated, Math.Max(lrclibDuration, estimated.Count * 4.0),
                           label + " 无时间轴 · 按 4 秒估算");
            }
            else
            {
                var staticLines = new List<LyricLine>();
                foreach (string row in rows)
                {
                    if (string.IsNullOrWhiteSpace(row)) continue;
                    staticLines.Add(new LyricLine { Time = 0, Text = ChineseText.ToSimplified(row.Trim()) });
                    if (staticLines.Count >= 4) break;
                }
                ApplyLines(staticLines, 0, label + " 无时间轴 · 静态显示");
            }
            return;
        }

        SetStatus(label + " 无歌词", "");
    }

    void ApplyLines(List<LyricLine> lines, double duration, string status)
    {
        _loadAttempts = 0;
        _failedKey = "";
        _lines = lines;
        _lyricsDuration = duration;
        _lineIndex = -2;
        _particle.Reset();
        _current.Visibility = Visibility.Visible;
        SetStatus(status, "");
    }

    void ScheduleRetry(string key, TimeSpan suggested)
    {
        _loadAttempts++;
        _failedKey = key;
        double seconds = _loadAttempts <= 1
            ? Math.Max(5, suggested.TotalSeconds)
            : _loadAttempts == 2 ? 15 : 60;
        _loadRetryUtc = DateTime.UtcNow.AddSeconds(seconds);
    }

    static TimeSpan RetryAfter(HttpResponseMessage response, TimeSpan fallback)
    {
        var header = response.Headers.RetryAfter;
        if (header is null) return fallback;
        if (header.Delta.HasValue && header.Delta.Value > TimeSpan.Zero) return header.Delta.Value;
        if (header.Date.HasValue)
        {
            TimeSpan delta = header.Date.Value - DateTimeOffset.UtcNow;
            if (delta > TimeSpan.Zero) return delta;
        }
        return fallback;
    }

    void UpdateLine(double position)
    {
        if (_lines.Count == 0)
        {
            SetCurrentLine("暂无歌词", -1);
            _next.Text = "";
            return;
        }

        double adjusted = position + _extras.OffsetMs / 1000.0;
        int index = -1;
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i].Time <= adjusted + 0.15) index = i;
            else break;
        }

        string text = index < 0 ? "♪" : _lines[index].Text;
        SetCurrentLine(text, index);
        _next.Text = index + 1 < _lines.Count ? _lines[index + 1].Text : "";
        _next.Opacity = 0.55;
    }

    /// <summary>
    /// 换行统一入口：只在歌词真的换了才触发粒子。
    /// 先让粒子层采样并起播，再隐藏文字——顺序反了会闪一帧“只有粒子没有字”。
    /// </summary>
    void SetCurrentLine(string text, int index)
    {
        if (index == _lineIndex && string.Equals(_current.Text, text, StringComparison.Ordinal)) return;
        _lineIndex = index;
        _current.Text = text;
        _current.Opacity = 1.0;

        if (index < 0)
        {
            // 前奏 / 间奏的占位符不参与聚字：清空粒子池，新歌第一句从静态开始。
            _particle.Stop();
            _particle.Reset();
            _current.Visibility = Visibility.Visible;
            return;
        }

        if (!_particleEnabled || string.IsNullOrWhiteSpace(text))
        {
            _particle.Stop();
            _current.Visibility = Visibility.Visible;
            return;
        }

        ParticlePlayResult result = _particle.Play(text, _particleColor);
        if (result == ParticlePlayResult.Animated)
        {
            _current.Visibility = Visibility.Hidden;
            return;
        }

        // 首池（Primed）或采样不可用：文字照常显示，下一句再聚。
        _current.Visibility = Visibility.Visible;
    }

    void OnParticleSettled()
    {
        if (_disposed) return;
        _current.Visibility = Visibility.Visible;
    }

    void UpdateProgress()
    {
        double ratio = _duration > 0 ? Math.Max(0, Math.Min(1, _position / _duration)) : 0;
        _progressBar.Value = ratio;
        _time.Text = CardFormat.Clock(_position) + " / " + CardFormat.Clock(_duration);
    }

    /// <summary>P0-9：宿主注入的 M6 面包屑与系统页脚；标题只放歌曲，页脚单独一行。</summary>
    public void SetMeta(string code, string footer)
    {
        _metaCode = code ?? "";
        if (_metaFooter is not null)
        {
            _metaFooter.Text = footer ?? "";
            _metaFooter.Visibility = string.IsNullOrWhiteSpace(_metaFooter.Text)
                ? Visibility.Collapsed : Visibility.Visible;
        }
        SetHeader(_titleText, _artistText);
    }

    void SetHeader(string title, string artist) =>
        _title.Text = _metaCode + (string.IsNullOrWhiteSpace(title)
            ? "歌词 · 未知曲目"
            : $"♪ {title}" + (string.IsNullOrWhiteSpace(artist) ? "" : $" — {artist}"));

    void SetStatus(string status, string title)
    {
        if (_status is not null) _status.Text = status ?? "";
        if (!string.IsNullOrWhiteSpace(title) && _title is not null) _title.Text = title;
    }

    static HttpClient CreateHttp()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        Version version = typeof(LyricsCard).Assembly.GetName().Version;
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MirrorpondHUD/{version?.ToString(3) ?? "2.48"} (lyrics card)");
        return client;
    }
}
