using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>渲染调度需要宿主提供的状态与动作。</summary>
internal interface IRenderHost
{
    Settings Settings { get; }
    IList<CardSlot> Cards { get; }
    KeyHistory Keys { get; }
    bool OverlayVisible { get; }
    bool IntroRunning { get; }

    bool IsIntroCard(CardSlot slot);
    void IntroLayoutChanged();
    void LayoutIfNeeded();
    void ReleaseContent(CardSlot slot);
    void ShowCard(CardSlot slot, string text);
}

/// <summary>
/// 渲染调度：120ms 渲染定时器、采样快照、每帧共享变量表、卡片文字 / 占位渲染，
/// 以及「内容 / 样式签名变了要不要重建」的刷新调度。
///
/// 从 <see cref="OverlayController"/> 抽出来（2026-11 审阅第三批第 12 项）：
/// 控制器只保留“哪个卡片该显示 / 隐藏”，这里负责“显示什么、多久重画一次”。
/// 变量表与采样快照只有这一份真相，别的组件只读，不再各存一份。
/// </summary>
internal sealed class RenderScheduler : IDisposable
{
    const int RenderIntervalMs = 120;

    /// <summary>
    /// 2.53.0 批次 D：前台模式（设置窗 / 命令行 / 弹窗可见）下的文字刷新间隔。
    ///
    /// 为什么可以慢到 500ms：这一层只负责「卡片文字 / 占位符重画」，内容来源是 1 秒一次的
    /// 采样快照与时钟（时钟自己按分钟走）。用户此刻在前台窗口里操作，看不到背后卡片换了哪个数字；
    /// 但设置窗关掉的一瞬间必须已经是最新数据——所以下限仍保持 2fps，不是停表。
    /// </summary>
    const int ShedRenderIntervalMs = 500;

    // 渲染失败日志节流（审阅 §7.2 第 6 条）：渲染循环 120ms 一轮，失败不节流约 8 条/秒，
    // 叠加 1MB 日志上限会很快挤掉历史。按卡片 id 各维护一个节流器：
    // 首次失败 Warn、恢复记一条 Info、持续失败每 30s 最多一条。
    const double RenderFailureIntervalMs = 30000;

    readonly IRenderHost _host;
    readonly Dispatcher _dispatcher;
    readonly Dictionary<string, LogThrottle> _renderThrottles =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>最近一次「定时器驱动」的渲染时刻，用于前台模式降低刷新频率。</summary>
    DateTime _lastTimerTickUtc = DateTime.MinValue;

    /// <summary>
    /// 上一轮是否处于降载（含遮挡）：降载结束后的第一帧先空着，避免渲染调度与
    /// 音频 / 等高线 / 玻璃泵在同一个 UI 帧里一起重启（报告 §P1-05「恢复时错峰」）。
    /// </summary>
    bool _shedWasActive;

    /// <summary>
    /// G-18：模块契约回调（RefreshIntervalMs / 内容签名序列化）在渲染循环里高频执行，
    /// 抛错时过去被空 catch 吞掉；这里按「状态转移 + 60 秒补记」留痕。
    /// </summary>
    static readonly LogThrottle _moduleFailure = new("卡片模块契约", 60000);

    DispatcherTimer _timer;
    MetricsSnapshot _last = new();
    bool _hasSnapshot;

