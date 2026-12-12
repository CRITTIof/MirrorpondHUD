using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 叠层卡片的布局：纵向一列、横向一条，排列全部由 <see cref="Settings.Overlay"/> 的三个字段决定
/// （<c>LayoutMode</c> / <c>HorizontalAnchor</c> / <c>VerticalAnchor</c>）。
///
/// 从 <see cref="OverlayController"/> 抽出来，控制器只负责“什么时候该排”，
/// 这里负责“怎么排”。坐标 / 显示器 / 对齐都只看 <see cref="Settings"/> 与卡片窗口。
/// 设计口径见 docs/design/layout-model-布局模型.md。
/// </summary>
internal sealed class CardLayoutCoordinator
{
    readonly IList<CardSlot> _cards;
    readonly Func<Settings> _settings;
    readonly Func<bool> _disposed;
    readonly Dispatcher _dispatcher;
    bool _scheduled;
    /// <summary>拖动期间暂停常规布局，避免窗口尺寸 / 内容变化把整叠拉回锚点。</summary>
    bool _suspended;
    /// <summary>最近一次被抓住的卡片：自动对齐以它为基准，其余卡片向它看齐。</summary>
    CardSlot _focus;
    /// <summary>本次拖动选定的左 / 右对齐；null = 未拖动过，按设置重新判断。</summary>
    string _alignOverride;
    /// <summary>上一次看到的水平对齐设置；设置被用户改过时清掉拖动选定的对齐。</summary>
    string _lastAlignSetting;
    /// <summary>上一次的布局方式：切换纵向 / 横向时缓存（右边缘、已知 X）必须作废。</summary>
    string _lastLayoutMode;
    /// <summary>
    /// 右对齐（纵/横都算）时真正固定的是右边缘：卡片内容变宽只向左长，整叠不会横向跳动。
    /// 锚点 / 对齐 / 卡片数量变化时才重新取一次。
    /// </summary>
    double _rightEdge;
    /// <summary>
    /// 横向布局下对齐到底部时固定的下边缘，与 <see cref="_rightEdge"/> 严格对称。
    /// 少了它，任意一张卡变高都会让整行上下跳一次。
    /// </summary>
    double _bottomEdge;
    /// <summary>最近一次布局算出的整叠最大宽度；EndDrag 用它重算右边缘（不能用 slot.Dialog 的副本）。</summary>
    double _stackWidth;
    /// <summary>最近一次横向布局算出的整行宽度；下边缘反算用。</summary>
    double _rowWidth;
    /// <summary>最近一次横向布局算出的整行高度（交叉轴对齐的基准）。</summary>
    double _rowHeight;
    double _lastAnchorX = double.NaN;
    int _lastCardCount = -1;
    string _lastAlign;
    bool _widthsComplete;
    /// <summary>每张卡上一次的 X。显隐动画期间保留它，只更新 Y，避免整排横向移动。</summary>
    readonly Dictionary<CardSlot, double> _knownX = new();

    /// <summary>T-9：堆叠超出工作区的告警节流（每 120ms 一次布局不能每条都写日志）。</summary>
    readonly LogThrottle _workAreaLog = new("卡片堆叠超出工作区", 30000);

    /// <summary>
    /// 2.45.4：长文本把卡片撑宽后，靠右锚点 / 右对齐会把窗口推出工作区，
    /// 用户看到的是"右边一截内容不见了"。宽度、高度各自用独立节流：
    /// 叠放高度正常（Success 会复位状态）时不能把宽度告警一起吞掉。
    /// </summary>
    readonly LogThrottle _cardWidthLog = new("卡片宽度超出工作区", 30000);
    readonly LogThrottle _cardHeightLog = new("卡片高度超出工作区", 30000);

    /// <summary>横向整行仍然塞不进工作区（横向不换行、不滚动，只能告警）。</summary>
    readonly LogThrottle _rowWidthLog = new("横向排列超出工作区", 30000);

    /// <summary>
    /// E1（J4-A2）：DIP 夹取之后又按物理像素夹回时打点。正常混合 DPI 下会零星出现
    /// （DIP→物理要取整两次），每 30s 汇总一条即可，不能每帧写日志。
    /// </summary>
    readonly LogThrottle _boundsLog = new("卡片外接矩形超出工作区", 30000);

    // ==================== J4-A2：逐卡串行动效 / 松手复位 ====================

    /// <summary>E3：松手复位时长（ease-out），与验收口径一致。</summary>
    internal const int SnapBackDurationMs = 180;

    /// <summary>串行队列的一项：卡片 + 这一步的动画时长。</summary>
    struct MotionStep
    {
        public CardSlot Slot;
        public int DurationMs;
    }

    readonly List<MotionStep> _motionQueue = new();
    DispatcherTimer _motionTimer;
    /// <summary>串行播放进度（只用于日志与验收取证：第几张 / 共几张）。</summary>
    int _motionPlayed;
    int _motionTotal;

    /// <summary>E3：松手复位进行中——常规布局写入全部挂起，只记一笔待补跑。</summary>
    bool _snapBackActive;
    bool _snapBackPending;
    DispatcherTimer _snapBackTimer;

    /// <summary>C6.2 自由布局：播种 / 应用 / 落位 / 回收 / Z 序都交给它，本类只做分发。</summary>
    readonly FreeLayoutHost _freeHost;

    /// <summary>自由布局运行时（供 OverlayController 触发播种 / 回收）。</summary>
    internal FreeLayoutHost FreeLayout => _freeHost;

    /// <summary>C6.2 网格层：每屏一窗，只在布局编辑态显示。依赖 <see cref="_freeHost"/> 的统一尺寸/矩形口径，必须在构造里晚于它创建。</summary>
    readonly GridLayerHost _gridLayer;

    internal GridLayerHost GridLayer => _gridLayer;

    /// <summary>宿主关闭时收掉网格窗口（隐藏态窗口不会自己退出）。</summary>
    internal void ShutdownGridLayer()
    {
        // J4-A2：逐卡 / 复位计时器挂在 Dispatcher 上，进程退出前必须停掉，
        // 否则最后一帧回调可能在窗口已释放后再写一次位置。
        ClearMotionQueue();
        StopSnapBack();
        _gridLayer.Dispose();
    }

    public CardLayoutCoordinator(IList<CardSlot> cards, Func<Settings> settings,
                                 Func<bool> disposed, Dispatcher dispatcher)
    {
        _cards = cards ?? throw new ArgumentNullException(nameof(cards));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _disposed = disposed ?? (() => false);
        _dispatcher = dispatcher ?? Dispatcher.CurrentDispatcher;
        _freeHost = new FreeLayoutHost(this, _settings, _cards);
        _gridLayer = new GridLayerHost(_freeHost);
    }

    /// <summary>窗口尺寸变化 / 模块请求布局时合并到下一次 Render 优先级执行。</summary>
    public void Schedule()
    {
        if (_suspended || _scheduled || _disposed()) return;
        _scheduled = true;

        _dispatcher.BeginInvoke(new Action(() =>
        {
            _scheduled = false;
            if (_disposed() || _suspended) return;
            SyncHeights();
            Layout();
        }), DispatcherPriority.Render);
    }

    /// <summary>
    /// 从锚点开始按顺序排卡片，间距取每张卡片自己的 Spacing。
    /// T-10：这里不再清 <see cref="_alignOverride"/>——拖动选定的对齐要一直有效到用户
    /// 下一次拖动（<see cref="BeginDrag"/> 才更新），否则高度变化触发的常规布局会把
    /// 刚对齐好的整叠重新翻边。
    /// </summary>
    public void Layout()
    {
        if (_suspended) return;
        // E3：复位动画期间不接受新的布局写入，否则每帧写入会把 180ms 复位拽回原处。
        if (_snapBackActive) { _snapBackPending = true; return; }
        LayoutCore(false, null);
    }

    /// <summary>
    /// 开始拖动：先停掉残余位置动画，把整叠落到上一轮的目标位并同步高度，
    /// 然后挂起常规布局。这样拖动起点和每张卡的布局坐标一致，不会出现
    /// “抓起的卡片已经动了、其它卡片还停在旧动画中间”的错位。
    /// 调用方必须已经 StopPositionMotion。
    /// </summary>
    public void BeginDrag(CardSlot slot)
    {
        _focus = slot;
        _alignOverride = null;
        // 新一轮拖动先清掉上一轮的串行队列与复位挂起：手里抓着的卡片必须立刻跟手。
        ClearMotionQueue();
        StopSnapBack();
        _suspended = true;
        SyncHeights();
        LayoutCore(false, null);
    }

