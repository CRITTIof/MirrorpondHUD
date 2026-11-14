using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 镜潭一览的设置窗口（5 个页：内容 / 外观 / 数据源 / 行为 / 热键）。
///
/// 本类是 partial，按职责拆在下列文件里（审阅报告 §4.2 / 第三批第 13 项）：
/// <list type="bullet">
/// <item><c>SettingsWindow.xaml.cs</c>：本文件 —— 构造、事件挂接、Reload、恢复默认、关闭与释放、克隆。</item>
/// <item><c>SettingsWindow.Load.cs</c>：LoadUi / ReadUi 两个总入口（顺序与语义是硬契约）。</item>
/// <item><c>SettingsWindow.Save.cs</c>：ValidateSettings / SaveClick / 运行时字段合并（P1-5、P0-2）。</item>
/// <item><c>SettingsWindow.Cards.cs</c>：「内容」页卡片列表与呼出热键。</item>
/// <item><c>SettingsWindow.Appearance.cs</c>：「外观」页字体 / 排版 / CLI / 背景图片 / 数字框。</item>
/// <item><c>SettingsWindow.Theme.cs</c>：「外观」页主题列表、导入导出（P2-7）、预览与色板。</item>
/// <item><c>SettingsWindow.Sources.cs</c>：「数据源」页下拉框填充（枚举在 SettingsDeviceCatalog）。</item>
/// <item><c>SettingsWindow.Behavior.cs</c>：「行为」页的位置 / 清除按键 / 打开目录等事件。</item>
/// <item><c>SettingsWindow.Hotkeys.cs</c>：「热键」页全局热键录制与卡片动作热键面板。</item>
/// </list>
/// </summary>
public partial class SettingsWindow : Window
{
    readonly Func<Settings, bool> _onApply;
    readonly Action<double, double, int> _onPosition;
    readonly Action _onClearKeys;
    /// <summary>读「当前实际玻璃实现」；无头截图等没有宿主的场景为 null。</summary>
    readonly Func<GlassRuntimeState> _glassState;
    readonly Func<string> _applyWarning;
    /// <summary>S-10：主题预览防抖定时器（第一次需要时创建）。</summary>
    DispatcherTimer _previewTimer;

    Settings _working;
    /// <summary>
    /// 打开窗口 / 上次保存成功时的设置快照。保存前用它判断「用户有没有在本窗口改过」运行时字段
    /// （见 <see cref="MergeRuntimeFields"/>）：和基线不同就当用户编辑过，保留用户的值。
    /// </summary>
    Settings _runtimeBaseline;
    /// <summary>控制器当前持有的 Settings 对象；热键切 Chat 模式、热键被占用回退都直接改这一份。</summary>
    Settings _liveSettings;
    /// <summary>点了「恢复默认值」后以界面为准，不再把 live 的运行时字段合并回来。</summary>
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
    /// </summary>
    internal SettingsWindow(Settings live, Func<Settings, bool> onApply,
                            Action<double, double, int> onPosition, Action onClearKeys,
                            Func<GlassRuntimeState> glassState = null,
                            Func<string> applyWarning = null)
    {
        InitializeComponent();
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

        HookEvents();
        BindNumberBoxes();
        BuildThemeList();
        // 必须先建镜像行，LoadUi 才能把「原来没有 UI」的颜色令牌回填进去（task-17）。
        BuildColorMirrors();
        LoadUi(live);
        // P10：布局文件与设置文件同目录；读取失败只进状态行，不阻止设置窗打开。
        LoadCardLayouts();
        NavList.SelectedIndex = Math.Max(0, Tabs.SelectedIndex);
        HookSettingsMotion();
    }

    // ==================== 动效（2.45.3，只作用于设置窗） ====================

