using System;
using System.Collections.Generic;
using System.Windows;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>设置应用 / 卡片同步需要宿主提供的状态与动作。</summary>
internal interface ISettingsHost
{
    Settings Settings { get; set; }
    IList<CardSlot> Cards { get; }
    bool OverlayVisible { get; set; }

    CardSlot CreateSlot(CardSettings config);
    void RebindSlot(CardSlot slot, CardSettings config, bool summoned);
    void CloseSlot(CardSlot slot);
    void ShowCard(CardSlot slot, string text, bool animate);
    void HideCard(CardSlot slot, bool animate);
    void BeginCardDrag(CardSlot slot);
    void OnCardDragging(CardSlot slot, int dx, int dy);
    void ToggleCommandCard(CardSlot slot);
    void ExitCommandLine();
    void FinishIntro();
    void RefreshVisibility();
    void RebuildHotkeys();
    void UpdateEngine();
    void RefreshTray();
    void SyncSettingsWindowAnchor(double x, double y, int monitor);
}

/// <summary>
/// 设置应用与卡片同步：应用设置窗里的新配置、增删 / 重排卡片窗口、拖拽后的锚点落盘、
/// 开机自启与非常驻卡片的呼出 / 收起。
///
/// 从 <see cref="OverlayController"/> 抽出来（2026-11 审阅第三批第 12 项）：
/// 控制器只保留“公开 API + 协调”。运行树允许承载实时预览，持久树单独保留正式应用结果，
/// 防止 F8、拖动和卡片保存绕过设置窗把草稿写盘。
/// </summary>
internal sealed class SettingsApplier
{
    readonly ISettingsHost _host;
    // 运行树可以是草稿；只有正式应用能替换持久树，任何旁路保存都不得把预览落盘。
    Settings _persistedSettings;

    public Settings PersistedSettings
    {
        get
        {
            // 即便拖动 / F8 尚未触发保存，恢复与重开设置窗也应看见最新运行时位置和锁定。
            MergeRuntimeOverlay(_persistedSettings, _host.Settings);
            return _persistedSettings;
        }
    }
    readonly RenderScheduler _render;
    readonly CardLayoutCoordinator _layout;
    readonly KeyHistory _keys;

    // 拖动期间只做「其他卡片按增量跟随」：锚点等到松手才更新，避免每帧落盘与重排。
    CardSlot _dragSlot;
    int _dragLastDx;
    int _dragLastDy;

    /// <summary>
    /// T-11：每张已显示卡片的拖动起点（物理像素）。拖动中整叠位置按「被拖卡片的合法落点」
    /// 绝对重算，不能靠增量累加——被工作区挡住时增量与实际位移不一致，其余卡片会越跟越偏。
    /// </summary>
    readonly Dictionary<CardSlot, (int X, int Y)> _dragStartPhys = new();

    /// <summary>本次拖动是否已经因工作区限制被夹过（只记一条 Debug，避免每帧刷日志）。</summary>
    bool _dragLimitedLogged;
    /// <summary>C6.2 拖动性能采样：只统计自由布局的布局回调耗时（门槛 p95 ≤ 4ms）。</summary>
    readonly FreeLayoutModel.DragPerfSampler _dragCallbackSampler = new();
    readonly FreeLayoutModel.DragPerfSampler _dragIntervalSampler = new();
    readonly System.Diagnostics.Stopwatch _dragCallbackWatch = new();
    readonly System.Diagnostics.Stopwatch _dragFrameWatch = new();

    /// <summary>
    /// S-06：本次 Apply 中“设置已生效但附属动作失败”的原因（目前是开机自启写注册表）。
    /// 设置窗在成功后把它追加到状态行，避免出现“已保存并应用”但自启其实没写进去。
    /// </summary>
    public string LastApplyWarning { get; private set; }