    /// <summary>
    /// 拖动结束：resolvedAlign 是松手时按被抓卡片算出的左 / 右对齐（Auto 已解析），
    /// 恢复到它并让其余卡片动画跟过去。传 null 则按设置重新判断。
    /// 横向布局时这个值只用于文字 / 边缘条方向，行位置由水平对齐决定，不再回写右边缘。
    /// </summary>
    public void EndDrag(CardSlot slot, string resolvedAlign)
    {
        _focus = slot;
        _alignOverride = resolvedAlign;
        _suspended = false;
        SyncHeights();
        // 拖动只更新宿主锚点；slot.Dialog.Overlay 是 BuildDialog 的副本，拖动期间不会更新。
        // 用最近一次布局的整叠宽度重算右边缘，避免松手后按旧坐标回跳。
        Settings settings = _settings();
        bool horizontal = string.Equals(Settings.NormalizeLayoutMode(settings.Overlay.LayoutMode),
                                        Settings.LayoutModeHorizontal, StringComparison.Ordinal);
        if (slot is not null && !horizontal && string.Equals(resolvedAlign, "Right", StringComparison.OrdinalIgnoreCase))
            _rightEdge = settings.Overlay.X + _stackWidth;
        // 布局编辑退出可能先恢复旧锚点；无具体拖动卡片时必须废弃预览期间的边缘缓存。
        if (slot is null)
        {
            _rightEdge = 0;
            _bottomEdge = 0;
            _lastAnchorX = double.NaN;
            _knownX.Clear();
        }
        else _lastAnchorX = settings.Overlay.X;
        LayoutCore(true, null, false);
    }

    /// <summary>
    /// E3（J4-A2）：拖动松手复位。拖动中被拖卡片允许临时越出工作区（甚至跨屏），
    /// 松手后才用 180ms ease-out 回到合法位置。复位期间挂起常规布局写入：按钮悬停、
    /// 内容变高、SizeChanged 都会触发布局，若每条都写窗口位置，复位动画会被反复拽回原处。
    /// </summary>
    public void EndDragSnapBack(CardSlot slot, string resolvedAlign)
    {
        // 全局动效关闭时没有"复位动画"可言，直接按最终位置落位。
        if (!CardMotion.Enabled)
        {
            StopSnapBack();
            EndDrag(slot, resolvedAlign);
            return;
        }

        ClearMotionQueue();
        BeginSnapBack();
        try
        {
            EndDrag(slot, resolvedAlign);
        }
        finally
        {
            // EndDrag 已经按 _snapBackActive 把整叠同步发到 180ms 动画上；
            // 这里只负责在动画结束后解除挂起，并把期间攒下的布局请求补跑一次。
            ArmSnapBackEnd();
        }
    }

    void BeginSnapBack()
    {
        StopSnapBack();
        _snapBackActive = true;
        _snapBackPending = false;
    }

    void ArmSnapBackEnd()
    {
        StopSnapBackTimer();
        var timer = new DispatcherTimer(DispatcherPriority.Render, _dispatcher)
        {
            // 动画时长 + 两帧余量：确保最后一帧已经落地才恢复写入，避免尾帧被后续布局覆盖。
            Interval = TimeSpan.FromMilliseconds(SnapBackDurationMs + CardMotion.FrameIntervalMs * 2)
        };
        _snapBackTimer = timer;
        timer.Tick += (s, e) =>
        {
            StopSnapBackTimer();
            _snapBackActive = false;
            if (!_snapBackPending) return;
            _snapBackPending = false;
            if (_disposed() || _suspended) return;
            // 复位期间到达的布局请求（显隐 / 尺寸 / 锚点改动）在这里补跑一次，仍然带动画。
            LayoutCore(true, null, false);
        };
        timer.Start();
    }

    void StopSnapBackTimer()
    {
        DispatcherTimer timer = _snapBackTimer;
        _snapBackTimer = null;
        if (timer is null) return;
        SafeRelease.Run(timer.Stop, "松手复位计时器");
    }

    void StopSnapBack()
    {
        StopSnapBackTimer();
        _snapBackActive = false;
        _snapBackPending = false;
    }

    /// <summary>
    /// D4：逐卡动画开关（行为 → 窗口）。关掉就退回原来的并行补位。
    /// 直接读设置树而不是缓存：设置窗保存后立刻生效，不需要等下一次布局。
    /// </summary>
    bool SequentialMotion
    {
        get
        {
            BehaviorSettings behavior = _settings()?.Behavior;
            return behavior is null || behavior.SequentialCardMotion;
        }
    }

    /// <summary>
    /// 这张卡这一帧该用多长动画。0 = 直接到位（全局动效关 / 单卡动效关），
    /// 其它值统一取当前动效档位的布局时长（Cut 90 / Industrial 120 / 默认 180）。
    /// </summary>
    static int ResolveMotionDuration(CardSlot slot)
    {
        if (!CardMotion.Enabled) return 0;
        if (slot?.Config is not null && !slot.Config.Animation) return 0;
        return CardMotion.LayoutDurationMs;
    }

    /// <summary>
    /// 串行播放：同一帧里多张卡都要动时，按 <see cref="_cards"/> 顺序排队，一次只动一张，
    /// 每张之间等它的布局时长。同一张卡已在队列里就不再入队 —— 这是"避免每帧重新触发"的关键：
    /// 布局每帧都会重算落点，但队列只认"还没到目标位"的卡。
    /// </summary>
    void EnqueueMotion(CardSlot slot, int durationMs)
    {
        if (slot?.Window is null) return;

        // 单卡静音不占档期：它应该立刻到位，而不是把整条队列拖慢一个时长。
        if (durationMs <= 0)
        {
            slot.Window.ApplyPosition(true, 0);
            return;
        }

        foreach (MotionStep step in _motionQueue)
        {
            if (ReferenceEquals(step.Slot, slot)) return;
        }

        // 已经在目标位（误差 1px）就不再触发：显隐 / 尺寸变化反复调布局时，
        // 静止的卡片不该反复占据串行档期。
        if (IsAtAnchorTarget(slot)) return;

        int queued = _motionQueue.Count;
        _motionTotal = Math.Max(_motionPlayed + queued + 1, _motionTotal);
        _motionQueue.Add(new MotionStep { Slot = slot, DurationMs = durationMs });
        PumpMotion();
    }

    void PumpMotion()
    {
        if (_motionTimer is not null) return;   // 上一步还在播：等它的计时器回来
        if (_motionQueue.Count == 0) return;
        if (_disposed())
        {
            ClearMotionQueue();
            return;
        }

        MotionStep step = _motionQueue[0];
        _motionQueue.RemoveAt(0);
        CardSlot slot = step.Slot;
        if (slot?.Window is null || !slot.Shown)
        {
            // 队列里的卡被藏起来了：跳过，且不占序号。
            PumpMotion();
            return;
        }

        _motionPlayed++;
        if (!slot.Window.TryGetPhysicalPosition(out int fromX, out int fromY)) { fromX = 0; fromY = 0; }
        slot.Window.ApplyPosition(true, step.DurationMs);

        if (!TryGetAnchorTargetPhysical(slot, out int toX, out int toY)) { toX = fromX; toY = fromY; }
        Log.Info($"逐卡动效 {_motionPlayed}/{Math.Max(_motionTotal, _motionPlayed)}：「{slot.Config?.Name}」 "
                 + $"时长={step.DurationMs}ms 起点=({fromX},{fromY}) 目标=({toX},{toY}) 剩余={_motionQueue.Count}");
        StartMotionDelay(step.DurationMs);
    }

    void StartMotionDelay(int durationMs)
    {
        StopMotionTimer();
        var timer = new DispatcherTimer(DispatcherPriority.Render, _dispatcher)
        {
            // 单卡间隔 ≈ 该卡布局时长；多加一帧让上一张的最后一帧先落地，视觉上确实是"一张一张"。
            Interval = TimeSpan.FromMilliseconds(Math.Max(1, durationMs) + CardMotion.FrameIntervalMs)
        };
        _motionTimer = timer;
        timer.Tick += (s, e) =>
        {
            StopMotionTimer();
            PumpMotion();
        };
        timer.Start();
    }

    void StopMotionTimer()
    {
        DispatcherTimer timer = _motionTimer;
        _motionTimer = null;
        if (timer is null) return;
        SafeRelease.Run(timer.Stop, "逐卡动效计时器");
    }

    void ClearMotionQueue()
    {
        StopMotionTimer();
        _motionQueue.Clear();
        _motionPlayed = 0;
        _motionTotal = 0;
    }