    /// <summary>
    /// 设置窗动效的挂接点，全部集中在这里，事件处理器里只留一行调用：
    /// · 窗口变为可见 → 淡入 + 轻微缩放（隐藏后重新 Show 也会播）；
    /// · 状态行文案 → 淡入（用依赖属性监听一次接管约 30 处赋值点，不必逐个改成 SetStatus）；
    /// · 左侧导航 → 悬停底块过渡，并在首次加载时把选中态直接摆好。
    /// 所有时长 / 缓动 / 减少动效判断都在 <see cref="SettingsMotion"/> 里。
    /// </summary>
    void HookSettingsMotion()
    {
        IsVisibleChanged += (sender, e) =>
        {
            if (IsVisible) SettingsMotion.PlayWindowIn(WindowRoot);
        };

        // 状态行没有绑定，用属性变更描述符接管所有赋值点（含 Save / Load 里的失败文案）。
        _statusTextDescriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        if (_statusTextDescriptor is null)
            Log.Warn("状态行属性监听不可用：状态文案更新将不带淡入");
        else
            _statusTextDescriptor.AddValueChanged(StatusText, (sender, e) => SettingsMotion.FadeStatusIn(StatusText));

        // 本窗口内勾选「减少动效」立刻生效，不必等保存（与卡片动效的实时性一致）。
        ReduceMotionCheck.Checked += (sender, e) => SettingsMotion.SyncReduceMotion(true);
        ReduceMotionCheck.Unchecked += (sender, e) => SettingsMotion.SyncReduceMotion(false);

        NavList.Loaded += (sender, e) => HookNavMotion();
    }

    /// <summary>
    /// 导航项动效：5 个 ListBoxItem 直接写在 XAML 里，加载后逐项挂一次悬停事件，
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
    /// 否则选中底块 / 指示条仍写在旧模板的 Border 上。先强制一轮布局，保证新模板部件已生成。
    /// </summary>
    void RefreshNavSelection()
    {
        if (NavList is null) return;
        NavList.UpdateLayout();
        SettingsMotion.ResetNavCache();
        for (int i = 0; i < NavList.Items.Count; i++)
        {
            ListBoxItem item = NavListItem(i);
            if (item is null) continue;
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

    void DisplayModeChanged(object sender, SelectionChangedEventArgs e) => UiChanged();

    void NavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Tabs is null || NavList is null) return;
        int index = NavList.SelectedIndex;
        if (index >= 0 && Tabs.SelectedIndex != index) Tabs.SelectedIndex = index;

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

        // 2.45.3：内容区淡入 + 8px 位移归位（180ms）。切走的页由 TabControl 模板立刻摘掉，
        // 不会叠影；连点快速切换时每次都重挂动画，最后一页自然接管。
        if (!IsVisible) return;
        SettingsMotion.FadeSlide(Tabs.SelectedContent as UIElement, -8, SettingsMotion.PageMs);
    }

    // ==================== 初始化 ====================

    /// <summary>
    /// 透明窗的圆角由内层 Border + 几何裁切保证；这里反而要关掉 DWM 的圆角和非客户区渲染，
    /// 否则系统会在内层圆角外再画一圈半径不同的阴影/边框，中间露出透明缝隙（2.44.1 截图）。
    /// DWM 调用失败只记日志，不影响窗口。
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TryDisableSystemWindowFrame();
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

    /// <summary>让标题栏 / 页签 / 底栏贴合窗口圆角，否则四角会露出直角内容。</summary>
    void UpdateFrameClip()
    {
        if (WindowFrame is null || FrameContent is null) return;

        bool maximized = WindowState == WindowState.Maximized;
        WindowFrame.Margin = new Thickness(0);
        // W4-03：圆角与裁切同源，都读外观包的 WindowRadius（Theme.xaml 默认 22，endfield = 4）。
        // 写死 22/21 会让外观包的几何令牌失效，边框与内容裁切还会错开 1px。
        double radius = FrameCornerRadius();
        WindowFrame.CornerRadius = new CornerRadius(maximized ? 0 : radius);

        double width = FrameContent.ActualWidth;
        double height = FrameContent.ActualHeight;
        if (maximized || width < 1 || height < 1)
        {
            FrameContent.Clip = null;
            return;
        }

        var clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        clip.Freeze();
        FrameContent.Clip = clip;
    }

    /// <summary>设置窗圆角令牌；资源缺失时按 Theme.xaml 的默认 22 收口。</summary>
    double FrameCornerRadius() =>
        TryFindResource("SettingsWindowRadius") is CornerRadius radius ? radius.TopLeft : 22;

