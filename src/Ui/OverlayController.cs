using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 把配置、采样、卡片窗口、托盘、热键串起来。
/// 卡片位置不再逐张保存：所有可见卡片从配置的锚点开始共享一条垂直堆叠，
/// 每张卡片只负责自己内容与「与上一张的间距」。
/// </summary>
public sealed class OverlayController : IDisposable
{
    readonly List<string> _args;
    readonly KeyHistory _keys = new();

    Settings _settings;
    MetricEngine _engine;
    KeyboardHook _hook;
    SettingsWindow _settingsWindow;
    LayoutEditController _layoutEditor;
    TrayController _tray;
    HotkeyManager _hotkeys;
    HotkeyRouter _hotkeyRouter;
    EventWaitHandle _activation;
    Thread _activationThread;
    DispatcherTimer _topmostTimer;
    volatile bool _disposed;
    bool _overlayVisible;

    readonly List<CardSlot> _cards = new();
    readonly CardLayoutCoordinator _layout;
    readonly RenderScheduler _render;
    readonly SettingsApplier _settingsApplier;
    readonly OverlayIntro _intro;
    readonly CommandModeController _command;
    readonly BackgroundSavingService _backgroundSaving;

    /// <summary>把控制器的公开 / 私有动作暴露给 HotkeyRouter，避免把 CardSlot 抬成公开契约。</summary>
    sealed class HotkeyHostAdapter : IHotkeyHost
    {
        readonly OverlayController _owner;

        public HotkeyHostAdapter(OverlayController owner)
        {
            _owner = owner;
        }

        public Settings Settings => _owner._settings;
        public IList<CardSlot> Cards => _owner._cards;
        public bool TrayVisible => _owner._tray is not null && _owner._tray.Visible;
        public bool SettingsForeground => HotkeyRouter.IsSettingsForeground(_owner._settingsWindow);

        public void ToggleVisibility() => _owner.ToggleVisibility();
        public void ShowSettings() => _owner.ShowSettings();
        public void ToggleLock() => _owner.ToggleLock();
        public CardSlot FindCard(string id) => _owner.FindCard(id);
        public void ToggleCard(CardSlot slot) => _owner.ToggleCard(slot);
        public void SaveSettings() => _owner.SaveSettings();

        public void ReloadSettings()
        {
            if (_owner._settingsWindow is not null) _owner._settingsWindow.Reload(_owner._settings);
        }

        public void ShowBalloon(string title, string text)
        {
            if (_owner._tray is not null) _owner._tray.ShowBalloon(title, text);
        }
    }

    /// <summary>把控制器的状态与动作暴露给 TrayController。</summary>
    sealed class TrayHostAdapter : ITrayHost
    {
        readonly OverlayController _owner;

        public TrayHostAdapter(OverlayController owner)
        {
            _owner = owner;
        }

        public Settings Settings => _owner._settings;
        public bool OverlayVisible => _owner._overlayVisible;

        public void ToggleVisibility() => _owner.ToggleVisibility();

        public void SummonCard(string cardId) => _owner.SummonCard(cardId);

        public void ShowSettings() => _owner.ShowSettings();
        public void ToggleLock() => _owner.ToggleLock();
        public void Exit() => _owner.Exit();
    }

    /// <summary>把控制器的显示 / 键盘 / 重绘动作暴露给 CommandModeController。</summary>
    sealed class CommandHostAdapter : ICommandModeHost
    {
        readonly OverlayController _owner;

        public CommandHostAdapter(OverlayController owner)
        {
            _owner = owner;
        }

        public IList<CardSlot> Cards => _owner._cards;
        public bool OverlayVisible => _owner._overlayVisible;
        public bool IntroRunning => _owner._intro.IsRunning;

        public void FinishIntro() => _owner._intro.Finish();

        public void ShowOverlay()
        {
            _owner._overlayVisible = true;
            _owner.RefreshVisibility();
        }

        public void ShowCard(CardSlot slot, string text, bool animate) => _owner.ShowCard(slot, text, animate);
        public void HideCard(CardSlot slot, bool animate) => _owner.HideCard(slot, animate);
        public void RenderNow() => _owner.RenderNow();

        public void SetKeyboardSuppressed(bool suppressed)
        {
            if (_owner._hook is not null) _owner._hook.Suppress = suppressed;

            // 2.53.0：命令行是前台输入界面，用户正在敲字时后台泵同样要让路。
            // 挂在这里而不是 ToggleCommandLine：命令行可以被 Esc / 提交从内部控制权退出，
            // 那条路径只回调 SetKeyboardSuppressed(false)，宿主没有别的通知点。
            if (suppressed) UiLoadShed.Enter(CommandShedReason);
            else UiLoadShed.Exit(CommandShedReason);
        }
    }

    /// <summary>把渲染调度需要的状态与卡片动作暴露给 RenderScheduler。</summary>
    sealed class RenderHostAdapter : IRenderHost
    {
        readonly OverlayController _owner;

        public RenderHostAdapter(OverlayController owner)
        {
            _owner = owner;
        }

        public Settings Settings => _owner._settings;
        public IList<CardSlot> Cards => _owner._cards;
        public KeyHistory Keys => _owner._keys;
        public bool OverlayVisible => _owner._overlayVisible;
        public bool IntroRunning => _owner._intro.IsRunning;

        public bool IsIntroCard(CardSlot slot) => _owner._intro.IsCard(slot);
        public void IntroLayoutChanged() => _owner._intro.LayoutChanged();
        public void LayoutIfNeeded() => _owner._layout.LayoutIfNeeded();
        public void ReleaseContent(CardSlot slot) => _owner.ReleaseContent(slot);
        public void ShowCard(CardSlot slot, string text) => _owner.ShowCard(slot, text);
    }

    /// <summary>把设置应用需要的状态与卡片动作暴露给 SettingsApplier。</summary>
    sealed class SettingsHostAdapter : ISettingsHost
    {
        readonly OverlayController _owner;

        public SettingsHostAdapter(OverlayController owner)
        {
            _owner = owner;
        }

        public Settings Settings
        {
            get => _owner._settings; set => _owner._settings = value;
        }

        public IList<CardSlot> Cards => _owner._cards;

        public bool OverlayVisible
        {
            get => _owner._overlayVisible; set => _owner._overlayVisible = value;
        }

        public CardSlot CreateSlot(CardSettings config) => _owner.CreateSlot(config);
        public void RebindSlot(CardSlot slot, CardSettings config, bool summoned) => _owner.RebindSlot(slot, config, summoned);

        public void CloseSlot(CardSlot slot) => _owner.CloseSlot(slot);
        public void ShowCard(CardSlot slot, string text, bool animate) => _owner.ShowCard(slot, text, animate);
        public void HideCard(CardSlot slot, bool animate) => _owner.HideCard(slot, animate);
        public void BeginCardDrag(CardSlot slot) => _owner._settingsApplier.BeginCardDrag(slot);
        public void OnCardDragging(CardSlot slot, int dx, int dy) => _owner._settingsApplier.OnCardDragging(slot, dx, dy);
        public void ToggleCommandCard(CardSlot slot) => _owner._command.Toggle(slot);
        public void ExitCommandLine() { if (_owner._command.IsActive) _owner._command.Exit(); }
        public void FinishIntro() => _owner._intro.Finish();
        public void RefreshVisibility() => _owner.RefreshVisibility();
        public void RebuildHotkeys() { if (_owner._hotkeyRouter is not null) _owner._hotkeyRouter.Register(persist: false); }
        public void UpdateEngine() { if (_owner._engine is not null) _owner._engine.UpdateSettings(_owner._settings); }
        public void RefreshTray() { if (_owner._tray is not null) _owner._tray.Update(); }

