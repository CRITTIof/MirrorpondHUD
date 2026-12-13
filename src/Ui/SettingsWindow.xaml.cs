using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 镜潭一览的设置窗口（6 个页：内容 / 外观 / 动效 / 数据源 / 行为 / 热键）。
///
/// 本类是 partial，按职责拆在下列文件里（审阅报告 §4.2 / 第三批第 13 项）：
/// <list type="bullet">
/// <item><c>SettingsWindow.xaml.cs</c>：本文件 —— 构造、事件挂接、Reload、恢复上次保存、关闭与释放、克隆。</item>
/// <item><c>SettingsWindow.Load.cs</c>：LoadUi / ReadUi 两个总入口（顺序与语义是硬契约）。</item>
/// <item><c>SettingsWindow.Save.cs</c>：ValidateSettings / SaveClick / 运行时字段合并（P1-5、P0-2）。</item>
/// <item><c>SettingsWindow.Preview.cs</c>：实时预览（2.51.1）——草稿防抖、应用 / 放弃 / 停止的时机。</item>
/// <item><c>SettingsWindow.Cards.cs</c>：「内容」页卡片列表与呼出热键。</item>
/// <item><c>SettingsWindow.Appearance.cs</c>：「外观」页的宿主侧收口——背景 / 主题文件对话框、
///   设置页外观资源与预览底色防抖、外观落树后的分区 / 边框 / 编辑器刷新。</item>
/// <item><c>SettingsWindow.Sources.cs</c>：数据源页的设备快照接线（开始枚举 / 延后回填 / 失败状态行）。</item>
/// <item><c>SettingsWindow.Behavior.cs</c>：「行为」页的位置 / 清除按键 / 打开目录等事件。</item>
/// <item><c>SettingsWindow.Hotkeys.cs</c>：「内容」页卡片的呼出热键清空（热键页已迁成分区模块）。</item>
/// </list>
/// </summary>
public partial class SettingsWindow : Window
{
    readonly Func<Settings, bool> _onApply;
    readonly Action<double, double, int> _onPosition;
    readonly Action _onClearKeys;
    /// <summary>读「当前实际玻璃实现」；无头截图等没有宿主的场景为 null。经分区上下文交给外观·高级分区。</summary>
    readonly Func<GlassRuntimeState> _glassState;
    readonly Func<string> _applyWarning;
    readonly Func<Settings> _persistedSettings;

    Settings CurrentPersistedSettings => _persistedSettings is null ? _liveSettings : _persistedSettings();
    /// <summary>--perf-settings 的「布局」段令牌：构造结束开始，OnContentRendered 结束。</summary>
    long _perfLayoutToken;

    Settings _working;
    /// <summary>
    /// 打开窗口 / 上次保存成功时的设置快照。保存前用它判断「用户有没有在本窗口改过」运行时字段
    /// （见 <see cref="MergeRuntimeFields"/>）：和基线不同就当用户编辑过，保留用户的值。
    /// </summary>
    Settings _runtimeBaseline;
    /// <summary>控制器当前持有的 Settings 对象；热键切 Chat 模式、热键被占用回退都直接改这一份。</summary>
    Settings _liveSettings;
    /// <summary>点了「恢复默认设置…」后以界面为准，不再把 live 的运行时字段合并回来。</summary>
    bool _skipRuntimeMerge;
    bool _suppress;
    /// <summary>正在把控件值读回设置树：读取期间不能因为「改外观」把刚套用的主题名清掉。</summary>
    bool _readingUi;
    /// <summary>有未保存编辑；关闭窗口时据此提示保存 / 放弃。</summary>
    bool _dirty;
    /// <summary>上次成功加载 / 保存时的设置快照，用来兜住没有接 UiChanged 的控件。</summary>
    string _cleanSnapshot;
    bool _reallyClose;
    bool _loadFailed;
    /// <summary>设置窗口当前是否暗色；只影响设置窗，随设置一起保存。</summary>
    bool _settingsDark = true;
    /// <summary>主题缩略图的衬底色；和明暗主题分开保存，切明暗时保留用户选择。</summary>
    string _previewBg = "#0B1020";
    SettingsAppearancePack _settingsAppearancePack;

    /// <summary>
    /// P1-04：上次已应用的外观三元组（外观包 id | 明暗 | 预览底色）。
    ///
    /// 开窗 / Reload 每次都会走到 <see cref="ApplySettingsAppearance"/>，而它要重写
    /// <c>Application.Resources</c>（设置页 XAML 内 96 处 DynamicResource 全部失效）、
    /// 强制一次 <c>NavList.UpdateLayout()</c>、再刷一遍编辑器配色。三元组没变时这些工作
    /// 没有任何视觉产出——实测开窗延迟在 0.16–2.60 秒之间波动，主要就来自这类重复重写。
    /// </summary>
    string _appliedAppearanceKey;

    /// <summary>导航项的悬停事件只挂一次（窗口隐藏再显示会重新触发 Loaded）。</summary>
    bool _navMotionHooked;
    /// <summary>
    /// 状态行的属性变更描述符必须由窗口持有引用：DependencyPropertyDescriptor 是弱缓存，
    /// 只留局部变量会被回收，之后状态文案就不再触发淡入。
    /// </summary>
    DependencyPropertyDescriptor _statusTextDescriptor;