    public SettingsApplier(ISettingsHost host, RenderScheduler render,
                           CardLayoutCoordinator layout, KeyHistory keys)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _persistedSettings = host.Settings;
        _render = render ?? throw new ArgumentNullException(nameof(render));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
    }

    /// <summary>
    /// 每张卡片的窗口需要「外观 + 本卡位置」。这里浅拷贝一份 <see cref="Settings"/>：
    /// 外观 / CLI / 热键这些大对象共享同一个实例，只有 <see cref="OverlaySettings"/> 单独复制
    /// （窗口会改自己的 X / Y / 锁定状态，不能互相踩）。
    ///
    /// 不做整份 JSON 深拷贝：卡片越多副本越多；而且克隆绕过 Normalize，两份配置容易再次漂移。
    /// </summary>
    public Settings BuildDialog()
    {
        Settings settings = _host.Settings;
        return new Settings
        {
            SchemaVersion = settings.SchemaVersion,
            Overlay = CopyOverlay(settings.Overlay),
            Style = settings.Style,
            Cli = settings.Cli,
            Data = settings.Data,
            Behavior = settings.Behavior,
            Hotkeys = settings.Hotkeys,
            Cards = settings.Cards
        };
    }

    static OverlaySettings CopyOverlay(OverlaySettings source)
    {
        if (source is null) return new OverlaySettings();
        return new OverlaySettings
        {
            X = source.X,
            Y = source.Y,
            Monitor = source.Monitor,
            // G-14：显示器身份是设备名；对话框复制设置时必须一起带上，否则应用设置时
            // 会把旧序号当成新选择。
            MonitorDevice = source.MonitorDevice,
            Locked = source.Locked,
            DisplayMode = source.DisplayMode,
            CornerRadius = source.CornerRadius,
            Shadow = source.Shadow,
            // C3/C23：布局三字段与「全部使用全局设定」也必须跟着拷贝——卡片窗口从这份副本
            // 读布局模式决定排布、读开关决定是否套用每卡覆盖尺寸，漏拷会静默回落默认值。
            LayoutMode = source.LayoutMode,
            HorizontalAnchor = source.HorizontalAnchor,
            VerticalAnchor = source.VerticalAnchor,
            UseGlobalGeometry = source.UseGlobalGeometry,
            // C6.2：网格密度 / 显示模式也是布局状态，副本漏拷会让预览回落到默认值。
            GridDensity = source.GridDensity,
            GridDisplay = source.GridDisplay
        };
    }

    /// <summary>正式应用：把设置交给运行中的叠层，并注册热键、同步开机自启、写入磁盘。</summary>
    public bool Apply(Settings settings) => ApplyCore(settings, persist: true);

    /// <summary>
    /// 实时预览（2.51.1）：把设置窗里的草稿应用到叠层 / 卡片，**不落盘、不注册热键、不改开机自启**，
    /// 也不提前收掉启动打字动画。失败回滚与正式应用共用同一条路径。
    ///
    /// 为什么卡片内容 / 顺序也要一起同步：预览的验收目标不是“只换颜色”，用户在外观页调完颜色后
    /// 还可能在内容页改名 / 改模板 / 拖动顺序，切回卡片时必须看到同一份草稿。
    /// 预览只改内存里的实时设置树；恢复 / 放弃时由设置窗读取 <see cref="PersistedSettings"/> 重新应用。
    /// </summary>
    public bool ApplyPreview(Settings settings) => ApplyCore(settings, persist: false);

    /// <summary>
    /// 设置应用的唯一入口。<paramref name="persist"/> 为 false 时只做运行期生效的步骤：
    /// Normalize / SyncCards / 引擎与可见性刷新 / 立即重绘；落盘、热键与开机自启全部跳过。
    /// </summary>
    bool ApplyCore(Settings settings, bool persist)
    {
        if (settings is null)
        {
            Log.Warn("设置应用被忽略：传入的设置对象为空");
            return false;
        }

        // 预览不打断命令行：设置窗打开时命令行已经退出，预览路径没有理由再动它。
        if (persist) _host.ExitCommandLine();
        LastApplyWarning = null;

        // 位置与锁定是运行时状态：只由拖动、F8 和托盘菜单改变。
        // 设置窗口里的坐标是打开窗口那一刻的快照，这里必须以实时值为准。
        Settings current = _host.Settings;
        MergeRuntimeOverlay(settings, current);

        // 正式应用会结束启动动画；预览只是“看看效果”，不能把用户还没看完的动画吃掉。
        if (persist) _host.FinishIntro();

        var summoned = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (CardSlot slot in _host.Cards) summoned[slot.Config.Id] = slot.Summoned;

        _host.Settings = settings;
        try
        {
            settings.Normalize();
            CardModel.Normalize(settings);
            // 日志等级属于“立即生效”的运行期偏好：放在写日志 / SyncCards 之前，
            // 保存后的日志就按新等级过滤。
            Log.SetMinLevel(settings.Behavior.LogLevel);
            // C20：有效性标记是全局绘制开关，必须在重建卡片视图之前落到 UiKit 静态位，
            // 否则新视图首帧仍按旧值画，要等下一次刷新才更新。
            CardSourceState.ShowValidityMark = settings.Style.ShowValidityMark;

            SyncCards(summoned);

            // C23：把每卡尺寸开关与配置注入窗口。窗口只读引用，写回统一走 Moved → OnCardMoved。
            foreach (CardSlot slot in _host.Cards)
            {
                if (slot.Window is null) continue;
                slot.Window.CardConfig = slot.Config;
                slot.Window.ResizeEnabled = !settings.Overlay.UseGlobalGeometry;
                slot.Window.ApplyCardSize();
            }

            // 编辑态里改网格密度 / 显示方式（或主题色）立即重建网格层；非编辑态只记签名，
            // 下次 BeginEdit 会按最新设置重建，不产生窗口。
            _layout.GridLayer.Refresh(settings);
        }
        catch (Exception ex)
        {
            // SyncCards 可能已经改了一部分槽位（RebindSlot 先于 cards.Clear）。
            // 这里恢复旧 Settings，再用旧树重建一次卡片视图，避免“运行用旧树、内存是新树”。
            Log.Error(persist ? "应用设置失败，回滚到旧设置" : "预览设置失败，回滚到旧设置", ex);
            _host.Settings = current;
            try
            {
                SyncCards(summoned);
                _host.RefreshVisibility();
            }
            catch (Exception rollback)
            {
                Log.Error("应用设置回滚失败（界面可能处于新旧混合状态）", rollback);
            }
            throw;
        }

        _keys.Configure(settings.Data.KeyHistoryCount, settings.Data.RepeatThreshold,
                        settings.Data.MaxKeyChars);
        CardMotion.ApplySettings(settings);

        _host.UpdateEngine();

        if (persist)
        {
            // 先注册热键：注册失败会改写内存里的回退组合键，统一在下面一次落盘。
            // 旧顺序是“先存盘、再让路由器存第二次并 Reload”，LastSaveError 会被后一次覆盖，
            // 保存状态可能说反（S-02），并且整棵卡片列表会被重建三次（S-04）。
            _host.RebuildHotkeys();
            // 与正式应用的运行树一同推进；写盘失败仍保留这次正式应用，供重试保存。
            _persistedSettings = settings;

            // C6.2：换屏 / 改分辨率 / 改网格密度后重放自由布局，并把跑到屏幕外的卡片回收一次；
            // 位置改动与本次应用共用同一回 SaveSettings，不额外多写一次盘。
            if (Settings.IsFreeLayout(settings.Overlay.LayoutMode))
            {
                // 回收只改 placement，不摆窗；必须在回收之后再 ApplyAll 一次，
                // 否则这一轮画面仍停在回收前的位置，要等下一次布局才动（Lead 复核 C6.4）。
                int reclaimed = _layout.FreeLayout.ReclaimPlacements(settings);
                _layout.FreeLayout.ApplyAll(settings, false);
                if (reclaimed > 0)
                    Log.Info($"自由布局回收完成（{reclaimed} 张），已按回收后的位置重新摆放并随本次应用统一落盘");
            }

            // 内存里的设置已经生效；落盘失败时必须如实告诉窗口，不能谎报成功（P0-2）。
            bool saved = SaveSettings();
            ApplyAutoStart();
            _host.RefreshTray();
            _host.RefreshVisibility();
            _render.RenderNow();

            Log.Info($"设置已应用（卡片 {_host.Cards.Count} 张{(saved ? "" : "，未写入磁盘")}）");
            return saved;
        }

        // 预览路径到这里为止：不 SaveSettings（不改 ConfigStore.LastSaveError）、不 RebuildHotkeys、
        // 不 ApplyAutoStart。托盘菜单里的文字也跟随草稿，否则会出现“叠层变了、托盘还是旧值”。
        _host.RefreshTray();
        _host.RefreshVisibility();
        _render.RenderNow();

        Log.Debug($"设置预览已应用（不落盘，卡片 {_host.Cards.Count} 张）");
        return true;
    }

    /// <summary>按新设置增删 / 重排卡片窗口，保留仍在列表里的窗口和它们的呼出状态。</summary>
    void SyncCards(Dictionary<string, bool> summoned)
    {
        IList<CardSlot> cards = _host.Cards;

        var existing = new Dictionary<string, CardSlot>(StringComparer.OrdinalIgnoreCase);
        foreach (CardSlot slot in cards) existing[slot.Config.Id] = slot;

        var next = new List<CardSlot>();

        foreach (CardSettings config in _host.Settings.Cards)
        {
            if (existing.TryGetValue(config.Id, out var slot))
            {
                existing.Remove(config.Id);

                // 呼出状态跨设置应用保留：没在这次快照里出现的卡片沿用当前值。
                if (!summoned.TryGetValue(config.Id, out var summonedNow)) summonedNow = slot.Summoned;

                _host.RebindSlot(slot, config, summonedNow);
                _render.RefreshSlot(slot, config);
                next.Add(slot);
            }
            else
            {
                next.Add(_host.CreateSlot(config));
            }
        }

        foreach (CardSlot removed in existing.Values) _host.CloseSlot(removed);

        cards.Clear();
        foreach (CardSlot slot in next) cards.Add(slot);
    }

    /// <summary>
    /// C23：把一次拖边结果写回该卡的覆盖字段。只改尺寸，不动锚点 / 间距 / 顺序；
    /// 全局设定重新打开时覆盖值保留在树里但不生效（与 C6.1 的字段双源缺口 R8 隔离）。
    /// </summary>
    void CommitCardResize(CardSlot slot, double width, double height, bool persist)
    {
        Settings settings = _host.Settings;
        if (settings.Overlay.UseGlobalGeometry)
        {
            // 开关在拖动过程中被打开：本次手势作废，窗口回到全局尺寸。
            slot.Window.ApplyCardSize();
            Log.Debug($"全局尺寸设定已开启，忽略本轮尺寸调整（{slot.Config?.Name}）");
            return;
        }

        if (width > 0) slot.Config.WidthOverride = Math.Round(width, 1);
        if (height > 0) slot.Config.HeightOverride = Math.Round(height, 1);
        Settings.NormalizeCardGeometry(slot.Config);
        slot.Window.CardConfig = slot.Config;
        slot.Window.ApplyCardSize();
        _render.RefreshSlot(slot, slot.Config);
        _layout.Layout();

        if (persist && !SaveSettings())
            Log.Warn($"卡片尺寸已生效但写入磁盘失败: {ConfigStore.LastSaveError}");

        Log.Info($"卡片尺寸覆盖：{slot.Config.Name} = {slot.Config.WidthOverride:0.#}x{slot.Config.HeightOverride:0.#} DIP"
                 + $"（全局设定=关闭）");
    }

    public void ApplyAnchor(double x, double y, int monitor)
    {
        Settings settings = _host.Settings;
        settings.Overlay.X = x;
        settings.Overlay.Y = y;
        settings.Overlay.Monitor = monitor;
        // G-14：序号只是运行时缓存，持久身份是设备名（设置窗下拉框给的是当前枚举序号）。
        settings.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);

        if (!_host.OverlayVisible)
        {
            _host.OverlayVisible = true;
            _host.RefreshVisibility();
        }
        else
        {
            _layout.Layout();
        }

        SaveSettings();

        _host.SyncSettingsWindowAnchor(x, y, monitor);
    }

    /// <summary>
    /// 开始拖动：取消所有卡片正在跑的补位动画，并记下每张已显示卡片的物理起点。
    /// 拖动中的位置按「被拖卡片的合法落点」绝对重算，所以起点必须是布局落地后的位置
    /// （<see cref="CardLayoutCoordinator.BeginDrag"/> 已把整叠落到上一轮目标位）。
    /// </summary>
    public void BeginCardDrag(CardSlot slot)
    {
        _dragSlot = slot;
        _dragLastDx = 0;
        _dragLastDy = 0;
        _dragLimitedLogged = false;
        _dragStartPhys.Clear();
        _dragCallbackSampler.Reset();
        _dragIntervalSampler.Reset();
        _dragFrameWatch.Restart();

        foreach (CardSlot card in _host.Cards)
        {
            if (card.Window is not null) card.Window.StopPositionMotion();
        }

        // 停掉动画后先让整叠落到目标位并挂起布局，再读取拖动起点（OverlayWindow 已调整顺序）。
        // 否则残余动画中途的坐标会被当成起点，松手时锚点算错几像素。
        _layout.BeginDrag(slot);

        foreach (CardSlot card in _host.Cards)
        {
            if (!card.Shown || card.Window is null) continue;
            if (card.Window.TryGetPhysicalPosition(out int x, out int y)) _dragStartPhys[card] = (x, y);
        }

        if (!_dragStartPhys.ContainsKey(slot))
            Log.Debug("拖动起点不可读（窗口句柄未就绪），本次拖动不做整叠限制");
    }

    /// <summary>
    /// 拖动中：把整叠限制在目标屏工作区内（T-11）。以前只让窗口跟手、松手后才夹取，
    /// 用户能把卡片拖到「整叠放不下」的落点，松手时 Layout 把整叠拉回可容纳位置，
    /// 表现为拖到屏幕下部松手被吸回原位。现在边界在拖动过程中就可见地挡住。
    /// 锚点仍然只在松手时落盘。
    /// </summary>
    public void OnCardDragging(CardSlot slot, int dx, int dy)
    {
        if (slot is null || !ReferenceEquals(slot, _dragSlot)) return;
        if (slot.Window is null) return;
        if (dx == _dragLastDx && dy == _dragLastDy) return;
        _dragLastDx = dx;
        _dragLastDy = dy;

        // 设计 §9 的 4ms 门槛量的是「布局回调」本身，不含两个鼠标事件之间的等待；
        // 帧间隔另采一份，4K 合成受 WPF 分层窗口限制，不能拿它冒充回调耗时。
        _dragCallbackWatch.Restart();

        if (!_dragStartPhys.TryGetValue(slot, out (int X, int Y) draggedStart)) return;
        if (!slot.Window.TryGetDragTarget(out int rawX, out int rawY)) return;

        // E3（J4-A2）：布局演奏模式下被拖卡先跟手——允许临时压住任务栏 / 跨出屏幕，
        // 松手后统一由 EndDragSnapBack 用 180ms 复位回合法落点。
        // 自由布局没有"整叠锚点"这一步，其本体约束（C6.2）继续在拖动中生效。
        bool free = Settings.IsFreeLayout(_host.Settings.Overlay?.LayoutMode);
        (int targetX, int targetY) = free ? ClampDragTarget(slot, rawX, rawY) : (rawX, rawY);

        if (free)
        {
            // C6.2：自由布局里每张卡各自为政——被拖的这张跟手，其余卡片绝不能被刚性带走。
            slot.Window.MoveToPhysical(targetX, targetY);
            // 网格层只更新遮罩 / 高亮，不重建几何；候选交点非法时用 danger 描边。
            _layout.GridLayer.TrackDrag(slot, _host.Settings);
        }
        else
        {
            // 被拖窗口此时已被 OverlayWindow 摆到 raw 位置；这里按绝对位置
            // 把整叠（含被拖卡片）重新摆一次。不能用增量累加：多次回调累积误差会让其余卡片越跟越偏。
            // 落点允许越界（E3），整叠外侧部分会在松手复位时被收回。
            foreach (CardSlot card in _host.Cards)
            {
                if (!card.Shown || card.Window is null) continue;
                if (!_dragStartPhys.TryGetValue(card, out (int X, int Y) origin)) continue;
                card.Window.MoveToPhysical(origin.X + (targetX - draggedStart.X),
                                           origin.Y + (targetY - draggedStart.Y));
            }
        }

        _dragCallbackWatch.Stop();
        _dragCallbackSampler.Add(_dragCallbackWatch.Elapsed.TotalMilliseconds);
        _dragFrameWatch.Stop();
        _dragIntervalSampler.Add(_dragFrameWatch.Elapsed.TotalMilliseconds);
        _dragFrameWatch.Restart();
    }

    /// <summary>
    /// 拖动中的合法落点（物理像素）：纵向按整叠可容纳范围，横向按「至少留一部分可见」，
    /// 与松手换算 / Layout 使用同一套纯函数（T-11）。
    /// </summary>
    (int X, int Y) ClampDragTarget(CardSlot slot, int physicalX, int physicalY)
    {
        // 落点在哪台屏：与松手时 OverlayWindow.FinishDrag 的 DetectMonitor 同一套判定，
        // 否则跨屏拖动时「拖动中用的工作区」和「松手用的工作区」可能不是同一块。
        ScreenInfo screen = ScreenGeometry.Get(slot.Window.DetectMonitorAt(physicalX, physicalY));
        if (screen is null || screen.WorkWidth < 40 || screen.WorkHeight < 40)
            return (physicalX, physicalY);

        // C6.2：自由布局只约束被拖的这一张——本体必须完整留在工作区内（不吸附；
        // 吸附发生在松手的 CommitFreePlacement，否则拖动过程中会来回“粘”格点）。
        if (Settings.IsFreeLayout(_host.Settings.Overlay?.LayoutMode))
        {
            OverlaySurface surface = slot.Window.Surface;
            double marginX = surface?.Margin.Left ?? 0;
            double marginY = surface?.Margin.Top ?? 0;
            (int bodyX, int bodyY) = FreeLayoutModel.WindowToBody(physicalX, physicalY, screen, marginX, marginY);
            (double widthDip, double heightDip) = FreeLayoutHost.CardSizeDip(slot, _host.Settings);
            FreeLayoutModel.ResolvedCard resolved = FreeLayoutModel.ResolveCardScreen(
                new CardPlacement { X = bodyX, Y = bodyY, MonitorDevice = screen.DeviceName ?? "" },
                widthDip, heightDip);
            ScreenInfo target = resolved.Screen ?? screen;
            (int clampedX, int clampedY) = FreeLayoutModel.ClampIntoWorkArea(bodyX, bodyY,
                resolved.BodyWidth, resolved.BodyHeight, target, 0);
            (int windowX, int windowY) = FreeLayoutModel.BodyToWindow(
                new CardPlacement { X = clampedX, Y = clampedY }, target, marginX, marginY);
            if (windowX == physicalX && windowY == physicalY) return (physicalX, physicalY);

            if (!_dragLimitedLogged)
            {
                _dragLimitedLogged = true;
                Log.Debug($"自由布局拖动已限在工作区内: ({physicalX},{physicalY})→({windowX},{windowY}) 屏={target.DeviceName}");
            }
            return (windowX, windowY);
        }

        double scaleX = screen.ScaleX > 0.1 ? screen.ScaleX : 1.0;
        double scaleY = screen.ScaleY > 0.1 ? screen.ScaleY : 1.0;
        double workWidth = screen.WorkWidth / scaleX;
        double workHeight = screen.WorkHeight / scaleY;
        double cardLeft = CardLayoutCoordinator.PhysicalToDip(physicalX, scaleX, screen.WorkLeft);
        double cardTop = CardLayoutCoordinator.PhysicalToDip(physicalY, scaleY, screen.WorkTop);
        double cardWidth = slot.Window.CardWidth;
        double cardHeight = slot.Window.CardHeight;

        // C3：横向布局的主轴是 X、交叉轴是 Y，纵向正好相反；两者用不同的纯函数夹取，
        // 不能混用——否则横向拖动时卡片会被“整叠高度”约束住，视觉上根本拖不动。
        bool horizontal = IsHorizontalLayout(_host.Settings);
        double targetLeft;
        double targetTop;
        string stackShape;
        if (horizontal)
        {
            CardLayoutCoordinator.RowPlan row = _layout.PlanRowVisible(
                workWidth, workHeight, _host.Settings.Overlay.X, _host.Settings.Overlay.Y);
            targetLeft = CardLayoutCoordinator.ClampCardLeftInRow(cardLeft, _layout.ShownIndexOf(slot), row);
            targetTop = CardLayoutCoordinator.ClampCardY(cardTop, cardHeight, workHeight);
            stackShape = $"整行={row.RowWidth:0.#}";
        }
        else
        {
            CardLayoutCoordinator.StackPlan plan = _layout.PlanVisible(workHeight, _host.Settings.Overlay.Y);
            targetLeft = CardLayoutCoordinator.ClampCardLeft(
                cardLeft, cardWidth, workWidth, ResolveDragAlign(cardLeft, cardWidth, workWidth));
            targetTop = CardLayoutCoordinator.ClampCardTop(cardTop, _layout.ShownIndexOf(slot), plan);
            stackShape = $"整叠={plan.StackHeight:0.#}";
        }

        // 没有被夹取时保留原始物理落点：DIP 往返在 125% / 175% 缩放下可能差 1px，
        // 每帧重算会让拖动看起来抖一下。夹取时才按目标屏 DPI 重新换算。
        if (Math.Abs(targetLeft - cardLeft) < 0.001 && Math.Abs(targetTop - cardTop) < 0.001)
            return (physicalX, physicalY);

        int x = CardLayoutCoordinator.DipToPhysical(targetLeft, scaleX, screen.WorkLeft);
        int y = CardLayoutCoordinator.DipToPhysical(targetTop, scaleY, screen.WorkTop);

        if (!_dragLimitedLogged)
        {
            _dragLimitedLogged = true;
            Log.Debug($"拖动已在工作区内受限: 卡片=({physicalX},{physicalY})→({x},{y}) "
                      + $"{stackShape} 工作区={workWidth:0}x{workHeight:0} 屏={screen.DeviceName}");
        }

        return (x, y);
    }

    /// <summary>
    /// 拖动中预判左 / 右对齐，与松手时 OnCardMoved 的 Auto 判定同一口径（都看未夹取的卡片中心）。
    /// 右对齐时卡片左边缘不能为负：Layout 用 <c>max(0, 右边缘 - 卡宽)</c> 会把它推到 0。
    /// </summary>
    bool ResolveDragAlign(double cardLeft, double cardWidth, double workWidth)
    {
        string align = Settings.NormalizeHorizontalAnchor(_host.Settings.Overlay.HorizontalAnchor);
        if (string.Equals(align, Settings.HAnchorRight, StringComparison.Ordinal)) return true;
        if (string.Equals(align, Settings.HAnchorLeft, StringComparison.Ordinal)) return false;
        if (string.Equals(align, Settings.HAnchorCenter, StringComparison.Ordinal)) return false;
        return cardLeft + cardWidth / 2 >= workWidth / 2;
    }

    /// <summary>C3：当前是否横向排列（拖动 / 落点换算走另一套行几何）。</summary>
    static bool IsHorizontalLayout(Settings settings) =>
        string.Equals(Settings.NormalizeLayoutMode(settings?.Overlay?.LayoutMode),
                      Settings.LayoutModeHorizontal, StringComparison.Ordinal);

    /// <summary>拖拽整叠卡片后的新锚点：动画重排、落盘，并同步设置窗里的位置显示。</summary>
    public void OnCardMoved(CardSlot slot, int physicalX, int physicalY, int monitor, bool persist = true)
    {
        if (slot is null) return;

        _dragSlot = null;
        _dragLastDx = 0;
        _dragLastDy = 0;
        _dragLimitedLogged = false;
        _dragStartPhys.Clear();

        Settings settings = _host.Settings;

        // C23：尺寸手势走同一条 Moved 通道，但语义是「改这张卡的大小」而不是「移动整叠」。
        // 必须在位置反算之前分流，否则一次拖边会把锚点也改掉。
        if (slot.Window is not null && slot.Window.ConsumeResize(out double resizeWidth, out double resizeHeight))
        {
            CommitCardResize(slot, resizeWidth, resizeHeight, persist);
            return;
        }

        // C6.2：自由布局松手——吸附 / 推出到最近空位 / 兜底，写回 placement 后统一重放与落盘。
        // 不走下面的锚点反算：那张卡的位置就是它自己，不存在“整叠锚点”。
        if (Settings.IsFreeLayout(settings.Overlay?.LayoutMode))
        {
            ScreenInfo freeScreen = ScreenGeometry.Get(monitor);
            if (freeScreen is null || slot.Window is null)
            {
                Log.Warn("自由布局落位失败：目标显示器不可用，卡片停在松手位置（未记录）");
                _layout.EndDrag(slot, null);
                return;
            }

            _layout.FreeLayout.CommitFreePlacement(slot, settings);
            _layout.GridLayer.ClearDrag(settings);
            _layout.EndDrag(slot, null);
            if (persist) SaveSettings();

            _host.SyncSettingsWindowAnchor(settings.Overlay.X, settings.Overlay.Y, settings.Overlay.Monitor);
            LogFreeDragPerformance(freeScreen);
            CardPlacement placement = slot.Config?.Placement;
            Log.Info($"自由布局落位：卡片={slot.Config?.Name} 本体=({placement?.X},{placement?.Y}) "
                     + $"显示器={placement?.MonitorDevice}");
            return;
        }

        // 落点是物理像素；锚点是「目标工作区左上角起的 DIP」，按目标屏 DPI 反算。
        // 被拖的不一定是第一张卡，先扣掉它在叠层里的对齐 / 间距偏移。
        ScreenInfo screen = ScreenGeometry.Get(monitor);
        if (screen is null || slot.Window is null)
        {
            // 目标屏信息拿不到时也必须恢复布局，否则整叠会一直停在“拖动挂起”状态。
            _layout.EndDrag(slot, null);
            return;
        }

        double scaleX = screen.ScaleX > 0.1 ? screen.ScaleX : 1.0;
        double scaleY = screen.ScaleY > 0.1 ? screen.ScaleY : 1.0;
        double workWidth = screen.WorkWidth / scaleX;
        double workHeight = screen.WorkHeight / scaleY;
        double landedX = CardLayoutCoordinator.PhysicalToDip(physicalX, scaleX, screen.WorkLeft);
        double landedY = CardLayoutCoordinator.PhysicalToDip(physicalY, scaleY, screen.WorkTop);
        double cardWidth = slot.Window.CardWidth;
        double cardCenterX = landedX + cardWidth / 2;
        string align;

        if (IsHorizontalLayout(settings))
        {
            // C3 横向：主轴 X 由整行几何反算，交叉轴 Y 由行高与垂直对齐反算。
            // 锚点仍统一为「目标工作区左上角起的 DIP」，横向时它是整行的左上起点。
            CardLayoutCoordinator.RowPlan row = _layout.PlanRowVisible(
                workWidth, workHeight, settings.Overlay.X, settings.Overlay.Y);
            int rowIndex = _layout.ShownIndexOf(slot);
            double rowCardLeft = CardLayoutCoordinator.ClampCardLeftInRow(landedX, rowIndex, row);
            double rowCardTop = CardLayoutCoordinator.ClampCardY(landedY, slot.Window.CardHeight, workHeight);
            double offsetX = rowIndex >= 0 && rowIndex < row.Lefts.Length ? row.Lefts[rowIndex] : 0.0;
            double crossOffset = rowIndex >= 0 && rowIndex < row.Tops.Length
                ? row.Tops[rowIndex] - row.StartY
                : 0.0;

            // 整行 / 整行高放不进工作区时合法起点只有 0；锚点不写负值。
            settings.Overlay.X = Math.Max(0.0, Math.Min(rowCardLeft - offsetX,
                                                       Math.Max(0.0, workWidth - row.RowWidth)));
            settings.Overlay.Y = Math.Max(0.0, Math.Min(rowCardTop - crossOffset,
                                                       Math.Max(0.0, workHeight - row.RowHeight)));
            align = Settings.NormalizeHorizontalAnchor(settings.Overlay.HorizontalAnchor);

            settings.Overlay.Monitor = monitor;
            settings.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);

            Log.Debug($"拖动落点（横向）: 卡片({landedX:0.#},{landedY:0.#})→({rowCardLeft:0.#},{rowCardTop:0.#}) "
                      + $"行内偏移={offsetX:0.#} 交叉偏移={crossOffset:0.#} "
                      + $"锚点=({settings.Overlay.X:0.#},{settings.Overlay.Y:0.#}) "
                      + $"整行={row.RowWidth:0.#} 工作区={workWidth:0}x{workHeight:0} 对齐={align}");
        }
        else
        {
            // 整叠宽度取 Layout 算出的那个值：EndDrag 重算右边缘用的就是它，
            // 两处取不同宽度会让右对齐松手后横向跳。
            double stackWidth = _layout.StackWidth;
            if (stackWidth <= 0)
            {
                stackWidth = cardWidth;
                foreach (CardSlot card in _host.Cards)
                {
                    if (card.Shown && card.Window is not null)
                        stackWidth = Math.Max(stackWidth, card.Window.CardWidth);
                }
            }

            // 自动对齐以“被抓住的卡片”为基准：它在屏幕左半边就整叠左对齐，
            // 在右半边就整叠右对齐；显式左 / 右对齐也统一用同一个公式，
            // 保证松手时被抓卡正好停在落点，其余卡片向它看齐。
            align = Settings.NormalizeHorizontalAnchor(settings.Overlay.HorizontalAnchor);
            if (string.Equals(align, Settings.HAnchorAuto, StringComparison.Ordinal))
                align = cardCenterX < workWidth / 2 ? Settings.HAnchorLeft : Settings.HAnchorRight;

            // T-11：锚点由「落点 - 卡片在整叠内的偏移」反算，偏移来自 PlanStack 的几何，
            // 不再用 slot.Dialog.Overlay.Y - 锚点。后者是上一帧被夹取过的显示位置：
            // 整叠一贴过底，这个偏移就永久带着夹取误差，之后即使落点合法也会被 Layout 吸回。
            CardLayoutCoordinator.StackPlan plan = _layout.PlanVisible(workHeight, settings.Overlay.Y);
            int index = _layout.ShownIndexOf(slot);
            double cardTop = CardLayoutCoordinator.ClampCardTop(landedY, index, plan);
            double cardLeft = CardLayoutCoordinator.ClampCardLeft(
                landedX, cardWidth, workWidth, string.Equals(align, Settings.HAnchorRight, StringComparison.Ordinal));

            double offsetY = index >= 0 && index < plan.Tops.Length ? plan.Tops[index] : 0.0;
            double anchorY = cardTop - offsetY;
            // 整叠超高时合法起始 Y 只有 0；锚点语义是「工作区左上角起的 DIP」，不写负值。
            anchorY = Math.Max(0.0, Math.Min(anchorY, Math.Max(0.0, workHeight - plan.StackHeight)));
            settings.Overlay.Y = anchorY;

            settings.Overlay.X = string.Equals(align, Settings.HAnchorRight, StringComparison.Ordinal)
                ? cardLeft + cardWidth - stackWidth
                : cardLeft;

            settings.Overlay.Monitor = monitor;
            // G-14：被拖到哪台显示器，就把那台的设备名一起落盘，之后枚举顺序变化也能找回来。
            settings.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);

            // 拖动中已按同一口径限制过落点，这里不再做第二次「贴边吸附」：
            // 两套 clamp 不一致正是松手回跳的来源；EndDrag 的 Layout 会复现同一结果。
            Log.Debug($"拖动落点: 卡片({landedX:0.#},{landedY:0.#})→({cardLeft:0.#},{cardTop:0.#}) "
                      + $"卡内偏移={offsetY:0.#} 锚点=({settings.Overlay.X:0.#},{anchorY:0.#}) "
                      + $"整叠={plan.StackHeight:0.#} 工作区={workWidth:0}x{workHeight:0} 对齐={align}");
        }

        // E3（J4-A2）：松手后的落点从这里开始用 180ms ease-out 复位，
        // 而不是让窗口停在松手瞬间的越界位置再被下一帧 Layout 硬拽回去。
        _layout.EndDragSnapBack(slot, align);
        if (persist) SaveSettings();

        _host.SyncSettingsWindowAnchor(settings.Overlay.X, settings.Overlay.Y, settings.Overlay.Monitor);

        Log.Info($"叠层移动，锚点={settings.Overlay.X},{settings.Overlay.Y} 显示器={monitor}");
    }

    /// <summary>
    /// C6.2：把一次自由布局拖动的回调耗时打出来。p95 超过 4ms 说明布局回调已经开始影响手感，
    /// 如实 Warn（不造假、不截断），供 REPORT 与后续优化定位；没有采样帧时静默返回。
    /// </summary>
    void LogFreeDragPerformance(ScreenInfo screen)
    {
        _dragFrameWatch.Stop();
        int frames = _dragCallbackSampler.FrameCount;
        if (frames <= 0) return;

        (double p50, double p95, double max) = _dragCallbackSampler.Summarize();
        (double f50, double f95, double fmax) = _dragIntervalSampler.Summarize();
        string detail = $"自由布局拖动性能：帧={frames} 回调 p50={p50:0.00}ms p95={p95:0.00}ms max={max:0.00}ms；"
                        + $"帧间隔 p50={f50:0.00}ms p95={f95:0.00}ms max={fmax:0.00}ms "
                        + $"（门槛 4ms，屏={screen.WorkWidth}x{screen.WorkHeight}@{screen.ScaleX:P0}）";
        if (p95 > 4.0) Log.Warn(detail);
        else Log.Info(detail);
        _dragCallbackSampler.Reset();
        _dragIntervalSampler.Reset();
    }

    /// <summary>写设置文件并如实记录失败；调用方（设置窗 / 卡片宿主）按返回值提示（P0-2）。</summary>
    public bool SaveSettings()
    {
        try
        {
            MergeRuntimeOverlay(_persistedSettings, _host.Settings);
            bool saved = ConfigStore.Save(_persistedSettings);
            if (!saved)
                Log.Warn($"设置仅内存生效，写入磁盘失败: {(ConfigStore.LastSaveError ?? "原因未知")}");
            return saved;
        }
        catch (Exception ex)
        {
            // ConfigStore.Save 设计上不抛；这里兜底，避免“保存失败”升级成 UI 线程未捕获异常。
            Log.Error("保存设置时出现未预期异常", ex);
            return false;
        }
    }

    static void MergeRuntimeOverlay(Settings target, Settings current)
    {
        target.Overlay.X = current.Overlay.X;
        target.Overlay.Y = current.Overlay.Y;
        target.Overlay.Monitor = current.Overlay.Monitor;
        target.Overlay.MonitorDevice = current.Overlay.MonitorDevice;
        target.Overlay.Locked = current.Overlay.Locked;
    }

    public void ApplyAutoStart()
    {
        AutoStart.CleanLegacy();

        bool enabled = _persistedSettings.Behavior.AutoStart;
        if (AutoStart.IsEnabled() != enabled)
        {
            if (!AutoStart.Set(enabled, _persistedSettings.Behavior.StartMinimized))
                LastApplyWarning = $"开机自启{(enabled ? "开启" : "关闭")}失败：{AutoStart.LastError ?? "未知原因"}";
        }
        else if (enabled)
        {
            // 已开启时重写一次，保证 exe 路径 / --minimized 跟随当前设置。
            if (!AutoStart.Set(true, _persistedSettings.Behavior.StartMinimized))
                LastApplyWarning = $"开机自启更新失败：{AutoStart.LastError ?? "未知原因"}";
        }

        if (!string.IsNullOrWhiteSpace(LastApplyWarning))
            Log.Warn($"设置已应用，但{LastApplyWarning}");
    }

    public void ToggleAutoStart()
    {
        _persistedSettings.Behavior.AutoStart = !_persistedSettings.Behavior.AutoStart;
        _host.Settings.Behavior.AutoStart = _persistedSettings.Behavior.AutoStart;
        ApplyAutoStart();
        SaveSettings();
        _host.RefreshTray();
    }

    /// <summary>非常驻卡片的呼出 / 收起。</summary>
    public void ToggleCard(CardSlot slot)
    {
        if (slot is null) return;

        if (slot.Module.IsInteractive)
        {
            _host.ToggleCommandCard(slot);
            return;
        }

        if (!_host.OverlayVisible)
        {
            _host.OverlayVisible = true;
            _host.RefreshVisibility();
        }

        slot.Summoned = !slot.Summoned;

        if (slot.Summoned)
        {
            _host.ShowCard(slot, _render.RenderCardText(slot), true);
            slot.Window.AssertDisplayModeZOrder();
        }
        else
        {
            _host.HideCard(slot, true);
        }

        Log.Info($"卡片「{slot.Config.Name}」{(slot.Summoned ? "已呼出" : "已收起")}");
        _host.RefreshTray();
    }
}