        public void SyncSettingsWindowAnchor(double x, double y, int monitor)
        {
            if (_owner._settingsWindow is not null) _owner._settingsWindow.SyncAnchor(x, y, monitor);
        }
    }

    public OverlayController(Settings settings, List<string> args)
        : this(settings, args, null)
    {
    }

    /// <summary>
    /// G-12：宿主把「拿到互斥后立即创建」的唤醒事件转交进来；保留上面的公开两参构造，
    /// 不改变 OverlayController 的公共成员形状。
    /// </summary>
    internal OverlayController(Settings settings, List<string> args, EventWaitHandle activation)
    {
        _settings = settings;
        _args = args ?? new List<string>();
        // 命名事件由 App 在拿到互斥后立即创建并转交（冷启动窗口期第二实例也能找到）；
        // StartActivationListener 只负责起等待线程，句柄缺失时再补一次。
        _activation = activation;
        _layout = new CardLayoutCoordinator(_cards, () => _settings, () => _disposed,
                                            Dispatcher.CurrentDispatcher);
        _render = new RenderScheduler(new RenderHostAdapter(this), Dispatcher.CurrentDispatcher);
        _settingsApplier = new SettingsApplier(new SettingsHostAdapter(this), _render, _layout, _keys);
        _intro = new OverlayIntro(_cards, () => _settings, _render.CardTemplate,
                                  _render.RenderCardText, _layout.SyncHeight, _layout.Layout,
                                  _render.RenderNow, Dispatcher.CurrentDispatcher);
        _command = new CommandModeController(new CommandHostAdapter(this));
        // D3：后台节省只在叠层真的被别的进程窗口盖住时生效，巡检读的是当前 Settings 树，
        // 所以设置窗改档位后下一轮（≤500ms）就换档，不需要额外的应用钩子。
        _backgroundSaving = new BackgroundSavingService(_cards, () => _settings, Dispatcher.CurrentDispatcher);

        // S-18：趁启动阶段把系统字体表在后台枚举掉（独立 STA 线程），
        // 首次打开设置窗就不再在 UI 线程付那几百毫秒；失败只影响下拉框内容，绝不拖累启动。
        // 字体表随「外观·文字」分区迁出窗口（阶段 2 M4d），预热入口也挪到分区上。
        AppearanceTextSection.WarmFontCache();
    }

    public Settings CurrentSettings => _settings;

    /// <summary>
    /// 当前采样快照（供 <see cref="ICardMetricsHost"/> 的可选宿主能力读取）。
    /// 只读：卡片拿到的是采样线程产出的不可变快照，不要往回写。
    /// </summary>
    // 首轮采样回来之前 LastSnapshot 是空对象（Warmup=false），直接给数据卡会把 0 当真值；
    // 无快照返回 null，富内容按“预热”显示「—」。
    internal MetricsSnapshot CurrentSnapshot => _render.HasSnapshot ? _render.LastSnapshot : null;

    /// <summary>
    /// 当前实际生效的毛玻璃状态：取第一张有窗口的卡片（同一次运行里各卡片的实现一致，
    /// 只是降级时机可能差一帧）。设置窗用它显示「当前实际」，不再只按用户选的下拉框猜。
    /// 还没有卡片窗口时返回「未启用」。
    /// </summary>
    internal GlassRuntimeState CurrentGlassState
    {
        get
        {
            foreach (CardSlot slot in _cards)
            {
                if (slot is null || slot.Window is null) continue;
                return slot.Window.GlassState;
            }

            return new GlassRuntimeState(GlassBackdropKind.None, "", "", true, true);
        }
    }

    public void Start()
    {
        Log.Info("=== 开始启动 ===");
        _render.ResetSnapshot();
        _keys.Configure(_settings.Data.KeyHistoryCount, _settings.Data.RepeatThreshold,
                        _settings.Data.MaxKeyChars);

        bool forcedVisible = _args.Contains("--visible");
        // S-07：--autostart 也尊重“启动后最小化”（注册表命令会带 --minimized）。
        bool minimized = !forcedVisible &&
                         (_settings.Behavior.StartMinimized || _args.Contains("--minimized"));
        bool intro = _settings.Behavior.IntroEnabled && !minimized;
        CardMotion.ApplySettings(_settings);

        CreateCards();
        _overlayVisible = !minimized;

        RefreshVisibility();
        PersistColdStartFreePlacements();

        if (minimized)
            _intro.Reset();
        else if (intro)
            _intro.Begin();

        Log.Info($"卡片已创建，数量={_cards.Count}，可见={_overlayVisible}，显示模式={_settings.Overlay.DisplayMode}，锁定={_settings.Overlay.Locked}");

        _render.Start();
        Safe("后台节省巡检", _backgroundSaving.Start);
        Safe("叠层置顶调度", StartTopmostScheduler);

        Safe("键盘钩子", StartKeyboardHook);
        Safe("采样引擎", StartEngine);
        Safe("全局热键", StartHotkeys);
        Safe("托盘图标", StartTray);
        Safe("开机自启", _settingsApplier.ApplyAutoStart);
        Safe("单实例唤醒", StartActivationListener);

        Log.Info($"启动完成（叠层可见={_overlayVisible}，全局热键={_settings.Hotkeys.ToggleOverlay}/{_settings.Hotkeys.OpenSettings}/{_settings.Hotkeys.ToggleLock}）");

        _tray?.ShowStartupBalloon();
    }

    /// <summary>
    /// C6.2 / P1：冷启动即在自由布局时，第一次布局会给每张已显示卡片播种 placement。
    /// 播种只改内存的话，下次重启仍按「当前窗口」重新播种；迟到的 ApplyPosition 一旦把窗口
    /// 拉回锚点，两张卡就会记成同一坐标。这里在启动布局完成后补一次落盘，让位置真正稳定。
    /// 预览路径（ApplyPreview）不会走到这里，草稿不会被写进用户配置。
    /// </summary>
    void PersistColdStartFreePlacements()
    {
        if (!Settings.IsFreeLayout(_settings.Overlay.LayoutMode)) return;
        int seeded = _layout.FreeLayout.SeededCount;
        if (seeded <= 0) return;

        if (_settingsApplier.SaveSettings())
            Log.Info($"自由布局冷启动播种 {seeded} 张卡片，位置已写入磁盘");
        else
            Log.Warn($"自由布局冷启动播种 {seeded} 张卡片，写入磁盘失败: {(ConfigStore.LastSaveError ?? "原因未知")}");
    }

    // ==================== 卡片 ====================

