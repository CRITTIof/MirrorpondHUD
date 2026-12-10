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

    /// <summary>
    /// E4：远端歌词（LRCLIB / B 站字幕）是否繁转简。默认开启保持原有观感；
    /// 本地 LRC 是用户自己选的文件，无论开关都不转换。
    /// </summary>
    public bool SimplifyRemoteLyrics = true;

    /// <summary>B 站：手动 BV 号或完整视频 URL；空 = 不启用 B 站链路（自动匹配另开）。</summary>
    public string BiliBv = "";

    /// <summary>B 站可选 SESSDATA，必须是 SecretStore（DPAPI）加密后的串；明文一律丢弃。</summary>
    public string BiliSessData = "";

    /// <summary>B 站：按标题 + UP 主 + 时长自动匹配；默认关闭，30s 限流。</summary>
    public bool BiliAutoMatch;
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
    // 卡片保持鼠标穿透：宿主只能整窗切换 Interactive（WS_EX_TRANSPARENT + ContentHitTestVisible），
    // 无法只让某个按钮接收点击；把播放/暂停放在设置里，避免整卡挡住桌面点击与拖拽。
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
        extras.BiliBv = (extras.BiliBv ?? "").Trim();
        if (!string.IsNullOrEmpty(extras.BiliSessData) && !SecretStore.IsProtected(extras.BiliSessData))
        {
            // 明文的 SESSDATA 绝不落盘：旧配置 / 手改 JSON 一律按“未设置”处理并留日志。
            Log.Warn("歌词卡 B 站 SESSDATA 不是加密存储，已丢弃（请在设置里重新输入）");
            extras.BiliSessData = "";
        }
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        LyricsExtras extras = config.ExtrasAs<LyricsExtras>(SettingsKey);
        var form = new CardSettingsForm();
        double corner = Math.Max(0, settings?.Overlay?.CornerRadius ?? 10);

        form.AddDescription("跟随系统正在播放的歌曲显示歌词。默认自动：先用本地歌词，没有就联网查找。");

        var retry = new CardButton("重新获取当前歌词");
        retry.ApplyStyle(settings?.Style, corner);
        form.AddRow("手动重试", retry, "使用已保存的来源设置；换歌时不会沿用上一首歌词。");
        TextBlock retryState = form.AddDescription("");
        retry.Click += (sender, e) => retryState.Text = CardSourceState.RequestRetry(config?.Id)
            ? "已请求重新获取歌词，请查看卡片状态。" : "展示卡当前未运行或正在刷新，请显示卡片后稍候再试。";

        // ---------- 来源 ----------
        CardSelect source = form.AddSelect("歌词来源", SourceLabels, SourceLabel(extras.Source));

        // ---------- 本地 LRC ----------
        var lrc = new TextBox { Text = extras.LrcPath ?? "", MinHeight = 30 };
        var browse = new Button
        {
            Content = "选择…",
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(9, 2, 9, 2)
        };
        browse.Click += (s, e) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择 LRC 文件",
                Filter = "歌词文件 (*.lrc)|*.lrc|所有文件 (*.*)|*.*"
            };
            if (dialog.ShowDialog() == true) lrc.Text = dialog.FileName;
        };

        var lrcRow = new Grid();
        lrcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lrcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(lrc, 0);
        Grid.SetColumn(browse, 1);
        lrcRow.Children.Add(lrc);
        lrcRow.Children.Add(browse);
        form.AddRow("本地歌词", lrcRow);
        form.AddDescription("支持 .lrc；中文歌词站常见的 GBK 编码会自动识别。");

        // ---------- 偏移 ----------
        var offset = new TextBox
        {
            Text = extras.OffsetMs.ToString(CultureInfo.InvariantCulture),
            Width = 90,
            MinHeight = 30,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        form.AddRow("时间偏移", offset);
        form.AddDescription("歌词比声音快就调大；慢就调小（毫秒）。");

        // ---------- 复选框 ----------
        CardToggle particle = form.AddToggle("换行时粒子聚字", extras.Particle);
        form.AddDescription("只作用于当前歌词，标题与时间不动；开启「减少动效」时不播放。");

        CardToggle estimate = form.AddToggle("无时间轴时按 4 秒滚动", extras.EstimatePlainLines);
        form.AddDescription("关闭时整段歌词静态显示，不做假同步滚动。");

        CardToggle simplify = form.AddToggle("远端歌词转为简体", extras.SimplifyRemoteLyrics);
        form.AddDescription("只处理 LRCLIB 与 B 站字幕；本地 LRC 保持原文。");

        // ---------- B 站（可选） ----------
        form.AddDivider();
        TextBlock biliTitle = form.AddDescription("B 站（可选）");
        biliTitle.FontWeight = FontWeights.SemiBold;

        var bv = new TextBox { Text = extras.BiliBv ?? "", MinHeight = 30 };
        form.AddRow("BV 号 / 链接", bv);
        form.AddDescription("填一次 BV 号可避免自动匹配误判；也可以直接粘贴完整视频链接。");

        CardToggle auto = form.AddToggle("按标题自动匹配 B 站视频", extras.BiliAutoMatch);
        form.AddDescription("按标题 + UP 主 + 时长匹配；30 秒限流，匹配不确定时不会乱用字幕。");

        // SESSDATA：圆角 / 配色 / 焦点态全部走应用级 PasswordBox 隐式样式（Theme.xaml），
        // 这里只设尺寸，避免与全局样式形成第二份输入框实现。
        var sess = new PasswordBox { MinHeight = 30 };

        var sessSave = new Button
        {
            Content = "保存",
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(9, 2, 9, 2)
        };
        var sessClear = new Button
        {
            Content = "清除",
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(9, 2, 9, 2)
        };

        var sessRow = new Grid();
        sessRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sessRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sessRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(sess, 0);
        Grid.SetColumn(sessSave, 1);
        Grid.SetColumn(sessClear, 2);
        sessRow.Children.Add(sess);
        sessRow.Children.Add(sessSave);
        sessRow.Children.Add(sessClear);
        form.AddRow("SESSDATA", sessRow);

        TextBlock sessStatus = form.AddDescription(
            SecretStore.IsProtected(extras.BiliSessData) ? "已保存（本机加密）" : "未设置");
        // 状态文字对齐到输入框列（与旧布局一致），但颜色 / 字号走 CardSettingsForm 的编辑器主题。
        sessStatus.Margin = new Thickness(78, 0, 0, 0);
        form.AddDescription("仅用于 B 站字幕；本机 DPAPI 加密保存，不会写入日志。");

        // ---------- 播放 / 暂停 ----------
        // 卡片默认鼠标穿透，控制放在可交互的设置里，避免“按钮看得见但点不到”。
        var play = new Button { Content = "播放 / 暂停", Padding = new Thickness(9, 2, 9, 2) };
        var playRow = new StackPanel { Orientation = Orientation.Horizontal };
        playRow.Children.Add(play);
        form.AddRow("播放 / 暂停", playRow);
        TextBlock playStatus = form.AddDescription("");
        form.AddDescription("控制当前播放会话；B 站网页不支持上/下一首。");

        void Commit()
        {
            extras.Source = SourceFromLabel(source.SelectedItem);
            extras.LrcPath = (lrc.Text ?? "").Trim();
            extras.OffsetMs = int.TryParse(offset.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ms)
                ? Math.Max(-30000, Math.Min(30000, ms)) : 0;
            extras.Particle = particle.IsChecked == true;
            extras.EstimatePlainLines = estimate.IsChecked == true;
            extras.SimplifyRemoteLyrics = simplify.IsChecked == true;
            extras.BiliBv = (bv.Text ?? "").Trim();
            extras.BiliAutoMatch = auto.IsChecked == true;
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        }

        lrc.TextChanged += (s, e) => Commit();
        offset.TextChanged += (s, e) => Commit();
        bv.TextChanged += (s, e) => Commit();
        particle.Checked += (s, e) => Commit();
        particle.Unchecked += (s, e) => Commit();
        estimate.Checked += (s, e) => Commit();
        estimate.Unchecked += (s, e) => Commit();
        simplify.Checked += (s, e) => Commit();
        simplify.Unchecked += (s, e) => Commit();
        auto.Checked += (s, e) => Commit();
        auto.Unchecked += (s, e) => Commit();
        source.SelectionChanged += item => Commit();

        // SESSDATA 单独走“保存 / 清除”：只在点击保存时加密，不回显、不自动写盘。
        sessSave.Click += (s, e) =>
        {
            string plain = sess.Password ?? "";
            if (plain.Length == 0)
            {
                sessStatus.Text = "请输入 SESSDATA";
                return;
            }
            if (!SecretStore.TryProtect(plain, out string stored))
            {
                sessStatus.Text = "加密失败：" + (string.IsNullOrWhiteSpace(SecretStore.LastError)
                    ? "DPAPI 不可用" : SecretStore.LastError);
                return;
            }

            extras.BiliSessData = stored;
            sess.Password = "";
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
            sessStatus.Text = "已保存（本机加密）";
        };
        sessClear.Click += (s, e) =>
        {
            extras.BiliSessData = "";
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
            sessStatus.Text = "已清除";
        };

        bool playSupported = true;
        play.Click += async (s, e) =>
        {
            if (!playSupported) return;
            play.IsEnabled = false;
            try
            {
                GlobalSystemMediaTransportControlsSessionManager manager =
                    await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                GlobalSystemMediaTransportControlsSession session = manager?.GetCurrentSession();
                if (session is null)
                {
                    playStatus.Text = "未检测到播放会话";
                    return;
                }

                // 先探测能力，不盲目调用；false 是正常分支（源应用没注册该命令）。
                GlobalSystemMediaTransportControlsSessionPlaybackControls controls =
                    session.GetPlaybackInfo()?.Controls;
                if (controls is null || (!controls.IsPlayEnabled && !controls.IsPauseEnabled))
                {
                    playSupported = false;
                    playStatus.Text = "当前会话不支持控制";
                    return;
                }

                bool ok = await session.TryTogglePlayPauseAsync();
                playStatus.Text = ok ? "已发送播放 / 暂停" : "当前会话不支持控制";
                if (!ok) playSupported = false;
            }
            catch (Exception ex)
            {
                playSupported = false;
                playStatus.Text = "控制失败：" + ex.Message;
                Log.Warn("歌词卡播放控制失败: " + ex.Message);
            }
            finally
            {
                play.IsEnabled = playSupported;
            }
        };

        // 根必须是 CardSettingsForm：设置页主题切换时统一走 ICardFormControl.ApplyStyle。
        form.ApplyStyle(settings?.Style, corner);
        return form;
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

        string bv = (extras.BiliBv ?? "").Trim();
        if (bv.Length > 0
            && BilibiliClient.ParseBvid(bv) is null
            && !BilibiliClient.LooksLikeB23Link(bv))
            return "B 站 BV 号无法识别：请填写 BV 号或完整视频链接";
        if (!string.IsNullOrEmpty(extras.BiliSessData) && !SecretStore.IsProtected(extras.BiliSessData))
            return "B 站 SESSDATA 未加密保存，请重新输入";
        return null;
    }

    public string Summary(CardSettings config)
    {
        LyricsExtras extras = config is null ? new LyricsExtras() : config.ExtrasAs<LyricsExtras>(SettingsKey);
        string baseText = extras.Source == "Local" ? "本地 LRC" : extras.Source == "Lrclib" ? "LRCLIB" : "自动 · SMTC";
        string bv = (extras.BiliBv ?? "").Trim();
        if (bv.Length > 0)
        {
            string parsed = BilibiliClient.ParseBvid(bv);
            return baseText + " · B 站 " + (parsed ?? "链接");
        }
        return extras.BiliAutoMatch ? baseText + " · B 站自动匹配" : baseText;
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
        // E4：开关关闭时必须原样返回，不能只测转换表却漏掉开关分支。
        const string traditional = "載著我飛呀飛呀飛 越過了意義";
        const string simplified = "载着我飞呀飞呀飞 越过了意义";
        bool scriptOk = ChineseText.ToSimplified(traditional) == simplified
                        && ChineseText.ToSimplifiedIf(true, traditional) == simplified
                        && ChineseText.ToSimplifiedIf(false, traditional) == traditional;

        // C19：SMTC 里的网页地址不能显示成歌名/状态，正常歌名（含 AC/DC）不能误杀。
        bool captionOk = MediaCaption.CleanHeader("index.html#?lang=zh-cn&app_code=GzD1") == ""
                         && MediaCaption.CleanHeader("AC/DC") == "AC/DC"
                         && MediaCaption.SanitizeStatus("读取失败 index.html#?lang=zh-cn") == "读取失败";
        // E4：新字段必须有默认值；旧 settings.json 缺键时靠初始化器保持“默认开启”。
        bool simplifyDefault = new LyricsExtras().SimplifyRemoteLyrics;

        // 2.49.x：B 站 view/player/字幕/搜索全部用内嵌 JSON 断言，不依赖网络。
        string biliError = BilibiliClient.RunSelfTest();

        if (!parserOk || gbk != "中文" || !scriptOk || !captionOk || !simplifyDefault)
            return "LRC 解析器细节、GB18030 回退、繁转简开关、C19 文案清洗或默认值失败";
        return biliError is null ? null : "B 站解析 / 匹配自检失败：" + biliError;
    }

    static string NormalizeSource(string value) =>
        string.Equals(value, "Local", StringComparison.OrdinalIgnoreCase) ? "Local"
        : string.Equals(value, "Lrclib", StringComparison.OrdinalIgnoreCase) ? "Lrclib"
        : "Auto";

    static readonly string[] SourceLabels = { "自动（推荐）", "只用本地歌词", "只从网络获取" };

    static string SourceLabel(string source)
    {
        string normalized = NormalizeSource(source);
        return normalized == "Local" ? SourceLabels[1] : normalized == "Lrclib" ? SourceLabels[2] : SourceLabels[0];
    }

    static string SourceFromLabel(string label) =>
        string.Equals(label, SourceLabels[1], StringComparison.Ordinal) ? "Local"
        : string.Equals(label, SourceLabels[2], StringComparison.Ordinal) ? "Lrclib"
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
    readonly CardSourceState _sourceState = new();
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

    // 2.49.x B 站链路：手动 BV 优先；自动匹配默认关闭（30s 限流 + LRU 缓存）。
    readonly bool _biliEnabled;
    readonly string _biliManualInput;
    readonly bool _biliAutoMatch;
    readonly string _sessData;
    bool _biliPending;
    DateTime _biliDueUtc = DateTime.MinValue;
    DateTime _lastAutoMatchUtc = DateTime.MinValue;
    string _pendingTitle = "";
    string _pendingArtist = "";
    string _biliHint = "";
    double _lastBiliDuration = -1;
    DateTime _captionCleanLogUtc = DateTime.MinValue;

    public LyricsView(Settings settings, CardSettings config)
    {
        _settings = settings ?? new Settings();
        _config = config;
        _style = _settings.Style ?? new StyleSettings();
        _extras = config is null ? new LyricsExtras() : config.ExtrasAs<LyricsExtras>(LyricsCard.SettingsKey);
        _particleEnabled = _extras.Particle && _settings.Behavior is not null && !_settings.Behavior.ReduceMotion;
        _particleColor = CardPalette.TryColor(_style.Foreground, Colors.White);

        _biliManualInput = (_extras.BiliBv ?? "").Trim();
        _biliAutoMatch = _extras.BiliAutoMatch;
        _biliEnabled = _biliManualInput.Length > 0 || _biliAutoMatch;
        // SESSDATA 只在内存里短暂存在；磁盘上是 DPAPI 串，解密失败按未登录处理。
        _sessData = DecryptSessData(_extras.BiliSessData);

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
        _status.Text = "等待 · 播放会话";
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
        _sourceState.RegisterRetry(config?.Id, RetryCurrentLyrics);
        Loaded += (s, e) =>
        {
            // P2-8：隐藏不释放、释放即重建；重新上树时恢复可运行状态。
            _disposed = false;
            _timer.Start();
            if (_lines.Count == 0 && _titleText.Length > 0) RetryCurrentLyrics();
        };
        Unloaded += (s, e) =>
        {
            CancelLyricsLoad();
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
            if (_lines.Count == 0 && _titleText.Length > 0) RetryCurrentLyrics();
            return;
        }

        CancelLyricsLoad();
        _timer.Stop();
        _particle.Stop();
        _current.Visibility = Visibility.Visible;
    }

    void CancelLyricsLoad()
    {
        _lyricsGeneration++;
        // 旧代返回会被丢弃，必须同时结束忙态；已有歌词仍然可用，不必强制重新请求。
        if (_sourceState.CancelLoading())
            _status.Text = _sourceState.Describe(DateTime.UtcNow, TimeSpan.FromDays(1));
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
                // C19：先把网页 URL / 查询串挡在入口，既不显示成歌名，也不拿去搜歌词。
                string rawTitle = props?.Title ?? "";
                string rawArtist = props?.Artist ?? "";
                string title = MediaCaption.CleanHeader(rawTitle);
                string artist = MediaCaption.CleanHeader(rawArtist);
                if (title.Length == 0 && rawTitle.Trim().Length > 0) NoteCaptionCleaned("媒体标题");
                if (artist.Length == 0 && rawArtist.Trim().Length > 0) NoteCaptionCleaned("歌手名");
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
                    // P0-3：取词不阻塞时钟；B 站链路要先等标题/时长稳定 1.2s 再解析，避免误匹配。
                    ScheduleLyricsLoad(title, artist);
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

            // B 站链路防抖：标题 / 时长稳定 1.2s 后再解析，避免滚动标题或临时属性触发误匹配。
            if (_biliEnabled)
            {
                // 时长是自动匹配的第二硬信号：首次拿到时长（或标题不变但时长换了）且还没歌词时补一次解析。
                if (_lines.Count == 0 && !_biliPending
                    && Math.Abs(duration - _lastBiliDuration) > 2.0)
                {
                    _lastBiliDuration = duration;
                    ScheduleLyricsLoad(_titleText, _artistText);
                }
                else if (_lines.Count > 0)
                {
                    _lastBiliDuration = duration;
                }
            }

            if (_biliPending && DateTime.UtcNow >= _biliDueUtc)
            {
                _biliPending = false;
                StartLyricsLoad(_pendingTitle, _pendingArtist);
            }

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
        _sourceState.Clear();
        _lyricsDuration = 0;
        _loadAttempts = 0;
        _failedKey = "";
        _loadRetryUtc = DateTime.MinValue;
        _particle.Reset();
        _lineIndex = -2;
        _current.Visibility = Visibility.Visible;
        _biliHint = "";
        if (string.IsNullOrWhiteSpace(title))
        {
            // C19：标题被清洗成空（网页 URL 冒充歌名）时给一句可读提示，不沿用上一首的状态。
            SetStatus("无法识别歌曲信息", "");
            return;
        }

        _ = LoadLyricsAsync(key, title, artist, _lyricsGeneration);
    }

    bool RetryCurrentLyrics()
    {
        if (_disposed || !IsVisible) return false;
        _smtcRetryUtc = DateTime.MinValue;
        _nextPropertiesUtc = DateTime.MinValue;
        _loadAttempts = 0;
        _failedKey = "";
        if (!string.IsNullOrWhiteSpace(_titleText))
            _ = LoadLyricsAsync(_lyricsKey, _titleText, _artistText, ++_lyricsGeneration);
        else Tick();
        return true;
    }

    void MaybeRetryLyrics()
    {
        if (_failedKey.Length == 0 || _loadAttempts >= 3 || DateTime.UtcNow < _loadRetryUtc) return;

        _failedKey = "";
        _ = LoadLyricsAsync(_lyricsKey, _titleText, _artistText, ++_lyricsGeneration);
    }

    enum BiliLoadOutcome
    {
        /// <summary>已有结论（歌词 / 明确失败原因），不再走 LRCLIB。</summary>
        Handled,
        /// <summary>没有结论（例如自动匹配没找到），继续按 SMTC 标题走 LRCLIB。</summary>
        Continue
    }

    bool Stale(int generation) => _disposed || generation != _lyricsGeneration;

    /// <summary>SESSDATA 只在内存里解密一次；失败按未登录处理，绝不记录明文。</summary>
    static string DecryptSessData(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!SecretStore.IsProtected(stored))
        {
            Log.Warn("歌词卡 B 站 SESSDATA 未加密，已忽略");
            return "";
        }
        if (SecretStore.TryUnprotect(stored, out string plain)) return plain;

        Log.Warn("歌词卡 B 站 SESSDATA 解密失败，按未登录处理" +
                 (string.IsNullOrWhiteSpace(SecretStore.LastError) ? "" : ": " + SecretStore.LastError));
        return "";
    }

    /// <summary>
    /// 标题 / UP 主变化后的取词入口：B 站链路要等 1.2s（防抖）再解析，
    /// 避免浏览器滚动标题 / 临时属性把自动匹配带偏；未启用 B 站时保持原有即时行为。
    /// </summary>
    void ScheduleLyricsLoad(string title, string artist)
    {
        _pendingTitle = title ?? "";
        _pendingArtist = artist ?? "";

        if (!_biliEnabled || string.IsNullOrWhiteSpace(_pendingTitle))
        {
            _biliPending = false;
            StartLyricsLoad(title, artist);
            return;
        }

        _biliPending = true;
        _biliDueUtc = DateTime.UtcNow.AddSeconds(1.2);
        SetStatus("正在识别 B 站视频…", "");
    }

    /// <summary>
    /// B 站主链路：手动 BV（或 b23 短链）优先；否则按标题自动匹配。
    /// 有登录态且字幕可下载 → 字幕；否则 BGM 曲名 → LRCLIB；最后给出真实失败原因。
    /// </summary>
    async Task<BiliLoadOutcome> TryLoadBilibiliAsync(string title, string artist, double duration, int generation)
    {
        bool manual = _biliManualInput.Length > 0;
        string bvid = null;

        if (manual)
        {
            bvid = BilibiliClient.ParseBvid(_biliManualInput);
            // W6-01：这里原来也是整串 IndexOf("b23.tv")，同样会被子域名伪装骗过；
            // 统一改用 BilibiliClient 的 host 判定，避免两处各写一份不安全的拷贝。
            bool looksShortLink = BilibiliClient.LooksLikeB23Link(_biliManualInput);
            if (bvid is null && looksShortLink)
            {
                SetStatus("正在解析 B 站短链接…", "");
                bvid = await BilibiliClient.ResolveBvidAsync(_biliManualInput, _sessData, CancellationToken.None);
                if (Stale(generation)) return BiliLoadOutcome.Handled;
            }
            if (bvid is null)
            {
                SetStatus(looksShortLink
                    ? "短链接解析失败，请直接填 BV 号"
                    : "BV 号无法识别，请粘贴完整视频链接", "");
                return BiliLoadOutcome.Handled;
            }
        }
        else
        {
            if (!_biliAutoMatch) return BiliLoadOutcome.Continue;

            bvid = await MatchBilibiliAsync(title, artist, duration, generation);
            if (Stale(generation)) return BiliLoadOutcome.Handled;
            if (bvid is null) return BiliLoadOutcome.Continue;
        }

        BiliResult<BiliViewData> view = await BilibiliClient.GetViewAsync(bvid, _sessData, CancellationToken.None);
        if (Stale(generation)) return BiliLoadOutcome.Handled;
        if (!view.Ok)
        {
            SetStatus(view.Error, "");
            return manual ? BiliLoadOutcome.Handled : BiliLoadOutcome.Continue;
        }

        BiliViewData data = view.Data;

        long cid = BilibiliClient.SelectCid(data, title, duration);
        if (cid <= 0)
        {
            SetStatus("找不到可用的视频分 P", "");
            return BiliLoadOutcome.Handled;
        }

        BiliResult<BiliPlayerData> player = await BilibiliClient.GetPlayerAsync(bvid, cid, _sessData, CancellationToken.None);
        if (Stale(generation)) return BiliLoadOutcome.Handled;
        if (!player.Ok)
        {
            SetStatus(player.Error, "");
            return manual ? BiliLoadOutcome.Handled : BiliLoadOutcome.Continue;
        }

        BiliPlayerData play = player.Data;

        // 1) 有登录态 + 有 subtitle_url → 下字幕。
        BiliSubtitleTrack track = null;
        bool downloadFailed = false;
        foreach (BiliSubtitleTrack item in play.Subtitles)
        {
            if (string.IsNullOrEmpty(item.Url)) continue;
            if (track is null) track = item;
            if (string.Equals(item.Lan, "zh-CN", StringComparison.OrdinalIgnoreCase)) { track = item; break; }
        }

        if (track is not null && _sessData.Length > 0)
        {
            BiliResult<List<LyricLine>> subtitle =
                await BilibiliClient.GetSubtitleAsync(track.Url, _sessData, CancellationToken.None);
            if (Stale(generation)) return BiliLoadOutcome.Handled;

            if (subtitle.Ok && subtitle.Data.Count > 0)
            {
                // E4：B 站字幕同样属于远端结果，跟随卡片开关；关闭时保留字幕原文。
                if (_extras.SimplifyRemoteLyrics)
                {
                    foreach (LyricLine line in subtitle.Data) line.Text = ChineseText.ToSimplified(line.Text);
                }
                double subtitleDuration = data.Duration > 0
                    ? data.Duration
                    : subtitle.Data[^1].Time + 4;
                string lan = string.IsNullOrWhiteSpace(track.LanDoc) ? "字幕" : track.LanDoc;
                ApplyLines(subtitle.Data, subtitleDuration, "B 站字幕 · " + lan);
                return BiliLoadOutcome.Handled;
            }
            // 下载失败不当作“没有字幕”：继续尝试 BGM，并把原因留给最终状态行。
            downloadFailed = true;
            Log.Warn("歌词卡 B 站字幕下载失败: " + subtitle.Error);
        }

        // 2) 匿名就能拿到的 BGM 曲名 → LRCLIB。
        string bgm = BilibiliClient.CleanMusicTitle(play.BgmTitle);
        if (bgm.Length > 0)
        {
            bool applied = await TryBgmLyricsAsync(bgm, generation);
            if (Stale(generation)) return BiliLoadOutcome.Handled;
            if (applied) return BiliLoadOutcome.Handled;
        }

        // 3) 明确失败原因：不静默、不伪造“已获取字幕”。
        if (play.NeedLoginSubtitle)
        {
            SetStatus(data.SubtitleCount > 0
                ? $"这个视频有 {data.SubtitleCount} 条字幕，登录后可自动加载"
                : "B 站字幕需要登录，可在设置里粘贴 SESSDATA", "");
        }
        else if (downloadFailed)
        {
            SetStatus("B 站字幕下载失败，检查登录态", "");
        }
        else if (data.SubtitleCount == 0 && play.Subtitles.Count == 0)
        {
            SetStatus(bgm.Length > 0 ? "无字幕，BGM 歌词也没找到" : "这个视频没有字幕", "");
        }
        else
        {
            SetStatus("B 站字幕暂不可用", "");
        }

        return BiliLoadOutcome.Handled;
    }

    /// <summary>自动匹配：LRU 缓存优先、30s 限流；失败只返回 null，由上层回退 LRCLIB。</summary>
    async Task<string> MatchBilibiliAsync(string title, string artist, double duration, int generation)
    {
        string key = BilibiliClient.CacheKey(title, artist, duration);
        if (BilibiliClient.TryGetCachedMatch(key, out string cached)) return cached;

        if ((DateTime.UtcNow - _lastAutoMatchUtc).TotalSeconds < 30)
        {
            _biliHint = "B 站自动匹配限流";
            SetStatus("B 站自动匹配限流中，30 秒后重试", "");
            return null;
        }

        _lastAutoMatchUtc = DateTime.UtcNow;
        BiliResult<List<BiliCandidate>> search =
            await BilibiliClient.SearchAsync(title, _sessData, CancellationToken.None);
        if (Stale(generation)) return null;

        if (!search.Ok)
        {
            _biliHint = search.Error;
            SetStatus(search.Error, "");
            return null;
        }

        BiliCandidate best = BilibiliClient.PickBestMatch(search.Data, title, artist, duration);
        if (best is null)
        {
            _biliHint = "未能确认 B 站视频";
            SetStatus("未能确认正在播放的视频，可在设置里填 BV 号", "");
            return null;
        }

        BilibiliClient.CacheMatch(key, best.Bvid);
        return best.Bvid;
    }

    /// <summary>BGM 曲名走现有 LRCLIB 链路；失败不改写最终状态，由调用方给组合文案。</summary>
    async Task<bool> TryBgmLyricsAsync(string musicTitle, int generation)
    {
        try
        {
            string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(musicTitle)
                       + "&artist_name=";
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (Stale(generation)) return false;
            if ((int)response.StatusCode == 404) return await TryBgmLyricsSearchAsync(musicTitle, generation);
            if (!response.IsSuccessStatusCode) return false;

            string json = await response.Content.ReadAsStringAsync(cts.Token);
            if (Stale(generation)) return false;

            using JsonDocument doc = JsonDocument.Parse(json);
            ApplyLrclib(doc.RootElement, "BGM 歌词");
            return _lines.Count > 0;
        }
        catch (OperationCanceledException)
        {
            if (!Stale(generation)) Log.Warn("歌词卡获取 BGM 歌词超时（8 秒）");
            return false;
        }
        catch (Exception ex)
        {
            if (!Stale(generation)) Log.Warn("歌词卡获取 BGM 歌词失败: " + ex.Message);
            return false;
        }
    }

    /// <summary>BGM 精确 /get 没有时退回 /api/search（曲名常带版本后缀，精确命中率低）。</summary>
    async Task<bool> TryBgmLyricsSearchAsync(string musicTitle, int generation)
    {
        try
        {
            string url = "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(musicTitle);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (Stale(generation)) return false;
            if (!response.IsSuccessStatusCode) return false;

            string json = await response.Content.ReadAsStringAsync(cts.Token);
            if (Stale(generation)) return false;

            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return false;

            JsonElement[] items = doc.RootElement.EnumerateArray().ToArray();
            foreach (JsonElement item in items)
            {
                if (HasNonEmptyString(item, "syncedLyrics"))
                {
                    ApplyLrclib(item, "BGM 歌词");
                    return _lines.Count > 0;
                }
            }
            foreach (JsonElement item in items)
            {
                if (HasNonEmptyString(item, "plainLyrics")
                    || (item.TryGetProperty("instrumental", out JsonElement instrumental)
                        && instrumental.ValueKind == JsonValueKind.True))
                {
                    ApplyLrclib(item, "BGM 歌词");
                    return _lines.Count > 0;
                }
            }
            return false;
        }
        catch (Exception ex)
        {
            if (!Stale(generation)) Log.Warn("歌词卡搜索 BGM 歌词失败: " + ex.Message);
            return false;
        }
    }

    async Task LoadLyricsAsync(string key, string title, string artist, int generation)
    {
        _sourceState.Begin();
        _status.Text = _sourceState.Describe(DateTime.UtcNow, TimeSpan.FromDays(1));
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

            // B 站优先于 LRCLIB：手动 BV / 自动匹配命中后能拿到字幕或 BGM 曲名；
            // 用户显式选「只从网络获取」时仍尊重 LRCLIB，不抢这条路径。
            if (_biliEnabled && !string.Equals(source, "Lrclib", StringComparison.OrdinalIgnoreCase))
            {
                BiliLoadOutcome outcome = await TryLoadBilibiliAsync(title, artist, _duration, generation);
                if (Stale(generation)) return;
                if (outcome == BiliLoadOutcome.Handled) return;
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
                SetStatus(WithBiliHint("未找到歌词 · 可尝试手动搜索"), "");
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
            SetStatus(WithBiliHint("歌词获取超时"), "");
            Log.Warn("歌词卡获取歌词超时（8 秒）");
        }
        catch (Exception ex)
        {
            if (Stale(generation)) return;
            ScheduleRetry(key, TimeSpan.FromSeconds(10));
            SetStatus(WithBiliHint("歌词获取失败"), "");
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
            // LRCLIB 的中文歌词常是繁体：远端结果统一转简体，本地 LRC 不动；E4 开关关闭时保留原文。
            if (_extras.SimplifyRemoteLyrics)
            {
                foreach (LyricLine line in lines) line.Text = ChineseText.ToSimplified(line.Text);
            }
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
                        Text = ChineseText.ToSimplifiedIf(_extras.SimplifyRemoteLyrics, row.Trim())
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
                    staticLines.Add(new LyricLine
                    {
                        Time = 0,
                        Text = ChineseText.ToSimplifiedIf(_extras.SimplifyRemoteLyrics, row.Trim())
                    });
                    if (staticLines.Count >= 4) break;
                }
                ApplyLines(staticLines, 0, label + " 无时间轴 · 静态显示");
            }
            return;
        }

        SetStatus(WithBiliHint("未找到歌词 · 可尝试手动搜索"), "");
    }

    /// <summary>B 站链路失败过（限流 / 未确认）时，把原因保留到 LRCLIB 的最终状态里。</summary>
    string WithBiliHint(string message) =>
        _biliHint.Length == 0 ? message : _biliHint + " · " + message;

    void ApplyLines(List<LyricLine> lines, double duration, string status)
    {
        _loadAttempts = 0;
        _failedKey = "";
        _lines = lines;
        _sourceState.Succeed(DateTime.UtcNow);
        _lyricsDuration = duration;
        _lineIndex = -2;
        _particle.Reset();
        _current.Visibility = Visibility.Visible;
        // C19：B 站字幕的 lan / lan_doc 来自远端 JSON，和普通状态一样过一遍清洗。
        string statusText = MediaCaption.SanitizeStatus(status);
        if (statusText.Length == 0) statusText = "歌词已加载";
        if (!string.Equals(statusText, status, StringComparison.Ordinal))
            NoteCaptionCleaned("状态文案");
        _status.Text = CardSourceState.Combine(_sourceState.Describe(DateTime.UtcNow, TimeSpan.FromDays(1)), statusText);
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
        // W6-12：Clock 精度只到秒，200ms 定时器每 tick 都拼两段再写依赖属性是纯浪费；
        // 只有秒数真的变了才重写（同文件 SetCurrentLine 已是这个策略）。
        string time = CardFormat.Clock(_position) + " / " + CardFormat.Clock(_duration);
        if (!string.Equals(_time.Text, time, StringComparison.Ordinal)) _time.Text = time;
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

    void SetHeader(string title, string artist)
    {
        // C19 兜底：SetMeta / SetStatus 也可能走到这里，任何来源都不许把地址当标题。
        title = MediaCaption.CleanHeader(title);
        artist = MediaCaption.CleanHeader(artist);
        string text = _metaCode + (string.IsNullOrWhiteSpace(title)
            ? "歌词 · 未知曲目"
            : $"♪ {title}" + (string.IsNullOrWhiteSpace(artist) ? "" : $" — {artist}"));

        // W6-12：Tick 每 200ms 调一次这里，标题绝大多数 tick 不变；
        // 同值就返回，省掉一次依赖属性写入（与 SetCurrentLine:1361 保持一致）。
        if (string.Equals(_title.Text, text, StringComparison.Ordinal)) return;
        _title.Text = text;
    }

    /// <summary>
    /// C19：同类清洗只提示一次（5 分钟），避免每 3 秒读一次 SMTC 就刷一条日志；
    /// 日志不写原始文案 —— 查询串里可能带会话标识。
    /// </summary>
    void NoteCaptionCleaned(string what)
    {
        DateTime now = DateTime.UtcNow;
        if (now < _captionCleanLogUtc) return;
        _captionCleanLogUtc = now.AddMinutes(5);
        Log.Warn($"歌词卡已清洗疑似网页地址的{what}，避免把 URL 或查询串显示给用户");
    }

    void SetStatus(string status, string title)
    {
        if (_status is not null)
        {
            string raw = status ?? "";
            string message = MediaCaption.SanitizeStatus(raw);
            if (message.Length == 0) message = "歌词获取失败";
            if (raw.Length > 0 && !string.Equals(message, raw, StringComparison.Ordinal))
                NoteCaptionCleaned("状态文案");

            bool waiting = message.Contains("未检测") || message.Contains("无播放会话");
            bool loading = message.StartsWith("正在", StringComparison.Ordinal);
            if (loading) _sourceState.Begin();
            else if (!waiting) _sourceState.Fail(message);
            _status.Text = waiting ? "等待 · " + message
                : CardSourceState.Combine(_sourceState.Describe(DateTime.UtcNow, TimeSpan.FromDays(1)), loading ? message : "");
        }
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