    /// <summary>
    /// 第 5 个参数读「当前实际玻璃实现」（可为 null：无头截图等没有宿主窗口的场景）。
    /// 第 6 个参数读「本次应用的非致命警告」（S-06：如开机自启写注册表失败），
    /// 可为 null；类型均为程序集内部类型，所以构造函数保持 internal。
    /// 第 7 个参数是实时预览回调（2.51.1，可为 null：无头截图 / 测试宿主不需要叠层预览），
    /// 第 8 个参数读取当前正式持久树；恢复 / 放弃不能依赖打开窗口时的旧引用。
    /// 可选参数保证截图 / 性能探针调用点不受影响。
    /// </summary>
    internal SettingsWindow(Settings live, Func<Settings, bool> onApply,
                            Action<double, double, int> onPosition, Action onClearKeys,
                            Func<GlassRuntimeState> glassState = null,
                            Func<string> applyWarning = null,
                            Func<Settings, bool> onPreview = null,
                            Func<Settings> persistedSettings = null)
    {
        long perfConstruct = SettingsPerf.Begin(SettingsPerf.Stages.Construct);
        InitializeComponent();
        SystemThemeIcons.Attach(this);
        FontFamily = HudFont.Default;

        _settingsDark = SettingsTheme.IsDark(live is null ? null : live.Behavior.SettingsTheme);
        _previewBg = live is null ? "#0B1020" : live.Behavior.SettingsPreviewBg;
        _settingsAppearancePack = SettingsAppearanceCatalog.Find(
            live is null ? null : live.Behavior.SettingsAppearanceId);
        ApplySettingsAppearance();
        UpdateThemeToggleText();
        UpdateBrandLogo();

        BuildCollapsibleSections();

        _onApply = onApply;
        _onPosition = onPosition;
        _onClearKeys = onClearKeys;
        _glassState = glassState;
        _applyWarning = applyWarning;
        _onPreview = onPreview;
        _persistedSettings = persistedSettings;
        _liveSettings = live;
        try
        {
            VersionText.Text = $"v{typeof(SettingsWindow).Assembly.GetName().Version}";
        }
        catch (Exception ex)
        {
            // 版本号只是底栏信息：读取程序集版本失败不应该拖垮设置窗打开，
            // 但也不能完全无声，留 Debug 线索（X-9 / G-18）。
            Log.Debug($"设置窗版本号显示失败: {ex.Message}");
        }

        // M4e 起主题列表 / 配色镜像行都在分区 CreateView 里建设：窗口不再持有外观控件，
        // 装载顺序仍是「先 LoadUi 克隆工作副本，再创建页宿主与分区」。
        LoadUi(live);
        CreateSettingsPageHosts();
        InitializeExperience();
        // P10：布局文件与设置文件同目录；读取失败只进状态行，不阻止设置窗打开。
        LoadCardLayouts();
        NavList.SelectedIndex = Math.Max(0, Tabs.SelectedIndex);
        HookSettingsMotion();
        SettingsPerf.End(SettingsPerf.Stages.Construct, perfConstruct);
        // 布局段从构造结束开始，到 OnContentRendered 结束（含 Show 与首次布局）。
        _perfLayoutToken = SettingsPerf.Begin(SettingsPerf.Stages.Layout);
    }