    void CreateCards()
    {
        _cards.Clear();
        _command.Reset();
        _intro.Reset();

        foreach (CardSettings config in _settings.Cards)
            _cards.Add(CreateSlot(config));
    }

    CardSlot CreateSlot(CardSettings config)
    {
        Settings dialog = _settingsApplier.BuildDialog();
        var slot = new CardSlot
        {
            Config = config,
            Module = CardRegistry.Get(config.Kind),
            Dialog = dialog,
            ContentSignature = _render.ContentSignature(config),
            StyleSignature = _render.StyleSignature()
        };
        slot.Rich = slot.Module as IRichCardModule;
        slot.Host = new CardHost(this, config);

        var window = new OverlayWindow(dialog);
        // 带按钮 / 输入框的卡片（AI 对话、命令行）自己声明需要鼠标，宿主据此关掉这张卡的点击穿透。
        window.Interactive = slot.Rich is not null && slot.Rich.NeedsMouseInput;
        slot.Window = window;

        WireInputCapabilities(slot);

        window.SettingsRequested += ShowSettings;
        window.HideRequested += ToggleVisibility;
        window.LockToggleRequested += ToggleLock;
        window.ExitRequested += Exit;
        window.DragStarted += () => _settingsApplier.BeginCardDrag(slot);
        window.Dragging += (dx, dy) => _settingsApplier.OnCardDragging(slot, dx, dy);
        window.Moved += (dx, dy, monitor) => _settingsApplier.OnCardMoved(slot, dx, dy, monitor, _layoutEditor is null);
        window.SizeChanged += (s, e) => _layout.Schedule();
        window.RaisedTopmost += () =>
        {
            if (slot.Rich is null || slot.Content is null) return;
            try { slot.Rich.OnZOrderChanged(slot.Content); }
            catch (Exception ex) { Log.Warn($"卡片重新置顶后富内容 z 序恢复失败({slot.Config.Name}): {ex.Message}"); }
        };

        return slot;
    }

    /// <summary>
    /// 设置应用后复用一张仍然存在的卡片：换配置对象、模块与宿主服务，
    /// 并重接拖动 / 拖放能力。内容控件的保留或重建由 RenderScheduler 按签名决定。
    /// </summary>
    void RebindSlot(CardSlot slot, CardSettings config, bool summoned)
    {
        // 换配置 = 换 host 里的配置对象；模块种类可能变，内容签名会随之更新。
        slot.Config = config;
        slot.Module = CardRegistry.Get(config.Kind);
        slot.Rich = slot.Module as IRichCardModule;
        slot.Window.Interactive = slot.Rich is not null && slot.Rich.NeedsMouseInput;
        slot.Summoned = summoned;
        slot.Dialog = _settingsApplier.BuildDialog();

        if (slot.Host is null) slot.Host = new CardHost(this, config);
        else slot.Host.Config = config;

        // 设置刚变过：下一次渲染立刻生效，别被刷新间隔压住。
        slot.LastRenderUtc = DateTime.MinValue;

        // 卡片种类可能没变，但模块能力（拖动 / 拖放）要跟着重新接线。
        WireInputCapabilities(slot);
    }

    /// <summary>卡片被删掉：解绑宿主、释放富内容、关闭窗口。</summary>
    void CloseSlot(CardSlot slot)
    {
        if (ReferenceEquals(slot, _command.Card)) _command.Reset();

        ReleaseContent(slot);
        // 释放路径：卡片窗口可能已随设置重建 / 退出被关闭；Close 失败交给 SafeRelease 记录（X-9）。
        SafeRelease.Run(slot.Window.Close, "卡片窗口关闭");
    }

    /// <summary>
    /// 按卡片能力接线：内容自己处理拖动（<see cref="ICardModule.HandlesOwnDrag"/>）时关掉整卡拖动；
    /// 实现 <see cref="ICardDropTarget"/> 的卡片由宿主统一注册 AllowDrop / DragOver / Drop。
    /// </summary>
    void WireInputCapabilities(CardSlot slot)
    {
        if (slot is null || slot.Window is null) return;

        slot.Window.DragEnabled = slot.Module is null || !slot.Module.HandlesOwnDrag;

        var feedback = slot.Module as ICardDropFeedback;
        Action<bool, IDataObject> dropState = null;
        if (feedback is not null)
        {
            dropState = (over, data) =>
            {
                try { feedback.OnDropStateChanged(slot.Content, over, data); }
                catch (Exception ex) { Log.Warn($"卡片拖放状态处理失败: {ex.Message}"); }
            };
        }

        var drop = slot.Module as ICardDropTarget;
        if (drop is null)
        {
            slot.Window.EnableDrop(null, null, dropState);
            return;
        }

        CardSlot captured = slot;
        slot.Window.EnableDrop(
            data =>
            {
                try { return drop.CanDrop(data); }
                catch (Exception ex) { Log.Warn($"卡片拖放判定失败: {ex.Message}"); return false; }
            },
            data =>
            {
                try { drop.Drop(data, captured.Content); }
                catch (Exception ex) { Log.Warn($"卡片拖放处理失败: {ex.Message}"); }
            },
            dropState);
    }

    /// <summary>模块改了数据但采样快照没变：排一次重画。</summary>
    internal void RequestRenderFromModule()
    {
        if (_disposed || Application.Current is null) return;
        Application.Current.Dispatcher.BeginInvoke(new Action(RenderNow), DispatcherPriority.Background);
    }

    /// <summary>
    /// 卡片绕过设置窗改了运行期字段（Chat 模式）并落盘后，刷新它的内容签名。
    /// 不刷新的话下一次应用设置会把模式变化当成“内容变了”，重建 ChatView 并清空新对话。
    /// </summary>
    internal void RefreshContentSignature(CardSettings config)
    {
        if (config is null) return;

        foreach (CardSlot slot in _cards)
        {
            if (!ReferenceEquals(slot.Config, config)) continue;
            slot.ContentSignature = _render.ContentSignature(config);
            return;
        }
    }

    /// <summary>内容尺寸变了：排一次布局校正。</summary>
    internal void RequestLayoutFromModule()
    {
        if (_disposed) return;
        _layout.Schedule();
    }

    // ==================== 显示 / 隐藏 / 堆叠 ====================

    void RefreshVisibility() => RefreshVisibility(false);

    /// <summary>
    /// 按当前可见性刷新所有卡片。animate 只给“显示 / 隐藏全部”用；
    /// 启动、设置重建、截图仍走瞬切，避免离屏验收抓到中间帧。
    /// </summary>
    void RefreshVisibility(bool animate)
    {
        foreach (CardSlot slot in _cards)
        {
            bool show;
            if (!_overlayVisible) show = false;
            else if (slot.Module.IsInteractive) show = _command.IsActive && ReferenceEquals(slot, _command.Card);
            else show = slot.Config.Resident || slot.Summoned;

            if (show && !slot.Shown)
                ShowCard(slot, _render.HasSnapshot ? _render.RenderCardText(slot) : _render.RenderPlaceholderText(slot), animate);
            else if (!show && slot.Shown)
                HideCard(slot, animate);
        }

        if (!animate) _layout.Layout();
    }

