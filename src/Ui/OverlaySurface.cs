using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Contour;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>叠层内容与设置面板预览共用的绘制表面：底色 / 背景图 / 圆角 / 投影 / 文字。</summary>
public sealed class OverlaySurface : Border
{
    static readonly Dictionary<string, SolidColorBrush> BrushCache =
        new(StringComparer.OrdinalIgnoreCase);

    readonly Grid _root;
    readonly Border _tintLayer;
    readonly Border _glassLayer;
    readonly Border _imageLayer;
    readonly Border _decorLayer;
    readonly Border _loopLayer;
    readonly Border _loopBand;
    readonly Border _contentLayer;
    readonly TextCanvas _canvas;
    readonly ParticleTextLayer _particleLayer;

    /// <summary>
    /// G-19：玻璃画刷只建一次。旧实现每帧 new ImageBrush + Freeze + 重设 BitmapScalingMode，
    /// 每秒几十次分配，对静态属性重复赋值也会触发额外的属性失效。
    /// G-17：取样图改成可复用的 WriteableBitmap 后，同一实例的内容更新由 WPF 自己重绘，
    /// 这里只在换图（尺寸变化）时重建画刷。WriteableBitmap 不可 Freeze —— 只在 CanFreeze 时冻结。
    /// </summary>
    ImageBrush _glassBrush;

    /// <summary>
    /// W3-05：兼容取样路径复用的位图（尺寸变化才重建）。旧实现每帧由采集线程
    /// <c>BitmapSource.Create</c> 一块新图，画刷因为 ImageSource 换了实例也得重建；
    /// 改用与桌面取样（GlassFeed.EnsureBitmap）同源的 WriteableBitmap 后，每帧只剩一次 WritePixels。
    /// 线程归属：只能在 UI 线程写，调用方是 GlassRuntime 投递到 Dispatcher 的回调。
    /// </summary>
    WriteableBitmap _glassPixels;

    /// <summary>
    /// W3-05：像素缓冲与声明尺寸不符是内部不变量被破坏（调用方 bug），按 30s 节流留证据，
    /// 但这一帧绝不写半帧脏像素（AGENTS §5：降级必须可见）。
    /// </summary>
    static readonly LogThrottle GlassPixelShortage = new("兼容玻璃像素通道", 30000);
    readonly ContourDecoration _contourLayer;
    readonly CardFrame _cardFrame;
    readonly Border _accentBar;
    readonly GlassEdgeLayer _edgeLayer;
    string _cornerStyle = CardShapeGeometry.Round;
    double _shapeRadius = 10;
    bool _edgeBar;
    /// <summary>边缘条位置（C5）：Left / Right / Top / Bottom。由 Manual 设置或布局解析出来，决定条的方向与角处理。</summary>
    string _barSide = Settings.EdgeBarSideLeft;
    /// <summary>C6.3：自由布局按每张卡本体中心解析出的边缘条方向；null = 按对齐 / 设置自己解析。</summary>
    string _resolvedEdgeBarSide;
    readonly Border _contourHost;
    readonly TextBlock _metaTop;
    readonly TextBlock _metaBottom;
    CardSettings _metaConfig;
    /// <summary>
    /// 当前卡片模块（A2-03）：铭牌与粒子聚字都改读 ICardModule.ShowsMeta，
    /// 不再自己比较 Kind 字面量。模块缺失时为 null，CardMeta 会退回契约默认判定。
    /// </summary>
    ICardModule _metaModule;
    Thickness _textMargin;
    DispatcherTimer _contourTimer;
    readonly Stopwatch _contourWatch = new();
    double _contourPhase;
    double _contourSpeed = 1.0;

    Settings _lastSettings;
    string _resolvedCardAlign;
    string _lastCardAlignSetting;
    string _lastParticleText;
    DateTime _lastParticlePlayUtc = DateTime.MinValue;
    string _lastTextEffect = "None";
    string _lastParticleSettings;
    Color _particleColor = Colors.White;
    bool _particlePending;
    int _particleRetries;

    /// <summary>
    /// 2.49.0：粒子播放期间挂起的最新文本。性能卡 120ms 刷新一次，若直接改 TextCanvas，
    /// 粒子还在飞、普通文字已经换上，两者会同框重叠；先把数据冻结在动画开始的那一帧，
    /// 粒子收敛后再一次性应用最新值（中间帧没有保留价值）。
    /// null = 没有挂起文本；空字符串是合法的挂起文本，不能拿长度判断。
    /// </summary>
    string _deferredText;
    bool _deferredCursor;
    int _deferredCursorIndex;

    /// <summary>
    /// 2.45.3：模板动态掩码定位失败的节流打点（30s）。降级是"正确性优先"的正常路径，
    /// 不是错误，但必须留痕（Debug）——否则"某个字面量为什么还在动"会变成没法排查的黑盒。
    /// </summary>
    static readonly UiLogGate _particleMaskFallbackLog = new(30000);

    /// <summary>
    /// 2.45.4：文本已变但本次不播粒子时，旧遮罩必须立刻撤销。指标卡 120ms 刷新一次，
    /// 这是正常降级，按 30s 节流记 Debug，避免把限频误记成失败。
    /// </summary>
    static readonly UiLogGate _particleMaskStaleLog = new(30000);

    /// <summary>
    /// D3 后台节省：卡片被其它进程窗口完全盖住时由宿主置位。
    /// 只停会持续唤醒 UI 线程 / 合成器的动效（等高线定时器、粒子层、循环层）；
    /// 文字与数据刷新照常落到画布上，用户移开遮挡时看到的就是最新值。
    /// </summary>
    bool _backgroundSaving;

    BitmapImage _image;
    string _imagePath;
    // G-7：路径 + 最后写入时间 + 长度做缓存键；失败不再永久缓存（30s 后重试）。
    string _imageKey;
    DateTime _imageNextStat = DateTime.MinValue;