    /// <summary>这张卡按当前 Dialog 落点换算出的物理目标（与 ApplyPosition 同一套公式）。</summary>
    bool TryGetAnchorTargetPhysical(CardSlot slot, out int left, out int top)
    {
        left = 0;
        top = 0;
        OverlaySettings overlay = slot?.Dialog?.Overlay;
        if (overlay is null) return false;

        try
        {
            ScreenInfo screen = ScreenGeometry.Get(overlay.Monitor, overlay.MonitorDevice);
            if (screen is null || screen.ScaleX <= 0.1 || screen.ScaleY <= 0.1) return false;
            left = screen.WorkLeft + (int)Math.Round(overlay.X * screen.ScaleX);
            top = screen.WorkTop + (int)Math.Round(overlay.Y * screen.ScaleY);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"逐卡动效：读取目标显示器失败: {ex.Message}");
            return false;
        }
    }

    bool IsAtAnchorTarget(CardSlot slot) =>
        slot?.Window is not null
        && TryGetAnchorTargetPhysical(slot, out int left, out int top)
        && slot.Window.IsAtPhysical(left, top);

    /// <summary>
    /// E1（J4-A2）：DIP 夹取之后再按目标屏物理像素夹一次。混合 DPI 下 DIP 侧算不准
    /// （DIP→物理取整两次、卡片宽按 DIP 取整、投影留白按 20 DIP 估算），窗口外接矩形可能
    /// 压出工作区 1~2px。这里夹的是「含投影留白的外接矩形」，与验收探针口径一致。
    /// </summary>
    void ClampSlotToWorkArea(ref double x, ref double y, CardSlot slot, Settings settings, double cardWidth)
    {
        OverlaySettings overlay = settings.Overlay;
        if (overlay is null) return;

        ScreenInfo screen;
        try
        {
            screen = ScreenGeometry.Get(overlay.Monitor, overlay.MonitorDevice);
        }
        catch (Exception ex)
        {
            Log.Warn($"读取工作区失败，跳过落点夹取: {ex.Message}");
            return;
        }
        if (screen is null || screen.ScaleX <= 0.1 || screen.ScaleY <= 0.1) return;
        if (screen.WorkWidth < 40 || screen.WorkHeight < 40) return;

        double dipWidth = slot.Window is not null && slot.Window.ActualWidth > 1
            ? slot.Window.ActualWidth
            : cardWidth + (overlay.Shadow ? 20 : 0);
        double dipHeight = slot.Window is not null && slot.Window.ActualHeight > 1
            ? slot.Window.ActualHeight
            : (slot.BodyHeight > 0 ? slot.BodyHeight : cardWidth) + (overlay.Shadow ? 20 : 0);

        int left = DipToPhysical(x, screen.ScaleX, screen.WorkLeft);
        int top = DipToPhysical(y, screen.ScaleY, screen.WorkTop);
        int width = Math.Max(1, (int)Math.Round(dipWidth * screen.ScaleX));
        int height = Math.Max(1, (int)Math.Round(dipHeight * screen.ScaleY));
        int maxLeft = screen.WorkLeft + Math.Max(0, screen.WorkWidth - width);
        int maxTop = screen.WorkTop + Math.Max(0, screen.WorkHeight - height);

        int clampedLeft = Math.Clamp(left, screen.WorkLeft, maxLeft);
        int clampedTop = Math.Clamp(top, screen.WorkTop, maxTop);
        if (clampedLeft == left && clampedTop == top)
        {
            _boundsLog.Success();
            return;
        }

        _boundsLog.Failure(
            $"卡片「{slot.Config?.Name}」落点越出工作区，按物理像素夹回 ({left},{top})→({clampedLeft},{clampedTop})，"
            + $"外接 {width}x{height}，工作区 {screen.WorkLeft},{screen.WorkTop} {screen.WorkWidth}x{screen.WorkHeight}");
        x = PhysicalToDip(clampedLeft, screen.ScaleX, screen.WorkLeft);
        y = PhysicalToDip(clampedTop, screen.ScaleY, screen.WorkTop);
    }

    /// <summary>
    /// 带动画的补位：已显示的卡片从当前位置 ease-out 到新位置；
    /// appearing 不为空时，这张新卡直接落到目标位（内容由呼出动画负责），
    /// 避免它从窗口默认位置「飞」到锚点。
    /// T-10：同样不清 <see cref="_alignOverride"/>。
    /// </summary>
    public void LayoutAnimated(CardSlot appearing = null)
    {
        if (_suspended) return;
        if (_snapBackActive) { _snapBackPending = true; return; }
        LayoutCore(true, appearing, true);
    }

    void LayoutCore(bool animate, CardSlot appearing, bool preserveX = false)
    {
        Settings settings = _settings();
        OverlaySettings overlay = settings.Overlay;

        string layoutMode = Settings.NormalizeLayoutMode(overlay.LayoutMode);
        bool free = string.Equals(layoutMode, Settings.LayoutModeFree, StringComparison.Ordinal);
        bool wasFree = string.Equals(_lastLayoutMode, Settings.LayoutModeFree, StringComparison.Ordinal);
        if (wasFree && !free) Log.Info($"布局切换：自由→{DescribeMode(layoutMode)}，保留 {CountPlacements()} 张卡片的自由位置");

        // C6.2：自由布局由每张卡自己的 placement 接管。首次进入先按当前窗口位置播种（不吸附 / 不夹取 /
        // 不落盘，视觉零位移），之后每次布局只按 placement 重放；切走时不清空位置（设计 D6）。
        if (free)
        {
            // 只有运行中从纵向 / 横向切到自由时，窗口位置才是上一轮布局的结果；冷启动
            // （_lastLayoutMode 为空）必须按卡片显示顺序叠放播种，否则所有卡都记在锚点上（P1）。
            _freeHost.SeedFreeLayout(settings, FreeLayoutHost.SeedFromWindows(wasFree, _lastLayoutMode));
            _freeHost.ApplyAll(settings, animate);
            if (!wasFree && _lastLayoutMode is not null)
                Log.Info($"布局切换：{DescribeMode(_lastLayoutMode)}→自由，按记录位置恢复 {CountPlacements()} 张卡片");
            _lastLayoutMode = layoutMode;
            return;
        }

        bool horizontal = string.Equals(layoutMode, Settings.LayoutModeHorizontal, StringComparison.Ordinal);
        string hAnchorSetting = Settings.NormalizeHorizontalAnchor(overlay.HorizontalAnchor);
        string vAnchorSetting = Settings.NormalizeVerticalAnchor(overlay.VerticalAnchor);

        // T-10：拖动选定的对齐只在两种情况下失效——用户重新拖动（BeginDrag），
        // 或用户改了水平对齐设置。高度变化 / 显隐 / 常规补位都不再清它。
        if (!string.Equals(_lastAlignSetting, hAnchorSetting, StringComparison.Ordinal))
        {
            _alignOverride = null;
            _lastAlignSetting = hAnchorSetting;
        }

        // 纵横向切换时右 / 下边缘与已知 X 全部作废：它们各自绑定一种排布。
        bool modeChanged = !string.Equals(_lastLayoutMode, layoutMode, StringComparison.Ordinal);
        if (modeChanged)
        {
            _lastLayoutMode = layoutMode;
            _rightEdge = 0;
            _bottomEdge = 0;
            _knownX.Clear();
        }

        // 先量出整叠卡片里最宽的一张：水平对齐 Right 时每张卡片的右边缘落在同一条竖线上。
        // 右对齐的 X 由“整叠最宽卡片”决定。若只统计当前显示的卡片，
        // 整体隐藏 / 显示时最宽卡片消失或回来，其余卡片会横向重排，
        // 看起来像无论设置什么方向都在向右滑。这里把常驻卡片也算进去，
        // 显隐期间保持同一条右边缘；非常驻的临时卡片只在显示时参与。
        // C23：布局只认 EffectiveCardSize 的统一口径；全局设定关闭时覆盖值优先，
        // 这样整叠宽度 / 整行宽度在卡片被拖宽后立刻按新尺寸重排，不用等窗口下一帧测量。
        bool useGlobalGeometry = overlay.UseGlobalGeometry;
        double visibleWidth = 0;
        double stackWidth = 0;
        bool widthsComplete = true;
        foreach (CardSlot slot in _cards)
        {
            Settings.EffectiveCardSize(slot.Config, settings.Style, useGlobalGeometry,
                                       slot.Window.CardWidth, 0, out double width, out _);
            bool resident = slot.Config is not null && slot.Config.Resident;
            bool relevant = slot.Shown || resident;
            if (relevant && width <= 0) widthsComplete = false;
            if (width <= 0) continue;

            if (slot.Shown) visibleWidth = Math.Max(visibleWidth, width);
            if (relevant) stackWidth = Math.Max(stackWidth, width);
        }

        if (stackWidth <= 0) stackWidth = visibleWidth;
        _stackWidth = stackWidth;

        // T-9：整叠必须夹在工作区内。以前 Y 只做加法，卡片一多最下面的窗口就落到
        // 任务栏以下，用户看不到也拖不回来（拖动要先命中卡片）。这里按目标屏工作区
        // （物理像素 / ScaleY，天然扣掉任务栏）先算总高：放不下就压缩间距，
        // 仍放不下再逐卡夹取（会重叠，但每张都可见、可拖）。
        double workHeight = double.PositiveInfinity;
        double workWidth = double.PositiveInfinity;
        try
        {
            // G-14：优先按设备名定位（多屏热插拔后整数序号可能已指到别的屏）。
            ScreenInfo screen = ScreenGeometry.Get(overlay.Monitor, overlay.MonitorDevice);
            if (screen is not null && screen.ScaleY > 0.1)
                workHeight = screen.WorkHeight / screen.ScaleY;
            if (screen is not null && screen.ScaleX > 0.1)
                workWidth = screen.WorkWidth / screen.ScaleX;
        }
        catch (Exception ex)
        {
            // 拿不到显示器信息时按"不夹取"继续布局，至少不能让整叠消失。
            Log.Warn($"读取工作区尺寸失败，跳过堆叠夹取: {ex.Message}");
        }
        bool hasWorkWidth = !double.IsInfinity(workWidth) && workWidth > 1.0;

        // 逐卡几何（顺序 = Settings.Cards 顺序，这是唯一权威顺序）。
        int count = 0;
        foreach (CardSlot slot in _cards) if (slot.Shown) count++;
        var shown = new List<CardSlot>(count);
        var heights = new double[count];
        var widths = new double[count];
        var spacings = new double[count];
        double rowHeight = 0;
        foreach (CardSlot slot in _cards)
        {
            if (!slot.Shown) continue;
            // C23：宽度与高度都走统一入口；高度优先用实测 BodyHeight（扣掉投影留白），
            // 未布局时回落到窗口高度，覆盖值在关闭全局设定时优先。
            Settings.EffectiveCardSize(slot.Config, settings.Style, useGlobalGeometry,
                                       slot.Window.CardWidth,
                                       slot.BodyHeight > 0 ? slot.BodyHeight : slot.Window.CardHeight,
                                       out double cardWidth, out double cardHeight);
            heights[shown.Count] = cardHeight;
            widths[shown.Count] = cardWidth;
            spacings[shown.Count] = slot.Config is null ? 0.0 : slot.Config.Spacing;
            rowHeight = Math.Max(rowHeight, cardHeight);
            shown.Add(slot);
        }
        _rowHeight = rowHeight;

        // 自动锚点只读锚点与静态尺寸，不读窗口实际位置：读实际位置会和刚写下的坐标
        // 形成自反馈，让整叠在两半边之间来回抖动。
        string hResolved = ResolveHorizontalAnchor(settings, visibleWidth > 0 ? visibleWidth : stackWidth);
        string vResolved = horizontal
            ? ResolveVerticalAnchor(settings, rowHeight)
            : (string.Equals(vAnchorSetting, Settings.VAnchorMiddle, StringComparison.Ordinal)
                ? Settings.VAnchorMiddle
                : Settings.VAnchorTop);

        bool anchorChanged = double.IsNaN(_lastAnchorX)
                             || Math.Abs(overlay.X - _lastAnchorX) > 0.5;
        bool cardsChanged = _lastCardCount != _cards.Count;
        bool alignChanged = !string.Equals(_lastAlign, hResolved, StringComparison.Ordinal);
        if (alignChanged || anchorChanged || cardsChanged) _knownX.Clear();
        bool resetEdges = alignChanged || anchorChanged || cardsChanged || modeChanged || !_widthsComplete;

        if (horizontal)
        {
            SimulateRow(settings, shown, widths, heights, spacings, hResolved, vResolved,
                        workWidth, workHeight, hasWorkWidth, widthsComplete, resetEdges,
                        animate, appearing, preserveX);
        }
        else
        {
            SimulateStack(settings, shown, widths, heights, spacings, hResolved, vResolved,
                          workWidth, workHeight, hasWorkWidth, resetEdges,
                          animate, appearing, preserveX);
        }

        _widthsComplete = widthsComplete;
        _lastAnchorX = overlay.X;
        _lastCardCount = _cards.Count;
        _lastAlign = hResolved;
    }

    /// <summary>纵向一列：主轴 Y 由 <see cref="PlanStack"/> 决定，交叉轴 X 由水平对齐决定。</summary>
    void SimulateStack(Settings settings, List<CardSlot> shown, double[] widths, double[] heights, double[] spacings,
                       string hResolved, string vResolved, double workWidth, double workHeight, bool hasWorkWidth,
                       bool resetEdges, bool animate, CardSlot appearing, bool preserveX)
    {
        StackPlan plan = PlanStack(settings.Overlay.Y, workHeight, heights, spacings, vResolved);
        if (plan.HasWorkArea && plan.StackHeight > workHeight)
        {
            _workAreaLog.Failure(
                $"可见卡片总高 {plan.StackHeight:0} DIP 超出工作区 {workHeight:0} DIP，已压缩间距 {plan.SpacingScale:P0}");
        }
        else
        {
            _workAreaLog.Success();
        }

        // 只平移本次布局的起点，不改用户锚点：每帧按同一公式重算，结果稳定；
        // 落盘会在下一次拖动松手时按实际堆叠位置反算锚点。
        double startY = plan.StartY;
        if (plan.HasWorkArea && Math.Abs(startY - settings.Overlay.Y) > 0.5)
        {
            // 诊断：锚点在工作区外时整叠会被平移到可容纳位置，松手换算必须按同一口径，
            // 否则下一次拖动的落点会持续偏移（Debug 级，默认等级下不写日志）。
            Log.Debug($"整叠起始 Y 被工作区夹取: 锚点={settings.Overlay.Y:0.#} → 起始={startY:0.#} "
                      + $"整叠={plan.StackHeight:0.#} 工作区={plan.WorkHeight:0.#}");
        }

        // 右对齐固定右边缘而不是“锚点 + 会变的整叠宽度”：
        // 指标卡宽度变化、整体显隐时，卡片只向左长 / 缩，不会整排向右滑。
        if (string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal))
        {
            // 首帧只显示了第一张卡时，其余常驻卡宽度还是 0；此时定型会把右边缘钉死。
            // 先沿用当前估算，等所有相关宽度到齐后再补一次。
            if (_rightEdge <= 0)
                _rightEdge = settings.Overlay.X + _stackWidth;
            if (_widthsComplete && resetEdges)
                _rightEdge = settings.Overlay.X + _stackWidth;
        }
        else
        {
            _rightEdge = 0;
        }
        _bottomEdge = 0;

        double baseX;
        if (string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal))
            baseX = Math.Max(0.0, _rightEdge - _stackWidth);
        else if (string.Equals(hResolved, Settings.HAnchorCenter, StringComparison.Ordinal))
            baseX = hasWorkWidth
                ? Math.Clamp((workWidth - _stackWidth) / 2.0, 0.0, Math.Max(0.0, workWidth - _stackWidth))
                : settings.Overlay.X;
        else
            baseX = settings.Overlay.X;

        for (int i = 0; i < shown.Count; i++)
        {
            CardSlot slot = shown[i];
            double cardWidth = widths[i];
            double crossOffset = string.Equals(hResolved, Settings.HAnchorCenter, StringComparison.Ordinal)
                ? Math.Max(0.0, (_stackWidth - cardWidth) / 2.0)
                : string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal)
                    ? Math.Max(0.0, _stackWidth - cardWidth)
                    : 0.0;

            bool keepX = preserveX && _knownX.TryGetValue(slot, out _);
            double x = keepX ? _knownX[slot] : baseX + crossOffset;

            double y = startY + plan.Tops[i];
            if (plan.HasWorkArea)
            {
                // 2.45.4：单张卡就比整个工作区高时，平移只能把顶部对齐（y=0），
                // 底部一定会被屏幕裁掉。这是"必须裁"的场景，给出具体数值而不是静默。
                if (heights[i] > workHeight)
                {
                    _cardHeightLog.Failure(
                        $"卡片高 {heights[i]:0} DIP 超出工作区 {workHeight:0} DIP，底部内容会被屏幕裁掉");
                }
                y = ClampCardY(y, heights[i], plan.WorkHeight);
            }

            CommitSlot(settings, slot, x, y, cardWidth, workWidth, hasWorkWidth, animate, appearing, hResolved);
        }
    }

    /// <summary>横向一条：主轴 X 由 <see cref="PlanRow"/> 决定，交叉轴 Y 由垂直对齐决定。</summary>
    void SimulateRow(Settings settings, List<CardSlot> shown, double[] widths, double[] heights, double[] spacings,
                     string hResolved, string vResolved, double workWidth, double workHeight, bool hasWorkWidth,
                     bool widthsComplete, bool resetEdges, bool animate, CardSlot appearing, bool preserveX)
    {
        bool rightPinned = string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal);
        bool bottomPinned = string.Equals(vResolved, Settings.VAnchorBottom, StringComparison.Ordinal);

        RowPlan plan = PlanRow(settings.Overlay.X, settings.Overlay.Y, workWidth, workHeight,
                               widths, heights, spacings, hResolved, rightPinned,
                               rightPinned ? _rightEdge : 0.0, vResolved, bottomPinned, bottomPinned ? _bottomEdge : 0.0);
        _rowWidth = plan.RowWidth;
        _rowHeight = plan.RowHeight;

        if (plan.HasWorkWidth && plan.RowWidth > workWidth)
        {
            // 横向不换行、不滚动：整行比工作区还宽时只能溢出（逐卡夹取会让它们叠在一起，
            // 反而更难看清）。这是已知缺口，给出具体数值而不是静默。
            _rowWidthLog.Failure(
                $"横向排列宽 {plan.RowWidth:0} DIP 超出工作区 {workWidth:0} DIP，已压缩间距 {plan.SpacingScale:P0}");
        }
        else
        {
            _rowWidthLog.Success();
        }
        _workAreaLog.Success();

        // 右边缘 / 下边缘固定：卡片变宽变高时整行只向左、向上长，不会整体跳。
        if (rightPinned)
        {
            if (_rightEdge <= 0) _rightEdge = settings.Overlay.X + plan.RowWidth;
            if (widthsComplete && resetEdges) _rightEdge = settings.Overlay.X + plan.RowWidth;
        }
        else _rightEdge = 0;

        if (bottomPinned)
        {
            if (_bottomEdge <= 0) _bottomEdge = settings.Overlay.Y + plan.RowHeight;
            if (resetEdges) _bottomEdge = settings.Overlay.Y + plan.RowHeight;
        }
        else _bottomEdge = 0;

        for (int i = 0; i < shown.Count; i++)
        {
            CardSlot slot = shown[i];
            double cardWidth = widths[i];

            bool keepX = preserveX && _knownX.TryGetValue(slot, out _);
            double x = keepX ? _knownX[slot] : plan.StartX + plan.Lefts[i];
            double y = plan.Tops[i];

            if (plan.HasWorkArea && heights[i] > workHeight)
            {
                _cardHeightLog.Failure(
                    $"卡片高 {heights[i]:0} DIP 超出工作区 {workHeight:0} DIP，底部内容会被屏幕裁掉");
            }

            CommitSlot(settings, slot, x, y, cardWidth, workWidth, hasWorkWidth, animate, appearing, hResolved);
        }
    }

    /// <summary>
    /// 把一张卡的坐标写进它的 Dialog 配置并落到窗口。纵向 / 横向共用，
    /// 保证「宽度夹取 + 显示器字段 + 文字对齐 + 动画开关」两种排布完全一致。
    /// </summary>
    void CommitSlot(Settings settings, CardSlot slot, double x, double y, double cardWidth,
                    double workWidth, bool hasWorkWidth, bool animate, CardSlot appearing, string resolvedAlign)
    {
        // C23：启动时卡片窗口先于设置应用创建，CardConfig 还是空的；在这里补一次注入，
        // 否则「关闭全局设定」的覆盖尺寸要等用户动一下设置才生效（首帧仍按全局大小）。
        // 只在配置对象换了时执行，避免每帧重置正在手势里的实时尺寸。
        if (!ReferenceEquals(slot.Window.CardConfig, slot.Config))
        {
            slot.Window.CardConfig = slot.Config;
            slot.Window.ResizeEnabled = !settings.Overlay.UseGlobalGeometry;
            slot.Window.ApplyCardSize();
        }

        // T-9 / 2.45.4：纵向只夹 Y 还不够——信息 / 文本卡的文字变长会把窗口撑宽，
        // 靠右锚点或右对齐时右半边直接落到工作区外，用户看到"内容被裁掉"。
        // 与纵向一致：只平移、不缩放。夹取用窗口实际宽度（CardWidth 已扣掉投影留白，
        // 直接拿它算会残留 10px 出屏）；卡片本身比工作区还宽时平移无法补救，
        // 由 TextCanvas 的宽度上限裁剪（画省略号）兜底，这里留具体数值的日志。
        if (hasWorkWidth)
        {
            if (cardWidth > workWidth)
            {
                _cardWidthLog.Failure(
                    $"卡片宽 {cardWidth:0} DIP 超出工作区 {workWidth:0} DIP，左右内容会被屏幕裁掉");
            }
            else
            {
                double windowWidth = cardWidth + (settings.Overlay.Shadow ? 20 : 0);
                double maxX = Math.Max(0, workWidth - windowWidth);
                if (x < 0) x = 0;
                if (x > maxX) x = maxX;
            }
        }

        // E1：DIP 侧夹完再按物理像素夹一次（混合 DPI 的取整误差），保证外接矩形完整在屏内。
        ClampSlotToWorkArea(ref x, ref y, slot, settings, cardWidth);

        _knownX[slot] = x;

        slot.Dialog.Overlay.X = x;
        slot.Dialog.Overlay.Y = y;
        slot.Dialog.Overlay.Monitor = settings.Overlay.Monitor;
        slot.Dialog.Overlay.MonitorDevice = settings.Overlay.MonitorDevice;
        slot.Dialog.Overlay.Locked = settings.Overlay.Locked;
        // “跟随卡片对齐”的文字与边缘条方向需要知道布局最终选了哪一边；由布局统一告知，
        // 避免每张卡按自己的中心各猜一个方向。
        slot.Window.SetResolvedCardAlignment(resolvedAlign);
        // C6.3：非自由布局一律清掉逐卡边缘条覆盖，回到「跟随对齐 / 设置」的常规解析。
        slot.Window.SetResolvedEdgeBarSide(null);

        // D4 / E3（J4-A2）：这一帧怎么动，由「复位中 / 串行开关 / 单卡动效」决定，
        // 不再一律 ApplyPosition(true) 并行起飞。
        if (!animate || ReferenceEquals(slot, appearing)) slot.Window.ApplyPosition(false);
        else DispatchMotion(slot);
    }

    /// <summary>
    /// 把"这张卡要动"分派到三条路径之一：复位同步 / 逐卡串行 / 并行补位。
    /// 时长只看单卡动效与当前档位，所以 Cut 档（90ms）下串行间隔也会跟着变短。
    /// </summary>
    void DispatchMotion(CardSlot slot)
    {
        int duration = ResolveMotionDuration(slot);

        // 复位期间整叠同步回位：再逐卡排队会把"松手就回位"拖成 N × 时长。
        if (_snapBackActive)
        {
            slot.Window.ApplyPosition(true, duration);
            return;
        }

        if (SequentialMotion)
        {
            EnqueueMotion(slot, duration);
            return;
        }

        slot.Window.ApplyPosition(true, duration);
    }

    /// <summary>
    /// T-11：一帧卡片堆叠的纵向几何。布局、拖动限制与松手换算共用这一份计算——
    /// 三处各自算一套 clamp 是「卡片拖到屏幕下部松手被吸回」的根因。
    /// 纯计算，不碰窗口 / 设置，自检可直接断言。
    /// </summary>
    static string DescribeMode(string layoutMode) => layoutMode switch
    {
        Settings.LayoutModeHorizontal => "横向",
        Settings.LayoutModeVertical => "纵向",
        _ => "自由"
    };

    int CountPlacements()
    {
        int count = 0;
        foreach (CardSlot slot in _cards)
        {
            if (slot?.Config?.Placement is not null) count++;
        }
        return count;
    }

    internal struct StackPlan
    {
        /// <summary>间距压缩比例（1 = 原始间距；整叠放不下时按比例收掉空隙）。</summary>
        public double SpacingScale;
        /// <summary>压缩后的整叠高度（只算可见卡片）。</summary>
        public double StackHeight;
        /// <summary>按锚点夹取后的整叠起始 Y；拿不到工作区时等于锚点。</summary>
        public double StartY;
        /// <summary>每张可见卡片相对 <see cref="StartY"/> 的偏移。</summary>
        public double[] Tops;
        /// <summary>每张可见卡片的高度。</summary>
        public double[] Heights;
        /// <summary>目标屏工作区高度（DIP）；无效时为 <see cref="double.PositiveInfinity"/>。</summary>
        public double WorkHeight;
        /// <summary>是否拿到有效工作区（拿不到时整叠不做夹取）。</summary>
        public bool HasWorkArea;
    }

    /// <summary>
    /// 横向一条的几何。与 <see cref="StackPlan"/> 严格对称：主轴是 X（宽度 + 间距），
    /// 交叉轴是每张卡在行内按垂直对齐落位。
    /// </summary>
    internal struct RowPlan
    {
        /// <summary>间距压缩比例（1 = 原始间距）。</summary>
        public double SpacingScale;
        /// <summary>压缩后的整行宽度。</summary>
        public double RowWidth;
        /// <summary>整行高度（最高的一张卡）。</summary>
        public double RowHeight;
        /// <summary>整行起点 X（已按水平对齐解算）。</summary>
        public double StartX;
        /// <summary>整行起点 Y（已按垂直对齐解算）。</summary>
        public double StartY;
        /// <summary>每张卡相对 <see cref="StartX"/> 的偏移。</summary>
        public double[] Lefts;
        /// <summary>每张卡的绝对顶部 Y。</summary>
        public double[] Tops;
        public double[] Widths;
        public double[] Heights;
        public double WorkWidth;
        public double WorkHeight;
        public bool HasWorkWidth;
        public bool HasWorkArea;
    }

    /// <summary>
    /// 把可见卡片按顺序压成整叠几何。整叠超出工作区时先按比例收掉间距（保留卡片高度），
    /// 仍超出则起始 Y 固定为 0，由 <see cref="ClampCardY"/> 逐卡塞进工作区。
    /// <paramref name="verticalAnchor"/> 只影响起始 Y：Top 用锚点，Middle 上下居中。
    /// </summary>
    internal static StackPlan PlanStack(double anchorY, double workHeight, double[] heights, double[] spacings,
                                        string verticalAnchor = Settings.VAnchorTop)
    {
        int count = heights?.Length ?? 0;
        var tops = new double[count];
        var plan = new StackPlan
        {
            SpacingScale = 1.0,
            Tops = tops,
            Heights = heights ?? Array.Empty<double>(),
            WorkHeight = workHeight,
            HasWorkArea = workHeight > 1.0 && !double.IsInfinity(workHeight) && !double.IsNaN(workHeight)
        };

        // 先用原始间距量一次总高，再判断能否靠压缩间距塞进工作区。
        double rawHeight = 0;
        double gaps = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                double gap = Math.Max(0.0, SpacingAt(spacings, i));
                rawHeight += gap;
                gaps += gap;
            }
            rawHeight += heights[i];
        }

        if (plan.HasWorkArea && rawHeight > workHeight && gaps > 0)
            plan.SpacingScale = Math.Clamp((workHeight - (rawHeight - gaps)) / gaps, 0.0, 1.0);

        double top = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) top += Math.Max(0.0, SpacingAt(spacings, i)) * plan.SpacingScale;
            tops[i] = top;
            top += heights[i];
        }

        plan.StackHeight = top;
        plan.StartY = ResolveStart(anchorY, top, plan.WorkHeight, plan.HasWorkArea, verticalAnchor);
        return plan;
    }

    /// <summary>
    /// 把可见卡片按顺序压成整行几何。整行超出工作区时同样先压缩间距；
    /// 横向不换行、不滚动，仍然放不下就只告警（由调用方逐卡夹取，允许重叠）。
    /// </summary>
    internal static RowPlan PlanRow(double anchorX, double anchorY, double workWidth, double workHeight,
                                    double[] widths, double[] heights, double[] spacings,
                                    string horizontalAnchor, bool rightEdgePinned, double rightEdge,
                                    string verticalAnchor, bool bottomEdgePinned = false, double bottomEdge = 0.0)
    {
        int count = widths?.Length ?? 0;
        var lefts = new double[count];
        var tops = new double[count];
        var plan = new RowPlan
        {
            SpacingScale = 1.0,
            Lefts = lefts,
            Tops = tops,
            Widths = widths ?? Array.Empty<double>(),
            Heights = heights ?? Array.Empty<double>(),
            WorkWidth = workWidth,
            WorkHeight = workHeight,
            HasWorkWidth = workWidth > 1.0 && !double.IsInfinity(workWidth) && !double.IsNaN(workWidth),
            HasWorkArea = workHeight > 1.0 && !double.IsInfinity(workHeight) && !double.IsNaN(workHeight)
        };

        double rawWidth = 0;
        double gaps = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                double gap = Math.Max(0.0, SpacingAt(spacings, i));
                rawWidth += gap;
                gaps += gap;
            }
            rawWidth += widths[i];
        }

        if (plan.HasWorkWidth && rawWidth > workWidth && gaps > 0)
            plan.SpacingScale = Math.Clamp((workWidth - (rawWidth - gaps)) / gaps, 0.0, 1.0);

        double left = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) left += Math.Max(0.0, SpacingAt(spacings, i)) * plan.SpacingScale;
            lefts[i] = left;
            left += widths[i];
        }
        plan.RowWidth = left;

        double rowHeight = 0;
        for (int i = 0; i < count; i++) rowHeight = Math.Max(rowHeight, heights[i]);
        plan.RowHeight = rowHeight;

        // 主轴起点：Left 贴锚点、Center 居中、Right 钉住右边缘。
        if (!plan.HasWorkWidth)
        {
            plan.StartX = anchorX;
        }
        else if (string.Equals(horizontalAnchor, Settings.HAnchorCenter, StringComparison.OrdinalIgnoreCase))
        {
            plan.StartX = Math.Clamp((workWidth - plan.RowWidth) / 2.0, 0.0, Math.Max(0.0, workWidth - plan.RowWidth));
        }
        else if (string.Equals(horizontalAnchor, Settings.HAnchorRight, StringComparison.OrdinalIgnoreCase))
        {
            double right = rightEdgePinned && rightEdge > 0
                ? ClampRowRight(rightEdge, plan.RowWidth, workWidth)
                : ClampRowRight(anchorX + plan.RowWidth, plan.RowWidth, workWidth);
            plan.StartX = right - plan.RowWidth;
        }
        else
        {
            plan.StartX = ClampRowStartX(anchorX, plan.RowWidth, workWidth);
        }

        plan.StartY = bottomEdgePinned
            ? ResolveStart(anchorY, plan.RowHeight, workHeight, plan.HasWorkArea, Settings.VAnchorBottom, true, bottomEdge)
            : ResolveStart(anchorY, plan.RowHeight, workHeight, plan.HasWorkArea, verticalAnchor);

        for (int i = 0; i < count; i++)
            tops[i] = plan.StartY + CrossOffset(heights[i], plan.RowHeight, verticalAnchor);

        return plan;
    }

    static double SpacingAt(double[] spacings, int index) =>
        spacings is not null && index < spacings.Length ? spacings[index] : 0.0;

    /// <summary>交叉轴（行内）偏移：贴顶 0、居中一半、贴底贴齐行底。</summary>
    static double CrossOffset(double cardHeight, double rowHeight, string verticalAnchor)
    {
        if (string.Equals(verticalAnchor, Settings.VAnchorMiddle, StringComparison.OrdinalIgnoreCase))
            return Math.Max(0.0, (rowHeight - cardHeight) / 2.0);
        if (string.Equals(verticalAnchor, Settings.VAnchorBottom, StringComparison.OrdinalIgnoreCase))
            return Math.Max(0.0, rowHeight - cardHeight);
        return 0.0;
    }

    /// <summary>
    /// 主轴起始位置：Top 走锚点夹取，Middle 上下居中，Bottom 钉下边缘。
    /// 纯计算，自检可直接断言（不依赖窗口）。
    /// </summary>
    internal static double ResolveStart(double anchor, double size, double workSize, bool hasWorkArea,
                                        string anchorMode, bool edgePinned = false, double edge = 0.0)
    {
        if (!hasWorkArea) return anchor;
        if (string.Equals(anchorMode, Settings.VAnchorMiddle, StringComparison.OrdinalIgnoreCase))
            return Math.Max(0.0, (workSize - size) / 2.0);
        if (string.Equals(anchorMode, Settings.VAnchorBottom, StringComparison.OrdinalIgnoreCase))
        {
            double bottom = edgePinned && edge > 0 ? Math.Min(edge, workSize) : workSize;
            return Math.Max(0.0, bottom - size);
        }
        return ClampStackStartY(anchor, size, workSize, hasWorkArea);
    }

    /// <summary>整叠起始 Y 的合法范围：0 到「工作区 - 整叠高」（放不下时只能取 0）。</summary>
    internal static double ClampStackStartY(double anchorY, double stackHeight, double workHeight, bool hasWorkArea)
    {
        if (!hasWorkArea) return anchorY;

        double startY = anchorY;
        if (startY + stackHeight > workHeight) startY = Math.Max(0.0, workHeight - stackHeight);
        if (startY < 0.0) startY = 0.0;
        return startY;
    }

    /// <summary>整行起始 X 的合法范围：0 到「工作区 - 整行宽」（放不下时只能取 0）。</summary>
    internal static double ClampRowStartX(double anchorX, double rowWidth, double workWidth)
    {
        if (!(workWidth > 1.0)) return anchorX;

        double startX = anchorX;
        if (startX + rowWidth > workWidth) startX = Math.Max(0.0, workWidth - rowWidth);
        if (startX < 0.0) startX = 0.0;
        return startX;
    }

    /// <summary>右边缘的合法范围：整行放得下时落在 [整行宽, 工作区宽]；放不下时仍允许贴到工作区右边。</summary>
    internal static double ClampRowRight(double right, double rowWidth, double workWidth)
    {
        if (!(workWidth > 1.0)) return right;
        return Math.Clamp(right, Math.Min(rowWidth, workWidth), Math.Max(rowWidth, workWidth));
    }

    /// <summary>单张卡片自身的纵向夹取（整叠比工作区还高时逐卡塞进去）。</summary>
    internal static double ClampCardY(double y, double cardHeight, double workHeight)
    {
        if (!(workHeight > 1.0)) return y;
        if (y < 0.0) return 0.0;
        if (y + cardHeight > workHeight) return Math.Max(0.0, workHeight - cardHeight);
        return y;
    }

    /// <summary>单张卡片自身的横向夹取（整行比工作区还宽时逐卡塞进去）。</summary>
    internal static double ClampCardX(double x, double cardWidth, double workWidth)
    {
        if (!(workWidth > 1.0)) return x;
        if (x < 0.0) return 0.0;
        if (x + cardWidth > workWidth) return Math.Max(0.0, workWidth - cardWidth);
        return x;
    }

    /// <summary>
    /// T-11：被抓住的卡片能落到的顶部 Y（DIP，工作区坐标）。拖动与松手共用。
    /// 整叠放得下：落点必须让整叠仍留在工作区内（对应起始 Y ∈ [0, 工作区-整叠高]）；
    /// 整叠超高：Layout 只能把整叠钉在顶部并逐卡夹取，此时卡片只有一个合法位置，
    /// 拖动中就用它挡住用户——用户看得见边界，松手后不会再跳。
    /// </summary>
    internal static double ClampCardTop(double cardTop, int index, StackPlan plan)
    {
        if (!plan.HasWorkArea || index < 0 || index >= plan.Tops.Length) return cardTop;

        double height = plan.Heights[index];
        if (plan.StackHeight > plan.WorkHeight)
            return ClampCardY(plan.Tops[index], height, plan.WorkHeight);

        double min = plan.Tops[index];
        double max = Math.Max(min, plan.WorkHeight - plan.StackHeight + plan.Tops[index]);
        // 兜底：卡片本身比工作区还高时只保留上沿，避免 min > max。
        max = Math.Max(min, Math.Min(max, plan.WorkHeight - height));

        if (cardTop < min) return min;
        if (cardTop > max) return max;
        return cardTop;
    }

    /// <summary>横向：被抓住的卡片能落到的左边缘。口径与 <see cref="ClampCardTop"/> 对称（整行超高则逐卡夹取）。</summary>
    internal static double ClampCardLeftInRow(double cardLeft, int index, RowPlan plan)
    {
        if (!plan.HasWorkWidth || index < 0 || index >= plan.Lefts.Length) return cardLeft;

        // Lefts 是相对整行起点的偏移：拖动可以把整行推到工作区左缘，
        // 所以左边界是 Lefts 本身，右边界让整行右缘不越过工作区右缘。
        double start = plan.StartX + plan.Lefts[index];
        if (plan.RowWidth > plan.WorkWidth)
            return ClampCardX(start, plan.Widths[index], plan.WorkWidth);

        double min = plan.Lefts[index];
        double max = Math.Max(min, plan.WorkWidth - (plan.RowWidth - plan.Lefts[index]));
        max = Math.Max(min, Math.Min(max, plan.WorkWidth - plan.Widths[index]));

        if (cardLeft < min) return min;
        if (cardLeft > max) return max;
        return cardLeft;
    }

    /// <summary>
    /// T-11：被抓住的卡片能落到的左边缘（DIP）。至少在屏内留一部分可见，靠近边缘 16 DIP 吸附。
    /// 右对齐时卡片 X 由 Layout 的 <c>max(0, 右边缘 - 卡宽)</c> 决定，左边缘不能为负，
    /// 否则松手会被推到 0（横向的“吸回”）；这里用同一口径提前挡住。
    /// </summary>
    internal static double ClampCardLeft(double cardLeft, double cardWidth, double workWidth, bool rightAligned)
    {
        if (!(workWidth > 1.0)) return cardLeft;

        double width = Math.Max(40.0, cardWidth);
        double visible = Math.Min(80.0, workWidth / 3.0);
        double min = visible - width;
        if (rightAligned) min = Math.Max(0.0, min);
        double max = Math.Max(min, workWidth - visible);

        if (cardLeft < min + 16.0) return min;
        if (cardLeft > max - 16.0) return max;
        return cardLeft;
    }

    /// <summary>DIP → 物理像素（锚点 / 尺寸都按目标屏 DPI 换算，跨屏不双重缩放）。</summary>
    internal static int DipToPhysical(double dip, double scale, int origin) =>
        origin + (int)Math.Round(dip * (scale > 0.1 ? scale : 1.0));

    /// <summary>物理像素 → DIP（<paramref name="origin"/> 是该屏工作区左上角的物理坐标）。</summary>
    internal static double PhysicalToDip(int physical, double scale, int origin) =>
        (physical - origin) / (scale > 0.1 ? scale : 1.0);

    /// <summary>当前可见卡片的纵向几何（拖动限制 / 松手换算用）。</summary>
    public StackPlan PlanVisible(double workHeight, double anchorY)
    {
        var heights = new List<double>(_cards.Count);
        var spacings = new List<double>(_cards.Count);
        string vAnchor = Settings.NormalizeVerticalAnchor(_settings().Overlay.VerticalAnchor);
        if (!string.Equals(vAnchor, Settings.VAnchorMiddle, StringComparison.Ordinal))
            vAnchor = Settings.VAnchorTop;
        foreach (CardSlot slot in _cards)
        {
            if (!slot.Shown) continue;
            heights.Add(slot.BodyHeight > 0 ? slot.BodyHeight : slot.Window.CardHeight);
            spacings.Add(slot.Config is null ? 0.0 : slot.Config.Spacing);
        }
        return PlanStack(anchorY, workHeight, heights.ToArray(), spacings.ToArray(), vAnchor);
    }

    /// <summary>
    /// 推算一张卡片在纵 / 横向布局下「本该在」的 DIP 位置，只给自由布局首次播种用——
    /// 隐藏卡片没有有效窗口，不能靠 GetWindowRect。公式与 <see cref="SimulateStack"/> 同源但无副作用，
    /// 不写缓存、不动窗口，偏差只会影响播种的初始摆放，后续都以 placement 为准。
    /// </summary>
    internal Point PreviewPositionOf(CardSlot slot, Settings settings)
    {
        settings ??= _settings();
        OverlaySettings overlay = settings.Overlay;
        ScreenInfo screen = ScreenGeometry.Get(overlay.Monitor, overlay.MonitorDevice) ?? ScreenGeometry.Primary();
        double scaleX = FreeLayoutModel.ScaleOf(screen?.ScaleX ?? 1.0);
        double scaleY = FreeLayoutModel.ScaleOf(screen?.ScaleY ?? 1.0);
        double workWidth = screen is null ? 0 : screen.WorkWidth / scaleX;
        double workHeight = screen is null ? 0 : screen.WorkHeight / scaleY;
        bool hasWorkWidth = workWidth > 1.0;
        bool hasWorkArea = workHeight > 1.0;

        var shown = new List<CardSlot>();
        var widths = new List<double>();
        var heights = new List<double>();
        var spacings = new List<double>();
        foreach (CardSlot card in _cards)
        {
            if (!card.Shown) continue;
            shown.Add(card);
            widths.Add(card.Window?.CardWidth ?? 0);
            heights.Add(card.BodyHeight > 0 ? card.BodyHeight : card.Window?.CardHeight ?? 0);
            spacings.Add(card.Config is null ? 0.0 : card.Config.Spacing);
        }
        if (!shown.Contains(slot)) return new Point(overlay.X, overlay.Y);

        double stackWidth = 0;
        foreach (double width in widths) stackWidth = Math.Max(stackWidth, width);
        string hResolved = ResolveHorizontalAnchor(settings, stackWidth);
        string vResolved = ResolveVerticalAnchor(settings, 0.0);
        if (!string.Equals(vResolved, Settings.VAnchorMiddle, StringComparison.Ordinal))
            vResolved = Settings.VAnchorTop;

        StackPlan plan = PlanStack(overlay.Y, workHeight, heights.ToArray(), spacings.ToArray(), vResolved);
        int index = shown.IndexOf(slot);
        double y = plan.StartY + plan.Tops[index];
        if (plan.HasWorkArea) y = ClampCardY(y, heights[index], plan.WorkHeight);

        double baseX;
        if (string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal))
            baseX = Math.Max(0.0, overlay.X + stackWidth - stackWidth);
        else if (string.Equals(hResolved, Settings.HAnchorCenter, StringComparison.Ordinal))
            baseX = hasWorkWidth
                ? Math.Clamp((workWidth - stackWidth) / 2.0, 0.0, Math.Max(0.0, workWidth - stackWidth))
                : overlay.X;
        else
            baseX = overlay.X;

        double crossOffset = string.Equals(hResolved, Settings.HAnchorCenter, StringComparison.Ordinal)
            ? Math.Max(0.0, (stackWidth - widths[index]) / 2.0)
            : string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal)
                ? Math.Max(0.0, stackWidth - widths[index])
                : 0.0;
        return new Point(baseX + crossOffset, y);
    }

    /// <summary>当前可见卡片的横向几何（横向拖动限制 / 松手换算用）。</summary>
    public RowPlan PlanRowVisible(double workWidth, double workHeight, double anchorX, double anchorY)
    {
        Settings settings = _settings();
        var widths = new List<double>(_cards.Count);
        var heights = new List<double>(_cards.Count);
        var spacings = new List<double>(_cards.Count);
        foreach (CardSlot slot in _cards)
        {
            if (!slot.Shown) continue;
            widths.Add(slot.Window.CardWidth);
            heights.Add(slot.BodyHeight > 0 ? slot.BodyHeight : slot.Window.CardHeight);
            spacings.Add(slot.Config is null ? 0.0 : slot.Config.Spacing);
        }
        string hResolved = ResolveHorizontalAnchor(settings, _stackWidth);
        string vResolved = ResolveVerticalAnchor(settings, 0.0);
        bool rightPinned = string.Equals(hResolved, Settings.HAnchorRight, StringComparison.Ordinal);
        bool bottomPinned = string.Equals(vResolved, Settings.VAnchorBottom, StringComparison.Ordinal);
        return PlanRow(anchorX, anchorY, workWidth, workHeight, widths.ToArray(), heights.ToArray(), spacings.ToArray(),
                       hResolved, rightPinned, rightPinned ? _rightEdge : 0.0, vResolved,
                       bottomPinned, bottomPinned ? _bottomEdge : 0.0);
    }

    /// <summary>卡片在可见序列里的下标（与 <see cref="PlanVisible"/> 的 Tops 下标一致）。</summary>
    public int ShownIndexOf(CardSlot slot)
    {
        int index = 0;
        foreach (CardSlot card in _cards)
        {
            if (!card.Shown) continue;
            if (ReferenceEquals(card, slot)) return index;
            index++;
        }
        return -1;
    }

    /// <summary>最近一次布局算出的整叠宽度（松手换算右对齐锚点时与 Layout 用同一个值）。</summary>
    public double StackWidth => _stackWidth;

    /// <summary>最近一次布局算出的整行宽度。</summary>
    public double RowWidth => _rowWidth;

    /// <summary>文字变长 / 命令行展开后窗口会自己长高：渲染后校正一次堆叠位置。</summary>
    public void LayoutIfNeeded()
    {
        bool changed = false;
        foreach (CardSlot slot in _cards)
        {
            if (!slot.Shown) continue;
            double height = slot.Window.CardHeight;
            if (Math.Abs(height - slot.BodyHeight) > 0.5)
            {
                slot.BodyHeight = height;
                changed = true;
            }
        }

        // T-10：高度变化走带动画的布局。以前走 Layout() 是无动画瞬移，
        // 补位动画刚结束时正好碰上一次高度变化，会在动画末尾再跳一下；
        // LayoutAnimated 的 AnimateTo 支持从当前位置重定向，不会和上一段动画打架。
        if (changed && !_suspended) LayoutAnimated();
    }

    public void SyncHeight(CardSlot slot)
    {
        if (slot is null) return;
        slot.BodyHeight = slot.Shown ? slot.Window.CardHeight : 0;
    }

    public void SyncHeights()
    {
        foreach (CardSlot slot in _cards) SyncHeight(slot);
    }

    /// <summary>
    /// 水平对齐解析：显式 Left / Center / Right 直接生效；自动（左右）优先用“最近抓住的卡片”
    /// 在屏幕左 / 右半边决定——用户拖哪张卡，哪张卡就是对基准，其余卡片向它对齐；
    /// 没有焦点时才退回整叠中心。判据只看锚点与静态尺寸，不读窗口实际位置（防自反馈抖动）。
    /// </summary>
    string ResolveHorizontalAnchor(Settings settings, double stackWidth)
    {
        string mode = Settings.NormalizeHorizontalAnchor(settings.Overlay.HorizontalAnchor);
        if (!string.Equals(mode, Settings.HAnchorAuto, StringComparison.Ordinal)) return mode;
        if (!string.IsNullOrEmpty(_alignOverride)) return _alignOverride;

        try
        {
            ScreenInfo screen = ScreenGeometry.Get(settings.Overlay.Monitor, settings.Overlay.MonitorDevice);
            if (screen is null) return Settings.HAnchorLeft;

            double scaleX = screen.ScaleX > 0.1 ? screen.ScaleX : 1.0;
            double workWidthDip = screen.WorkWidth / scaleX;

            double center;
            if (_focus is not null && _focus.Shown && _focus.Window is not null)
            {
                center = _focus.Dialog.Overlay.X + _focus.Window.CardWidth / 2;
            }
            else
            {
                center = settings.Overlay.X + stackWidth / 2;
            }
            return center < workWidthDip / 2 ? Settings.HAnchorLeft : Settings.HAnchorRight;
        }
        catch (Exception ex)
        {
            Log.Warn($"判断卡片水平对齐失败，回落左对齐: {ex.Message}");
            return Settings.HAnchorLeft;
        }
    }

    /// <summary>
    /// 垂直对齐解析（仅横向布局）：自动（上下）按整行中心落在工作区上半边还是下半边决定。
    /// 与水平自动判据严格对称，纵向布局不会走到这里（纵向只认 Top / Middle）。
    /// </summary>
    string ResolveVerticalAnchor(Settings settings, double rowHeight)
    {
        string mode = Settings.NormalizeVerticalAnchor(settings.Overlay.VerticalAnchor);
        if (!string.Equals(mode, Settings.VAnchorAuto, StringComparison.Ordinal)) return mode;

        try
        {
            ScreenInfo screen = ScreenGeometry.Get(settings.Overlay.Monitor, settings.Overlay.MonitorDevice);
            if (screen is null) return Settings.VAnchorTop;

            double scaleY = screen.ScaleY > 0.1 ? screen.ScaleY : 1.0;
            double workHeightDip = screen.WorkHeight / scaleY;

            double center;
            if (_focus is not null && _focus.Shown && _focus.Window is not null)
            {
                center = _focus.Dialog.Overlay.Y + _focus.Window.CardHeight / 2;
            }
            else
            {
                center = settings.Overlay.Y + rowHeight / 2;
            }
            return center < workHeightDip / 2 ? Settings.VAnchorTop : Settings.VAnchorBottom;
        }
        catch (Exception ex)
        {
            Log.Warn($"判断卡片垂直对齐失败，回落顶对齐: {ex.Message}");
            return Settings.VAnchorTop;
        }
    }
}