    void ShowCard(CardSlot slot, string text) => ShowCard(slot, text, false);

    /// <summary>
    /// 显示卡片。animate=true 时内容淡入 + 上移 8px，其余已显示卡片同时补位；
    /// 启动 / 设置重建 / 截图走 animate=false，保持原来的瞬切语义。
    /// </summary>
    void ShowCard(CardSlot slot, string text, bool animate)
    {
        if (slot is null) return;

        // 刚显示要立刻画一帧，不要等模块的刷新间隔。
        slot.LastRenderUtc = DateTime.MinValue;

        if (slot.Rich is not null)
        {
            EnsureContent(slot);
            slot.Window.ApplyRich(slot.Dialog, slot.Content);
        }
        else
        {
            slot.Window.Apply(slot.Dialog, text ?? "", slot.Config);
        }

        bool motion = animate && CardMotion.Enabled;
        if (motion) slot.Window.PrepareShowMotion();
        else slot.Window.ResetContentMotion();

        slot.Window.Show();
        slot.Window.UpdateLayout();

        slot.Shown = true;
        slot.BodyHeight = slot.Window.CardHeight;
        if (motion) _layout.LayoutAnimated(slot);
        else _layout.Layout();

        if (motion) slot.Window.AnimateShowMotion();

        slot.Window.UpdateClickThrough();
        slot.Window.AssertDisplayModeZOrder();

        // 富内容要等卡片窗口真正显示、布局完成后再开始播放（视频子窗口要贴到正确位置）。
        if (slot.Rich is not null && slot.Content is not null)
        {
            try { slot.Rich.OnVisibilityChanged(slot.Content, true); }
            catch (Exception ex) { Log.Warn($"卡片显示后内容启动失败({slot.Config.Name}): {ex.Message}"); }
        }
    }

    /// <summary>富内容卡片的控件按需创建；重建前释放旧控件（停掉视频 / 动图）。</summary>
    void EnsureContent(CardSlot slot)
    {
        if (slot is null || slot.Rich is null) return;
        if (slot.Content is not null) return;

        try
        {
            slot.Content = slot.Rich.CreateContent(
                new CardRenderContext(_settings,
                    _render.HasSnapshot ? _render.LastSnapshot : null,
                    _keys, slot.Config, null, slot.Host));
            if (slot.Content is not null)
                CardTextStyle.ApplyRichText(_settings.Style, slot.Content);
        }
        catch (Exception ex)
        {
            Log.Warn($"卡片内容创建失败({slot.Config.Name}): {ex.Message}");
            slot.Content = null;
        }
    }

    void ReleaseContent(CardSlot slot)
    {
        if (slot is null || slot.Content is null) return;

        try
        {
            if (slot.Rich is not null) slot.Rich.OnVisibilityChanged(slot.Content, false);
        }
        catch (Exception ex)
        {
            Log.Warn($"卡片释放前停止内容失败({slot.Config.Name}): {ex.Message}");
        }

        try
        {
            var disposable = slot.Content as IDisposable;
            if (disposable is not null) disposable.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn($"卡片富内容释放失败({slot.Config.Name}): {ex.Message}");
        }

        slot.Content = null;
        try { slot.Window.ClearRichContent(); }
        catch (Exception ex) { Log.Warn($"卡片富内容宿主清理失败({slot.Config.Name}): {ex.Message}"); }
    }

    void HideCard(CardSlot slot) => HideCard(slot, false);

    /// <summary>
    /// 隐藏卡片。animate=true 时先把 slot 标记为不占位并让其余卡片补位，
    /// 内容淡出 160ms 后才真正 Hide；若期间又被呼出，完成回调不会误隐藏。
    /// </summary>
    void HideCard(CardSlot slot, bool animate)
    {
        if (slot is null || !slot.Shown) return;

        if (slot.Rich is not null && slot.Content is not null)
        {
            try { slot.Rich.OnVisibilityChanged(slot.Content, false); }
            catch (Exception ex) { Log.Warn($"卡片隐藏前停止内容失败({slot.Config.Name}): {ex.Message}"); }
        }

        slot.Shown = false;
        slot.BodyHeight = 0;

        bool motion = animate && CardMotion.Enabled;
        if (!motion)
        {
            slot.Window.ResetContentMotion();
            slot.Window.Hide();
            _layout.Layout();
            return;
        }

        // 先让其余卡片补位，再淡出旧窗口；两者并行，视觉上像卡片被抽走后空位合拢。
        _layout.LayoutAnimated();
        slot.Window.AnimateHideMotion(() =>
        {
            if (_disposed || slot.Shown) return;
            try { slot.Window.Hide(); }
            catch (Exception ex) { Log.Warn($"卡片隐藏收尾失败: {ex.Message}"); }
        });
    }

    CardSlot FindCommandCard()
    {
        foreach (CardSlot slot in _cards)
            if (slot.Module is not null && slot.Module.IsInteractive) return slot;
        return null;
    }

    CardSlot FindCard(string id)
    {
        foreach (CardSlot slot in _cards)
            if (slot.Config is not null && string.Equals(slot.Config.Id, id, StringComparison.OrdinalIgnoreCase))
                return slot;
        return null;
    }