    void TryDisableSystemWindowFrame()
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;

            // Windows 11：先取消系统圆角，避免它按 8px 半径再给窗口裁一次。
            int noRound = DwmWindowCornerDoNotRound;
            int hr = DwmSetWindowAttribute(handle, DwmWindowCornerPreference, ref noRound, sizeof(int));
            if (hr != 0)
            {
                Log.Info($"设置窗 DWM 圆角关闭不可用（HRESULT=0x{hr:X8}），继续关闭非客户区渲染");
            }

            // 再关闭非客户区渲染：WS_THICKFRAME 带来的系统阴影/边框不再绘制，
            // 窗口只剩内层 Border 的 22px 圆角和外层透明像素。
            int disabled = DwmNcRenderingDisabled;
            hr = DwmSetWindowAttribute(handle, DwmNcRenderingPolicy, ref disabled, sizeof(int));
            if (hr != 0)
            {
                Log.Info($"设置窗 DWM 非客户区渲染关闭不可用（HRESULT=0x{hr:X8}），系统阴影可能仍存在");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"设置窗 DWM 窗口框调用失败: {ex.Message}");
        }
    }

    const int DwmNcRenderingPolicy = 2;
    const int DwmNcRenderingDisabled = 1;
    const int DwmWindowCornerPreference = 33;
    const int DwmWindowCornerDoNotRound = 1;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    void HookEvents()
    {
        FontCombo.SelectionChanged += (s, e) =>
        {
            // S-18：程序化套用字体列表 / 筛选结果时也会改 SelectedItem，
            // 那不是用户操作，不能借此标脏或重渲染预览。
            if (_applyingFonts) return;

            FontItem item = FontCombo.SelectedItem as FontItem;
            if (item is not null) _selectedFont = item;
            UiChanged();
        };
        FontSizeSlider.ValueChanged += (s, e) => UiChanged();
        BoldCheck.Checked += (s, e) => UiChanged();
        BoldCheck.Unchecked += (s, e) => UiChanged();
        FgBox.TextChanged += (s, e) => UiChanged();
        FgBox.TextChanged += (s, e) => ValidateColorBox(FgBox, false);
        BgBox.TextChanged += (s, e) => UiChanged();
        BgBox.TextChanged += (s, e) => ValidateColorBox(BgBox, false);
        BgOpacitySlider.ValueChanged += (s, e) => UiChanged();
        AcrylicCheck.Checked += (s, e) => { UiChanged(); UpdateGlassUiState(); UpdateContextUiState(); };
        AcrylicCheck.Unchecked += (s, e) => { UiChanged(); UpdateGlassUiState(); UpdateContextUiState(); };
        GlassModeCombo.SelectionChanged += (s, e) => { UiChanged(); UpdateGlassUiState(); UpdateContextUiState(); };
        GlassSourceCombo.SelectionChanged += (s, e) => { UiChanged(); UpdateGlassUiState(); UpdateContextUiState(); };
        GlassBlurSlider.ValueChanged += (s, e) => UiChanged();
        GlassFpsSlider.ValueChanged += (s, e) => UiChanged();
        IconScaleSlider.ValueChanged += (s, e) => UiChanged();
        FontFilterBox.TextChanged += (s, e) => FilterFonts(FontFilterBox.Text);
        AlignCombo.SelectionChanged += (s, e) => UiChanged();
        PaddingSlider.ValueChanged += (s, e) => UiChanged();
        LineHeightSlider.ValueChanged += (s, e) => UiChanged();
        CornerSlider.ValueChanged += (s, e) => UiChanged();
        EdgeBarCheck.Checked += (s, e) => { UiChanged(); EdgeBarWipeCheck.IsEnabled = true; };
        EdgeBarCheck.Unchecked += (s, e) => { UiChanged(); EdgeBarWipeCheck.IsEnabled = false; };
        EdgeBarWipeCheck.Checked += (s, e) => UiChanged();
        EdgeBarWipeCheck.Unchecked += (s, e) => UiChanged();
        EdgeBarWidthSlider.ValueChanged += (s, e) => UiChanged();
        EdgeBarColorBox.TextChanged += (s, e) => UiChanged();
        ProgressColorBox.TextChanged += (s, e) => UiChanged();
        ProgressColorBox.TextChanged += (s, e) => ValidateColorBox(ProgressColorBox, true);
        ShadowCheck.Checked += (s, e) => UiChanged();
        ShadowCheck.Unchecked += (s, e) => UiChanged();
        IntroCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        IntroCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        OverallMotionCheck.Checked += (s, e) => UiChanged();
        OverallMotionCheck.Unchecked += (s, e) => UiChanged();
        CardSlideCombo.SelectionChanged += (s, e) => UiChanged();
        LogLevelCombo.SelectionChanged += (s, e) => UiChanged();
        TrayCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        TrayCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        GpuCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        GpuCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        DiskCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        DiskCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        NetCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        NetCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        KeysCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        KeysCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        NvidiaCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        NvidiaCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        MonoReadoutsCheck.Checked += (s, e) => UiChanged();
        MonoReadoutsCheck.Unchecked += (s, e) => UiChanged();
        DecorationCombo.SelectionChanged += (s, e) => { UiChanged(); UpdateDecorationUiState(); };
        DecorationDensitySlider.ValueChanged += (s, e) => UiChanged();
        ContourLevelsSlider.ValueChanged += (s, e) => UiChanged();
        ContourEveningSlider.ValueChanged += (s, e) => UiChanged();
        ContourReliefSlider.ValueChanged += (s, e) => UiChanged();
        ContourSmoothSlider.ValueChanged += (s, e) => UiChanged();
        ContourMinLoopSlider.ValueChanged += (s, e) => UiChanged();
        MotionProfileCombo.SelectionChanged += (s, e) => { UiChanged(); UpdateContextUiState(); };
        TextEffectCombo.SelectionChanged += (s, e) => { UiChanged(); UpdateContextUiState(); };
        TextParticleSizeSlider.ValueChanged += (s, e) => UiChanged();
        TextParticleCountSlider.ValueChanged += (s, e) => UiChanged();
        TextParticleSpeedSlider.ValueChanged += (s, e) => UiChanged();
        TextParticleNearestCheck.Checked += (s, e) => UiChanged();
        TextParticleNearestCheck.Unchecked += (s, e) => UiChanged();
        TextParticleGeometryCheck.Checked += (s, e) => UiChanged();
        TextParticleGeometryCheck.Unchecked += (s, e) => UiChanged();
        ReduceMotionCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        ReduceMotionCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        LoopEffectCombo.SelectionChanged += (s, e) => { UiChanged(); UpdateLoopUiState(); };
        LoopDurationSlider.ValueChanged += (s, e) => UiChanged();
        LoopAmplitudeSlider.ValueChanged += (s, e) => UiChanged();
        PulseThicknessSlider.ValueChanged += (s, e) => UiChanged();
        ScanlineThicknessSlider.ValueChanged += (s, e) => UiChanged();
        SuccessColorBox.TextChanged += (s, e) => UiChanged();
        SuccessColorBox.TextChanged += (s, e) => ValidateColorBox(SuccessColorBox, true);
        WarningColorBox.TextChanged += (s, e) => UiChanged();
        WarningColorBox.TextChanged += (s, e) => ValidateColorBox(WarningColorBox, true);

        OutlineCheck.Checked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        OutlineCheck.Unchecked += (s, e) => { UiChanged(); UpdateContextUiState(); };
        OutlineColorBox.TextChanged += (s, e) => UiChanged();
        OutlineColorBox.TextChanged += (s, e) => ValidateColorBox(OutlineColorBox, true);
        OutlineSlider.ValueChanged += (s, e) => UiChanged();
        ImagePathBox.TextChanged += (s, e) => { UiChanged(); UpdateContextUiState(); };
        ImageOpacitySlider.ValueChanged += (s, e) => UiChanged();
        StretchCombo.SelectionChanged += (s, e) => UiChanged();
        FixedWidthSlider.ValueChanged += (s, e) => UiChanged();
        CursorStyleCombo.SelectionChanged += (s, e) => UiChanged();
        CursorBlinkCheck.Checked += (s, e) => UiChanged();
        CursorBlinkCheck.Unchecked += (s, e) => UiChanged();
        HookEndfieldEvents();
    }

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
        if (!_applyingTheme) ClearThemeName();
        UpdateSwatches();
        // S-10：预览走防抖，拖动滑块 / 连续输入时只渲染最后一帧。
        RequestThemePreview();
    }

    /// <summary>用户改了任一设置：标题加 *，关闭时提示保存 / 放弃。</summary>
    void MarkDirty()
    {
        if (_suppress || _readingUi) return;
        _dirty = true;
        if (!Title.EndsWith(" *", StringComparison.Ordinal)) Title = $"{Title} *";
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

    /// <summary>颜色框就地校验：非法值标红并给 ToolTip，不必等到保存才在底部报错。</summary>
    void ValidateColorBox(TextBox box, bool allowEmpty)
    {
        if (box is null) return;

        string text = (box.Text ?? "").Trim();
        bool ok = allowEmpty
            ? text.Length == 0 || Settings.IsColorToken(text)
            : Settings.IsHexColor(text);

        if (ok)
        {
            box.ClearValue(Control.BorderBrushProperty);
            box.ToolTip = null;
            return;
        }

        box.BorderBrush = FindResource("Danger") as Brush;
        box.ToolTip = allowEmpty
            ? "留空，或填 #RRGGBB / #AARRGGBB"
            : "需要 7 位 #RRGGBB（透明度请用背景不透明度）";
    }

    /// <summary>热键框就地校验；空串表示不启用，属于合法值。</summary>
    void ValidateHotkeyBox(TextBox box)
    {
        if (box is null) return;

        string text = (box.Text ?? "").Trim();
        bool ok = text.Length == 0 || HotkeyManager.TryParse(text, out var mods, out var vk);

        if (ok)
        {
            box.ClearValue(Control.BorderBrushProperty);
            box.ToolTip = null;
            return;
        }

        box.BorderBrush = FindResource("Danger") as Brush;
        box.ToolTip = "无法识别的组合键；支持 Ctrl / Alt / Shift / Win + 键";
    }

    // ==================== 恢复默认 / 关闭 ====================

    void ResetClick(object sender, RoutedEventArgs e)
    {
        var fresh = new Settings();
        fresh.Normalize();
        CardModel.Normalize(fresh);
        LoadUi(fresh);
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
        // 2.45.3：整窗换色的那一帧给内容区一次 160ms 的不透明度起伏，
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
        SettingsAppearancePack pack = _settingsAppearancePack ?? SettingsAppearanceCatalog.Find("endfield");
        SettingsAppearanceRuntime.Apply(pack, _settingsDark, _previewBg);
        FontFamily = HudFont.Resolve(pack.FontFamily);
        if (NavList is not null)
        {
            // 切回 Endfield 时 Theme.xaml 没有同名全局样式，必须落回窗口里的默认样式，
            // 否则会继续沿用上一个包的 Arknights 模板。
            Style nav = SettingsAppearanceRuntime.ResolveNavItemStyle(pack)
                        ?? TryFindResource("SettingsNavItem") as Style;
            if (nav is not null) NavList.ItemContainerStyle = nav;
            // 样式换了，模板部件也换新：清缓存并立即重放选中态，否则选中底块 / 指示条会消失。
            RefreshNavSelection();
        }

        // W4-03：外观包换了 WindowRadius 之后，边框圆角与内容裁切要一起重算。
        UpdateFrameClip();
        // W4-22：卡片标题栏圆角同源，也要按新令牌刷新。
        foreach (CardEditor editor in _editors) editor.RefreshHeaderCorner();

        // P9：设置页明暗 / 外观包变化后，卡片编辑器区块也要换到新的设置页配色。
        RefreshEditorThemes();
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

    /// <summary>
    /// 品牌标识（2.49.x）：标题栏 Logo 已改成「黑色遮罩 + Accent 填充」（XAML 定义，换明暗/外观包
    /// 自动跟色），这里只负责窗口图标。外部可见图标统一黑色，任务栏不再按明暗切两种黄色。
    /// </summary>
    void UpdateBrandLogo()
    {
        const string icon = "assets/MirrorpondHUDLogoBlack.ico";
        try
        {
            Icon = LoadLargestIconFrame(icon);
        }
        catch (Exception ex)
        {
            Log.Warn($"设置窗口图标加载失败({icon}): {ex.Message}");
        }
    }

    /// <summary>ICO 解码器按帧保存多尺寸；取最大一帧给 Window.Icon，避免系统先取到 16px 帧。</summary>
    static BitmapSource LoadLargestIconFrame(string asset)
    {
        var uri = new Uri("pack://application:,,,/" + asset, UriKind.Absolute);
        BitmapDecoder decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        BitmapFrame largest = null;
        foreach (BitmapFrame frame in decoder.Frames)
        {
            if (largest is null || frame.PixelWidth > largest.PixelWidth) largest = frame;
        }
        if (largest is null) throw new InvalidOperationException($"ICO 没有可用帧: {asset}");
        largest.Freeze();
        return largest;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_reallyClose)
        {
            if (IsDirty())
            {
                // 设置窗内的弹窗跟随设置窗当前明暗，并保留状态图标。
                HudDialogResult answer = HudDialog.Show(this,
                    "镜潭一览 · 未保存的修改",
                    "设置还有未保存的修改。\n\n是 = 保存并应用后关闭；否 = 放弃修改；取消 = 继续编辑。",
                    HudDialogButtons.YesNoCancel, HudDialogIcon.Question,
                    _working is null ? null : _working.Style,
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
                    ClearDirty();
                    // S-11：判脏 / 主题预览可能已经动过 _working（读回控件、归一化、草稿提交）。
                    // 选择“放弃”必须从 live 设置重载，不能让被改过的副本留在内存里。
                    if (!Reload(_liveSettings))
                        Log.Warn("放弃修改时重载设置失败，内存副本可能仍含未保存改动");
                }
            }

            e.Cancel = true;
            // S-10：窗口隐藏后不再需要为残留的输入事件渲染预览。
            _previewTimer?.Stop();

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
        Hide();
        ReleaseTransientState();
    }

    /// <summary>
    /// S-14：Hide 不是真正关闭，但隐藏期间没有理由继续持有模块区块 / 主题预览位图 / 字体视图。
    ///
    /// 这些都能从设置树重建：下次 OverlayController 走 <see cref="Reload"/> → LoadUi 时，
    /// RebuildCardList 重建模块区块、RenderThemePreview 重建预览位图、LoadFontsIntoUi 重新装字体视图
    /// （字体表本身在进程级静态缓存里，不会因此重新枚举）。
    /// _working / _liveSettings / _runtimeBaseline 不能在这里清空 —— 保存链路与判脏都要用它们。
    /// </summary>
    void ReleaseTransientState()
    {
        ReleaseCardEditors();

        // 2× 缩放的 Pbgra32 预览位图：隐藏期间没人看，留着就是几百 KB 常驻。
        if (ThemePreviewImage is not null) ThemePreviewImage.Source = null;

        _applyingFonts = true;
        try
        {
            if (FontCombo is not null)
            {
                FontCombo.ItemsSource = null;
                FontCombo.SelectedItem = null;
            }
        }
        finally
        {
            _applyingFonts = false;
        }

        _allFonts = null;
        _fontView = null;
        _fontKeyword = "";
    }

    /// <summary>
    /// 断开设置页对卡片模块的引用（真正关闭与 S-14 的隐藏释放共用）。
    /// WPF 的绑定引擎在窗口关闭后还可能短暂保留 ItemsControl/ListCollectionView；
    /// 只 Close 不摘 ItemsSource 会让 CardEditor 继续持有插件模块 / 内容。
    /// </summary>
    public void ReleaseCardEditors()
    {
        // 释放路径统一走 SafeRelease.Run（X-9），不再写空 catch。
        foreach (CardEditor editor in _editors)
            SafeRelease.Run(editor.ReleaseModule, "卡片编辑区块");

        SafeRelease.Run(() => CardList.ItemsSource = null, "卡片列表绑定");
        _editors.Clear();
    }

    public void CloseForReal()
    {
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

    static int ParseInt(string text, int fallback) => int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var v) ? v : fallback;

    static double ParseDouble(string text, double fallback) => double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var v) ? v : fallback;
}