    /// <summary>首次内容渲染完成：收掉「布局」段（含 Show 与首次 Measure/Arrange/Render）。</summary>
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        SettingsPerf.End(SettingsPerf.Stages.Layout, _perfLayoutToken);
        _perfLayoutToken = 0;
    }

    // ==================== 动效（2.45.3，只作用于设置窗） ====================

    /// <summary>
    /// 设置窗动效的挂接点，全部集中在这里，事件处理器里只留一行调用：
    /// · 窗口变为可见 → 只作废上一次退场淡出（批次 B：开场整窗 opacity + scale 已删除）；
    /// · 状态行文案 → 淡入（用依赖属性监听一次接管约 30 处赋值点，不必逐个改成 SetStatus）；
    /// · 左侧导航 → 悬停底块过渡，并在首次加载时把选中态直接摆好。
    /// 所有时长 / 缓动 / 减少动效判断都在 <see cref="SettingsMotion"/> 里。
    /// </summary>
    void HookSettingsMotion()
    {
        IsVisibleChanged += (sender, e) =>
        {
            // P2-02 / 批次 B：开窗不再播整窗 opacity + scale，只把窗口摆回完全可见的终态，
            // 并作废「上一次关闭还在跑的淡出」——否则刚打开的窗口会被它藏掉。
            if (IsVisible) SettingsMotion.CancelWindowFade(WindowRoot);
        };

        // 状态行没有绑定，用属性变更描述符接管所有赋值点（含 Save / Load 里的失败文案）。
        _statusTextDescriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        if (_statusTextDescriptor is null)
            Log.Warn("状态行属性监听不可用：状态文案更新将不带淡入");
        else
            _statusTextDescriptor.AddValueChanged(StatusText, (sender, e) => SettingsMotion.FadeStatusIn(StatusText));

        NavList.Loaded += (sender, e) => HookNavMotion();
    }

    /// <summary>
    /// 导航项动效：导航项由 XAML 的 NavList 定义（当前 8 个，数量以实际项为准），
    /// 加载后按 Items.Count 逐项挂一次悬停事件，
    /// 同时把当前选中项的底块 / 指示条直接摆到终态（开场不播选中动画）。
    /// </summary>
    void HookNavMotion()
    {
        if (_navMotionHooked) return;
        _navMotionHooked = true;

        // 模板可能在加载期间已被外观包换过一次：先清旧部件缓存，下面按当前模板重新解析。
        SettingsMotion.ResetNavCache();

        for (int i = 0; i < NavList.Items.Count; i++)
        {
            ListBoxItem item = NavListItem(i);
            if (item is null) continue;

            ListBoxItem captured = item;
            captured.MouseEnter += (sender, e) => SettingsMotion.NavHover(captured, true);
            captured.MouseLeave += (sender, e) => SettingsMotion.NavHover(captured, false);
            SettingsMotion.NavSelected(captured, captured.IsSelected, animate: false);
        }
    }

    /// <summary>
    /// 换完导航项模板后重放选中态：模板部件已经是新实例，SettingsMotion 的缓存必须清空，
    /// 否则选中底块 / 指示条仍写在旧模板的 Border 上。
    ///
    /// P1-03 / 批次 B：不再强制 <c>NavList.UpdateLayout()</c>。导航宽度、字体、圆角一变就要
    /// 重放选中态，而同步强制布局会在换肤这一刻把整窗 Measure/Arrange 跑一遍；改成
    /// 「按需换样式 + 延迟到 Loaded 优先级重放」，让这次换肤先回到 Dispatcher。
    /// </summary>
    bool ApplyNavItemStyle(SettingsAppearancePack pack)
    {
        if (NavList is null) return false;

        // 切回 Endfield 时 Theme.xaml 没有同名全局样式，必须落回窗口里的默认样式，
        // 否则会继续沿用上一个包的 Arknights 模板。
        Style nav = SettingsAppearanceRuntime.ResolveNavItemStyle(pack)
                    ?? TryFindResource("SettingsNavItem") as Style;
        if (nav is null || ReferenceEquals(nav, NavList.ItemContainerStyle)) return false;

        NavList.ItemContainerStyle = nav;
        SettingsMotion.ResetNavCache();
        return true;
    }

    /// <summary>把选中态重放推迟到本次换肤之后的 Loaded 优先级（不阻塞当前 Dispatcher 轮次）。</summary>
    void ScheduleNavReplay() =>
        Dispatcher.BeginInvoke(new Action(ReplayNavSelection), DispatcherPriority.Loaded);

    /// <summary>
    /// 重放导航选中态：逐项套模板（换 ItemContainerStyle 后模板部件要等布局才生成），
    /// 再直接落到终态。逐项 <c>ApplyTemplate()</c> 只处理 5 个导航项，代价远小于整窗强制布局。
    /// </summary>
    void ReplayNavSelection()
    {
        if (NavList is null) return;

        for (int i = 0; i < NavList.Items.Count; i++)
        {
            ListBoxItem item = NavListItem(i);
            if (item is null) continue;
            item.ApplyTemplate();
            SettingsMotion.NavSelected(item, item.IsSelected, animate: false);
        }
    }

    /// <summary>取第 i 个导航项；容器还没生成时退回 Items 里的 ListBoxItem 本身。</summary>
    ListBoxItem NavListItem(int index)
    {
        if (NavList is null || index < 0 || index >= NavList.Items.Count) return null;
        return NavList.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem
               ?? NavList.Items[index] as ListBoxItem;
    }

    void NavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Tabs is null || NavList is null) return;
        int index = NavList.SelectedIndex;
        if (_experienceReady) SelectExperiencePage(index);
        else if (index >= 0 && index < Tabs.Items.Count && Tabs.SelectedIndex != index) Tabs.SelectedIndex = index;

        // 2.45.3：选中底块 0 → 0.78、3px 指示条从左侧滑入，各 140ms；旧项同时淡出。
        // 窗口还没显示时不播（开场那一次由 NavList.Loaded 直接落终态）。
        foreach (object removed in e.RemovedItems)
            if (removed is ListBoxItem previous) SettingsMotion.NavSelected(previous, false);

        foreach (object added in e.AddedItems)
            if (added is ListBoxItem current) SettingsMotion.NavSelected(current, true, IsVisible);
    }

    void TabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Tabs is null || NavList is null) return;
        int index = Tabs.SelectedIndex;
        if (index >= 0 && NavList.SelectedIndex != index) NavList.SelectedIndex = index;

        // 2.45.3 / P1-01 / 批次 B（P2-02）：内容区 4px 位移归位（60ms）。不再叠整页淡入——
        // 那会让每帧重新混合整窗像素；位移本身也收敛到 4px / 4 帧，只表达「换了一页」。
        if (!IsVisible) return;
        SettingsMotion.SlideIn(Tabs.SelectedContent as UIElement, -4, SettingsMotion.PageMs);
    }

    // ==================== 初始化 ====================

    /// <summary>
    /// P0-01：窗口改成**不透明**（AllowsTransparency=false）后，圆角不能再靠逐像素 alpha
    /// 自己画，改由 DWM 提供（Win11 圆角 + 系统阴影）。Win10 没有这个属性，四角为直角，
    /// 这是「换回硬件合成」付出的已知代价。DWM 调用失败只记日志，不影响窗口可用性。
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplySystemWindowFrame();
        Loaded += (s, a) => UpdateFrameClip();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        UpdateFrameClip();
        // 最大化 / 还原时 ActualWidth 在状态切换后一帧才稳定，补一次。
        Dispatcher.BeginInvoke(new Action(UpdateFrameClip),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void FrameContentSizeChanged(object sender, SizeChangedEventArgs e) => UpdateFrameClip();

    /// <summary>
    /// 整块内容的圆角裁切几何（批次 B / P2-01）。
    ///
    /// 旧实现每次 <c>SizeChanged</c> 都 <c>new RectangleGeometry(...)</c> 再赋给
    /// <c>FrameContent.Clip</c>：拖动改尺寸时每帧新建一个几何对象，并且整窗失效一次。
    /// 现在复用同一个实例，只改 <see cref="RectangleGeometry.Rect"/> 与半径——
    /// 几何没有变化时连赋值都不做。刻意不 <c>Freeze()</c>：冻结后就不能再改尺寸了。
    /// </summary>
    RectangleGeometry _frameClip;

    /// <summary>
    /// 让标题栏 / 页签 / 底栏贴合窗口圆角，否则四角会露出直角内容；
    /// 同时按最大化状态同步 DWM 圆角（P0-01：窗口外轮廓由系统裁）。
    /// </summary>
    void UpdateFrameClip()
    {
        if (WindowFrame is null || FrameContent is null) return;

        bool maximized = WindowState == WindowState.Maximized;
        WindowFrame.Margin = new Thickness(0);
        // W4-03：圆角与裁切同源，都读外观包的 WindowRadius（Theme.xaml 默认 22，endfield = 4）。
        // 写死 22/21 会让外观包的几何令牌失效，边框与内容裁切还会错开 1px。
        double radius = FrameCornerRadius();
        WindowFrame.CornerRadius = new CornerRadius(maximized ? 0 : radius);

        // Win11 由 DWM 裁外框；Win10 不支持该属性时改用本机窗口区域裁切。
        ApplyWindowCorners(!maximized, radius);

        double width = FrameContent.ActualWidth;
        double height = FrameContent.ActualHeight;
        if (maximized || width < 1 || height < 1)
        {
            FrameContent.Clip = null;
            return;
        }

        if (_frameClip is null || _frameClip.IsFrozen)
        {
            _frameClip = new RectangleGeometry();
        }
        // B-01：最大化时上面的分支会把 Clip 置空，还原后必须无条件把复用几何装回去，
        // 否则只更新 Rect/Radius 而 Clip 永久为 null，四角圆角裁切丢失。
        if (!ReferenceEquals(FrameContent.Clip, _frameClip)) FrameContent.Clip = _frameClip;

        var bounds = new Rect(0, 0, width, height);
        if (_frameClip.Rect != bounds) _frameClip.Rect = bounds;
        if (Math.Abs(_frameClip.RadiusX - radius) > 0.01)
        {
            _frameClip.RadiusX = radius;
            _frameClip.RadiusY = radius;
        }
    }

    /// <summary>设置窗圆角令牌；资源缺失时按 Theme.xaml 的默认 22 收口。</summary>
    double FrameCornerRadius() =>
        TryFindResource("SettingsWindowRadius") is CornerRadius radius ? radius.TopLeft : 22;

    /// <summary>
    /// P0-01：把窗口边框交回 DWM。
    ///
    /// 旧实现是反过来的——字段透明窗自己画圆角，所以要关掉 DWM 圆角与非客户区渲染，
    /// 免得系统在内层圆角外再画一圈（2.44.1 截图）。现在窗口不透明，自己画不了逐像素圆角，
    /// 圆角与阴影都交给 DWM；同时不再关闭非客户区渲染，让窗口拿到系统阴影。
    /// </summary>
    void ApplySystemWindowFrame()
    {
        try
        {
            ApplyWindowCorners(WindowState != WindowState.Maximized, FrameCornerRadius());
        }
        catch (Exception ex)
        {
            // 最坏情况只是没有圆角，窗口仍然可用：按可见提示记 Warn 即可。
            Log.Warn($"设置窗 DWM 圆角设置失败，窗口将按直角显示: {ex.Message}");
        }
    }

    void ApplyWindowCorners(bool rounded, double radius)
    {
        if (_dwmCornerUnsupported)
        {
            ApplyWindowRegion(rounded, radius);
            return;
        }

        ApplyDwmCorners(rounded);
        if (_dwmCornerUnsupported) ApplyWindowRegion(rounded, radius);
    }

    /// <summary>
    /// 写一次 DWM 圆角偏好。尺寸变化会频繁走到这里，所以按上次写入值去重，
    /// 拖动改尺寸时不会每帧都调一次 dwmapi。
    /// </summary>
    void ApplyDwmCorners(bool rounded)
    {
        if (_dwmCornerUnsupported || _dwmRounded == rounded) return;

        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        int preference = rounded ? DwmWindowCornerRound : DwmWindowCornerDoNotRound;
        int hr = DwmSetWindowAttribute(handle, DwmWindowCornerPreference, ref preference, sizeof(int));
        if (hr != 0)
        {
            // Win10 没有圆角属性（E_INVALIDARG）；后续改走自有窗口区域。
            _dwmCornerUnsupported = true;
            Log.Info($"设置窗 DWM 圆角不可用（HRESULT=0x{hr:X8}）：改用自绘圆角窗口区域");
            return;
        }

        _dwmRounded = rounded;
    }

    /// <summary>上一次写给 DWM 的圆角状态；null = 还没成功写过。</summary>
    bool? _dwmRounded;

    /// <summary>系统不支持圆角（Win10）：置位后不再重试。</summary>
    bool _dwmCornerUnsupported;

    bool _windowRegionFailureLogged;

    void ApplyWindowRegion(bool rounded, double radiusDip)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;

        if (!rounded || radiusDip <= 0)
        {
            if (SetWindowRgn(handle, IntPtr.Zero, true) == 0) LogWindowRegionFailure("移除窗口区域失败");
            else RecoverWindowRegion();
            return;
        }

        if (!Native.GetWindowRect(handle, out Native.Rect bounds))
        {
            LogWindowRegionFailure($"读取窗口尺寸失败，错误码={Marshal.GetLastWin32Error()}");
            return;
        }

        int width = bounds.Right - bounds.Left;
        int height = bounds.Bottom - bounds.Top;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        if (!WindowRegionGeometry.TryCreate(width, height, radiusDip, dpi.DpiScaleX, dpi.DpiScaleY,
                out RoundRectRegionParameters parameters)) return;

        IntPtr region = CreateRoundRectRgn(0, 0, parameters.Width, parameters.Height,
            parameters.EllipseWidth, parameters.EllipseHeight);
        if (region == IntPtr.Zero)
        {
            LogWindowRegionFailure($"创建圆角区域失败，错误码={Marshal.GetLastWin32Error()}");
            return;
        }

        // SetWindowRgn 成功后系统取得 region 所有权；失败时仍由本进程负责释放。
        if (SetWindowRgn(handle, region, true) == 0)
        {
            int error = Marshal.GetLastWin32Error();
            SafeRelease.Run(() =>
            {
                if (!DeleteObject(region))
                    Log.Warn($"释放未应用的 Win10 圆角区域失败，错误码={Marshal.GetLastWin32Error()}");
            }, "未应用的 Win10 圆角区域");
            LogWindowRegionFailure($"应用圆角区域失败，错误码={error}");
            return;
        }

        RecoverWindowRegion();
    }

    void LogWindowRegionFailure(string reason)
    {
        if (_windowRegionFailureLogged) return;
        _windowRegionFailureLogged = true;
        Log.Warn($"设置窗 Win10 圆角窗口区域失败：{reason}；本次将以系统默认窗口形状显示");
    }

    void RecoverWindowRegion()
    {
        if (!_windowRegionFailureLogged) return;
        _windowRegionFailureLogged = false;
        Log.Info("设置窗圆角窗口区域已恢复");
    }

    const int DwmWindowCornerPreference = 33;
    const int DwmWindowCornerDoNotRound = 1;
    const int DwmWindowCornerRound = 2;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("gdi32.dll", SetLastError = true)]
    static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [DllImport("user32.dll", SetLastError = true)]
    static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeleteObject(IntPtr handle);

    public bool Reload(Settings live)
    {
        if (!LoadUi(live)) return false;

        _liveSettings = live;
        _skipRuntimeMerge = false;
        return true;
    }

    // ==================== 状态 ====================

    void UiChanged()
    {
        if (_suppress) return;
        MarkDirty();
        // 手动改外观 = 不再是某个主题 / 外观包：主题分区把身份回落成「自定义」
        // （它自己在套用 / 回填期间忽略；迁移前这里是窗口的 ClearThemeName）。
        _appearancePage?.ClearThemeIdentity();
        UpdateSwatches();
        // S-10：预览走防抖，拖动滑块 / 连续输入时只渲染最后一帧。
        RequestThemePreview();
        // 2.51.1：外观 / 卡片内容 / 顺序的草稿也要实时落到叠层（与缩略图防抖各自独立）。
        RequestLivePreview();
        QueueDraftCapture();
    }

    /// <summary>用户改了任一设置：标题加 *，关闭时提示保存 / 放弃。</summary>
    void MarkDirty()
    {
        if (_suppress || _readingUi) return;
        _dirty = true;
        if (!Title.EndsWith(" *", StringComparison.Ordinal)) Title = $"{Title} *";
        // 2.51.1：草稿变化后延迟一拍预览；ReadUi / 无工作副本 / 加载失败时由 RequestLivePreview 自行跳过。
        RequestLivePreview();
        QueueDraftCapture();
    }

    void ClearDirty()
    {
        _dirty = false;
        if (Title.EndsWith(" *", StringComparison.Ordinal))
            Title = Title.Substring(0, Title.Length - 2);
    }

    /// <summary>保存一份“干净”快照；没有显式 UiChanged 的控件也靠它判断是否改过。</summary>
    void CaptureCleanSnapshot()
    {
        try { _cleanSnapshot = _working is null ? null : Json.Serialize(_working); }
        catch (Exception ex)
        {
            _cleanSnapshot = null;
            Log.Warn($"设置脏状态快照失败: {ex.Message}");
        }
        ResetDraftExperience();
    }

    /// <summary>
    /// 关闭前判断是否有未保存编辑。先看显式脏标记，再看控件读回与干净快照（S-11：
    /// 判脏走副本，不提交草稿、不原地归一化；草稿存在性单独查询）。
    /// </summary>
    bool IsDirty()
    {
        if (_dirty) return true;
        if (_working is null || _cleanSnapshot is null) return false;

        // API Key 这类“失焦才提交”的草稿不会触发 UiChanged，但它确实是未保存修改。
        foreach (CardEditor editor in _editors)
            if (editor.HasPendingEdits) return true;

        // CLI 尺寸框同理：旧 ReadUiCore 判脏会把框里的值读进探测副本；迁进 appearance.cli 后
        // 窗口读不到这些框，由分区报告「框里有尚未落树的合法输入」（阶段 2 M4d）。
        if (_appearancePage?.HasPendingEdits == true) return true;
        if (_motionPage?.HasPendingEdits == true) return true;

        try
        {
            if (!TryClone(_working, out var probe, out var cloneError))
            {
                Log.Warn($"设置判脏克隆失败，按有修改处理: {cloneError}");
                return true;
            }

            Settings current = ReadUiCore(probe, commitPending: false);
            return current is null ||
                   !string.Equals(Json.Serialize(current), _cleanSnapshot, StringComparison.Ordinal);
        }
        catch (Exception ex)
        {
            Log.Warn($"检查未保存修改失败，按有修改处理: {ex.Message}");
            return true;
        }
    }

    // ==================== 卡片编辑器：UiKit 表单控件（A6-03 / A6-05） ====================

    /// <summary>
    /// 「布局」下拉背后的原生 <see cref="ComboBox"/>（A6-03）。
    ///
    /// XAML 侧的裸 ComboBox 已换成 CardSelect：它只有带参构造，XAML 无参实例化会 NRE，
    /// 而 UiKit 不在本轮写域、不能补无参构造，所以控件在 <see cref="LayoutComboHostLoaded"/> 里建。
    /// 字段仍叫 LayoutCombo、仍是 ComboBox，指向 CardSelect.InnerComboBox：
    /// SettingsWindow.Cards.cs 里 Items.Clear/Add、SelectedIndex 与 _layoutComboUpdating 守卫的语义原样成立。
    /// </summary>
    ComboBox LayoutCombo;

    /// <summary>
    /// 程序性回填 Card* 控件时置位：CardSlider / CardSelect 不区分「用户改的」和「我们写的」，
    /// 重建卡片列表（加卡 / 删卡 / 恢复布局）时的回填若不屏蔽，「修改」页会冒出并不存在的修改。
    /// </summary>
    bool _cardControlSyncing;

    /// <summary>布局下拉宿主加载：建 CardSelect，并把它接回原有的 LayoutSelectionChanged。</summary>
    void LayoutComboHostLoaded(object sender, RoutedEventArgs e)
    {
        if (LayoutCombo is not null || sender is not ContentControl host) return;

        var select = new CardSelect { Width = 150, VerticalAlignment = VerticalAlignment.Center };
        // 设置页配色：CardSelect 默认按卡片暖黑调色板换肤，浅色设置页里会变成浅字浅底。
        select.ApplyStyle(SettingsEditorTheme.Create(), SettingsEditorTheme.CornerRadius());
        host.Content = select;

        LayoutCombo = select.InnerComboBox;
        // 事件方法名不变（§4 红线）：原 XAML 的 SelectionChanged="LayoutSelectionChanged" 搬到这里接线。
        LayoutCombo.SelectionChanged += LayoutSelectionChanged;
        // 窗口构造期 LayoutCombo 仍是 null，LoadCardLayouts 那次刷新会空转；控件建好后补一次。
        RefreshLayoutCombo();
    }

    /// <summary>
    /// 卡片「占位符」下拉（A6-03）：XAML 里的裸 ComboBox 换成 UiKit CardSelect，
    /// 与「布局」「预设」同一套设置页下拉视觉；事件方法名 <c>InsertTokenClick</c> 不变，
    /// 处理器仍按 sender 与 Tag 取令牌和内容框。
    /// </summary>
    void TokenComboHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ContentControl host || host.Content is CardSelect) return;

        var select = new CardSelect { Width = 270, VerticalAlignment = VerticalAlignment.Center };
        select.ApplyStyle(SettingsEditorTheme.Create(), SettingsEditorTheme.CornerRadius());

        ComboBox combo = select.InnerComboBox;
        combo.DisplayMemberPath = nameof(TokenInfo.Display);
        // 令牌表在 CardEditor 上：绑定跟着宿主 DataContext 走，卡片列表重建后自动换源。
        combo.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(CardEditor.Tokens)));
        combo.SelectionChanged += InsertTokenClick;

        // 原 XAML 的 Tag="{Binding ElementName=ContentBox}"：同一 DataTemplate 里按名字取内容框；
        // 模板命名域在 Loaded 时已就绪。取不到时退回绑定，仍让插入逻辑有机会工作。
        if (host.FindName("ContentBox") is TextBox contentBox)
            combo.Tag = contentBox;
        else
        {
            combo.SetBinding(FrameworkElement.TagProperty, new Binding { ElementName = "ContentBox" });
            Log.Warn("卡片占位符下拉找不到内容框，改为按 ElementName 绑定，插入占位符可能失效");
        }

        host.Content = select;
    }

    /// <summary>
    /// 卡片「与上方卡片间距」（A6-03）：XAML 里的裸 Slider 换成 CardSlider，同样只能在模板命中后建。
    /// 数值显示改由控件自己承担，原来的 SpacingText 文本块随迁删除。
    /// </summary>
    void CardSpacingHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ContentControl host || host.Content is CardSlider) return;

        var slider = new CardSlider("与上方卡片间距", 0, 120)
        {
            Width = 190,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            // 间距按整像素存：拖动一档一像素，显示也不带小数。
            ValueFormat = "0",
        };
        slider.ApplyStyle(SettingsEditorTheme.Create(), SettingsEditorTheme.CornerRadius());
        slider.Step = 1;

        slider.ValueChanged += value =>
        {
            if (_cardControlSyncing) return;
            if (host.DataContext is CardEditor editor) editor.Spacing = value;

            // A6-05：卡片级控件不走 UiChanged——它不是外观字段，清主题身份 / 重画缩略图与它无关；
            // 但脏标记 + 实时预览 + 草稿捕获必须和普通设置行一样，否则「修改」页计数与预览都慢一拍。
            MarkDirty();
        };

        host.Content = slider;
        SyncCardSpacing(host, slider);
        host.DataContextChanged += (s, args) => SyncCardSpacing(host, slider);
    }

    /// <summary>回填间距滑块；IsEnabled 走绑定，卡片列表重建换成另一份编辑器后自动跟上。</summary>
    void SyncCardSpacing(ContentControl host, CardSlider slider)
    {
        if (host.DataContext is not CardEditor editor) return;

        _cardControlSyncing = true;
        try
        {
            slider.Value = editor.Spacing;
            slider.InnerSlider.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(CardEditor.SpacingEnabled)));
        }
        finally
        {
            _cardControlSyncing = false;
        }
    }

    /// <summary>
    /// 卡片「预设」（A6-03）：XAML 里的裸 ComboBox 换成 CardSelect；「预设」标签由控件自己画，
    /// 选中项仍写回 <see cref="CardEditor.PresetIndex"/>（模块声明的 PresetItems / ApplyPreset 语义不变）。
    /// </summary>
    void CardPresetHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ContentControl host || host.Content is CardSelect) return;

        var select = new CardSelect("预设")
        {
            Width = 280,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        select.ApplyStyle(SettingsEditorTheme.Create(), SettingsEditorTheme.CornerRadius());

        select.InnerComboBox.SelectionChanged += (s, args) =>
        {
            if (_cardControlSyncing) return;
            if (host.DataContext is not CardEditor editor || select.SelectedIndex < 0) return;

            editor.PresetIndex = select.SelectedIndex;
            MarkDirty();
        };

        host.Content = select;
        SyncCardPreset(host, select);
        host.DataContextChanged += (s, args) => SyncCardPreset(host, select);
    }

    /// <summary>回填预设下拉：预设项由模块声明，卡片列表重建后要整份重灌。</summary>
    void SyncCardPreset(ContentControl host, CardSelect select)
    {
        if (host.DataContext is not CardEditor editor) return;

        _cardControlSyncing = true;
        try
        {
            select.ItemsSource = editor.PresetItems;
            select.SelectedIndex = editor.PresetIndex;
        }
        finally
        {
            _cardControlSyncing = false;
        }
    }

    /// <summary>
    /// 卡片「常驻 / 动效」（A6-05）：XAML 里的 ui:CardToggle 绑定会先把值写回编辑器，
    /// 这里补脏标记（含实时预览与草稿捕获）；加载 / 重建期间 MarkDirty 自己会跳过 _suppress / _readingUi。
    /// </summary>
    void CardEditorToggleChanged(object sender, RoutedEventArgs e) => MarkDirty();



    // ==================== 恢复 / 关闭 ====================

    /// <summary>
    /// 底栏「恢复」：回到**上次保存并应用**的状态，不写盘、不重载默认。
    ///
    /// 与「恢复默认设置…」的区别：恢复只丢弃本次打开窗口后的草稿（含实时预览），
    /// 完整默认（卡片 / 数据源 / 热键 / 行为全部重置）在外观页由 <see cref="ResetAllDefaults"/> 承担。
    /// 顺序：停预览计时器 → 应用当前持久树到叠层 → Reload 界面副本 → 成功后清脏标记。
    /// 失败保留草稿和可见状态，不让界面刷新掩盖恢复失败。
    /// </summary>
    void RestoreClick(object sender, RoutedEventArgs e) => RestoreLiveState();

    /// <summary>
    /// 恢复的实现（按钮与回归测试共用）。恢复和关闭放弃都读取当前持久树，
    /// 叠层恢复失败时不刷新界面、不清脏，状态行保留错误供用户重试。
    /// </summary>
    internal void RestoreLiveState()
    {
        StopLivePreview();

        Settings persisted = CurrentPersistedSettings;
        if (persisted is null)
        {
            _dirty = true;
            StatusText.Text = "无法恢复：没有可用的上次保存设置（详情见日志）";
            return;
        }

        // 先恢复叠层，失败时保留草稿和状态，不能被 Reload / ClearDirty 覆盖错误。
        if (!ApplyPreviewToOverlay(persisted, "恢复上次保存设置"))
        {
            _dirty = true;
            return;
        }
        bool reloaded = Reload(persisted);
        StopLivePreview();
        if (!reloaded)
        {
            _dirty = true;
            StatusText.Text = "已把叠层恢复到上次保存状态，但设置界面刷新失败（详情见日志）";
            return;
        }

        ClearDirty();
        StatusText.Text = "已恢复到上次保存并应用的状态";
    }

    /// <summary>
    /// 完整恢复默认设置（原底栏「恢复默认」的全部逻辑）：卡片 / 数据源 / 热键 / 行为全部重置，
    /// 只改当前工作副本并标脏，点「保存并应用」才落盘。入口在「外观 · 主题」分区。
    /// </summary>
    internal void ResetAllDefaults()
    {
        var fresh = new Settings();
        fresh.Normalize();
        CardModel.Normalize(fresh);
        if (_experienceReady) ApplyDraftSnapshot(Json.Serialize(fresh));
        else LoadUi(fresh);
        // 「恢复默认值」是用户的显式意图（含热键与 Chat 模式），保存时不要再被 live 的运行时字段盖回去。
        _skipRuntimeMerge = true;
        MarkDirty();
        StatusText.Text = "已恢复默认值，点击“保存并应用”生效";
    }

    void CloseClick(object sender, RoutedEventArgs e) =>
        // 走 OnClosing 的“未保存”提示；不能直接 Hide，否则修改会被静默丢弃。
        Close();

    void ToggleSettingsThemeClick(object sender, RoutedEventArgs e)
    {
        _settingsDark = !_settingsDark;
        ApplySettingsAppearance();
        UpdateThemeToggleText();
        UpdateBrandLogo();
        // 2.45.3 / P1-01：整窗换色的那一帧给内容区一次 120ms 的不透明度起伏，
        // 只动内容不动窗口——窗口允许透明，整窗变淡会透出桌面。
        SettingsMotion.PlayThemeDip(FrameContent);
        MarkDirty();
    }

    void TitleBarMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != System.Windows.Input.MouseButton.Left) return;
        if (e.OriginalSource is ButtonBase) return;

        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        try { DragMove(); }
        catch (InvalidOperationException)
        {
            // 双击 / 非客户区释放等良性竞态：拖拽未真正开始，不影响窗口。
        }
    }

    void TitleBarMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void TitleBarCloseClick(object sender, RoutedEventArgs e) => Close();

    void UpdateThemeToggleText()
    {
        if (ThemeModeText is null) return;
        ThemeModeText.Text = _settingsDark ? "暗黑模式" : "明亮模式";
        if (ThemeIcon is not null) ThemeIcon.Text = _settingsDark ? "\uE11E" : "\uE178";
    }

    /// <summary>2.46.1：设置页外观包 → 调色板 + 几何令牌 + recipe；只改资源，不重建窗口。</summary>
    void ApplySettingsAppearance()
    {
        // 取色器的明暗与字体归各自分区（RefreshAppearance），这里不再逐控件同步；
        // 分区在 Reload / RefreshAppearance 里按上下文拿到新明暗与 StyleSettings。

        SettingsAppearancePack pack = _settingsAppearancePack ?? SettingsAppearanceCatalog.Find("endfield");

        // P1-04：三元组没变就直接返回。外观包 / 明暗 / 预览底色是这套资源的全部输入，
        // 三者相同意味着资源字典内容不会变，重写一次只是白让 96 处 DynamicResource 失效。
        string key = (pack is null ? "" : pack.Id) + "|" + (_settingsDark ? "1" : "0") + "|" + (_previewBg ?? "");
        if (string.Equals(key, _appliedAppearanceKey, StringComparison.Ordinal)) return;
        RestoreResultControls();
        QueueResultRefresh();

        long perfAppearance = SettingsPerf.Begin(SettingsPerf.Stages.Appearance);
        SettingsAppearanceRuntime.Apply(pack, _settingsDark, _previewBg);
        FontFamily = HudFont.Resolve(pack.FontFamily);

        // 导航项模板只在真的换样式时才动：宽度 / 字体 / 圆角变化不需要重放选中态，
        // 更不需要（像过去那样）同步强制一次整窗布局。
        if (ApplyNavItemStyle(pack)) ScheduleNavReplay();

        // W4-03：外观包换了 WindowRadius 之后，边框圆角与内容裁切要一起重算。
        UpdateFrameClip();
        // 2.51.1 阶段 2：已迁页的分区拿到新的明暗 / 外观令牌（未创建的分区在创建时再读）。
        SyncSectionAppearance();
        // W4-22：卡片标题栏圆角同源，也要按新令牌刷新。
        foreach (CardEditor editor in _editors) editor.RefreshHeaderCorner();

        // P9：设置页明暗 / 外观包变化后，卡片编辑器区块也要换到新的设置页配色。
        RefreshEditorThemes();

        // 只在真的走到这里（资源已经写过）才记键：pack 为 null 时上面会提前返回，
        // 那种情况不能记，否则下次就再也不会重试应用。
        if (pack is not null) _appliedAppearanceKey = key;
        SettingsPerf.End(SettingsPerf.Stages.Appearance, perfAppearance);
    }

    void UpdateSettingsTheme(Settings settings)
    {
        _settingsDark = SettingsTheme.IsDark(settings is null ? null : settings.Behavior.SettingsTheme);
        if (settings is not null)
        {
            if (Settings.IsHexColor(settings.Behavior.SettingsPreviewBg))
                _previewBg = settings.Behavior.SettingsPreviewBg;
            _settingsAppearancePack = SettingsAppearanceCatalog.Find(settings.Behavior.SettingsAppearanceId);
        }
        ApplySettingsAppearance();
        UpdateThemeToggleText();
        UpdateBrandLogo();
    }

    /// <summary>窗口图标跟随系统外壳明暗，与设置页配色独立。</summary>
    void UpdateBrandLogo() => SystemThemeIcons.Apply(this);

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_reallyClose)
        {
            if (IsDirty())
            {
                // 设置窗内的弹窗跟随设置窗当前明暗，和外观包。
                HudDialogResult answer = HudDialog.Show(this,
                    "镜潭一览 · 未保存的修改",
                    "设置还有未保存的修改。\n\n是 = 保存并应用后关闭；否 = 放弃修改；取消 = 继续编辑。",
                    HudDialogButtons.YesNoCancel, HudDialogIcon.Question,
                    SettingsEditorTheme.Create(),
                    dark: _settingsDark, showIcon: true);

                if (answer == HudDialogResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }

                if (answer == HudDialogResult.Yes && !TrySaveSettings())
                {
                    e.Cancel = true;
                    return;
                }

                if (answer == HudDialogResult.No)
                {
                    // 恢复失败时不能隐藏窗口，否则状态行不可见、下次打开还会丢掉失败草稿。
                    if (!AbortLivePreview())
                    {
                        e.Cancel = true;
                        return;
                    }
                    if (!Reload(CurrentPersistedSettings))
                    {
                        _dirty = true;
                        StatusText.Text = "放弃修改时设置界面刷新失败，请重试恢复（详情见日志）";
                        e.Cancel = true;
                        return;
                    }
                    StopLivePreview();
                    ClearDirty();
                }
            }

            e.Cancel = true;
            // S-10：窗口隐藏后不再需要为残留的输入事件渲染预览；预览底色的防抖也一并停掉。
            // 主题预览的防抖计时器已随 appearance.theme 迁走，由 ReleaseTransientState 释放。
            _previewBgTimer?.Stop();

            // 2.45.3：退场只淡出 120ms，完成后再隐藏。保存 / 放弃提示已经在上面同步处理完，
            // 这条路径不会被动画拖住；退出软件走 CloseForReal，不经过这里，也不等动画。
            if (!SettingsMotion.TryFadeWindowOut(WindowRoot, HideAfterCloseFade))
                HideAfterCloseFade();
            return;
        }
        base.OnClosing(e);
    }

    /// <summary>
    /// 关闭淡出结束（或动效被关掉）后的真正隐藏。
    /// S-14：先隐藏再释放，避免看到可视树被拆的瞬间。
    /// </summary>
    void HideAfterCloseFade()
    {
        // 2.51.1：窗口隐藏后不再有编辑，任何尚未拍下的预览都必须停掉；
        // 保存 / 放弃路径已经停过一次，这里兜住“没有脏标记但计时器还挂着”的边界。
        StopLivePreview();
        Hide();
        ReleaseTransientState();
    }

    /// <summary>
    /// S-14：Hide 不是真正关闭，但隐藏期间没有理由继续持有模块区块 / 主题预览位图 / 字体视图。
    ///
    /// 这些都能从设置树重建：下次 OverlayController 走 <see cref="Reload"/> → LoadUi 时，
    /// RebuildCardList 重建模块区块、<c>appearance.theme</c> 在 Reload 后重绘预览位图；
    /// 字体视图由 <c>appearance.text</c> 分区在 Reload 时按进程级静态缓存重装
    /// （阶段 2 M4e 起预览缓存也归主题分区所有）。_working / _liveSettings /
    /// _runtimeBaseline 不能在这里清空 —— 保存链路与判脏都要用它们。
    /// </summary>
    void ReleaseTransientState()
    {
        RestoreResultControls();
        ReleaseCardEditors();

        // 2× 缩放的 Pbgra32 预览位图：隐藏期间没人看，留着就是几百 KB 常驻。
        // 批次 B 起预览还复用离屏 OverlaySurface（含阴影 Effect），一并释放；下次 Reload 重建。
        ReleaseThemePreviewCache();

        // 字体下拉视图归「外观·文字」分区所有（阶段 2 M4d）：字体表本身在进程级静态缓存里，
        // 这里只让分区把当前窗口的视图 / 列表引用放掉，下次 Reload 走缓存重建。
        _appearancePage?.ReleaseTransientState();
        _motionPage?.ReleaseTransientState();
    }

    /// <summary>
    /// 断开设置页对卡片模块的引用（真正关闭与 S-14 的隐藏释放共用）。
    /// WPF 的绑定引擎在窗口关闭后还可能短暂保留 ItemsControl/ListCollectionView；
    /// 只 Close 不摘 ItemsSource 会让 CardEditor 继续持有插件模块 / 内容。
    /// </summary>
    public void ReleaseCardEditors()
    {
        RestoreResultControls();
        // 释放路径统一走 SafeRelease.Run（X-9），不再写空 catch。
        foreach (CardEditor editor in _editors)
            SafeRelease.Run(editor.ReleaseModule, "卡片编辑区块");

        SafeRelease.Run(() => CardList.ItemsSource = null, "卡片列表绑定");
        _editors.Clear();
    }

    public void CloseForReal()
    {
        // 真正关闭（含退出软件）：进程/窗口都要没了，不再回滚叠层；只停止预览计时器，
        // 避免窗口销毁前最后一拍还去改运行期设置。
        StopLivePreview();
        _draftTimer?.Stop();
        ClearSettingsFocus();
        if (ExperiencePopup is not null) ExperiencePopup.IsOpen = false;
        _reallyClose = true;
        ReleaseCardEditors();
        Close();
    }

    /// <summary>
    /// 应用退出时专用：先无提示关闭设置窗，再让宿主 Shutdown。
    /// 未保存提示只属于「用户主动退出设置」，不能因为退出整个软件而弹出来。
    /// </summary>
    public void CloseForShutdown() => CloseForReal();

    /// <summary>加载当前设置是否失败（失败时窗口不打开、保存被禁用）。</summary>
    public bool LoadFailed => _loadFailed;

    // ==================== 小工具 ====================

    /// <summary>克隆当前设置；失败返回 false（clone 为 null）。调用方必须拒绝继续，不能拿默认值顶上。</summary>
    internal static bool TryClone(Settings source, out Settings clone, out string error)
    {
        clone = null;
        error = null;
        try
        {
            clone = Json.Deserialize<Settings>(Json.Serialize(source));
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Error("设置副本克隆失败", ex);
        }
        return clone is not null;
    }
}