    void Safe(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Error($"{name} 初始化失败", ex);
        }
    }

    // ==================== 各子系统 ====================

    void StartKeyboardHook()
    {
        _hook = new KeyboardHook(_keys);
        bool ok = _hook.Start();
        Log.Info($"键盘钩子：{(ok ? "已安装" : "安装失败")}");
    }

    void StartEngine()
    {
        _engine = new MetricEngine(_settings);
        _engine.Updated += _render.OnSnapshot;
        _engine.Start();
    }

    void StartHotkeys()
    {
        _hotkeys = new HotkeyManager();
        _hotkeyRouter = new HotkeyRouter(_hotkeys, new HotkeyHostAdapter(this));
        _hotkeyRouter.Register();
    }

    void StartTray()
    {
        _tray = new TrayController(new TrayHostAdapter(this));
        _tray.Start();
    }

    /// <summary>
    /// G-13：全局共享一个置顶调度，2.5 秒遍历一次所有可见叠层。
    /// 每张卡自己持有定时器时，N 张卡 = 每 2.5 秒 N 次无条件 SetWindowPos + 重摆底板；
    /// 现在窗口只在 Z 序真的变化 / topmost 丢失时才动作。
    /// </summary>
    void StartTopmostScheduler()
    {
        _topmostTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(2500)
        };
        _topmostTimer.Tick += (s, e) => RefreshTopmost();
        _topmostTimer.Start();
    }

    void RefreshTopmost()
    {
        if (_disposed) return;

        bool topmost = string.Equals(Settings.NormalizeDisplayMode(_settings.Overlay.DisplayMode),
                                    Settings.DisplayModeTopmost, StringComparison.Ordinal);
        bool desktop = string.Equals(Settings.NormalizeDisplayMode(_settings.Overlay.DisplayMode),
                                     Settings.DisplayModeDesktop, StringComparison.Ordinal);

        // 复制一份再遍历：遍历期间不会有卡片增删（同一 UI 线程），但显式快照更抗未来改动。
        CardSlot[] snapshot = _cards.ToArray();
        foreach (CardSlot slot in snapshot)
        {
            OverlayWindow window = slot is null ? null : slot.Window;
            if (window is null || !window.IsVisible) continue;

            if (topmost) window.RefreshTopmostIfNeeded();
            else if (desktop) window.RefreshDesktopBottomIfNeeded();

            // 无论是否置顶都保留“降级后的玻璃自动重试”：桌面亚克力因瞬态黑屏失败后，
            // 冷却结束要靠这里重新尝试；正常状态该方法直接返回，不反复 Apply 材质。
            window.RetryBackdropIfDegraded();
        }

        // 2.53.0：顺带按真实 Z 序复核一次遮挡结论（2.5 秒一次，设置窗不可见时直接返回）。
        // 别的程序 / 系统改过窗口 Z 序后，遮挡判定不能一直用旧结论。
        UpdateSettingsOccluder();
    }

    /// <summary>
    /// G-12：命名唤醒事件。App 在拿到单实例互斥后立即调用它创建；
    /// 本控制器只在这里兜底（例如单独构造控制器的测试 / 截图模式）。
    /// </summary>
    internal const string ActivationEventName = "Local\\MirrorpondHUD.Activate";

    /// <summary>创建失败返回 null，并把原因写进 <paramref name="error"/>（调用方必须落日志）。</summary>
    internal static EventWaitHandle CreateActivationEvent(out string error)
    {
        try
        {
            error = "";
            return new EventWaitHandle(false, EventResetMode.AutoReset, ActivationEventName);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    void StartActivationListener()
    {
        if (_activation is null)
        {
            // 句柄缺失时再补一次；仍失败就明确记录“第二实例唤不醒本进程”，不能静默跳过。
            _activation = CreateActivationEvent(out string error);
            if (_activation is null)
            {
                Log.Warn($"单实例唤醒不可用（创建命名事件失败）: {error}");
                return;
            }
        }

        _activationThread = new Thread(() =>
        {
            while (!_disposed)
            {
                try
                {
                    if (_activation.WaitOne(500) && !_disposed)
                    {
                        Application.Current.Dispatcher.BeginInvoke(new Action(ShowSettings));
                    }
                }
                catch (ObjectDisposedException)
                {
                    // G-19：退出流程是「先 Set 再 Dispose」，监听线程可能正好在 WaitOne 里醒来并撞上
                    // 已释放的句柄。这是停机时的预期竞态，不是故障 —— 以前它会写一条伪 WARN，
                    // 让每次正常退出都像出了事。
                    Log.Debug("唤醒监听在停机阶段结束（句柄已释放，预期竞态）");
                    return;
                }
                catch (Exception ex)
                {
                    // 已经在退出 / 已释放：不再把收尾期异常报成业务失败。
                    if (_disposed)
                    {
                        Log.Debug($"唤醒监听在停机阶段结束: {ex.Message}");
                        return;
                    }

                    Log.Warn($"唤醒监听退出: {ex.Message}");
                    return;
                }
            }
        })
        {
            IsBackground = true,
            Name = "MirrorpondHUD.Activate"
        };
        _activationThread.Start();
        Log.Info("单实例唤醒监听已启动");
    }

    // ==================== 渲染 ====================

    /// <summary>渲染入口；定时器 / 快照 / 变量表都在 <see cref="RenderScheduler"/> 里。</summary>
    void RenderNow() => _render.RenderNow();

    // ==================== 快捷命令行 ====================

    public void ToggleCommandLine() => _command.Toggle(FindCommandCard());

    public void ExitCommandLine() => _command.Exit();

    // ==================== 操作 ====================

    public void ToggleVisibility()
    {
        _layoutEditor?.Dispose();
        if (_cards.Count == 0) return;

        bool animate = CardMotion.OverallMotion;
        if (_overlayVisible)
        {
            if (_command.IsActive) _command.Exit();
            if (_intro.IsRunning) _intro.Finish();
            _overlayVisible = false;
            foreach (CardSlot slot in _cards) HideCard(slot, animate);
        }
        else
        {
            _overlayVisible = true;
            RefreshVisibility(animate);
            RenderNow();
        }

        Log.Info($"叠层可见={_overlayVisible} 整体动效={animate}");
        _tray?.Update();
    }

    public void ToggleLock()
    {
        _layoutEditor?.Dispose();
        if (_command.IsActive) _command.Exit();
        SetLocked(!_settings.Overlay.Locked);
    }

    /// <summary>设置叠层是否锁定（锁定 = 鼠标穿透）。</summary>
    void SetLocked(bool locked)
    {
        bool changed = _settings.Overlay.Locked != locked;
        _settings.Overlay.Locked = locked;

        foreach (CardSlot slot in _cards)
        {
            slot.Dialog.Overlay.Locked = locked;
            slot.Window.RefreshSettings(slot.Dialog);
        }

        if (changed)
        {
            SaveSettings();
            _tray?.Update();
            Log.Info($"叠层锁定={locked}");
        }
    }

    public void ShowSettings()
    {
        _layoutEditor?.Dispose();
        if (_command.IsActive) _command.Exit();

        if (_settingsWindow is null)
        {
            // 第 5 个参数把「当前实际实现」提供给设置窗：下拉框是用户的期望，运行时状态才是事实。
            _settingsWindow = new SettingsWindow(_settingsApplier.PersistedSettings, ApplySettings, ApplyAnchor, ClearKeys,
                                                 () => CurrentGlassState,
                                                 () => _settingsApplier.LastApplyWarning,
                                                 ApplyPreview,
                                                 () => _settingsApplier.PersistedSettings);
            // J1-4：设置页「显示一次」走和托盘找回同一条链路，不保存、不写盘。
            _settingsWindow.SummonCardHandler = SummonCard;
            _settingsWindow.BeginLayoutEdit = BeginLayoutEdit;
            // 2.52.0：设置窗可见期间给后台取样泵降载。挂在这里而不是 ShowSettings 末尾：
            // 窗口隐藏（关闭走的是隐藏而不是销毁）时也要能收到通知，否则泵会一直停在低频。
            _settingsWindow.IsVisibleChanged += (s, e) => SyncSettingsLoadShed();
            _settingsWindow.Activated += (s, e) => _hotkeyRouter?.RefreshForeground();
            _settingsWindow.Deactivated += (s, e) => _hotkeyRouter?.RefreshForeground();
            // 2.53.0：移动 / 改尺寸都要重算遮挡；设置窗可以拖到卡片上，也可以只遮住一部分卡片。
            _settingsWindow.LocationChanged += (s, e) => UpdateSettingsOccluder();
            _settingsWindow.SizeChanged += (s, e) => UpdateSettingsOccluder();
            if (_settingsWindow.LoadFailed)
            {
                _settingsWindow.CloseForReal();
                _settingsWindow = null;
                // 设置窗刚被关掉，不能再当 Owner；传 null 让提示置顶居中，避免又一次打不开。
                ShowOwnedWarning(null,
                    "无法读取当前设置，设置窗口没有打开（详情见日志）。\n" +
                    "为避免把默认值写回 settings.json，本次不允许保存。");
                return;
            }
        }
        else if (!_settingsWindow.Reload(_settingsApplier.PersistedSettings))
        {
            ShowOwnedWarning(_settingsWindow,
                "无法读取当前设置，设置窗口没有刷新（详情见日志）。\n" +
                "为避免把默认值写回 settings.json，本次不允许保存。");
            return;
        }

        _settingsWindow.Show();
        _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
        _settingsWindow.Topmost = true;
        _settingsWindow.Topmost = false;
        Log.Info("设置窗口已打开");
    }

    /// <summary>
    /// 2.52.0：设置窗可见时给后台 UI 线程泵降载；2.53.0 批次 D 起同时登记遮挡矩形，
    /// 让「被完全盖住的卡片」可以连一帧都不画（露在外面的仍降频运行）。
    ///
    /// 为什么不是简单计数：<c>IsVisibleChanged</c> 在一次开窗里可能触发多次，
    /// 用计数会在多 Enter 一次之后永远回不到 0，泵就永久停在低频档。
    /// <see cref="UiLoadShed"/> 按原因去重，这里重复调用无副作用。
    /// </summary>
    void SyncSettingsLoadShed()
    {
        _hotkeyRouter?.WatchSettingsForeground(_settingsWindow is not null && _settingsWindow.IsVisible);
        if (_settingsWindow is null || !_settingsWindow.IsVisible)
        {
            // Exit 会连这个原因登记的遮挡矩形一起丢掉：设置窗关掉后不能留下「幽灵遮挡」，
            // 否则卡片动画会永久停在冻结状态，而日志里降载已经结束。
            UiLoadShed.Exit(SettingsShedReason);
            return;
        }

        UiLoadShed.Enter(SettingsShedReason);
        UpdateSettingsOccluder();
    }

    /// <summary>
    /// 把设置窗当前的屏幕矩形登记为遮挡源。移动 / 改尺寸都要重算：
    /// 设置窗可以被拖到卡片上，也可以被缩小到只遮住一部分卡片。
    /// 坐标用 <c>GetWindowRect</c> 的物理像素，与 <see cref="UiLoadShed.TryGetScreenBounds"/>
    /// （<c>PointToScreen</c> + DPI 缩放）同一口径，跨屏不会错位。
    /// </summary>
    void UpdateSettingsOccluder()
    {
        if (_settingsWindow is null || !_settingsWindow.IsVisible) return;

        IntPtr hwnd = new WindowInteropHelper(_settingsWindow).Handle;
        if (hwnd == IntPtr.Zero || !TryGetWindowScreenRect(hwnd, out ScreenRect rect))
        {
            // 量不到矩形就只能退化成"只降频、不冻结"：所有卡片都按露在外面处理。
            // 这是降级不是静默：原因进日志（窗口移动会高频触发，按 30 秒节流）。
            _occluderFailure.Failure($"设置窗矩形读取失败（hwnd={hwnd}），本轮不做遮挡冻结");
            UiLoadShed.ClearOccluder(SettingsShedReason);
            return;
        }

        // 遮挡必须先看 Z 序，不能只看矩形相交。默认显示模式为置顶时卡片窗口是 topmost，
        // 而设置窗只是普通窗口 —— 设置窗其实在卡片下面，卡片浮在设置窗之上，用户看得见。
        // 这时按矩形判"被完全遮住"会把一张明明在动的卡片冻住，比多画一帧严重得多
        // （报告 §7.3 也明确要求"不要冻结露在设置窗外的卡片"）。
        // 只有设置窗确实压在所有可见卡片之上（仅桌面 / 普通模式）才启用遮挡冻结。
        if (AnyCardAboveSettings(hwnd))
        {
            _occluderFailure.Success();
            UiLoadShed.ClearOccluder(SettingsShedReason);
            return;
        }

        _occluderFailure.Success();
        // 带上 owner：设置窗自己的预览控件（主题预览的 OverlaySurface 等）落在同一个矩形里，
        // 但它们没被遮住，不能被判成遮挡。
        UiLoadShed.SetOccluder(SettingsShedReason, rect, _settingsWindow);
    }

    /// <summary>
    /// Z 序里是否有卡片压在设置窗上方。GW_HWNDPREV 是"更靠上"的窗口：
    /// 从设置窗往上走，遇到任何一张可见卡片就说明设置窗盖不住它。
    /// 只走设置窗上方那一小段，代价与卡片数无关。
    /// </summary>
    bool AnyCardAboveSettings(IntPtr settingsHwnd)
    {
        var handles = new List<IntPtr>(_cards.Count);
        foreach (CardSlot slot in _cards)
        {
            OverlayWindow window = slot.Window;
            if (window is null || !window.IsVisible) continue;
            IntPtr cardHwnd = new WindowInteropHelper(window).Handle;
            if (cardHwnd != IntPtr.Zero) handles.Add(cardHwnd);
        }
        if (handles.Count == 0) return false;

        IntPtr current = Native.GetWindow(settingsHwnd, Native.GwHwndPrev);
        // 防御性上限：Z 序链理论上有限，异常时也不能在这个 UI 线程路径上死转。
        for (int guard = 0; current != IntPtr.Zero && guard < 4096; guard++)
        {
            if (handles.Contains(current)) return true;
            current = Native.GetWindow(current, Native.GwHwndPrev);
        }
        return false;
    }

    /// <summary>窗口的屏幕矩形（物理像素）；句柄无效时返回 false。</summary>
    static bool TryGetWindowScreenRect(IntPtr hwnd, out ScreenRect rect)
    {
        rect = default;
        if (hwnd == IntPtr.Zero) return false;
        if (!Native.GetWindowRect(hwnd, out Native.Rect native)) return false;

        rect = new ScreenRect(native.Left, native.Top, native.Right, native.Bottom);
        return !rect.IsEmpty;
    }

    /// <summary>设置窗遮挡矩形读取失败的节流打点。</summary>
    readonly LogThrottle _occluderFailure = new("设置窗遮挡矩形", 30000);

    /// <summary>降载原因标识；Enter / Exit 必须用同一个字符串，否则去重集合对不上。</summary>
    const string SettingsShedReason = "设置窗口";

    /// <summary>命令行（前台输入界面）的降载原因。</summary>
    const string CommandShedReason = "命令行";

    /// <summary>宿主自己弹出的提示窗（<see cref="HudDialog"/>）的降载原因。</summary>
    const string DialogShedReason = "提示弹窗";

    /// <summary>
    /// 提示弹窗也是前台界面：<see cref="HudDialog"/> 内部跑的是 <c>ShowDialog</c> 的嵌套消息循环，
    /// 后台泵照样在转，所以弹窗期间同样登记降载原因。弹窗实现文件不在批次 D 的改动范围内，
    /// 这里在宿主自己的调用点登记，覆盖「设置读取失败」这类必经路径。
    /// </summary>
    void ShowOwnedWarning(Window owner, string message)
    {
        UiLoadShed.Enter(DialogShedReason);
        try
        {
            // C10：样式交给统一解析（窗口级 provider → 应用级 provider），持有可见设置窗时仍是设置页配色，
            // owner 为空（设置读取失败 / 设置窗已隐藏）时跟随当前外观包，不再固定成中性白。
            HudDialog.ShowWarning(owner, "MirrorpondHUD", message);
        }
        finally
        {
            UiLoadShed.Exit(DialogShedReason);
        }
    }

    void ClearKeys()
    {
        _keys.Clear();
        RenderNow();
    }

    public bool ApplySettings(Settings settings)
    {
        _layoutEditor?.Dispose();
        bool applied = _settingsApplier.Apply(settings);
        // 置顶 / 显示模式可能刚被改过（设置窗自己就有"置顶"开关），卡片与设置窗的上下关系
        // 变了，遮挡结论必须立刻重算，否则会按旧 Z 序冻结 / 不冻结。
        UpdateSettingsOccluder();
        return applied;
    }

    /// <summary>
    /// 设置窗的实时预览（2.51.1）：只把草稿应用到叠层，不落盘 / 不注册热键 / 不改开机自启。
    /// 与 <see cref="ApplySettings"/> 一样，置顶开关可能刚被改过，遮挡结论要立即重算。
    /// </summary>
    internal bool ApplyPreview(Settings settings)
    {
        _layoutEditor?.Dispose();
        bool applied = _settingsApplier.ApplyPreview(settings);
        UpdateSettingsOccluder();
        return applied;
    }

    /// <summary>临时布局编辑不修改锁定配置；只有工具窗确认后才写入位置。</summary>
    internal bool BeginLayoutEdit()
    {
        if (_disposed) return false;
        _layoutEditor?.Dispose();
        bool free = Settings.IsFreeLayout(_settings.Overlay.LayoutMode);
        double x = _settings.Overlay.X;
        double y = _settings.Overlay.Y;
        int monitor = _settings.Overlay.Monitor;
        string device = _settings.Overlay.MonitorDevice;
        ScreenInfo screen = ScreenGeometry.Get(monitor, device);
        if (screen is null) { Log.Warn("无法编辑位置：没有可用显示器"); return false; }

        // 自由布局的事务边界是 CardSettings.Placement（设计 D12）：进入时先播种，再逐卡快照；
        // 取消必须把每一张卡的本体坐标都还原，不能只回滚 Overlay.X/Y。
        Dictionary<CardSettings, CardPlacement> snapshot = null;
        if (free)
        {
            _layout.FreeLayout.SeedFreeLayout(_settings);
            snapshot = SnapshotPlacements();
        }

        try
        {
            _layoutEditor = new LayoutEditController(_settings.Style, screen, free, save =>
            {
                Log.Info($"位置编辑结束：保存={save}，自由布局={free}");
                _layoutEditor = null;
                foreach (CardSlot slot in _cards)
                {
                    slot.Window.SetLayoutEditing(false);
                    slot.Window.LayoutSnap = null;
                }
                _layout.GridLayer.EndEdit();
                if (!save)
                {
                    _settings.Overlay.X = x;
                    _settings.Overlay.Y = y;
                    _settings.Overlay.Monitor = monitor;
                    _settings.Overlay.MonitorDevice = device;
                    if (free) RestorePlacements(snapshot);
                }
                _layout.EndDrag(null, null);
                if (free) _layout.FreeLayout.ApplyAll(_settings, false);
                _settingsWindow?.SyncAnchor(_settings.Overlay.X, _settings.Overlay.Y, _settings.Overlay.Monitor);
                if (save && !SaveSettings())
                    HudDialog.ShowWarning(_settingsWindow, "布局保存失败", ConfigStore.LastSaveError ?? "请稍后重试。");
            }, ShowSettings);
            foreach (CardSlot slot in _cards)
            {
                // 自由布局没有「整叠」概念：不挂吸附回调，拖动自由跟随，松手在 OnCardMoved 吸附。
                slot.Window.LayoutSnap = free
                    ? null
                    : (physicalX, physicalY) => SnapEditingStack(slot, physicalX, physicalY);
                slot.Window.SetLayoutEditing(true);
            }
            if (free)
            {
                _layout.FreeLayout.ApplyAll(_settings, false);
                _layout.GridLayer.BeginEdit(_settings);
            }
            _layoutEditor.Show();
            Log.Info(free ? "自由布局编辑已打开（拖动单卡，松手吸附网格）" : "位置编辑窗口已打开");
            return true;
        }
        catch (Exception ex)
        {
            _layoutEditor?.Dispose();
            _layout.GridLayer.EndEdit();
            Log.Error("打开布局编辑失败", ex);
            HudDialog.ShowWarning(_settingsWindow, "布局编辑", ex.Message);
            return false;
        }
    }

    Dictionary<CardSettings, CardPlacement> SnapshotPlacements()
    {
        var snapshot = new Dictionary<CardSettings, CardPlacement>();
        foreach (CardSlot slot in _cards)
        {
            CardSettings config = slot?.Config;
            if (config is null) continue;
            CardPlacement source = config.Placement;
            snapshot[config] = source is null ? null : new CardPlacement
            {
                MonitorDevice = source.MonitorDevice ?? "",
                X = source.X,
                Y = source.Y,
                EdgeBarSide = source.EdgeBarSide ?? "",
                Z = source.Z
            };
        }
        return snapshot;
    }

    void RestorePlacements(Dictionary<CardSettings, CardPlacement> snapshot)
    {
        if (snapshot is null) return;
        foreach (KeyValuePair<CardSettings, CardPlacement> pair in snapshot)
        {
            CardSettings config = pair.Key;
            CardPlacement saved = pair.Value;
            if (saved is null) { config.Placement = null; continue; }
            CardPlacement target = config.Placement ?? (config.Placement = new CardPlacement());
            target.MonitorDevice = saved.MonitorDevice;
            target.X = saved.X;
            target.Y = saved.Y;
            target.EdgeBarSide = saved.EdgeBarSide;
            target.Z = saved.Z;
        }
    }

    Point SnapEditingStack(CardSlot slot, int physicalX, int physicalY)
    {
        ScreenInfo screen = ScreenGeometry.Get(slot.Window.DetectMonitorAt(physicalX, physicalY));
        if (screen is null) return new Point(physicalX, physicalY);
        _layoutEditor?.MoveGuides(screen);
        double width = screen.WorkWidth / screen.ScaleX;
        double height = screen.WorkHeight / screen.ScaleY;
        double left = (physicalX - screen.WorkLeft) / screen.ScaleX;
        double top = (physicalY - screen.WorkTop) / screen.ScaleY;
        CardLayoutCoordinator.StackPlan plan = _layout.PlanVisible(height, _settings.Overlay.Y);
        int index = _layout.ShownIndexOf(slot);
        double offsetY = index >= 0 && index < plan.Tops.Length ? plan.Tops[index] : 0;
        string align = Settings.NormalizeCardAlign(_settings.Style.CardAlign);
        bool right = align == "Right" || (align == "Auto" && left + slot.Window.CardWidth / 2 >= width / 2);
        double stackWidth = Math.Max(_layout.StackWidth, slot.Window.CardWidth);
        double offsetX = right ? stackWidth - slot.Window.CardWidth : 0;
        double shadow = _settings.Overlay.Shadow ? 20 : 0;
        Point anchor = LayoutEditGeometry.Snap(new Point(left - offsetX, top - offsetY),
            new Size(stackWidth + shadow, plan.StackHeight + shadow), new Size(width, height));
        return new Point(screen.WorkLeft + (anchor.X + offsetX) * screen.ScaleX,
            screen.WorkTop + (anchor.Y + offsetY) * screen.ScaleY);
    }

    void ApplyAnchor(double x, double y, int monitor)
    {
        _layoutEditor?.Dispose();
        _settingsApplier.ApplyAnchor(x, y, monitor);
    }

    /// <summary>写设置文件并如实记录失败；调用方（设置窗 / 卡片宿主）按返回值提示（P0-2）。</summary>
    bool SaveSettings() => LayoutEditPersistence.Run(_layoutEditor, _settingsApplier.SaveSettings);

    internal bool SaveCardSettings() => LayoutEditPersistence.Run(_layoutEditor, () => ConfigStore.Save(_settings));

    void ToggleAutoStart() => LayoutEditPersistence.Run(_layoutEditor, () =>
    {
        _settingsApplier.ToggleAutoStart();
        return true;
    });

    // ==================== 热键 ====================

    /// <summary>非常驻卡片的呼出 / 收起。</summary>
    void ToggleCard(CardSlot slot) => _settingsApplier.ToggleCard(slot);

    /// <summary>
    /// 找回一张没有呼出热键的卡片：确保叠层可见并把卡片标成 Summoned，复用普通渲染路径。
    /// 只改运行期状态，不写盘、不改 Resident / Hotkey；Summoned 的既有语义是「这次显示期间
    /// 要留在叠层上」，全局隐藏只隐藏窗口、不清标记，重新显示叠层时卡片会自己回来。
    /// 返回 null 表示已呼出，否则是给用户看的原因（同时已经写过 Warn 日志）。
    /// </summary>
    internal string SummonCard(string cardId)
    {
        if (_disposed) return "程序正在退出，无法呼出卡片";

        CardSlot slot = FindCard(cardId);
        if (slot is null)
        {
            Log.Warn($"找回卡片失败：找不到卡片 Id={cardId}（可能已删除，或改动尚未保存并应用）");
            return "找不到这张卡片：可能刚被删除，或改动尚未保存并应用。";
        }

        if (slot.Module is null)
        {
            Log.Warn($"找回卡片失败：卡片「{slot.Config.Name}」的模块没有加载");
            return "这张卡片加载失败，无法显示（详情见日志）。";
        }

        if (slot.Module.IsInteractive)
        {
            Log.Warn($"找回卡片失败：卡片「{slot.Config.Name}」是交互卡片，没有固定的叠层位置");
            return "交互卡片请用它自己的呼出热键，不能从找回入口呼出。";
        }

        if (!_overlayVisible)
        {
            // 先让叠层回到可见状态：常驻卡一起补位，跟手动显示叠层是同一个观感。
            _overlayVisible = true;
            RefreshVisibility();
        }

        if (!slot.Summoned || !slot.Shown)
        {
            slot.Summoned = true;
            ShowCard(slot, _render.HasSnapshot ? _render.RenderCardText(slot) : _render.RenderPlaceholderText(slot),
                     CardMotion.OverallMotion);
            Log.Info($"卡片「{slot.Config.Name}」已从找回入口呼出");
        }
        else
        {
            // 已经在屏幕上：复核一次 Z 序，避免用户以为点了没反应。
            slot.Window.AssertDisplayModeZOrder();
            Log.Info($"卡片「{slot.Config.Name}」已在叠层上显示，无需重复呼出");
        }

        RenderNow();
        _tray?.Update();
        return null;
    }

    public void Exit()
    {
        _layoutEditor?.Dispose();
        // 退出软件不是「退出设置」：先无提示关闭设置窗，避免未保存弹窗挡住 Shutdown。
        try
        {
            if (_settingsWindow is not null) _settingsWindow.CloseForShutdown();
        }
        catch (Exception ex)
        {
            Log.Warn($"退出前关闭设置窗失败: {ex.Message}");
        }

        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _layoutEditor?.Dispose();
        _disposed = true;

        // G-13：共享置顶调度随控制器一起停，不能留一个每 2.5 秒遍历已关闭窗口的定时器。
        if (_topmostTimer is not null)
        {
            try { _topmostTimer.Stop(); } catch (Exception ex) { Log.Debug($"停止置顶调度失败: {ex.Message}"); }
            _topmostTimer = null;
        }

        // 以下全部处在释放路径：渲染 / 主题 / 激活事件 / 采样 / 钩子 / 托盘
        // 可能已经随窗口关闭或上一次清理释放。统一走 SafeRelease.Run（X-9）：
        // 「对象已释放 / 状态已失效」记 Debug，其余异常记 Warn，不再用空 catch 吞掉。
        SafeRelease.Run(_render.Dispose, "渲染调度");
        SafeRelease.Run(_intro.Dispose, "入场动画");
        // 巡检定时器必须先停：卡片窗口随后关闭，再让它跑一轮会碰到半拆的窗口。
        SafeRelease.Run(_backgroundSaving.Dispose, "后台节省巡检");

        foreach (CardSlot slot in _cards)
        {
            ICliFocusTarget target = slot.Content as ICliFocusTarget;
            if (target is not null) SafeRelease.Run(target.Cancel, "命令行焦点取消");
        }

        // G-19：先唤醒监听线程（它会看到 _disposed 直接退出），再释放句柄；
        // 顺序反了就会稳定触发 ObjectDisposedException。
        SafeRelease.Run(() => _activation?.Set(), "唤醒事件触发");
        SafeRelease.Run(() => _activation?.Dispose(), "唤醒事件句柄");
        _activation = null;

        SafeRelease.Run(() => _engine?.Dispose(), "指标采样");
        SafeRelease.Run(() => _hook?.Dispose(), "键盘钩子");
        SafeRelease.Run(() => _hotkeyRouter?.Dispose(), "热键路由");
        SafeRelease.Run(() => _hotkeys?.Dispose(), "全局热键");
        SafeRelease.Run(() => _tray?.Dispose(), "托盘图标");

        SafeRelease.Run(() =>
        {
            if (_settingsWindow is not null) _settingsWindow.CloseForReal();
        }, "设置窗口");

        // 2.52.0：窗口销毁后不一定还会收到 IsVisibleChanged，这里兜底收回降载请求，
        // 否则进程里会一直挂着一个「设置窗口」原因（调试期看 UiLoadShed.Current 会误判）。
        // 2.53.0：命令行 / 提示弹窗的原因同样兜底清掉，遮挡矩形随原因一起丢弃。
        UiLoadShed.Exit(SettingsShedReason);
        UiLoadShed.Exit(CommandShedReason);
        UiLoadShed.Exit(DialogShedReason);

        foreach (CardSlot slot in _cards)
        {
            ReleaseContent(slot);
            SafeRelease.Run(slot.Window.Close, "卡片窗口");
        }
        _cards.Clear();
    }
}