    public OverlaySurface()
    {
        _canvas = new TextCanvas();
        _particleLayer = new ParticleTextLayer();
        _particleLayer.Finished += OnParticleFinished;
        _tintLayer = new Border { IsHitTestVisible = false };
        _glassLayer = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        _imageLayer = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        // M6：装饰纹样画在底色 / 背景图之上、文字与富内容之下；不参与命中测试。
        _decorLayer = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        // M7 循环呼吸：常驻合成动画；默认关闭，描述见 OverlaySurface.ApplyLoopMotion。
        _loopLayer = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Opacity = 0
        };
        _loopBand = new Border
        {
            Height = 2,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Opacity = 0,
            RenderTransform = new TranslateTransform()
        };
        _edgeLayer = new GlassEdgeLayer();
        _accentBar = new Border
        {
            Width = 3,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        _cardFrame = new CardFrame();
        _contourLayer = new ContourDecoration { Visibility = Visibility.Visible };
        _contourLayer.SizeChanged += (s, e) => _contourLayer.InvalidateVisual();
        _contourHost = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            ClipToBounds = true,
            Child = _contourLayer
        };
        _contentLayer = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            ClipToBounds = true
        };
        _metaTop = new TextBlock
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _metaBottom = new TextBlock
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };

        _root = new Grid();
        _root.Children.Add(_glassLayer);
        _root.Children.Add(_tintLayer);
        _root.Children.Add(_imageLayer);
        _root.Children.Add(_decorLayer);
        _root.Children.Add(_contourHost);
        _root.Children.Add(_loopLayer);
        _root.Children.Add(_loopBand);
        // C8 G0：边缘光压在背景图/装饰之上、文字与内容之下，不挡交互。
        _root.Children.Add(_edgeLayer);
        _root.Children.Add(_accentBar);
        _root.Children.Add(_canvas);
        _root.Children.Add(_particleLayer);
        _root.Children.Add(_contentLayer);
        _root.Children.Add(_metaTop);
        _root.Children.Add(_metaBottom);
        _root.Children.Add(_cardFrame);
        _root.SizeChanged += (s, e) => UpdateCardShape();
        Unloaded += (s, e) => StopContourLoop();
        Unloaded += (s, e) => _particleLayer.Stop();
        Loaded += OnSurfaceLoaded;
        IsVisibleChanged += OnSurfaceVisibleChanged;


        Child = _root;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
    }

    public TextCanvas Canvas => _canvas;

    void OnParticleFinished()
    {
        _canvas.ClearHiddenChars();

        // 动画期间被挂起的数据只保留最后一帧；取消 / 隐藏 / 未加载时不应用，
        // 否则卡片已经不可见还会再起一轮粒子，等于给隐藏卡做无用功。
        if (!IsVisible || !IsLoaded)
        {
            _deferredText = null;
            return;
        }
        if (_deferredText is null) return;

        string text = _deferredText;
        bool cursor = _deferredCursor;
        int cursorIndex = _deferredCursorIndex;
        _deferredText = null;
        ApplyTextNow(text, cursor, cursorIndex);
    }

    void OnSurfaceLoaded(object sender, RoutedEventArgs e) => FlushParticlePending();

    void OnSurfaceVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) FlushParticlePending();
        else
        {
            _particlePending = false;
            _particleRetries = 0;
            _deferredText = null;
            _particleLayer.Stop();
            _canvas.ClearHiddenChars();
            // 隐藏后再呼出同一句也要重新播；下次显示从当前文字重新开始。
            _lastParticleText = null;
        }
    }

    void FlushParticlePending()
    {
        if (!_particlePending) return;
        // D3：后台节省期间卡片刚好显示出来时也不能补一轮粒子，等恢复后再按新文本播。
        if (_backgroundSaving)
        {
            _particlePending = false;
            _particleRetries = 0;
            return;
        }
        if (!ParticleEnabled())
        {
            _particlePending = false;
            _particleRetries = 0;
            return;
        }

        if (_particleRetries++ > 8)
        {
            // 画布一直没量好（例如卡片刚创建就被折叠）：放弃这次，等下一次 SetText。
            _particlePending = false;
            _particleRetries = 0;
            return;
        }

        PlayParticle(_canvas.Text ?? "");
        if (!_particlePending) return;

        // 首次显示时 IsVisibleChanged 往往早于布局，ActualWidth 还是 0；等下一轮布局再试。
        Dispatcher.BeginInvoke(new Action(FlushParticlePending),
            System.Windows.Threading.DispatcherPriority.Background);
    }

    bool ParticleEnabled()
    {
        if (_lastSettings is null || _metaConfig is null) return false;
        // 铭牌开着时不聚字：文字卡默认没有铭牌，富内容卡不该被粒子盖住（与 DisplayMeta 同一判定）。
        if (CardMeta.ShowsMeta(_metaConfig, _metaModule)) return false;
        return CardMotion.ParticleTextEnabled(_lastSettings);
    }

    /// <summary>纯文字卡的 M6 编号 / 页脚；富内容卡由各自控件画，传 null 即隐藏。</summary>
    public void SetCardMeta(CardSettings config)
    {
        bool kindChanged = !string.Equals(_metaConfig?.Kind, config?.Kind, StringComparison.OrdinalIgnoreCase);
        _metaConfig = config;
        // 模块可能在注册表初始化晚于首次挂卡；未命中时每次重试，避免把 null 缓存成永久状态。
        if (kindChanged || _metaModule is null)
        {
            _metaModule = !string.IsNullOrEmpty(config?.Kind) && CardRegistry.TryGet(config.Kind, out ICardModule module)
                ? module
                : null;
        }
        if (kindChanged)
        {
            // Stop 会同步触发 Finished；必须先丢弃挂起帧，否则取消瞬间会把它再应用一次。
            _deferredText = null;
            _particleLayer.Stop();
            _canvas.ClearHiddenChars();
            _lastParticleText = null;
            _particlePending = false;
        }
        UpdateMeta();
    }

    void UpdateMeta()
    {
        bool textMode = !HasContent && _lastSettings is not null && _metaConfig is not null
                        && CardMeta.Enabled(_lastSettings, _metaConfig, _metaModule);
        string header = textMode ? CardMeta.Header(_lastSettings, _metaConfig) : "";
        string footer = textMode ? CardMeta.Footer(_lastSettings, _metaConfig) : "";
        string title = textMode ? (_metaConfig.Name ?? "") : "";

        _metaTop.Text = header + title;
        _metaBottom.Text = footer;
        _metaTop.Visibility = string.IsNullOrWhiteSpace(_metaTop.Text) ? Visibility.Collapsed : Visibility.Visible;
        _metaBottom.Visibility = string.IsNullOrWhiteSpace(footer) ? Visibility.Collapsed : Visibility.Visible;

        if (textMode)
        {
            _canvas.Margin = new Thickness(
                _textMargin.Left,
                _textMargin.Top + 20,
                _textMargin.Right,
                _textMargin.Bottom + 20);
        }
        else
        {
            _canvas.Margin = _textMargin;
        }
        _particleLayer.Margin = _canvas.Margin;
    }

    /// <summary>装饰层是否为等高线且首帧几何已就绪；截图等离屏路径用。</summary>
    public bool ContourReady => _contourHost.Visibility != Visibility.Visible || _contourLayer.IsReady;

    /// <summary>主动预热等高线首帧；离屏渲染不会自动跑 OnRender 的请求。</summary>
    public void PrimeContour()
    {
        if (_contourHost.Visibility == Visibility.Visible) _contourLayer.Prime();
    }

    /// <summary>
    /// 布局协调器算出的整叠对齐（Left / Right）。只影响“跟随卡片对齐”的文字；
    /// 空 = 让表面按卡片位置自己判断（设置窗预览 / 截图等没有协调器的场景）。
    /// </summary>
    public void SetResolvedCardAlignment(string value)
    {
        string normalized = string.IsNullOrEmpty(value)
            ? null
            : (string.Equals(value, "Right", StringComparison.OrdinalIgnoreCase) ? "Right" : "Left");
        if (string.Equals(_resolvedCardAlign, normalized, StringComparison.Ordinal)) return;
        _resolvedCardAlign = normalized;
        // 对齐方向变了，边缘条要换边，角处理也要把新边缘侧改成直角。
        if (_lastSettings is not null)
        {
            ApplyEdgeBarSide();
            UpdateCardShape();
        }
        UpdateTextAlignment();
    }

    /// <summary>
    /// C6.3：自由布局下由布局方按「本体中心到工作区四边距离」解析出边缘条方向后覆盖。
    /// 传 null 清除覆盖，回到跟随对齐 / 设置的常规解析；非自由布局必须清除，否则会残留上一次的方向。
    /// </summary>
    public void SetResolvedEdgeBarSide(string side)
    {
        string normalized = string.IsNullOrEmpty(side) ? null : Settings.NormalizeEdgeBarSideFull(side);
        if (string.Equals(_resolvedEdgeBarSide, normalized, StringComparison.Ordinal)) return;
        _resolvedEdgeBarSide = normalized;
        if (_lastSettings is not null)
        {
            ApplyEdgeBarSide();
            UpdateCardShape();
        }
    }

    /// <summary>最近一次布局协调器解析出的整叠对齐；卡片滑入“跟随对齐”用。</summary>
    public string ResolvedCardAlignment => _resolvedCardAlign;

    /// <summary>
    /// 文字对齐：Left / Center / Right / Justify 直接映射；Card 跟随整叠对齐。
    /// 没有协调器传入的整叠对齐时，用卡片自身在屏幕上的位置兜底。
    /// </summary>
    void UpdateTextAlignment()
    {
        if (_lastSettings is null) return;

        string mode = Settings.NormalizeTextAlign(_lastSettings.Style.TextAlignment);
        if (!string.Equals(mode, "Card", StringComparison.Ordinal))
        {
            _canvas.Alignment = ParseAlignment(mode);
            return;
        }

        string cardAlign = _resolvedCardAlign;
        if (string.IsNullOrEmpty(cardAlign))
        {
            cardAlign = Settings.NormalizeCardAlign(_lastSettings.Style.CardAlign);
            if (cardAlign == "Auto") cardAlign = ResolveAutoCardAlign();
        }

        _canvas.Alignment = string.Equals(cardAlign, "Right", StringComparison.OrdinalIgnoreCase)
            ? TextAlignment.Right
            : TextAlignment.Left;
    }

    string ResolveAutoCardAlign()
    {
        try
        {
            ScreenInfo screen = ScreenGeometry.Get(_lastSettings.Overlay.Monitor, _lastSettings.Overlay.MonitorDevice);
            if (screen is null) return "Left";

            double scaleX = screen.ScaleX > 0.1 ? screen.ScaleX : 1.0;
            double workWidth = screen.WorkWidth / scaleX;
            double width = ActualWidth > 0 ? ActualWidth : 320;
            double center = _lastSettings.Overlay.X + width / 2;
            return center < workWidth / 2 ? "Left" : "Right";
        }
        catch (Exception ex)
        {
            Log.Warn($"判断文字跟随对齐失败，回落左对齐: {ex.Message}");
            return "Left";
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (_lastSettings is not null
            && string.Equals(Settings.NormalizeTextAlign(_lastSettings.Style.TextAlignment),
                "Card", StringComparison.Ordinal)
            && string.IsNullOrEmpty(_resolvedCardAlign))
        {
            UpdateTextAlignment();
        }
    }

    /// <summary>
    /// 富内容里的控件能不能收到鼠标。默认 false（图片 / 视频不该挡住桌面点击）；
    /// 交互卡片（按钮 / 输入框）由宿主设成 true，否则命中测试会停在内容层外面。
    /// </summary>
    public bool ContentHitTestVisible
    {
        get => _contentLayer.IsHitTestVisible; set => _contentLayer.IsHitTestVisible = value;
    }

    /// <summary>富内容（图片 / 动图 / 视频）的宿主；有内容时文字层隐藏。</summary>
    public void SetContent(FrameworkElement content)
    {
        if (content is null)
        {
            ClearContent();
            return;
        }

        _contentLayer.Child = content;
        _contentLayer.Visibility = Visibility.Visible;
        _canvas.Visibility = Visibility.Collapsed;
        UpdateMeta();
    }

    public void ClearContent()
    {
        _contentLayer.Child = null;
        _contentLayer.Visibility = Visibility.Collapsed;
        _canvas.Visibility = Visibility.Visible;
        UpdateMeta();
    }

    public bool HasContent => _contentLayer.Child is not null;

    /// <summary>当前富内容控件（宿主用它把焦点交给 CLI 面板的输入行）。</summary>
    public FrameworkElement ContentElement => _contentLayer.Child as FrameworkElement;

    public void SetText(string text, bool cursor) => SetText(text, cursor, -1);

    void MaybePlayParticle(string text, bool cursor)
    {
        if (_lastSettings is null) return;

        string current = text ?? "";

        // D3 后台节省：卡片被完全遮住时不播粒子（本轮已经停掉）。只更新画布文字，
        // 并把"已播到这句"记下来，恢复时不会因为文本没变又补一轮。
        if (_backgroundSaving)
        {
            _deferredText = null;
            if (_particleLayer.IsPlaying) _particleLayer.Stop();
            _lastParticleText = current;
            _particlePending = false;
            return;
        }
        if (!ParticleEnabled())
        {
            _deferredText = null;
            _particleLayer.Stop();
            _canvas.ClearHiddenChars();
            _lastParticleText = current;
            _particlePending = false;
            return;
        }

        // 启动打字动画 / CLI 光标逐字刷新不播粒子；打字动画与粒子互斥。
        if (cursor)
        {
            _deferredText = null;
            _particleLayer.Stop();
            _canvas.ClearHiddenChars();
            _lastParticleText = current;
            _particlePending = false;
            return;
        }

        if (string.Equals(current, _lastParticleText, StringComparison.Ordinal)) return;

        if (!IsLoaded || !IsVisible)
        {
            _particlePending = true;
            _particleRetries = 0;
            // 2.45.4：文本换了但卡片还不可见，旧隐藏下标不能留到下次显示。
            EnsureParticleMaskFresh("卡片未加载 / 未显示，本次不启动粒子");
            return;
        }

        // 指标卡 120ms 刷新一次；按卡片限频，避免粒子层永远在重启动。
        bool metrics = string.Equals(_metaConfig?.Preset, "metrics", StringComparison.OrdinalIgnoreCase);
        if (metrics && (DateTime.UtcNow - _lastParticlePlayUtc).TotalMilliseconds < 800)
        {
            // 2.45.4：限频期间文本已经变了，上一轮按旧文本算出的隐藏下标会遮住新字符。
            // 先全部恢复显示；800ms 到点后的新一轮会用自己的目标重新遮。
            EnsureParticleMaskFresh("指标卡粒子限频，本次不重播");
            return;
        }

        PlayParticle(current);
    }

    /// <summary>
    /// 2.45.4：本次不启动新粒子时，保证旧遮罩不会落到新文本上。
    ///
    /// 隐藏集合是上一段文本的 UTF-16 下标；文本变长/变短后继续套用会遮错字符
    /// （用户看到"少字 / 整段缺字"）。本轮还在播时交给粒子层按同一规则判断能否继续用；
    /// 没有在播的轮次就直接清空。粒子层自己每帧也会做同样的检查（兜住不经它触发的文本变化）。
    /// </summary>
    void EnsureParticleMaskFresh(string reason)
    {
        if (_canvas is null) return;
        if (_particleLayer.SyncHiddenCharsToText()) return;

        _canvas.ClearHiddenChars();

        if (_particleMaskStaleLog.TryPass()) Log.Debug($"粒子遮罩已恢复显示: {reason}");
    }

    /// <summary>
    /// 只把变化字符交给粒子层，未变字符继续由 TextCanvas 正常绘制。
    /// 2.45.3：模板里预先写好的文字与图标 / 键帽码位一律不参赛——前者由
    /// <see cref="TemplateEngine.TryBuildDynamicMask"/> 的掩码剔除，后者按字形恒排除
    /// （即使掩码失败也不放过）；首播（整段文本都算"变化"）走同一条过滤。
    /// </summary>
    void PlayParticle(string current)
    {
        int[] changed = ChangedIndices(_lastParticleText ?? "", current);
        if (changed.Length == 0)
        {
            _lastParticleText = current;
            // 2.45.4：纯删除时新文本里没有要重采的字符（ChangedIndices 返回空），
            // 但上一轮按旧文本设置的隐藏下标还在，必须一并撤掉，否则会遮住剩余字符。
            EnsureParticleMaskFresh("文本纯删除，旧遮罩下标已失效");
            return;
        }

        string template = _metaConfig?.Content;
        bool[] mask = BuildParticleMask(template, current);
        int changedBefore = changed.Length;
        changed = ParticleTextLayer.FilterParticleTargets(current, changed, mask);
        // 诊断（Debug，默认关闭）：冒烟时用来核对"参赛字符"只覆盖动态值。
        Log.Debug($"粒子参赛字符：变化 {changedBefore} → {changed.Length}"
            + $"（{(mask is null ? "掩码不可用，仅排除图标/键帽" : "模板动态掩码生效")}，文本 {current.Length} 字符）");
        if (changed.Length == 0)
        {
            // 本次变化全在模板字面量 / 图标上：粒子没有可动的字符。
            // 不启动粒子层，但必须清掉遮罩——上一轮藏起来的字符不能一直缺字。
            _canvas.ClearHiddenChars();
            _lastParticleText = current;
            return;
        }

        // 遮罩由粒子层在 BeginPlay 里与“显示粒子”同一回调设置；
        // 宿主不能提前藏字，否则 WPF 可能在粒子出现前合成一帧缺字。
        bool firstPool = !_particleLayer.HasPool;
        int configured = (int)Math.Max(200, Math.Min(3000,
            _lastSettings is null ? 900 : _lastSettings.Style.TextParticleCount));
        int count = firstPool ? configured
            : Math.Max(60, Math.Min(configured, changed.Length * 120));

        _particleLayer.Margin = _canvas.Margin;
        // 动画中途换文本时由粒子层用同一个掩码工厂按新文本重算（见 ResolveChangedTargets）。
        if (_particleLayer.SchedulePlay(_canvas, _particleColor, _lastSettings.Style, changed, count,
                                        mask, text => BuildParticleMask(template, text)))
        {
            _lastParticleText = current;
            _lastParticlePlayUtc = DateTime.UtcNow;
            _particlePending = false;
            _particleRetries = 0;
        }
        else
        {
            _particlePending = true;
            // 2.45.4：画布没量好时不播粒子，但文本已经变了，旧遮罩必须先撤。
            EnsureParticleMaskFresh("画布未就绪，本轮粒子未启动");
            // 不要重置 _particleRetries：否则画布长期量不出来时会在 Background 级无限自旋。
        }
    }

    /// <summary>
    /// 2.45.3：算本卡模板的动态字符掩码。只有 infotext 卡的
    /// <see cref="CardSettings.Content"/> 就是渲染模板，粒子也只对这类卡生效
    /// （见 <see cref="ParticleEnabled"/>）。返回 null = 退回"仅排除图标 / 键帽"，
    /// 绝不猜一个可能错位的掩码。
    ///
    /// 模板先按画布同样的规则归一换行：<see cref="SetText(string, bool, int)"/> 会把 CRLF
    /// 压成 LF，不归一就会让字面量定位整体错一位。
    /// </summary>
    bool[] BuildParticleMask(string template, string text)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            LogParticleMaskFallback("卡片模板为空，无法区分字面量与动态值");
            return null;
        }

        if (TemplateEngine.TryBuildDynamicMask(NormalizeNewlines(template), text ?? "", out bool[] mask))
            return mask;

        LogParticleMaskFallback("模板字面量在渲染文本里定位失败（用户内容可能含相同片段，或模板与渲染不同源）");
        return null;
    }

    /// <summary>2.45.3：掩码降级按 30s 节流写 Debug（保守回退不是错误，但必须可见）。</summary>
    void LogParticleMaskFallback(string reason)
    {
        if (_particleMaskFallbackLog.TryPass())
            Log.Debug($"粒子动态掩码退回「仅排除图标/键帽」: {reason}");
    }

    /// <summary>统一换行：TextCanvas 的 Split 会把 CRLF / CR 归一成 LF，
    /// 遮罩下标必须基于同一字符串，否则多行文本从第二行起会整体错一位。</summary>
    static string NormalizeNewlines(string text) =>
        (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// 按字符找变化位置（只服务粒子层：变化字符交给粒子，未变字符继续由画布绘制）。
    ///
    /// · 等长：逐字符比较，最精确（时钟 "11:08:21" → "11:08:23" 只标最后一位）；
    /// · 不等长：行数相同时按行对齐，逐行取「行内公共前缀 + 公共后缀」之外的新字符。
    ///   2.45.2 之前是全局公共前后缀包住一整段——多行各自变长/变短（指标卡同时改两行）
    ///   时，中间没变的那一行也会被标成变化，整段重采、粒子多摊一片。
    /// · 行数不同（有整行增删 / 行号已错位）时无法安全对齐，退回全局公共前后缀整段标记。
    ///
    /// 两种策略都只会多标、不会漏标：返回的下标一定覆盖新文本里所有真正变化的字符。
    /// 纯删除某一行的字符时该行窗口为空（新文本里没有要重采的字符），不会退化成整行重采。
    /// </summary>
    internal static int[] ChangedIndices(string oldText, string newText)
    {
        oldText ??= "";
        newText ??= "";
        if (string.Equals(oldText, newText, StringComparison.Ordinal))
            return Array.Empty<int>();

        if (oldText.Length == newText.Length)
        {
            var changed = new List<int>();
            for (int i = 0; i < newText.Length; i++)
                if (oldText[i] != newText[i]) changed.Add(i);
            return changed.ToArray();
        }

        List<(int Start, int Length)> oldLines = SplitLineSpans(oldText);
        List<(int Start, int Length)> newLines = SplitLineSpans(newText);
        if (oldLines.Count == newLines.Count)
        {
            List<int> refined = null;
            for (int i = 0; i < newLines.Count; i++)
            {
                string oldLine = oldText.Substring(oldLines[i].Start, oldLines[i].Length);
                string newLine = newText.Substring(newLines[i].Start, newLines[i].Length);
                if (string.Equals(oldLine, newLine, StringComparison.Ordinal)) continue;

                refined ??= new List<int>();
                AddLineChange(oldLine, newLine, newLines[i].Start, refined);
            }

            // 行数相同时"所有行都相同"不可能（文本不等、且等长分支已排除），
            // 但纯删除会让所有窗口为空：新文本里确实没有需要重采的字符。
            if (refined is not null) return refined.ToArray();
        }

        int prefix = 0;
        while (prefix < oldText.Length && prefix < newText.Length && oldText[prefix] == newText[prefix])
            prefix++;
        int suffix = 0;
        while (suffix < oldText.Length - prefix && suffix < newText.Length - prefix
               && oldText[oldText.Length - 1 - suffix] == newText[newText.Length - 1 - suffix])
            suffix++;

        int count = newText.Length - prefix - suffix;
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = prefix + i;
        return result;
    }

    /// <summary>
    /// 按 '\n' 切行并给出每行在原文里的 [Start, Start+Length)（不含行尾换行符）。
    /// 与 <c>TextCanvas.Split</c> 同源：宿主在 SetText 已把 '\r' 归一成 '\n'，
    /// 这里不再处理 '\r'，避免行起点与画布文本错位。
    /// </summary>
    static List<(int Start, int Length)> SplitLineSpans(string text)
    {
        var spans = new List<(int Start, int Length)>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            spans.Add((start, i - start));
            start = i + 1;
        }
        spans.Add((start, text.Length - start));
        return spans;
    }

    /// <summary>
    /// 一对不同行之间的最小变化窗口：行内公共前缀 + 公共后缀之外的新字符。
    /// 前缀 / 后缀都不跨行，所以一行内的插入只标插入段，不会波及其它行。
    /// </summary>
    static void AddLineChange(string oldLine, string newLine, int newLineStart, List<int> result)
    {
        int prefix = 0;
        while (prefix < oldLine.Length && prefix < newLine.Length && oldLine[prefix] == newLine[prefix])
            prefix++;
        int suffix = 0;
        while (suffix < oldLine.Length - prefix && suffix < newLine.Length - prefix
               && oldLine[oldLine.Length - 1 - suffix] == newLine[newLine.Length - 1 - suffix])
        {
            suffix++;
        }

        for (int i = prefix; i < newLine.Length - suffix; i++) result.Add(newLineStart + i);
    }

    /// <summary>当前文字层内容（只重画底层时用来原样恢复）。</summary>
    public string Text => _canvas.Text;

    public void SetText(string text, bool cursor, int cursorIndex)
    {
        string normalized = NormalizeNewlines(text);

        // 粒子播放期间冻结数据：高性能指标卡 120ms 就刷新一次，若直接换 TextCanvas，
        // 粒子还在半路、普通文字已经显示，会出现两者同框重叠。这里只记录最新一帧，
        // 等 Finished 后由 OnParticleFinished 应用。光标输入不冻结（打字必须即时反馈）。
        if (!cursor && _particleLayer.IsPlaying)
        {
            if (string.Equals(normalized, _canvas.Text, StringComparison.Ordinal))
            {
                _canvas.CursorIndex = cursorIndex;
                _canvas.CursorVisible = cursor;
                return;
            }

            _deferredText = normalized;
            _deferredCursor = cursor;
            _deferredCursorIndex = cursorIndex;
            return;
        }

        ApplyTextNow(normalized, cursor, cursorIndex);
    }

    /// <summary>把文本真正写进画布并决定是否启动粒子；延迟队列与普通路径共用。</summary>
    void ApplyTextNow(string normalized, bool cursor, int cursorIndex)
    {
        _canvas.Text = normalized;
        _canvas.CursorIndex = cursorIndex;
        _canvas.CursorVisible = cursor;
        MaybePlayParticle(normalized, cursor);
    }

    /// <summary>重新按当前内容量尺寸（切换命令行时用）。</summary>
    public void ResetStableSize() => _canvas.ResetStableSize();

    /// <summary>用于计算尺寸的文本；null / 空串 = 跟随显示内容。启动动画期间传完整内容。</summary>
    public void SetLayoutText(string text)
    {
        // 2.46.3：null 与空串都还原成"跟随显示内容"。NormalizeNewlines 会把 null 变成 ""，
        // 直接塞给 TextCanvas 时，空串会顶替 _text 参与测量，卡片宽度塌成 1 DIP
        // （启动动画结束后信息卡只剩一条细缝的根因）。
        string normalized = NormalizeNewlines(text);
        _canvas.LayoutText = normalized.Length == 0 ? null : normalized;
    }

    public void Apply(Settings settings, string text) => Apply(settings, text, false);

    /// <summary>
    /// C23：把「每卡宽度覆盖」落到文字层。全局设定开启时完全等价于
    /// <see cref="Apply"/> 里按 <c>Style.FixedWidth</c> 排版（逐像素不变）；
    /// 关闭时才读 <see cref="CardSettings.WidthOverride"/>。
    /// 只改文字画布宽度，不碰字号与窗口尺寸（窗口由 <c>OverlayWindow.ApplyCardSize</c> 负责）。
    /// </summary>
    public void ApplyCardWidth(CardSettings card, bool useGlobalGeometry)
    {
        if (_lastSettings is null) return;
        StyleSettings style = _lastSettings.Style ?? new StyleSettings();
        double fixedWidth = Math.Max(0, style.FixedWidth);
        if (!useGlobalGeometry && card is not null && card.WidthOverride > 0)
        {
            // 覆盖值是卡片外宽，文字可用宽度要扣掉左右内边距（Apply 里用 pad * 1.15）。
            double pad = Math.Max(0, style.Padding);
            fixedWidth = Math.Max(40, card.WidthOverride - pad * 2.3);
        }
        _canvas.FixedWidth = fixedWidth;
        _canvas.ResetStableSize();
    }

    public void Apply(Settings settings, string text, bool cursor)
    {
        StyleSettings style = settings.Style;
        OverlaySettings overlay = settings.Overlay;
        _lastSettings = settings;

        // W1-02：字体必须走 HudFont.Resolve。思源黑体是编进程序集的 pack URI 资源，
        // 裸 new FontFamily("Noto Sans SC") 解析不到嵌入副本，会退回系统字体；
        // 插件侧（Lyrics / Account 等）一直用 HudFont.Resolve，宿主漏了这一步就会
        // 出现「插件文字是思源、宿主文字是雅黑」的两套字形。
        _canvas.FontFamily = HudFont.Resolve(style.FontFamily);
        ThemeTokens tokens = ThemeResolver.Resolve(style);
        _canvas.MonoFont = new FontFamily(tokens.MonoFont);
        _canvas.MonoNumbers = style.MonoReadouts;
        _canvas.FontSize = Math.Max(4, style.FontSize);
        _canvas.IconScale = style.IconScale > 0 ? style.IconScale : 1.0;
        _canvas.FontWeight = style.Bold ? FontWeights.SemiBold : FontWeights.Normal;
        _canvas.Foreground = GetBrush(style.Foreground, 1.0);
        _canvas.LineHeight = style.LineHeight > 0 ? style.LineHeight : 0;

        // T-7 / 2.45.4：宽度上限必须按卡片所在显示器算。TextCanvas 的默认值是
        // SystemParameters.WorkArea（主屏），卡片放到更窄的副屏 / 笔记本内屏时，
        // 主屏上限会让窗口超出屏幕，右半边内容直接不可见。
        _canvas.MaxTextWidth = ResolveMaxTextWidth(settings);

        // 卡片对齐设置变了，上一轮布局传下来的 Left / Right 就过期了；
        // 先清掉，让本次 Apply 按新的显式值（或卡片自身位置）排版，等下一次布局再覆盖。
        string cardAlignSetting = Settings.NormalizeCardAlign(style.CardAlign);
        if (_lastCardAlignSetting is not null
            && !string.Equals(_lastCardAlignSetting, cardAlignSetting, StringComparison.Ordinal))
        {
            _resolvedCardAlign = null;
        }
        _lastCardAlignSetting = cardAlignSetting;

        UpdateTextAlignment();

        _canvas.Outline = style.TextOutline && style.OutlineThickness > 0.05;
        _canvas.OutlineBrush = GetBrush(style.OutlineColor, 1.0);
        _canvas.OutlineThickness = Math.Max(0.2, style.OutlineThickness);

        _canvas.FixedWidth = Math.Max(0, style.FixedWidth);
        _canvas.CursorStyle = Settings.NormalizeCursor(settings.Behavior.CursorStyle);
        _canvas.CursorBlink = settings.Behavior.CursorBlink;

        _canvas.ResetStableSize();
        _canvas.Text = NormalizeNewlines(text);
        _canvas.CursorVisible = cursor;

        Background = Brushes.Transparent;
        // 2.46.2：外轮廓统一由 _root.Clip 负责（切角/直角/圆角），各层不再各自圆角，
        // 否则切角卡片内部会露出圆角底。CornerRadius 仍保留为 0 交给自绘轮廓。
        _shapeRadius = Math.Max(0, overlay.CornerRadius);
        _cornerStyle = Settings.NormalizeCornerStyle(style.CornerStyle);
        // 滚动条样式是全局的：所有卡片的 ScrollViewer 共用 CliScrollBars.Mode。
        Ui.Controls.CliScrollBars.Mode = string.Equals(style.ScrollbarStyle, "Chat", StringComparison.OrdinalIgnoreCase)
            ? "Chat" : "Default";
        CornerRadius = new CornerRadius(0);
        _tintLayer.Background = GetBrush(style.Background, style.BackgroundOpacity);
        _tintLayer.CornerRadius = new CornerRadius(0);
        _glassLayer.CornerRadius = new CornerRadius(0);
        if (!style.Acrylic) ClearGlass();
        Padding = new Thickness(0);

        double pad = Math.Max(0, style.Padding);
        // 富内容（图片 / 视频）铺满卡片，文字按内边距缩进。
        _textMargin = new Thickness(pad * 1.15, pad * 0.7, pad * 1.15, pad * 0.7);
        _canvas.Margin = _textMargin;
        _metaTop.FontFamily = new FontFamily(tokens.MonoFont);
        _metaTop.FontSize = Math.Max(8, style.FontSize - 3);
        _metaTop.Foreground = GetBrush(style.Foreground, 0.46);
        _metaTop.Margin = new Thickness(pad * 1.15, Math.Max(9, pad * 0.8), 0, 0);
        _metaBottom.FontFamily = _metaTop.FontFamily;
        _metaBottom.FontSize = Math.Max(8, style.FontSize - 4);
        _metaBottom.Foreground = GetBrush(style.Foreground, 0.34);
        _metaBottom.Margin = new Thickness(0, 0, pad * 1.15, Math.Max(9, pad * 0.8));
        _contentLayer.Margin = new Thickness(0);
        _contentLayer.CornerRadius = new CornerRadius(0);

        _imageLayer.CornerRadius = new CornerRadius(0);
        _edgeBar = style.EdgeBar;
        _accentBar.Background = string.IsNullOrWhiteSpace(style.EdgeBarColor)
            ? new SolidColorBrush(tokens.Accent)
            : GetBrush(style.EdgeBarColor, 1.0);
        _accentBar.Visibility = _edgeBar ? Visibility.Visible : Visibility.Collapsed;
        ApplyEdgeBarSide();
        // 默认「圆角 + 无边缘条」保持旧观感；切角或边缘条开启时才画设计稿的 1px 轮廓。
        _cardFrame.Visibility = _edgeBar || _cornerStyle == CardShapeGeometry.Cut
            ? Visibility.Visible : Visibility.Collapsed;
        _cardFrame.Configure(_cornerStyle, _shapeRadius, _edgeBar, _barSide,
                             GetBrush(style.Foreground, 0.22));
        _edgeLayer.Apply(style.GlassEdge, _cornerStyle, _shapeRadius);
        UpdateCardShape();
        ApplyImage(style);
        ApplyDecoration(style, tokens);
        ApplyLoopMotion(style, tokens);

        if (overlay.Shadow)
        {
            // M2：柔和环境遮蔽 + 1px 接触阴影，避免纯零偏移时卡片像“浮在黑影上”。
            bool ambient = EndfieldVisuals.Shadow(style);
            Effect = new DropShadowEffect
            {
                BlurRadius = ambient ? 32 : 26,
                ShadowDepth = ambient ? 1 : 4,
                Direction = 270,
                Opacity = ambient ? 0.24 : 0.55,
                Color = Colors.Black
            };
            Margin = new Thickness(ambient ? 14 : 10);
        }
        else
        {
            Effect = null;
            Margin = new Thickness(0);
        }

        UpdateMeta();

        _particleColor = ParseColor(style.Foreground, Colors.White);
        string textEffect = Settings.NormalizeTextEffect(style.TextEffect);
        string particleSettings = $"{style.TextParticleSize:0.###}|{style.TextParticleCount}|"
            + $"{style.TextParticleSpeed:0.###}|{style.TextParticleNearest}|{style.TextParticleGeometry}";
        if (!string.Equals(particleSettings, _lastParticleSettings, StringComparison.Ordinal))
        {
            _lastParticleSettings = particleSettings;
            // 改大小 / 数量 / 速度 / 采样方式后，即使文字没变也重播一次，方便即时看效果。
            _lastParticleText = null;
            _lastParticlePlayUtc = DateTime.MinValue;
        }
        if (!string.Equals(textEffect, _lastTextEffect, StringComparison.Ordinal))
        {
            _lastTextEffect = textEffect;
            // 从“无”切到“粒子”时强制下一次播放，不能因为文字没变就看不到效果。
            _lastParticleText = null;
            _lastParticlePlayUtc = DateTime.MinValue;
        }
        _particleLayer.Margin = _canvas.Margin;
        MaybePlayParticle(_canvas.Text, cursor);
    }

    /// <summary>
    /// 2.45.4：按卡片所在显示器的可用宽度算文本宽度上限（DIP），留 3% 给圆角 / 投影。
    /// 取不到屏幕信息时保留 <see cref="TextCanvas.MaxTextWidth"/> 的当前值（主屏兜底），
    /// 不能回落成 0——0 表示不限制，长文本会把窗口撑出屏幕。
    /// </summary>
    double ResolveMaxTextWidth(Settings settings)
    {
        try
        {
            ScreenInfo screen = ScreenGeometry.Get(settings.Overlay.Monitor, settings.Overlay.MonitorDevice);
            if (screen is null || screen.ScaleX <= 0.1) return _canvas.MaxTextWidth;

            double workWidth = screen.WorkWidth / screen.ScaleX;
            return workWidth > 1.0 ? Math.Max(160, workWidth * 0.97) : _canvas.MaxTextWidth;
        }
        catch (Exception ex)
        {
            Log.Warn($"读取工作区宽度失败，文本宽度上限继续用主屏值: {ex.Message}");
            return _canvas.MaxTextWidth;
        }
    }

    // ==================== 背景图片 ====================

    /// <summary>G-7：同一路径换图 / 重写后也能发现；失败状态不再永久缓存。</summary>
    static string ImageCacheKey(string path)
    {
        try
        {
            var info = new System.IO.FileInfo(path);
            return info.Exists ? $"{path}|{info.LastWriteTimeUtc.Ticks}|{info.Length}" : $"{path}|missing";
        }
        catch (Exception ex)
        {
            Log.Debug($"读取背景图元数据失败({path}): {ex.Message}");
            return path;
        }
    }

    void ApplyImage(StyleSettings style)
    {
        string path = (style.BackgroundImage ?? "").Trim();
        if (path.Length == 0)
        {
            _imageLayer.Visibility = Visibility.Collapsed;
            _imageLayer.Background = null;
            _image = null;
            _imagePath = null;
            _imageKey = null;
            _imageNextStat = DateTime.MinValue;
            return;
        }

        bool reload = !string.Equals(path, _imagePath, StringComparison.OrdinalIgnoreCase);
        if (!reload && DateTime.UtcNow >= _imageNextStat)
        {
            _imageNextStat = DateTime.UtcNow.AddSeconds(2);
            reload = !string.Equals(ImageCacheKey(path), _imageKey, StringComparison.Ordinal);
        }

        if (reload)
        {
            _image = LoadImage(path);
            _imagePath = path;
            if (_image is not null)
            {
                _imageKey = ImageCacheKey(path);
                _imageNextStat = DateTime.UtcNow.AddSeconds(2);
            }
            else
            {
                _imageKey = null;
                _imageNextStat = DateTime.UtcNow.AddSeconds(30);
                Log.Warn($"背景图片无法加载: {path}");
            }
        }

        if (_image is null)
        {
            _imageLayer.Visibility = Visibility.Collapsed;
            return;
        }

        var brush = new ImageBrush(_image)
        {
            Stretch = ParseStretch(style.ImageStretch),
            AlignmentX = AlignmentX.Center,
            AlignmentY = AlignmentY.Center,
            TileMode = TileMode.None
        };
        brush.Freeze();

        _imageLayer.Background = brush;
        _imageLayer.Opacity = Math.Max(0, Math.Min(1, style.ImageOpacity));
        _imageLayer.Visibility = Visibility.Visible;
    }

    // ==================== M6 装饰纹样 ====================

    /// <summary>
    /// 低透明度纹样只作点缀：网格 / 扫描线 / 45° 斜纹 / 半调网点 / 等高线。
    /// 用冻结的 DrawingBrush 平铺，不建可视树、不参与命中测试；None 时整层折叠。
    /// </summary>
    /// <summary>2.46.2：按当前 CardShape 重算裁切与 1px 轮廓；尺寸变化时调用。</summary>
    void UpdateCardShape()
    {
        double w = _root.ActualWidth > 0 ? _root.ActualWidth : ActualWidth;
        double h = _root.ActualHeight > 0 ? _root.ActualHeight : ActualHeight;
        if (w < 1 || h < 1) return;

        _root.Clip = CardShapeGeometry.Build(new Size(w, h), _cornerStyle, _shapeRadius, _edgeBar, _barSide);
        _cardFrame.InvalidateVisual();
    }

    /// <summary>2.48.2 / C5：边缘条当前是否在右侧（横向擦入方向由它决定）。</summary>
    internal bool EdgeBarOnRight => string.Equals(_barSide, Settings.EdgeBarSideRight, StringComparison.Ordinal);

    /// <summary>
    /// 把边缘条摆到解析出的方向并同步角处理：竖条（左 / 右）用 Width，横条（上 / 下）用 Height，
    /// 另一维留 NaN（WPF 的 Auto），否则会撑成一条通栏色块。
    /// </summary>
    void ApplyEdgeBarSide()
    {
        StyleSettings style = _lastSettings?.Style;
        string side = _resolvedEdgeBarSide ?? ResolveEdgeBarSide(style);
        _barSide = side;
        double thickness = Math.Max(1, Math.Min(10, style?.EdgeBarWidth ?? 3));
        bool vertical = string.Equals(side, Settings.EdgeBarSideLeft, StringComparison.Ordinal)
                        || string.Equals(side, Settings.EdgeBarSideRight, StringComparison.Ordinal);
        if (vertical)
        {
            _accentBar.Width = thickness;
            _accentBar.Height = double.NaN;
        }
        else
        {
            _accentBar.Width = double.NaN;
            _accentBar.Height = thickness;
        }
        _accentBar.HorizontalAlignment = side switch
        {
            Settings.EdgeBarSideRight => HorizontalAlignment.Right,
            Settings.EdgeBarSideTop => HorizontalAlignment.Stretch,
            Settings.EdgeBarSideBottom => HorizontalAlignment.Stretch,
            _ => HorizontalAlignment.Left
        };
        _accentBar.VerticalAlignment = side switch
        {
            Settings.EdgeBarSideTop => VerticalAlignment.Top,
            Settings.EdgeBarSideBottom => VerticalAlignment.Bottom,
            _ => VerticalAlignment.Stretch
        };
    }

    /// <summary>
    /// 解析边缘条方向（C5）：手选方向优先；Auto 跟随布局——纵向按水平对齐取左 / 右，
    /// 横向按垂直对齐取上 / 下。表面拿不到布局对“自动（上下）”的解算结果（现有通道只传左 / 右），
    /// 因此这里用卡片自身中心估算上 / 下半边，与布局的锚点判据同口径。
    /// </summary>
    string ResolveEdgeBarSide(StyleSettings style)
    {
        if (style is null || !style.EdgeBar) return Settings.EdgeBarSideLeft;

        OverlaySettings overlay = _lastSettings?.Overlay;
        string hAnchor = _resolvedCardAlign;
        if (string.IsNullOrEmpty(hAnchor)) hAnchor = overlay?.HorizontalAnchor;
        string vAnchor = overlay?.VerticalAnchor ?? Settings.VAnchorTop;

        double workWidth = 0;
        double workHeight = 0;
        double centerX = 0;
        double centerY = 0;
        try
        {
            ScreenInfo screen = ScreenGeometry.Get(overlay?.Monitor ?? 0, overlay?.MonitorDevice);
            if (screen is not null)
            {
                double scaleX = screen.ScaleX > 0.1 ? screen.ScaleX : 1.0;
                double scaleY = screen.ScaleY > 0.1 ? screen.ScaleY : 1.0;
                workWidth = screen.WorkWidth / scaleX;
                workHeight = screen.WorkHeight / scaleY;
            }
            double width = ActualWidth > 0 ? ActualWidth : 320;
            double height = ActualHeight > 0 ? ActualHeight : 64;
            centerX = (overlay?.X ?? 0) + width / 2.0;
            centerY = (overlay?.Y ?? 0) + height / 2.0;
        }
        catch (Exception ex)
        {
            Log.Warn($"解析边缘条方向失败，按左侧条绘制: {ex.Message}");
        }

        string layoutMode = Settings.NormalizeLayoutMode(overlay?.LayoutMode);
        if (string.Equals(layoutMode, Settings.LayoutModeHorizontal, StringComparison.Ordinal)
            && string.Equals(Settings.NormalizeVerticalAnchor(vAnchor), Settings.VAnchorAuto, StringComparison.Ordinal))
        {
            vAnchor = workHeight > 1 && centerY < workHeight / 2 ? Settings.VAnchorTop : Settings.VAnchorBottom;
        }

        return Settings.ResolveEdgeBarSide(style.EdgeBarSide, layoutMode, hAnchor, vAnchor, centerX, workWidth);
    }

    void ApplyDecoration(StyleSettings style, ThemeTokens tokens)
    {
        string kind = Settings.NormalizeDecoration(style.Decoration);
        if (string.Equals(kind, "None", StringComparison.Ordinal))
        {
            _decorLayer.Background = null;
            _decorLayer.Visibility = Visibility.Collapsed;
            _contourHost.Visibility = Visibility.Collapsed;
            StopContourLoop();
            return;
        }

        if (string.Equals(kind, "Contour", StringComparison.Ordinal))
        {
            // 等高线不是平铺画刷：它是按卡片尺寸 + 地形场实时生成的几何。
            _decorLayer.Background = null;
            _decorLayer.Visibility = Visibility.Collapsed;
            _contourHost.CornerRadius = new CornerRadius(0);
            _contourHost.Visibility = Visibility.Visible;
            _contourLayer.Apply(style, ThemeResolver.WithAlpha(tokens.Border, 0.22));
            return;
        }

        _contourHost.Visibility = Visibility.Collapsed;
        StopContourLoop();

        DrawingBrush brush = BuildDecorationBrush(kind, tokens.Border, style.DecorationDensity);
        if (brush is null)
        {
            _decorLayer.Background = null;
            _decorLayer.Visibility = Visibility.Collapsed;
            return;
        }

        _decorLayer.CornerRadius = new CornerRadius(0);
        _decorLayer.Background = brush;
        // 纹样只做“坐标系”暗示：32% 是深色底上可见、又不压过文字的档位。
        _decorLayer.Opacity = 0.32;
        _decorLayer.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// 清掉循环层 / 扫光带的全部动画并折叠，同时停等高线定时器。
    /// 常规「关动效」、切样式与 D3 后台节省共用，避免三处各写一遍（漏清一处就会留下动画时钟）。
    /// </summary>
    void StopLoopMotion()
    {
        _loopLayer.BeginAnimation(UIElement.OpacityProperty, null);
        _loopLayer.Opacity = 0;
        _loopLayer.Background = null;
        _loopLayer.BorderBrush = null;
        _loopLayer.BorderThickness = new Thickness(0);
        _loopLayer.Visibility = Visibility.Collapsed;

        _loopBand.BeginAnimation(UIElement.OpacityProperty, null);
        _loopBand.Opacity = 0;
        _loopBand.Background = null;
        _loopBand.Visibility = Visibility.Collapsed;
        if (_loopBand.RenderTransform is TranslateTransform bandTransform)
            bandTransform.BeginAnimation(TranslateTransform.YProperty, null);

        StopContourLoop();
    }

    /// <summary>
    /// M7 循环动效：None / Breath（整卡明暗） / Scanline（横线扫过） / Pulse（描边明暗） /
    /// Contour（等高线相位漂移）。
    ///
    /// 性能代价（必须知道）：
    /// - Breath / Pulse 是 WPF 合成器动画，无每帧托管分配，但持续占用 GPU 填充/合成；
    ///   Scanline 只重绘一条 2px 横线；
    /// - Contour 不是合成动画：约 30fps 重算地形与几何；基础高度网格与容器已缓存，
    ///   几何在后台生成，UI 线程只提交冻结结果（详见 ContourDecoration）。
    /// - 4K@300% 的卡片约 1200×900 物理像素；默认关闭，ReduceMotion 一票否决。
    /// - 关掉后立即 BeginAnimation(null) / 停表并折叠，不保留动画时钟。
    /// </summary>
    void ApplyLoopMotion(StyleSettings style, ThemeTokens tokens)
    {
        _loopLayer.CornerRadius = new CornerRadius(0);
        StopLoopMotion();

        // D3：后台节省期间样式照常记录，但不重建任何常驻动画；
        // 恢复时由 SetBackgroundSaving(false) 用同一份样式重新起。
        if (_backgroundSaving) return;

        string effect = Settings.NormalizeLoopEffect(style.LoopEffect, style.LoopMotion);
        if (effect == "None" || !CardMotion.Enabled) return;

        double durationMs = Math.Max(600, Math.Min(20000, style.LoopDurationMs));
        double amplitude = Math.Max(0.02, Math.Min(0.8, style.LoopAmplitude));
        var brush = new SolidColorBrush(tokens.Accent);
        brush.Freeze();

        if (effect == "Contour")
        {
            StartContourLoop(style.ContourSpeed);
            return;
        }

        if (effect == "Scanline")
        {
            _loopBand.Height = Math.Max(1, Math.Min(10, style.LoopScanlineThickness));
            _loopBand.Background = brush;
            _loopBand.Opacity = amplitude;
            _loopBand.Visibility = Visibility.Visible;

            if (_loopBand.RenderTransform is TranslateTransform bandTransform)
            {
                // 固定 800 DIP 的行程覆盖常见卡片高度；超出部分在窗口外，不可见。
                var sweep = new DoubleAnimation(-4, 800, TimeSpan.FromMilliseconds(durationMs))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                };
                bandTransform.BeginAnimation(TranslateTransform.YProperty, sweep);
            }
            return;
        }

        _loopLayer.Visibility = Visibility.Visible;
        if (effect == "Pulse")
        {
            // 描边脉冲：只重绘细边框，比整卡填充便宜；粗细由「脉冲」设置控制。
            double thickness = Math.Max(1, Math.Min(8, style.LoopPulseThickness));
            _loopLayer.BorderBrush = brush;
            _loopLayer.BorderThickness = new Thickness(thickness);
        }
        else
        {
            _loopLayer.Background = brush;
        }

        var pulse = new DoubleAnimation(0.0, amplitude, TimeSpan.FromMilliseconds(durationMs / 2))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        _loopLayer.BeginAnimation(UIElement.OpacityProperty, pulse);
    }

    void StartContourLoop(double styleSpeed)
    {
        if (_backgroundSaving) return;
        if (_contourHost.Visibility != Visibility.Visible) return;

        // 原地形变：phase 只改变两套固定地形场的混合权重，不移动噪声坐标。
        // 速度 1.0 = 10 秒一个形变周期；2.0 约 5 秒，0.5 约 20 秒。
        _contourSpeed = Math.Max(0.1, Math.Min(4.0, styleSpeed));

        if (_contourTimer is null)
        {
            // 130ms（约 8fps）在等高线上会明显一顿一顿；30fps 配合后台几何生成，
            // 相位推进按真实经过时间计算，UI 偶发卡顿不会让动画越走越慢。
            // 2.53.0 批次 D：前台模式降到 10fps，完全被遮住时干脆不推进（见 OnContourTick）。
            _contourTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(ContourBaseIntervalMs)
            };
            _contourTimer.Tick += (s, e) => OnContourTick();
        }
        if (!_contourTimer.IsEnabled)
        {
            _contourWatch.Restart();
            _contourTimer.Start();
        }
    }

    /// <summary>1.0x 的等高线形变周期（毫秒）；与 StyleSettings.ContourPeriodSeconds 保持一致。</summary>
    const double ContourBasePeriodMs = 10000.0;

    /// <summary>等高线的基准出帧间隔（约 30fps）。</summary>
    const double ContourBaseIntervalMs = 33.0;

    /// <summary>
    /// 完全被设置窗盖住时的巡检间隔：不推进相位、不重建几何，只等遮挡解除。
    /// 250ms 足够快（设置窗关掉后 1 秒内恢复）又不会每 33ms 白醒一次 UI 线程。
    /// </summary>
    const double ContourOccludedIntervalMs = 250.0;

    /// <summary>
    /// 上一轮是否处于降载：降载结束后的第一帧先空着，避免等高线与渲染调度 / 音频 / 玻璃泵
    /// 在同一个 UI 帧里一起重启（报告 §P1-05「恢复时错峰」）。
    /// </summary>
    bool _contourShedWasActive;

    /// <summary>
    /// 等高线的一轮：按 <see cref="UiLoadShed"/> 的档位决定出帧间隔与是否推进相位。
    ///
    /// 为什么改定时器间隔而不是"每帧跳过"：出帧节奏就是相位推进的节奏，
    /// 直接把间隔拉到 100ms，连 Dispatcher 调度都省下来，且相位仍按真实经过时间推进，
    /// 形变速度不变（不会看起来变慢）。
    /// </summary>
    void OnContourTick()
    {
        UiLoadShedLevel level = UiLoadShed.LevelFor(this);
        bool shed = level != UiLoadShedLevel.None;
        bool resumeAfterShed = _contourShedWasActive && !shed;
        _contourShedWasActive = shed;

        double intervalMs = level switch
        {
            UiLoadShedLevel.Occluded => ContourOccludedIntervalMs,
            UiLoadShedLevel.Foreground => ContourDecoration.ShedIntervalMs,
            _ => ContourBaseIntervalMs
        };
        var interval = TimeSpan.FromMilliseconds(intervalMs);
        if (_contourTimer is not null && _contourTimer.Interval != interval) _contourTimer.Interval = interval;

        if (resumeAfterShed || level == UiLoadShedLevel.Occluded)
        {
            // 相位停在原地：恢复时从这里继续，不补帧、不跳变。
            _contourWatch.Restart();
            return;
        }

        double elapsed = _contourWatch.IsRunning ? _contourWatch.Elapsed.TotalMilliseconds : intervalMs;
        _contourWatch.Restart();
        // 休眠 / 卡顿后不要一次跳过半个周期，最多按 100ms 推进。
        if (elapsed < 0) elapsed = 0;
        if (elapsed > 100) elapsed = 100;

        _contourPhase += (2.0 * Math.PI * elapsed / ContourBasePeriodMs) * _contourSpeed;
        if (_contourPhase > 2.0 * Math.PI) _contourPhase -= 2.0 * Math.PI;
        // 重建节奏（量化 / 闸门）由 ContourDecoration 按速度 + 实测生成耗时自适应：
        // 低速率不再被 1/256 量化压到约 5fps。
        _contourLayer.SetPhase(_contourPhase, _contourSpeed);
    }

    void StopContourLoop()
    {
        if (_contourTimer is not null && _contourTimer.IsEnabled) _contourTimer.Stop();
        _contourWatch.Stop();
    }

    /// <summary>
    /// 离屏预览专用：预览 surface 从未加入可视树，<c>Unloaded</c> 永远不会触发。
    /// 渲染完成后必须显式停掉所有持续动画与定时器——否则隐藏设置窗后等高线仍按 33ms
    /// 唤醒 UI 线程，且每次重建预览 surface 都会再起一个定时器（B-02 的累积泄漏）。
    /// </summary>
    internal void StopPreviewAnimations()
    {
        StopContourLoop();
        _particleLayer.Stop();
        _loopLayer.BeginAnimation(UIElement.OpacityProperty, null);
        _loopLayer.Visibility = Visibility.Collapsed;
        _loopBand.BeginAnimation(UIElement.OpacityProperty, null);
        _loopBand.Visibility = Visibility.Collapsed;
        if (_loopBand.RenderTransform is TranslateTransform band)
            band.BeginAnimation(TranslateTransform.YProperty, null);
    }

    /// <summary>
    /// D3 后台节省：卡片被其它进程窗口完全盖住时，由宿主切换这一档。
    ///
    /// 只停动效，不碰文字、数据与可视树：数据刷新、SetText 与布局都照常执行，
    /// 移开遮挡时画布上已经是最新值，不需要补一帧。恢复按最近一次 Apply 的样式重起循环动效；
    /// 粒子不重放——那句话已完整显示，重播只是再抖一次。全程不调用任何 Dispose。
    /// </summary>
    internal void SetBackgroundSaving(bool saving)
    {
        if (_backgroundSaving == saving) return;
        _backgroundSaving = saving;

        if (saving)
        {
            // 先置位再停：粒子层 Stop() 会同步回发 Finished，
            // OnParticleFinished 里的 MaybePlayParticle 必须看到「已省电」才不会再起一轮。
            StopLoopMotion();
            _particlePending = false;
            _particleLayer.Stop();
            _canvas.ClearHiddenChars();
            return;
        }

        _lastParticleText = _canvas.Text;
        if (_lastSettings is null) return;
        ApplyLoopMotion(_lastSettings.Style, ThemeResolver.Resolve(_lastSettings.Style));
    }

    /// <summary>当前是否处于后台节省档（宿主与自检用来核对状态，不参与绘制）。</summary>
    internal bool BackgroundSaving => _backgroundSaving;

    /// <summary>武陵纸纹固定种子：纹样只生成一次并冻结，固定种子保证每次打开/重启都一致。</summary>
    const int WulingPaperSeed = 0x57554C;   // "WUL"

    /// <summary>武陵砖纹固定种子；约束不满足时按 +attempt 派生重采样，仍可复现。</summary>
    const int WulingBrickSeed = 0x57554B;   // "WUK"

    /// <summary>砖纹单格边长（DIP，0.5 密度时）；4×4 一格 tile = 120px。</summary>
    const double BrickCellSize = 30;

    internal static DrawingBrush BuildDecorationBrush(string kind, Color color, double density)
    {
        double densityValue = Math.Max(0.0, Math.Min(2.0, density));
        double factor = densityValue <= 1.0
            ? 1.6 - 1.2 * densityValue
            : Math.Max(0.18, 0.4 / densityValue);
        double size;
        Drawing drawing;

        switch (kind)
        {
            case "Grid":
                size = 24 * factor;
                drawing = Stroked(new GeometryGroup
                {
                    Children =
                    {
                        new LineGeometry(new Point(0, 0), new Point(size, 0)),
                        new LineGeometry(new Point(0, 0), new Point(0, size))
                    }
                }, color);
                break;

            case "Scanline":
                size = 4 * factor;
                drawing = Stroked(new LineGeometry(new Point(0, 0), new Point(size, 0)), color);
                break;

            case "Hatch":
                size = 12 * factor;
                drawing = Stroked(new LineGeometry(new Point(0, size), new Point(size, 0)), color);
                break;

            case "Halftone":
                size = 8 * factor;
                var dot = new SolidColorBrush(color);
                dot.Freeze();
                drawing = new GeometryDrawing(dot, null,
                    new EllipseGeometry(new Point(size / 2, size / 2), 1.1, 1.1));
                break;

            case "Wuling":
                {
                    // 武陵纸纹：固定种子随机短纤维 + 细点，tile 96px、20–30 个元素；
                    // 位置/方向/长度/透明度都轻微扰动，避免出现规则网格式的“假纸”。
                    size = 96 * factor;
                    drawing = BuildWulingPaperDrawing(color, size);
                    break;
                }

            case "WulingBrick":
                {
                    // 武陵砖纹：4×4 方砖，部分砖只有一个角内凹（以该角为圆心、半径半格的
                    // 四分之一圆缺口）；固定种子，内凹角格点保持 8 邻域不相邻。
                    size = 4 * BrickCellSize * factor;
                    drawing = BuildWulingBrickDrawing(color, size / 4);
                    break;
                }

            default:
                return null;
        }

        var brush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, size, size),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }

    static Drawing Stroked(Geometry geometry, Color color, double thickness = 1)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness);
        pen.Freeze();
        var drawing = new GeometryDrawing(null, pen, geometry);
        drawing.Freeze();
        return drawing;
    }

    /// <summary>只改 alpha、保留色相：纸纹的纤维与淡墨分成两档，避免同一种力度铺满。</summary>
    static Color Fade(Color color, double factor)
    {
        double alpha = Math.Max(0.0, Math.Min(1.0, factor));
        return Color.FromArgb((byte)Math.Round(color.A * alpha), color.R, color.G, color.B);
    }

    /// <summary>
    /// 武陵纸纹：固定种子生成 20–30 根短纤维/细点，tile 内随机分布；跨 tile 边界的纤维
    /// 在对侧复制一份，保证平铺后不出现 96px 一断的接缝。低 alpha，只做纸感。
    /// </summary>
    static DrawingGroup BuildWulingPaperDrawing(Color color, double size)
    {
        var rng = new Random(WulingPaperSeed);
        var group = new DrawingGroup();
        int count = 20 + rng.Next(11);

        for (int i = 0; i < count; i++)
        {
            double x = rng.NextDouble() * size;
            double y = rng.NextDouble() * size;
            double alpha = 0.25 + rng.NextDouble() * 0.6;

            if (rng.Next(4) == 0)
            {
                // 细点：纸张上的短纤维结节，比线更小更圆。
                double radius = 0.45 + rng.NextDouble() * 0.45;
                var dotBrush = new SolidColorBrush(Fade(color, alpha));
                dotBrush.Freeze();
                var dot = new GeometryDrawing(dotBrush, null, new EllipseGeometry(new Point(x, y), radius, radius));
                dot.Freeze();
                group.Children.Add(dot);
                continue;
            }

            double angle = rng.NextDouble() * Math.PI * 2;
            double length = 6 + rng.NextDouble() * 20;
            double thickness = 0.45 + rng.NextDouble() * 0.5;
            var start = new Point(x, y);
            var end = new Point(x + Math.Cos(angle) * length, y + Math.Sin(angle) * length);
            Color fiberColor = Fade(color, alpha);

            for (int ox = -1; ox <= 1; ox++)
            {
                for (int oy = -1; oy <= 1; oy++)
                {
                    var a = new Point(start.X + ox * size, start.Y + oy * size);
                    var b = new Point(end.X + ox * size, end.Y + oy * size);
                    if (!SegmentTouchesTile(a, b, size)) continue;
                    group.Children.Add(Stroked(new LineGeometry(a, b), fiberColor, thickness));
                }
            }
        }

        return group;
    }

    /// <summary>线段包围盒是否与 [0,size]² 相交（含 1px 余量）；用于判断纸纤维是否需要跨 tile 复制。</summary>
    static bool SegmentTouchesTile(Point a, Point b, double size)
    {
        double minX = Math.Min(a.X, b.X);
        double maxX = Math.Max(a.X, b.X);
        double minY = Math.Min(a.Y, b.Y);
        double maxY = Math.Max(a.Y, b.Y);
        return maxX >= -1 && minX <= size + 1 && maxY >= -1 && minY <= size + 1;
    }

    /// <summary>
    /// 武陵砖纹：4×4 方砖，普通砖 + 单角内凹砖（该角被半径半格的四分之一圆切掉）。
    /// 内凹角格点 = (方块列/行 + 角位置)，任意两个格点不能在 8 邻域内相邻；候选角冲突就换角，
    /// 整块校验失败则换盐重采样。固定种子，结果可复现。
    /// </summary>
    static DrawingGroup BuildWulingBrickDrawing(Color color, double cell)
    {
        const int side = 4;
        int[] chosen = new int[side * side];

        for (int attempt = 0; attempt < 8; attempt++)
        {
            var rng = new Random(WulingBrickSeed + attempt);
            var candidate = new int[side * side];
            var notches = new List<Point>(side * side);

            int[] order = new int[side * side];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Shuffle(order, rng);

            foreach (int index in order)
            {
                if (rng.NextDouble() > 0.62) continue;   // 大部分砖保持完整，图案更克制
                int[] corners = { 0, 1, 2, 3 };
                Shuffle(corners, rng);

                int col = index % side;
                int row = index / side;
                foreach (int corner in corners)
                {
                    int px = col + (corner == 1 || corner == 2 ? 1 : 0);
                    int py = row + (corner == 2 || corner == 3 ? 1 : 0);
                    if (HasNearbyNotch(notches, px, py)) continue;
                    candidate[index] = corner + 1;       // 1..4；0 = 普通砖
                    notches.Add(new Point(px, py));
                    break;
                }
            }

            if (!NotchesValid(notches)) continue;
            chosen = candidate;
            break;
        }

        var group = new DrawingGroup();
        Color fill = Fade(color, 0.55);
        Color stroke = Fade(color, 0.95);
        for (int row = 0; row < side; row++)
        {
            for (int col = 0; col < side; col++)
            {
                double x = col * cell;
                double y = row * cell;
                int corner = chosen[row * side + col];
                Geometry geometry = corner > 0
                    ? BuildBrickCell(x, y, cell, corner - 1)
                    : new RectangleGeometry(new Rect(x, y, cell, cell));
                group.Children.Add(Filled(geometry, fill, stroke, 1));
            }
        }

        return group;
    }

    /// <summary>单块砖：普通方形或一个内凹角。corner：0=左上 / 1=右上 / 2=右下 / 3=左下。</summary>
    static Geometry BuildBrickCell(double x, double y, double cell, int corner)
    {
        double r = cell / 2;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            switch (corner)
            {
                case 0: // 左上：从左边中点凹到上边中点
                    ctx.BeginFigure(new Point(x, y + r), true, true);
                    ctx.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                    ctx.LineTo(new Point(x + cell, y), true, false);
                    ctx.LineTo(new Point(x + cell, y + cell), true, false);
                    ctx.LineTo(new Point(x, y + cell), true, false);
                    break;
                case 1: // 右上
                    ctx.BeginFigure(new Point(x, y), true, true);
                    ctx.LineTo(new Point(x + r, y), true, false);
                    ctx.ArcTo(new Point(x + cell, y + r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                    ctx.LineTo(new Point(x + cell, y + cell), true, false);
                    ctx.LineTo(new Point(x, y + cell), true, false);
                    break;
                case 2: // 右下
                    ctx.BeginFigure(new Point(x, y), true, true);
                    ctx.LineTo(new Point(x + cell, y), true, false);
                    ctx.LineTo(new Point(x + cell, y + r), true, false);
                    ctx.ArcTo(new Point(x + r, y + cell), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                    ctx.LineTo(new Point(x, y + cell), true, false);
                    break;
                default: // 左下
                    ctx.BeginFigure(new Point(x, y), true, true);
                    ctx.LineTo(new Point(x + cell, y), true, false);
                    ctx.LineTo(new Point(x + cell, y + cell), true, false);
                    ctx.LineTo(new Point(x + r, y + cell), true, false);
                    ctx.ArcTo(new Point(x, y + r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                    break;
            }
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>低 alpha 填充 + 细描边的几何图元：砖纹要“面很淡、线很细”。</summary>
    static Drawing Filled(Geometry geometry, Color fill, Color stroke, double thickness)
    {
        var fillBrush = new SolidColorBrush(fill);
        fillBrush.Freeze();
        var pen = new Pen(new SolidColorBrush(stroke), thickness);
        pen.Freeze();
        var drawing = new GeometryDrawing(fillBrush, pen, geometry);
        drawing.Freeze();
        return drawing;
    }

    static void Shuffle(int[] values, Random rng)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }

    static bool HasNearbyNotch(List<Point> notches, int px, int py)
    {
        foreach (Point p in notches)
        {
            if (Math.Abs(p.X - px) <= 1 && Math.Abs(p.Y - py) <= 1) return true;
        }
        return false;
    }

    static bool NotchesValid(List<Point> notches)
    {
        for (int i = 0; i < notches.Count; i++)
        {
            for (int j = i + 1; j < notches.Count; j++)
            {
                if (Math.Abs(notches[i].X - notches[j].X) <= 1
                    && Math.Abs(notches[i].Y - notches[j].Y) <= 1) return false;
            }
        }
        return true;
    }

    static BitmapImage LoadImage(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex)
        {
            Log.Warn($"加载背景图片失败: {ex.Message}");
            return null;
        }
    }

    // ==================== 毛玻璃 ====================

    /// <summary>设置玻璃底图（已经在 CPU 上模糊好的小图，直接铺满卡片）。</summary>
    public void SetGlass(ImageSource image)
    {
        if (image is null)
        {
            ClearGlass();
            return;
        }

        _glassLayer.Child = null;

        // G-19 / G-17：同一张取样图（GlassFeed 的复用 WriteableBitmap）不重建画刷 ——
        // 位图内容更新会由 WPF 自动重绘；换图（尺寸变化）时才换画刷。
        if (_glassBrush is null || !ReferenceEquals(_glassBrush.ImageSource, image))
        {
            var brush = new ImageBrush(image)
            {
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };

            // G-17 修复：Freezable 是级联的——冻结 ImageBrush 会把作为子对象的
            // WriteableBitmap 一起冻结，下一帧 WritePixels 就会抛 “IsFrozen 必须为 false”。
            // 只有真正的不可变图源（背景图 BitmapImage 等）才冻结画刷。
            if (!(image is WriteableBitmap) && brush.CanFreeze) brush.Freeze();

            _glassBrush = brush;
            _glassLayer.Background = brush;

            // 取样图很小（几十像素），放大时用高质量插值，边缘不会出现方块。
            // 画刷复用时这条静态属性已经设过，不必每帧再设。
            RenderOptions.SetBitmapScalingMode(_glassLayer, BitmapScalingMode.HighQuality);
        }

        _glassLayer.Visibility = Visibility.Visible;
    }

    public void ClearGlass()
    {
        _glassBrush = null;
        _glassLayer.Background = null;
        _glassLayer.Child = null;
        _glassLayer.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// W3-05：把兼容取样拿到的 Bgr32 像素写进复用的位图再交给 <see cref="SetGlass"/>。
    /// 尺寸不变时位图实例不变，<see cref="SetGlass"/> 里的画刷也就不会重建。
    /// 必须在 UI 线程调用（WriteableBitmap 有线程归属）。
    /// </summary>
    public void SetGlassPixels(byte[] pixels, int width, int height)
    {
        if (pixels is null || width <= 0 || height <= 0)
        {
            ClearGlass();
            return;
        }

        int stride = width * 4;
        if (pixels.Length < stride * height)
        {
            GlassPixelShortage.Failure($"像素缓冲 {pixels.Length} 字节 < {stride * height}（{width}x{height}）");
            return;
        }

        if (_glassPixels is null || _glassPixels.PixelWidth != width || _glassPixels.PixelHeight != height)
        {
            _glassPixels = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
            // --perf 的 GlassBitmap 只在真的分配时 +1：尺寸稳定后这条计数应变成常数。
            PerformanceProbe.GlassBitmap();
        }

        _glassPixels.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
        SetGlass(_glassPixels);
    }

    public static Stretch ParseStretch(string value)
    {
        switch (Settings.NormalizeStretch(value))
        {
            case "Uniform": return Stretch.Uniform;
            case "Fill": return Stretch.Fill;
            case "None": return Stretch.None;
            default: return Stretch.UniformToFill;
        }
    }

    // ==================== 颜色 ====================

    public static TextAlignment ParseAlignment(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return TextAlignment.Left;
        switch (value.Trim().ToLowerInvariant())
        {
            case "center": return TextAlignment.Center;
            case "right": return TextAlignment.Right;
            case "justify": return TextAlignment.Justify;
            case "card":
            case "follow":
            case "followcard": return TextAlignment.Left;
            default: return TextAlignment.Left;
        }
    }

    public static SolidColorBrush GetBrush(string hex, double opacity)
    {
        string key = $"{(hex ?? "#000000")}|{opacity:0.00}";
        if (BrushCache.TryGetValue(key, out var cached)) return cached;

        Color color = ParseColor(hex);
        color.A = (byte)Math.Round(Math.Max(0, Math.Min(1, opacity)) * 255);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        BrushCache[key] = brush;
        return brush;
    }

    /// <summary>解析颜色；非法值返回白色（取色预览等“总能画出来”的场景用）。</summary>
    public static Color ParseColor(string hex) => ParseColor(hex, Colors.White);

    /// <summary>解析颜色；非法值返回 <paramref name="fallback"/>。唯一实现委托给 <see cref="ColorCode"/>。</summary>
    public static Color ParseColor(string hex, Color fallback)
    {
        if (!ColorCode.TryParse(hex, out var a, out var r, out var g, out var b)) return fallback;
        return Color.FromArgb(a, r, g, b);
    }
}