    public RenderScheduler(IRenderHost host, Dispatcher dispatcher)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dispatcher = dispatcher ?? Dispatcher.CurrentDispatcher;
    }

    /// <summary>首帧采样已经回来（标题为 false 时卡片显示占位符而不是假数据）。</summary>
    public bool HasSnapshot => _hasSnapshot;

    /// <summary>当前采样快照；创建富内容时作为初始上下文。</summary>
    public MetricsSnapshot LastSnapshot => _last;

    /// <summary>每次 Start 都把上一轮快照丢掉：新会话首帧仍先显示占位符。</summary>
    public void ResetSnapshot()
    {
        _last = new MetricsSnapshot();
        _hasSnapshot = false;
    }

    public void Start()
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(RenderIntervalMs)
            };
            // 定时器驱动的一轮与「事件触发的一轮」走不同的降频规则，所以分开入口。
            _timer.Tick += (s, e) => RenderTimerTick();
        }

        _timer.Start();
    }

    // 释放路径：计时器可能已随 Dispatcher 关闭，交给 SafeRelease 记录（X-9）。
    public void Stop() =>
        SafeRelease.Run(() =>
        {
            if (_timer is not null) _timer.Stop();
        }, "渲染定时器");

    public void Dispose() => Stop();

    public void RenderNow() => RenderFrame(fromTimer: false);

    /// <summary>定时器驱动的一轮：前台模式下按 <see cref="ShedRenderIntervalMs"/> 降频。</summary>
    void RenderTimerTick() => RenderFrame(fromTimer: true);

    void RenderFrame(bool fromTimer)
    {
        if (!_host.OverlayVisible) return;

        bool shed = UiLoadShed.Active;
        bool resumeAfterShed = _shedWasActive && !shed;
        _shedWasActive = shed;

        if (fromTimer)
        {
            DateTime stamp = DateTime.UtcNow;
            // 事件驱动的一轮（模块请求重画、换设置）不受这个间隔限制：它本身就很稀疏，
            // 而且往往是用户刚做了操作，必须立刻反映到卡片上。
            if (shed && (stamp - _lastTimerTickUtc).TotalMilliseconds < ShedRenderIntervalMs) return;
            _lastTimerTickUtc = stamp;
        }

        // 恢复错峰：降载结束后的第一帧先空着，让玻璃泵 / 等高线 / 音频各自按自己的节奏回来，
        // 而不是所有泵在同一个 UI 帧里一起重启（报告 §P1-05 修复方向最后一条）。
        if (resumeAfterShed) return;

        IDictionary<string, object> shared = null;
        DateTime now = DateTime.UtcNow;

        // 交互卡（命令行）自己管刷新，靠下面循环里的 IsInteractive 跳过；
        // 这里不能再按命令行状态整块返回，否则命令行一开，其它常驻卡片的文字就停更了。
        foreach (CardSlot slot in _host.Cards)
        {
            if (!slot.Shown || slot.Module.IsInteractive) continue;
            if (slot.Rich is not null) continue;   // 富内容（图片 / 视频）不需要逐帧刷新文字
            if (_host.IsIntroCard(slot) && _host.IntroRunning) continue;

            // 2.53.0 批次 D：被设置窗完全盖住的卡片，文字刷了也看不见，直接跳过；
            // 露在外面的照常刷新（部分露出 = 用户看得见，不能冻结）。
            if (UiLoadShed.IsOccluded(slot.Window)) continue;

            // 模块可以声明「最快多久重画一次」：时钟不必按 8 帧/秒重算模板。
            int interval = 0;
            try
            {
                interval = slot.Module.RefreshIntervalMs(slot.Config);
            }
            catch (Exception ex)
            {
                // 卡片自己声明的刷新间隔抛错：按 0（每轮都渲染）继续，保证内容仍然更新；
                // 但这是模块契约违约，必须让卡片作者看得到。
                _moduleFailure.Failure($"{ThrottleKey(slot)} RefreshIntervalMs 抛错: {ex.Message}（按 0 继续）");
                interval = 0;
            }

            if (_hasSnapshot && interval > 0 &&
                (now - slot.LastRenderUtc).TotalMilliseconds < interval)
                continue;

            if (shared is null) shared = BuildFrameVariables();

            // 首帧采样还没回来时显示占位符，不要把 "0.0%" 这种假数据显示给用户。
            slot.Window.SetText(_hasSnapshot ? RenderCardText(slot, shared) : RenderPlaceholderText(slot), false);
            slot.LastRenderUtc = now;
        }

        _host.LayoutIfNeeded();
    }

    public void OnSnapshot(MetricsSnapshot snapshot)
    {
        _last = snapshot;
        _hasSnapshot = !snapshot.Warmup;

        if (_host.IntroRunning)
        {
            // 动画期间不刷新内容，但可以按真实数据把整块尺寸先撑好，
            // 这样动画结束时不会突然变宽、文字位置也不会跳。
            _dispatcher.BeginInvoke(new Action(_host.IntroLayoutChanged), DispatcherPriority.Background);
            return;
        }

        _dispatcher.BeginInvoke(new Action(RenderNow), DispatcherPriority.Background);
    }

    /// <summary>
    /// 一帧只建一次变量表：同一帧里所有文字卡片共用，时间 / 采样值完全一致。
    /// 用只读包装，避免某个模块顺手改写变量串到别的卡片。
    /// </summary>
    IDictionary<string, object> BuildFrameVariables()
    {
        try
        {
            return new ReadOnlyDictionary<string, object>(Variables.Build(_last, _host.Settings, _host.Keys));
        }
        catch (Exception ex)
        {
            Log.Warn($"变量表构建失败: {ex.Message}");
            return null;
        }
    }

    public string RenderCardText(CardSlot slot) => RenderCardText(slot, null);

    /// <summary>用一帧里已经建好的变量表渲染（<paramref name="sharedVariables"/> 为 null 时自己建一份）。</summary>
    public string RenderCardText(CardSlot slot, IDictionary<string, object> sharedVariables)
    {
        if (slot is null || slot.Module.IsInteractive) return "";

        try
        {
            string text = slot.Module.Render(
                new CardRenderContext(_host.Settings, _last, _host.Keys, slot.Config, sharedVariables, slot.Host));

            // 恢复打点：只有真的从失败状态恢复才会记一条 Info，正常渲染没有额外输出。
            if (_renderThrottles.TryGetValue(ThrottleKey(slot), out var throttle)) throttle.Success();

            return text;
        }
        catch (Exception ex)
        {
            GetRenderThrottle(slot).Failure(ex.Message);
            return "(渲染失败)";
        }
    }

    /// <summary>首帧采样还没回来：所有占位符换成 ---，避免显示一堆假的 0。</summary>
    public string RenderPlaceholderText(CardSlot slot)
    {
        if (slot is null || slot.Module.IsInteractive) return "";

        try
        {
            return TemplateEngine.RenderPlaceholder(CardTemplate(slot), "---");
        }
        catch (Exception ex)
        {
            // 首帧占位符失败时卡片会显示空白：行为保持不变（不显示假的 0），但原因必须留痕。
            // 复用该卡片的渲染节流器，避免采样每轮失败时刷屏（与正式渲染路径同一口径）。
            GetRenderThrottle(slot).Failure($"占位符渲染失败: {ex.Message}");
            return "";
        }
    }

    public string CardTemplate(CardSlot slot)
    {
        string content = slot.Config is null ? null : slot.Config.Content;
        return string.IsNullOrWhiteSpace(content) ? slot.Module.DefaultContent : content;
    }

    /// <summary>
    /// 内容维度：种类、模板、本卡自己的设置（Extras）。变了才重建控件。
    /// 序列化成字符串快照存进 <see cref="CardSlot.ContentSignature"/>——设置页在副本上改、
    /// 点「应用」时才换成新对象，旧值只能靠快照记住。
    /// </summary>
    sealed class ContentInputs
    {
        public string Kind;
        public string Content;
        public Dictionary<string, object> Extras;
    }

    /// <summary>
    /// 样式维度：所有卡片共用的外观、CLI 尺寸、圆角与投影。
    /// 只有样式变化时走 <see cref="ICardStyleAware.ApplyStyle"/>（支持就地换肤就不重建），
    /// 不支持的模块仍回退到重建。
    /// </summary>
    sealed class StyleInputs
    {
        public StyleSettings Style;
        public CliSettings Cli;
        public double CornerRadius;
        public bool Shadow;
    }

    public string ContentSignature(CardSettings config)
    {
        if (config is null) return "";

        var inputs = new ContentInputs
        {
            Kind = config.Kind,
            Content = config.Content,
            Extras = config.Extras
        };

        try { return Json.Serialize(inputs); }
        catch (Exception ex)
        {
            // 序列化失败：当作「变了」，走重建，宁可贵一点也不要留下陈旧内容。
            // 但失败本身要可见，否则卡片配置里放了个序列化不了的字段会表现为「设置不生效」。
            _moduleFailure.Failure($"内容签名序列化失败: {ex.Message}");
            return null;
        }
    }

    public string StyleSignature()
    {
        Settings settings = _host.Settings;
        var inputs = new StyleInputs
        {
            Style = settings.Style,
            Cli = settings.Cli,
            CornerRadius = settings.Overlay.CornerRadius,
            Shadow = settings.Overlay.Shadow
        };

        try { return Json.Serialize(inputs); }
        catch (Exception ex)
        {
            _moduleFailure.Failure($"样式签名序列化失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 设置应用后刷新一张仍然存在的卡片：内容 / 样式签名没变就只喂新数据，
    /// 只变样式时优先就地换肤，内容相关设置变了才释放并重建富内容。
    /// </summary>
    public void RefreshSlot(CardSlot slot, CardSettings config)
    {
        if (slot is null || config is null) return;

        string contentKey = ContentSignature(config);
        string styleKey = StyleSignature();

        // 内容没变（改名字 / 热键 / 间距 / 只改外观）：不重建控件。
        // 视频不重启、动图不回第一帧、AI 对话的历史也还在。
        bool sameContent = slot.Content is not null &&
                           slot.Rich is not null &&
                           contentKey is not null &&
                           string.Equals(slot.ContentSignature, contentKey, StringComparison.Ordinal);

        bool sameStyle = styleKey is not null &&
                         string.Equals(slot.StyleSignature, styleKey, StringComparison.Ordinal);

        slot.ContentSignature = contentKey;
        slot.StyleSignature = styleKey;

        var context = new CardRenderContext(_host.Settings, _last, _host.Keys, config, null, slot.Host);

        if (sameContent && sameStyle)
        {
            slot.Window.RefreshSettings(slot.Dialog);

            try { slot.Rich.UpdateContent(slot.Content, context); }
            catch (Exception ex)
            {
                Log.Warn($"卡片内容刷新失败({config.Name}): {ex.Message}");
            }
        }
        else if (sameContent)
        {
            // 只改了外观 / CLI 尺寸：支持就地换肤的模块直接套新样式，不销毁内容。
            var styleAware = slot.Module as ICardStyleAware;
            if (styleAware is not null)
            {
                slot.Window.RefreshSettings(slot.Dialog);

                // 富内容卡的底色 / 不透明度 / 圆角 / 投影由 OverlaySurface 画；
                // 只调模块 ApplyStyle 的话，媒体卡与 CLI 卡会一直保留旧的外观。
                slot.Window.RefreshSurface(slot.Dialog);

                try { styleAware.ApplyStyle(slot.Content, context); }
                catch (Exception ex)
                {
                    Log.Warn($"卡片换肤失败({config.Name}): {ex.Message}");
                }
            }
            else
            {
                // 模块没实现就地换肤（CLI 面板的样式是构造期固化的）：回退到重建。
                _host.ReleaseContent(slot);

                if (slot.Shown)
                {
                    if (slot.Rich is not null) _host.ShowCard(slot, "");
                    else slot.Window.Apply(slot.Dialog, RenderCardText(slot), slot.Config);
                }
                else
                {
                    slot.Window.Apply(slot.Dialog, "", slot.Config);
                }
            }
        }
        else
        {
            // 内容相关设置变了（文件 / 工具 / 模型）：按新设置重建富内容。
            _host.ReleaseContent(slot);

            if (slot.Shown)
            {
                if (slot.Rich is not null) _host.ShowCard(slot, "");
                else slot.Window.Apply(slot.Dialog, RenderCardText(slot), slot.Config);
            }
            else
            {
                slot.Window.Apply(slot.Dialog, "", slot.Config);
            }
        }
    }

    string ThrottleKey(CardSlot slot)
    {
        string id = slot.Config is null ? null : slot.Config.Id;
        return string.IsNullOrEmpty(id) ? "?" : id;
    }

    /// <summary>
    /// 每张卡片一个失败节流器。卡片删掉后条目保留（很小）：重建同名 / 同 id 的卡片沿用
    /// 节流状态，避免刚删又加时从「首次失败」重新刷一轮。
    /// </summary>
    LogThrottle GetRenderThrottle(CardSlot slot)
    {
        string key = ThrottleKey(slot);

        if (_renderThrottles.TryGetValue(key, out var throttle)) return throttle;

        string name = slot.Config is null || string.IsNullOrEmpty(slot.Config.Name) ? key : slot.Config.Name;
        throttle = new LogThrottle($"卡片渲染({name})", RenderFailureIntervalMs);
        _renderThrottles[key] = throttle;
        return throttle;
    }
}
