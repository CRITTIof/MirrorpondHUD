using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗的「装载」与「读取」两个总入口：LoadUi 把设置树灌进控件，ReadUi 把控件收回设置树。
///
/// 这两个方法的**顺序与语义是硬契约**（报告 §4.2 / 第三批第 13 项）：
/// 顺序决定了「下拉框先填选项、再选中值」「_suppress 期间不触发 UiChanged」等依赖，
/// 拆分时逐行照搬，没有合并 / 重排任何一步。往设置树里写回时的数字钳制与文案也保持原样。
/// </summary>
public partial class SettingsWindow
{
    bool LoadUi(Settings s)
    {
        long perfLoadUi = SettingsPerf.Begin(SettingsPerf.Stages.LoadUi);
        _suppress = true;
        try
        {
            // W4-04：状态行先清空，后面的设备枚举失败提示才不会被无条件覆盖。
            StatusText.Text = "";

            if (!TryClone(s, out var working, out var cloneError))
            {
                // 绝不能用 new Settings() 顶上：那会让用户看到全默认值，一点保存就把默认值写盘。
                _loadFailed = true;
                StatusText.Text = $"读取当前设置失败：{cloneError}；已禁止保存，避免覆盖 settings.json";
                SettingsPerf.End(SettingsPerf.Stages.LoadUi, perfLoadUi);
                return false;
            }

            _loadFailed = false;
            _working = working;
            CardModel.Normalize(_working);
            // 2.45.3：设置树里的「减少动效」一票否决设置窗动效（与卡片动效同源，分组 / 切页都不播）。
            SettingsMotion.SyncReduceMotion(_working.Behavior is not null && _working.Behavior.ReduceMotion);
            UpdateSettingsTheme(_working);
            CaptureRuntimeBaseline();

            ThemeCombo.SelectedIndex = ThemeIndexOf(_working.Style.ThemeName);
            ThemeNameText.Text = string.IsNullOrWhiteSpace(_working.Style.ThemeName)
                ? "自定义" : _working.Style.ThemeName;
            _applyingSettingsAppearance = true;
            try
            {
                SettingsAppearanceCombo.SelectedIndex =
                    SettingsAppearanceIndexOf(_working.Behavior.SettingsAppearanceId);
            }
            finally { _applyingSettingsAppearance = false; }
            _applyingAppearance = true;
            try
            {
                int appearanceIndex = AppearanceIndexOf(_working.Style.AppearanceId);
                AppearanceCombo.SelectedIndex = appearanceIndex;
                // 离屏截图/首次布局时只改 SelectedIndex 偶尔不会刷新选中项文字；
                // 显式选回同一个 item，保证界面与持久化 id 一致。
                if (appearanceIndex >= 0 && appearanceIndex < AppearanceCombo.Items.Count)
                    AppearanceCombo.SelectedItem = AppearanceCombo.Items[appearanceIndex];
            }
            finally { _applyingAppearance = false; }
            ThemePreviewBgBox.Text = _working.Behavior.SettingsPreviewBg;

            // S-18：字体列表改成后台预热 + 缓存，UI 只负责装视图与选中项（不再在 UI 线程全量枚举）。
            LoadFontsIntoUi(s.Style.FontFamily);

            // 毛玻璃有三条实现：accent 底板（系统）/ 桌面取样（DesktopFeed）/ 兼容取样（Compat）。
            string align = Settings.NormalizeCardAlign(s.Style.CardAlign);
            CardAlignCombo.SelectedIndex = align == "Left" ? 1 : align == "Right" ? 2 : 0;

            string glassMode = Settings.NormalizeGlassMode(s.Style.GlassMode);
            GlassModeCombo.SelectedIndex = glassMode == "Compat" ? 2 : glassMode == "DesktopFeed" ? 1 : 0;
            GlassSourceCombo.SelectedIndex = GlassSourceIndex(s.Style.GlassSource);
            AcrylicCheck.IsChecked = s.Style.Acrylic;
            GlassBlurSlider.Value = s.Style.BlurRadius;
            GlassFpsSlider.Value = s.Style.BlurFps;
            UpdateGlassUiState();

            CliWidthBox.Text = s.Cli.MaxWidth.ToString("0", CultureInfo.InvariantCulture);
            CliHeightBox.Text = s.Cli.MaxHeight.ToString("0", CultureInfo.InvariantCulture);
            CliEntryBox.Text = s.Cli.EntryMaxHeight.ToString("0", CultureInfo.InvariantCulture);
            CliEntriesBox.Text = s.Cli.MaxEntries.ToString(CultureInfo.InvariantCulture);

            FontSizeSlider.Value = s.Style.FontSize;
            IconScaleSlider.Value = s.Style.IconScale;
            BoldCheck.IsChecked = s.Style.Bold;
            FgBox.Text = s.Style.Foreground;
            BgBox.Text = s.Style.Background;
            BgOpacitySlider.Value = s.Style.BackgroundOpacity;
            AlignCombo.SelectedIndex = AlignmentIndex(s.Style.TextAlignment);
            PaddingSlider.Value = s.Style.Padding;
            LineHeightSlider.Value = s.Style.LineHeight;
            CornerSlider.Value = s.Overlay.CornerRadius;
            CornerStyleCombo.SelectedIndex = string.Equals(s.Style.CornerStyle, "Cut", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            ProgressShapeCombo.SelectedIndex = ShapeIndex(s.Style.ProgressShape);
            RingShapeCombo.SelectedIndex = ShapeIndex(s.Style.RingShape);
            EdgeBarCheck.IsChecked = s.Style.EdgeBar;
            EdgeBarWidthSlider.Value = s.Style.EdgeBarWidth;
            EdgeBarWidthValue.Text = s.Style.EdgeBarWidth.ToString("0", CultureInfo.InvariantCulture);
            EdgeBarColorBox.Text = s.Style.EdgeBarColor ?? "";
            EdgeBarWipeCheck.IsChecked = s.Style.EdgeBarWipe;
            EdgeBarWipeCheck.IsEnabled = s.Style.EdgeBar;
            ProgressColorBox.Text = s.Style.Progress ?? "";
            ShadowCheck.IsChecked = s.Overlay.Shadow;
            MonoReadoutsCheck.IsChecked = s.Style.MonoReadouts;
            LoadEndfieldUi(s.Style);
            DecorationCombo.SelectedIndex = DecorationIndex(s.Style.Decoration);
            DecorationDensitySlider.Value = s.Style.DecorationDensity;
            ContourLevelsSlider.Value = s.Style.ContourLevels;
            ContourEveningSlider.Value = s.Style.ContourEvening;
            ContourReliefSlider.Value = s.Style.ContourRelief;
            ContourSmoothSlider.Value = s.Style.ContourSmooth;
            ContourMinLoopSlider.Value = s.Style.ContourMinLoopArea;
            MotionProfileCombo.SelectedIndex = MotionProfileIndex(s.Style.MotionProfile);
            TextEffectCombo.SelectedIndex = TextEffectIndex(s.Style.TextEffect);
            TextParticleSizeSlider.Value = s.Style.TextParticleSize;
            TextParticleCountSlider.Value = s.Style.TextParticleCount;
            TextParticleSpeedSlider.Value = s.Style.TextParticleSpeed;
            TextParticleNearestCheck.IsChecked = s.Style.TextParticleNearest;
            TextParticleGeometryCheck.IsChecked = s.Style.TextParticleGeometry;
            LoopEffectCombo.SelectedIndex = LoopEffectIndex(s.Style.LoopEffect);
            ContourSpeedSlider.Value = s.Style.ContourSpeed;
            LoopDurationSlider.Value = s.Style.LoopDurationMs;
            LoopAmplitudeSlider.Value = s.Style.LoopAmplitude;
            PulseThicknessSlider.Value = s.Style.LoopPulseThickness;
            ScanlineThicknessSlider.Value = s.Style.LoopScanlineThickness;
            SuccessColorBox.Text = s.Style.Success ?? "";
            WarningColorBox.Text = s.Style.Warning ?? "";

            OutlineCheck.IsChecked = s.Style.TextOutline;
            OutlineColorBox.Text = s.Style.OutlineColor;
            OutlineSlider.Value = s.Style.OutlineThickness;
            ImagePathBox.Text = s.Style.BackgroundImage ?? "";
            ImageOpacitySlider.Value = s.Style.ImageOpacity;
            StretchCombo.SelectedIndex = StretchIndex(s.Style.ImageStretch);
            FixedWidthSlider.Value = s.Style.FixedWidth;

            CpuCheck.IsChecked = s.Data.ShowCpu;
            GpuCheck.IsChecked = s.Data.ShowGpu;
            MemCheck.IsChecked = s.Data.ShowMemory;
            DiskCheck.IsChecked = s.Data.ShowDisk;
            NetCheck.IsChecked = s.Data.ShowNetwork;
            KeysCheck.IsChecked = s.Data.ShowKeyboard;
            KeyCountBox.Text = s.Data.KeyHistoryCount.ToString(CultureInfo.InvariantCulture);
            RepeatBox.Text = s.Data.RepeatThreshold.ToString(CultureInfo.InvariantCulture);
            NvidiaCheck.IsChecked = s.Data.ShowNvidia;

            int deviceGpuIndex = s.Data.GpuIndex;
            string deviceAdapter = s.Data.NetworkAdapter;
            long perfDevices = SettingsPerf.Begin(SettingsPerf.Stages.Devices);
            SettingsDeviceCatalog.BeginDeviceEnumeration();
            FillGpuCombo(deviceGpuIndex);
            FillRefreshCombo(s.Behavior.RefreshMs);
            FillNvidiaCombo(s.Data.NvidiaIntervalMs);
            FillAdapterCombo(deviceAdapter);
            FillDrives(s.Data.DiskDrives);
            _deviceGpuIndex = deviceGpuIndex;
            _deviceAdapter = deviceAdapter;
            _devicesUnreliable = SettingsDeviceCatalog.DeviceEnumerationFailed;
            if (_devicesUnreliable)
                StatusText.Text = "设备列表暂不可用：本次保存会保留原来的 GPU / 网卡选择。";
            FillMonitors(s.Overlay.Monitor);
            SettingsPerf.End(SettingsPerf.Stages.Devices, perfDevices);

            DisplayModeCombo.SelectedIndex = s.Overlay.Topmost ? 1 : 0;
            AutoStartCheck.IsChecked = s.Behavior.AutoStart;
            StartMinCheck.IsChecked = s.Behavior.StartMinimized;
            TrayCheck.IsChecked = s.Behavior.TrayEnabled;
            LogLevelCombo.SelectedIndex = LogLevelIndex(s.Behavior.LogLevel);
            IntroCheck.IsChecked = s.Behavior.IntroEnabled;
            ReduceMotionCheck.IsChecked = s.Behavior.ReduceMotion;
            OverallMotionCheck.IsChecked = s.Behavior.OverallMotion;
            CardSlideCombo.SelectedIndex = CardSlideIndex(s.Behavior.CardSlide);
            WelcomeBox.Text = string.IsNullOrEmpty(s.Behavior.WelcomeText) ? "Welcome Back" : s.Behavior.WelcomeText;
            TypeSpeedBox.Text = s.Behavior.TypeSpeedMs.ToString(CultureInfo.InvariantCulture);
            CursorStyleCombo.SelectedIndex = CursorIndex(s.Behavior.CursorStyle);
            CursorBlinkCheck.IsChecked = s.Behavior.CursorBlink;
            MaxKeyCharsBox.Text = s.Data.MaxKeyChars.ToString(CultureInfo.InvariantCulture);

            XBox.Text = s.Overlay.X.ToString("0", CultureInfo.InvariantCulture);
            YBox.Text = s.Overlay.Y.ToString("0", CultureInfo.InvariantCulture);

            HotkeyToggleBox.Text = s.Hotkeys.ToggleOverlay;
            HotkeySettingsBox.Text = s.Hotkeys.OpenSettings;
            HotkeyLockBox.Text = s.Hotkeys.ToggleLock;
            BuildCardHotkeyPanel();
            // 颜色合法性已由 CardColorPicker 自己标红；这里只做镜像行回填（含程序化赋值后的同步）。
            LoadColorFields();
            ValidateHotkeyBox(HotkeyToggleBox);
            ValidateHotkeyBox(HotkeySettingsBox);
            ValidateHotkeyBox(HotkeyLockBox);
            foreach (KeyValuePair<string, TextBox> pair in _cardHotkeyBoxes)
                ValidateHotkeyBox(pair.Value);

            PathText.Text = ConfigStore.Path;

            // P-9：插件加载失败必须有一个用户能看到的入口，而不是只在日志里。
            CardPluginLoadReport pluginReport = CardPluginLoader.LastLoadReport;
            if (pluginReport is not null && pluginReport.HasErrors)
            {
                PluginErrorBanner.Visibility = System.Windows.Visibility.Visible;
                string preview = "";
                int shown = 0;
                foreach (string error in pluginReport.Errors)
                {
                    if (shown >= 3) break;
                    preview += (shown == 0 ? "" : "；") + error;
                    shown++;
                }
                PluginErrorText.Text = $"有 {pluginReport.Errors.Count} 个卡片插件加载失败：{preview}（详见日志）";
            }
            else
            {
                PluginErrorBanner.Visibility = System.Windows.Visibility.Collapsed;
            }

            // 只读加载（更高版本 / 本次读取失败）时，整个会话内的保存都会被 ConfigStore 拒绝。
            // 必须在进入界面时就说明并禁用保存，否则用户会改完一整轮才发现全丢。
            if (ConfigStore.LastLoadReadOnly)
            {
                if (SaveButton is not null) SaveButton.IsEnabled = false;
                StatusText.Text = "配置为只读加载：本次会话内的保存都会被拒绝。请先处理设置文件，然后重启应用。";
            }
            else if (SaveButton is not null)
            {
                SaveButton.IsEnabled = true;
            }
        }
        finally
        {
            _suppress = false;
        }

        UpdateSwatches();
        UpdateDecorationUiState();
        UpdateLoopUiState();
        UpdateContextUiState();
        RebuildCardList();
        RenderThemePreview();
        ClearDirty();
        CaptureCleanSnapshot();
        SettingsPerf.End(SettingsPerf.Stages.LoadUi, perfLoadUi);
        return true;
    }

    // S-05：枚举失败时用于回写的原值（LoadUi 记录、ReadUi 使用）。
    int _deviceGpuIndex;
    string _deviceAdapter;
    bool _devicesUnreliable;

    // ==================== 下拉框取值辅助（LoadUi / ReadUi 使用） ====================

    static int AlignmentIndex(string value)
    {
        string mode = Settings.NormalizeTextAlign(value);
        if (mode == "Center") return 1;
        if (mode == "Right") return 2;
        if (mode == "Justify") return 3;
        if (mode == "Card") return 4;
        return 0;
    }

    static int LogLevelIndex(string value)
    {
        switch (Settings.NormalizeLogLevel(value))
        {
            case "Debug": return 0;
            case "Warn": return 2;
            case "Error": return 3;
            default: return 1;
        }
    }

    string LogLevelTag()
    {
        var item = LogLevelCombo is null ? null : LogLevelCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeLogLevel(item is null ? null : item.Tag as string);
    }

    string AlignmentTag()
    {
        var item = AlignCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeTextAlign(item is null ? "Left" : item.Tag as string);
    }

    /// <summary>进度条 / 圆环形状两个下拉共用：Auto=0 / Square=1 / Round=2 / Segmented=3。</summary>
    static int ShapeIndex(string value)
    {
        switch (Settings.NormalizeShape(value))
        {
            case "Square": return 1;
            case "Round": return 2;
            case "Segmented": return 3;
            default: return 0;
        }
    }

    /// <summary>从下拉项 Tag 取规范值；没有选中项时按 Auto 处理（与 Normalize 回落一致）。</summary>
    static string ShapeTag(ComboBox combo)
    {
        var item = combo is null ? null : combo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeShape(item is null ? null : item.Tag as string);
    }

    static int DecorationIndex(string value)
    {
        switch (Settings.NormalizeDecoration(value))
        {
            case "Grid": return 1;
            case "Scanline": return 2;
            case "Hatch": return 3;
            case "Halftone": return 4;
            case "Contour": return 5;
            // 2.50：武陵纸纹（宣纸纤维 + 淡墨短笔触）；顺序与 XAML 的 DecorationCombo 一致。
            case "Wuling": return 6;
            default: return 0;
        }
    }

    string DecorationTag()
    {
        var item = DecorationCombo is null ? null : DecorationCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeDecoration(item is null ? null : item.Tag as string);
    }

    static int MotionProfileIndex(string value)
    {
        switch (Settings.NormalizeMotionProfile(value))
        {
            case "Industrial": return 1;
            case "Cut": return 2;
            case "Off": return 3;
            default: return 0;
        }
    }

    string MotionProfileTag()
    {
        var item = MotionProfileCombo is null ? null : MotionProfileCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeMotionProfile(item is null ? null : item.Tag as string);
    }

    static int LoopEffectIndex(string value)
    {
        switch (Settings.NormalizeLoopEffect(value, false))
        {
            case "Breath": return 1;
            case "Scanline": return 2;
            case "Pulse": return 3;
            case "Contour": return 4;
            default: return 0;
        }
    }

    static int TextEffectIndex(string value) =>
        string.Equals(Settings.NormalizeTextEffect(value), "Particle", StringComparison.Ordinal) ? 1 : 0;

    string TextEffectTag()
    {
        var item = TextEffectCombo is null ? null : TextEffectCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeTextEffect(item is null ? null : item.Tag as string);
    }

    bool ParticleTextSelected() =>
        string.Equals(TextEffectTag(), "Particle", StringComparison.OrdinalIgnoreCase);

    string LoopEffectTag()
    {
        var item = LoopEffectCombo is null ? null : LoopEffectCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeLoopEffect(item is null ? null : item.Tag as string, false);
    }

    /// <summary>只有选择“等高线”才展示五项等高线参数；否则展示纹样密度。</summary>
    void UpdateDecorationUiState()
    {
        if (DecorationDensityRow is null || ContourOptionsPanel is null) return;

        bool contour = string.Equals(DecorationTag(), "Contour", StringComparison.OrdinalIgnoreCase);
        DecorationDensityRow.Visibility = contour ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        ContourOptionsPanel.Visibility = contour ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    /// <summary>
    /// 外观 / 行为 / 数据源里所有“子设置只在父选项打开时才有意义”的显隐。
    /// 统一放在一处，避免每个事件各写一套、漏掉某个入口（LoadUi / 主题应用 / 手动切换）。
    ///
    /// 注意：这里只控制显示与可用性，不改值。隐藏项仍会被 ReadUi 读回原值，
    /// 所以关掉父选项再打开，用户之前的子设置不会丢。
    /// </summary>
    void UpdateContextUiState()
    {
        if (AcrylicCheck is null) return;

        bool acrylic = AcrylicCheck.IsChecked == true;
        if (GlassOptionsPanel is not null)
            GlassOptionsPanel.Visibility = acrylic ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        // 系统亚克力的圆角由 DWM 底板决定；此时圆角滑块灰掉，避免用户以为改了会生效。
        bool systemAcrylic = acrylic && string.Equals(GlassModeTag(), "System", StringComparison.OrdinalIgnoreCase);
        if (CornerRow is not null)
        {
            CornerRow.IsEnabled = !systemAcrylic;
            CornerRow.Opacity = systemAcrylic ? 0.55 : 1.0;
        }
        if (CornerHint is not null)
            CornerHint.Visibility = systemAcrylic ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        if (OutlineOptionsRow is not null)
            OutlineOptionsRow.Visibility = OutlineCheck is not null && OutlineCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        if (ImageOptionsRow is not null)
            ImageOptionsRow.Visibility = !string.IsNullOrWhiteSpace(ImagePathBox is null ? null : ImagePathBox.Text)
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        // 粒子聚字与启动打字动画互斥：选了粒子就把打字动画入口整段收起，
        // 不留下“勾着却不生效”的控件；切回“无”后原值和入口都回来。
        bool reduceMotionNow = ReduceMotionCheck is not null && ReduceMotionCheck.IsChecked == true;
        bool motionOffNow = string.Equals(MotionProfileTag(), "Off", StringComparison.OrdinalIgnoreCase);
        bool particleText = ParticleTextSelected() && !reduceMotionNow && !motionOffNow;
        if (IntroCheck is not null)
            IntroCheck.Visibility = particleText
                ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        if (IntroOptionsPanel is not null)
            IntroOptionsPanel.Visibility = !particleText && IntroCheck is not null && IntroCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        // 托盘关闭时“启动后最小化到托盘”无处可去，直接禁用；值保留，重新开托盘即可复用。
        if (StartMinCheck is not null)
            StartMinCheck.IsEnabled = TrayCheck is not null && TrayCheck.IsChecked == true;

        if (GpuOptionsPanel is not null)
            GpuOptionsPanel.Visibility = GpuCheck is not null && GpuCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (DrivesOptionsPanel is not null)
            DrivesOptionsPanel.Visibility = DiskCheck is not null && DiskCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (NetworkOptionsPanel is not null)
            NetworkOptionsPanel.Visibility = NetCheck is not null && NetCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (KeyboardOptionsPanel is not null)
            KeyboardOptionsPanel.Visibility = KeysCheck is not null && KeysCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (NvidiaOptionsPanel is not null)
            NvidiaOptionsPanel.Visibility = NvidiaCheck is not null && NvidiaCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        // 减少动效 / 动效档位关闭时，循环效果不会运行：灰掉而不是隐藏，
        // 让用户看得到自己之前选的效果，关掉覆盖后还能原样恢复。
        bool reduceMotion = ReduceMotionCheck is not null && ReduceMotionCheck.IsChecked == true;
        bool motionOff = string.Equals(MotionProfileTag(), "Off", StringComparison.OrdinalIgnoreCase);
        bool loopUsable = !reduceMotion && !motionOff;
        if (MotionProfileCombo is not null) MotionProfileCombo.IsEnabled = !reduceMotion;
        if (LoopEffectCombo is not null) LoopEffectCombo.IsEnabled = loopUsable;
        if (LoopDurationRow is not null) LoopDurationRow.IsEnabled = loopUsable;
        if (LoopAmplitudeRow is not null) LoopAmplitudeRow.IsEnabled = loopUsable;
        if (ContourSpeedRow is not null) ContourSpeedRow.IsEnabled = loopUsable;

        bool motionUsable = !reduceMotion && !motionOff;
        if (OverallMotionCheck is not null) OverallMotionCheck.IsEnabled = motionUsable;
        if (CardSlideCombo is not null) CardSlideCombo.IsEnabled = motionUsable;
        if (TextEffectCombo is not null) TextEffectCombo.IsEnabled = motionUsable;
        UpdateTextEffectUiState();
        UpdateEndfieldUiState();
    }

    void UpdateTextEffectUiState()
    {
        if (TextEffectHint is null) return;
        bool particle = ParticleTextSelected();
        TextEffectHint.Visibility = particle
            ? System.Windows.Visibility.Visible
            : System.Windows.Visibility.Collapsed;
        if (TextParticlePanel is not null)
        {
            TextParticlePanel.Visibility = particle
                ? System.Windows.Visibility.Visible
                : System.Windows.Visibility.Collapsed;
            TextParticlePanel.IsEnabled = TextEffectCombo is null || TextEffectCombo.IsEnabled;
        }
    }

    /// <summary>
    /// 循环时长用于 Breath / Scanline / Pulse；呼吸幅度只在 Breath 出现；
    /// Contour 是原地形变，用“变化速度”而不是时长/幅度。
    /// </summary>
    void UpdateLoopUiState()
    {
        if (LoopDurationRow is null || LoopAmplitudeRow is null || ContourSpeedRow is null) return;

        string effect = LoopEffectTag();
        bool timed = effect == "Breath" || effect == "Scanline" || effect == "Pulse";
        LoopDurationRow.Visibility = timed ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        LoopAmplitudeRow.Visibility = effect == "Breath" ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        PulseThicknessRow.Visibility = effect == "Pulse" ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        ScanlineThicknessRow.Visibility = effect == "Scanline" ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        ContourSpeedRow.Visibility = effect == "Contour" ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    static int StretchIndex(string value)
    {
        switch (Settings.NormalizeStretch(value))
        {
            case "Uniform": return 1;
            case "Fill": return 2;
            case "None": return 3;
            default: return 0;
        }
    }

    string StretchTag()
    {
        var item = StretchCombo.SelectedItem as ComboBoxItem;
        return item is null ? "UniformToFill" : Settings.NormalizeStretch(item.Tag as string);
    }

    string GlassModeTag()
    {
        var item = GlassModeCombo is null ? null : GlassModeCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeGlassMode(item is null ? null : item.Tag as string);
    }

    string GlassSourceTag()
    {
        var item = GlassSourceCombo is null ? null : GlassSourceCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeGlassSource(item is null ? null : item.Tag as string);
    }

    static int GlassSourceIndex(string value)
    {
        switch (Settings.NormalizeGlassSource(value))
        {
            case "Gpu": return 1;
            case "Cpu": return 2;
            default: return 0;
        }
    }

    // ==================== 读取 ====================

    Settings ReadUi() => ReadUiCore(_working, commitPending: true);

    /// <summary>
    /// S-11：把控件读进指定设置对象。判脏传副本且 commitPending=false，
    /// 这样“只是检查有没有改动”不会加密 API Key、也不会原地 Normalize 活配置。
    /// </summary>
    Settings ReadUiCore(Settings s, bool commitPending)
    {
        _readingUi = true;
        try
        {
            if (s is null) return null;

            // 输入框里可能还有没失焦的 API Key（直接点了「确定」）：先加密收下来，别丢。
            if (commitPending)
            {
                foreach (CardEditor editor in _editors) editor.CommitPendingEdits();
                // 整分支评审 I-1：颜色输入允许省略 #（F5F5F0），但 TextChanged 只校验/回调归一化值，
                // 不回填原文；这里必须在读取颜色字段前提交，否则保存拿到原文、被 NormalizeColorToken 丢掉。
                CommitColorFields();
            }

            ApplyCliBoxesTo(s, writeBack: ReferenceEquals(s, _working));   // 输入框可能还没失焦（直接点了「确定」）

            FontItem font = FontCombo.SelectedItem as FontItem ?? _selectedFont;
            if (font is not null && !string.IsNullOrWhiteSpace(font.Family)) s.Style.FontFamily = font.Family;
            s.Style.FontSize = Math.Round(FontSizeSlider.Value);
            s.Style.IconScale = Math.Round(IconScaleSlider.Value, 2);
            s.Style.Bold = BoldCheck.IsChecked == true;
            s.Style.Foreground = (FgBox.Text ?? "").Trim();
            s.Style.Background = (BgBox.Text ?? "").Trim();
            s.Style.BackgroundOpacity = BgOpacitySlider.Value;
            s.Style.Acrylic = AcrylicCheck.IsChecked == true;
            s.Style.GlassMode = GlassModeTag();
            s.Style.GlassSource = GlassSourceTag();
            // Schema 7：Acrylic / Glass 双套模糊字段合并为 BlurRadius / BlurFps，三种实现共用。
            s.Style.BlurRadius = (int)Math.Round(GlassBlurSlider.Value);
            s.Style.BlurFps = (int)Math.Round(GlassFpsSlider.Value);
            s.Style.TextAlignment = AlignmentTag();
            s.Style.Padding = Math.Round(PaddingSlider.Value);
            s.Style.LineHeight = Math.Round(LineHeightSlider.Value);
            s.Overlay.CornerRadius = Math.Round(CornerSlider.Value);
            s.Style.CornerStyle = (CornerStyleCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Round";
            s.Style.ProgressShape = ShapeTag(ProgressShapeCombo);
            s.Style.RingShape = ShapeTag(RingShapeCombo);
            s.Style.EdgeBar = EdgeBarCheck.IsChecked == true;
            s.Style.EdgeBarWidth = Math.Round(EdgeBarWidthSlider.Value);
            s.Style.EdgeBarColor = (EdgeBarColorBox.Text ?? "").Trim();
            s.Style.EdgeBarWipe = EdgeBarWipeCheck.IsChecked == true;
            s.Style.Progress = (ProgressColorBox.Text ?? "").Trim();
            s.Overlay.Shadow = ShadowCheck.IsChecked == true;
            s.Style.MonoReadouts = MonoReadoutsCheck.IsChecked == true;
            ReadEndfieldUi(s.Style);
            s.Style.Decoration = DecorationTag();
            s.Style.DecorationDensity = Math.Round(DecorationDensitySlider.Value, 2);
            s.Style.ContourLevels = (int)Math.Round(ContourLevelsSlider.Value);
            s.Style.ContourEvening = Math.Round(ContourEveningSlider.Value, 2);
            s.Style.ContourRelief = Math.Round(ContourReliefSlider.Value, 2);
            s.Style.ContourSmooth = (int)Math.Round(ContourSmoothSlider.Value);
            s.Style.ContourMinLoopArea = Math.Round(ContourMinLoopSlider.Value);
            s.Style.ContourSpeed = Math.Round(ContourSpeedSlider.Value, 2);
            s.Style.MotionProfile = MotionProfileTag();
            s.Style.TextEffect = TextEffectTag();
            s.Style.TextParticleSize = Math.Round(TextParticleSizeSlider.Value, 2);
            s.Style.TextParticleCount = (int)Math.Round(TextParticleCountSlider.Value);
            s.Style.TextParticleSpeed = Math.Round(TextParticleSpeedSlider.Value, 2);
            s.Style.TextParticleNearest = TextParticleNearestCheck.IsChecked == true;
            s.Style.TextParticleGeometry = TextParticleGeometryCheck.IsChecked == true;
            s.Style.LoopEffect = LoopEffectTag();
            s.Style.LoopDurationMs = (int)Math.Round(LoopDurationSlider.Value);
            s.Style.LoopAmplitude = Math.Round(LoopAmplitudeSlider.Value, 2);
            s.Style.LoopPulseThickness = (int)Math.Round(PulseThicknessSlider.Value);
            s.Style.LoopScanlineThickness = (int)Math.Round(ScanlineThicknessSlider.Value);
            s.Style.Success = (SuccessColorBox.Text ?? "").Trim();
            s.Style.Warning = (WarningColorBox.Text ?? "").Trim();

            s.Style.TextOutline = OutlineCheck.IsChecked == true;
            s.Style.OutlineColor = (OutlineColorBox.Text ?? "").Trim();
            s.Style.OutlineThickness = Math.Round(OutlineSlider.Value, 2);
            s.Style.BackgroundImage = (ImagePathBox.Text ?? "").Trim();
            s.Style.ImageOpacity = ImageOpacitySlider.Value;
            s.Style.ImageStretch = StretchTag();
            s.Style.FixedWidth = Math.Round(FixedWidthSlider.Value);

            s.Data.ShowCpu = CpuCheck.IsChecked == true;
            s.Data.ShowGpu = GpuCheck.IsChecked == true;
            s.Data.ShowMemory = MemCheck.IsChecked == true;
            s.Data.ShowDisk = DiskCheck.IsChecked == true;
            s.Data.ShowNetwork = NetCheck.IsChecked == true;
            s.Data.ShowKeyboard = KeysCheck.IsChecked == true;
            s.Data.KeyHistoryCount = Math.Max(1, ParseInt(KeyCountBox.Text, s.Data.KeyHistoryCount));
            s.Data.MaxKeyChars = Math.Max(4, ParseInt(MaxKeyCharsBox.Text, s.Data.MaxKeyChars));
            s.Data.RepeatThreshold = Math.Max(1, ParseInt(RepeatBox.Text, s.Data.RepeatThreshold));
            s.Data.ShowNvidia = NvidiaCheck.IsChecked == true;
            s.Data.GpuIndex = _devicesUnreliable
                ? _deviceGpuIndex
                : Math.Max(0, GpuCombo.SelectedIndex) - 1;

            if (NvidiaIntervalCombo.SelectedIndex >= 0 &&
                NvidiaIntervalCombo.SelectedIndex < SettingsDeviceCatalog.NvidiaOptions.Length)
                s.Data.NvidiaIntervalMs = SettingsDeviceCatalog.NvidiaOptions[NvidiaIntervalCombo.SelectedIndex];

            s.Data.NetworkAdapter = _devicesUnreliable
                ? _deviceAdapter
                : (AdapterCombo.SelectedIndex <= 0
                    ? ""
                    : (AdapterCombo.SelectedItem as string ?? ""));

            var selectedDrives = new List<string>();
            var allDrives = new List<string>();
            foreach (object child in DrivesPanel.Children)
            {
                var box = child as CheckBox;
                if (box is null) continue;
                allDrives.Add((string)box.Tag);
                if (box.IsChecked == true) selectedDrives.Add((string)box.Tag);
            }
            s.Data.DiskDrives = selectedDrives.Count == allDrives.Count ? new List<string>() : selectedDrives;

            if (RefreshCombo.SelectedIndex >= 0 && RefreshCombo.SelectedIndex < SettingsDeviceCatalog.RefreshOptions.Length)
                s.Behavior.RefreshMs = SettingsDeviceCatalog.RefreshOptions[RefreshCombo.SelectedIndex];

            s.Overlay.Topmost = DisplayModeCombo.SelectedIndex == 1;
            s.Behavior.AutoStart = AutoStartCheck.IsChecked == true;
            s.Behavior.StartMinimized = StartMinCheck.IsChecked == true;
            s.Behavior.TrayEnabled = TrayCheck.IsChecked == true;
            s.Behavior.LogLevel = LogLevelTag();
            s.Behavior.IntroEnabled = IntroCheck.IsChecked == true;
            s.Behavior.ReduceMotion = ReduceMotionCheck.IsChecked == true;
            s.Behavior.OverallMotion = OverallMotionCheck.IsChecked == true;
            s.Behavior.CardSlide = CardSlideTag();
            s.Behavior.SettingsTheme = _settingsDark ? "Dark" : "Light";
            s.Behavior.SettingsPreviewBg = _previewBg;
            s.Behavior.WelcomeText = (WelcomeBox.Text ?? "").Trim();
            if (s.Behavior.WelcomeText.Length == 0) s.Behavior.WelcomeText = "Welcome Back";
            s.Behavior.TypeSpeedMs = Math.Max(8, ParseInt(TypeSpeedBox.Text, s.Behavior.TypeSpeedMs));
            s.Behavior.CursorStyle = CursorTag();
            s.Behavior.CursorBlink = CursorBlinkCheck.IsChecked == true;

            int monitor = Math.Max(0, MonitorCombo.SelectedIndex);
            s.Overlay.Monitor = monitor;
            // G-14：下拉框选的是当前枚举序号，落盘时同时记下设备名作为持久身份。
            s.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);
            s.Overlay.X = ParseDouble(XBox.Text, s.Overlay.X);
            s.Overlay.Y = ParseDouble(YBox.Text, s.Overlay.Y);

            s.Style.CardAlign = CardAlignCombo.SelectedIndex == 1 ? "Left"
                               : CardAlignCombo.SelectedIndex == 2 ? "Right" : "Auto";

            s.Hotkeys.ToggleOverlay = (HotkeyToggleBox.Text ?? "").Trim();
            s.Hotkeys.OpenSettings = (HotkeySettingsBox.Text ?? "").Trim();
            s.Hotkeys.ToggleLock = (HotkeyLockBox.Text ?? "").Trim();


            foreach (KeyValuePair<string, TextBox> pair in _cardHotkeyBoxes)
                s.Hotkeys.SetCardAction(pair.Key, (pair.Value.Text ?? "").Trim());

            ReadColorFields(s);
            s.Normalize();
            CardModel.Normalize(s);
            return s;
        }
        finally
        {
            _readingUi = false;
        }
    }

    /// <summary>
    /// 保存前提交所有颜色行的未失焦输入（整分支评审 I-1）：8 个原位控件读 <c>.Text</c>，
    /// 15 行配色镜像由 <see cref="ReadColorFields"/> 读 <c>.Text</c>，两处都必须先归一化回填。
    /// 非法值不会写回（保持原样标红），保存后仍由模型 <c>NormalizeColorToken</c> 兜底。
    /// </summary>
    void CommitColorFields()
    {
        CardColorPicker[] originals =
        {
            ThemePreviewBgBox, FgBox, BgBox, OutlineColorBox, EdgeBarColorBox,
            SuccessColorBox, WarningColorBox, ProgressColorBox
        };
        foreach (CardColorPicker picker in originals)
            picker?.CommitPendingEdits();
        foreach (ColorField field in _colorFields)
            field.Row?.CommitPendingEdits();
    }

    // ==================== 配色方案（颜色镜像组） ====================
    // 设计取舍：绝不为「配色组」在设置树里另存一份值——那会变成两份真相，还得决定先读谁。
    // · 有原控件的颜色：镜像行只是视图。改镜像 → 写回原控件 → 原控件原有的事件链照常跑；
    //   保存时 ReadUi 只读原控件，所以不可能出现「后读的新组把原控件刚改的值覆盖掉」。
    // · 原来没有 UI 的令牌（强调 / 危险 / 弱化 / 边框 / 面板 / 滚动条）：镜像行就是唯一入口，
    //   ReadUi 从这里取值；LoadUi / 恢复默认 / 套主题时从这里回填。

    /// <summary>「配色方案」组的一行映射。</summary>
    sealed class ColorField
    {
        public CardColorPicker Row;
        /// <summary>原控件；null = 这个颜色原先没有 UI，镜像行是唯一入口。</summary>
        public CardColorPicker Source;
        /// <summary>从设置树取值（仅 Source == null 的行需要）。</summary>
        public Func<StyleSettings, string> Read;
        /// <summary>写回设置树（仅 Source == null 的行需要）。</summary>
        public Action<StyleSettings, string> Write;
    }

    readonly List<ColorField> _colorFields = new();
    /// <summary>镜像 ↔ 原控件同步时置位，防止 ValueChanged 互相回灌成环。</summary>
    bool _colorSyncing;

    /// <summary>
    /// 构建「配色方案」组。必须早于第一次 LoadUi（构造函数里调用），LoadUi 才能回填没有原控件的行。
    /// 幂等：重复调用不会给原控件挂第二份 ValueChanged。
    /// </summary>
    void BuildColorMirrors()
    {
        if (ColorsPanel is null || _colorFields.Count > 0) return;

        ColorsPanel.Children.Clear();

        // 第三参数是 allowEmpty，最后参数是颜色文本语义 —— 必须与迁移前 ValidateColorBox 的
        // 调用点一一对应：前景 / 背景 / 预览底色只收 7 位（透明度走背景不透明度），
        // 其它令牌允许留空表示「派生 / 跟随」。
        // 有原控件的行直接引用原控件本身（Task 6 评审 I-1：XAML 已直写 CardColorPicker，
        // 不再有宿主外壳，也就没有 .Picker 转发属性）。
        AddColorMirror("文字颜色", FgBox, false, "7 位 #RRGGBB", null, null, ColorTextMode.StrictRgb);
        AddColorMirror("背景色", BgBox, false, "7 位 #RRGGBB，透明度用背景不透明度", null, null, ColorTextMode.StrictRgb);
        AddColorMirror("强调色", null, false, "#RRGGBB / #AARRGGBB；选中态、主按钮与强调元素",
                       s => s.Accent, (s, v) => s.Accent = v);
        AddColorMirror("危险色", null, false, "#RRGGBB / #AARRGGBB；错误文字与危险按钮",
                       s => s.Danger, (s, v) => s.Danger = v);
        AddColorMirror("成功色", SuccessColorBox, true, "空 = 沿用强调色", null, null);
        AddColorMirror("警告色", WarningColorBox, true, "空 = 前景色 90%", null, null);
        AddColorMirror("进度条颜色", ProgressColorBox, true, "空 = 跟随强调色", null, null);
        AddColorMirror("弱化色", null, true, "空 = 前景色 45%", s => s.Muted, (s, v) => s.Muted = v);
        AddColorMirror("边框色", null, true, "空 = 前景色 10%", s => s.Border, (s, v) => s.Border = v);
        AddColorMirror("面板色", null, true, "空 = 前景色 4.5%", s => s.Panel, (s, v) => s.Panel = v);
        AddColorMirror("滚动条", null, true, "空 = 前景色 18%", s => s.Scrollbar, (s, v) => s.Scrollbar = v);
        AddColorMirror("滚动条悬停", null, true, "空 = 前景色 40%", s => s.ScrollbarHot, (s, v) => s.ScrollbarHot = v);
        AddColorMirror("描边颜色", OutlineColorBox, true, "空 = 不描边", null, null);
        AddColorMirror("边缘条颜色", EdgeBarColorBox, true, "空 = 跟随强调色", null, null);
        AddColorMirror("预览底色", ThemePreviewBgBox, false, "设置窗主题缩略图的衬底色", null, null, ColorTextMode.StrictRgb);
    }

    /// <summary>
    /// 一行映射：建行、接线、初始回填。
    /// 有原控件时，双向同步都在这里统一处理，别的文件不需要为每种颜色各写一份事件。
    ///
    /// 行宽 / 外边距沿用迁移前的镜像行（248 + 右 12 / 下 8），WrapPanel 的三列几何不变；
    /// 差别只是取色按钮从 22px 的「…」换成 CardColorPicker 自带的「选择…」，
    /// 输入框因此收窄（这是 Task 6 接受的可视代价）。
    /// </summary>
    void AddColorMirror(string label, CardColorPicker source, bool allowEmpty, string hint,
                        Func<StyleSettings, string> read, Action<StyleSettings, string> write,
                        ColorTextMode mode = ColorTextMode.Flexible)
    {
        if (ColorsPanel is null) return;

        var row = new CardColorPicker(label, "")
        {
            Margin = new Thickness(0, 0, 12, 8),
            AllowEmpty = allowEmpty,
            Hint = hint,
            Mode = mode,
            Layout = ColorFieldLayout.Fixed248,
            Dark = _settingsDark,
        };
        _colorFields.Add(new ColorField { Row = row, Source = source, Read = read, Write = write });
        ColorsPanel.Children.Add(row);

        row.ValueChanged += value =>
        {
            if (_colorSyncing) return;

            if (source is null)
            {
                // 原来没有 UI 的令牌：即时写进工作副本，主题缩略图才跟手（ReadUi 会再统一收一次，幂等）。
                // ValueChanged 只给归一化后的合法值；空串在这里也合法（AllowEmpty），由 s.Normalize() 兜底。
                if (write is not null && _working is not null && _working.Style is not null)
                    write(_working.Style, value);

                // 再补上原控件那条事件链：标脏、刷新预览、主题名失效。
                // LoadUi 回填时 _suppress 为真，UiChanged 会自己早退，不会误标脏。
                UiChanged();
                return;
            }

            // 镜像 → 原控件：写的是归一化后的合法值。CardColorPicker 的程序化赋值不会触发
            // 自己的 ValueChanged，所以这里显式补上原控件原先由 TextChanged 承担的那一步
            // （普通颜色标脏 / 刷新预览；预览底色写设置树 + 防抖重刷设置页资源）。
            // _colorSyncing 只是防御性保险，和迁移前 TextChanged 的做法一致。
            _colorSyncing = true;
            try { source.Value = value; }
            finally { _colorSyncing = false; }

            if (ReferenceEquals(source, ThemePreviewBgBox))
                ThemePreviewBgChanged(value);
            else
                UiChanged();
        };

        if (source is null) return;

        // 原控件 → 镜像：只跟用户操作，程序化回填统一走 LoadColorFields（见下）。
        source.ValueChanged += value =>
        {
            if (_colorSyncing) return;
            _colorSyncing = true;
            try { row.Value = value; }
            finally { _colorSyncing = false; }
        };
        row.Value = source.Value;
    }

    /// <summary>
    /// 配色回填：有原控件的行读原控件，没有的从设置树取值。
    ///
    /// 迁移前有原控件的行靠 TextBox.TextChanged 在 LoadUi 赋值时自动同步；CardColorPicker 的
    /// 程序化 <see cref="CardColorPicker.Value"/> 不会触发 ValueChanged，所以 LoadUi / 套主题 /
    /// 还原默认结束时必须显式走一遍这里，否则镜像会停在旧值。
    /// 回填前顺带同步取色器皮肤（明暗 / 字体），两者都只在这几个入口刷新，合成一次遍历。
    /// </summary>
    void LoadColorFields()
    {
        if (_working is null || _working.Style is null) return;

        SyncColorPickerSkin();

        bool old = _colorSyncing;
        _colorSyncing = true;
        try
        {
            foreach (ColorField field in _colorFields)
            {
                string value = field.Source is not null
                    ? field.Source.Value
                    : field.Read is null ? "" : field.Read(_working.Style);
                field.Row.Value = value ?? "";
            }
        }
        finally
        {
            _colorSyncing = old;
        }
    }

    /// <summary>
    /// ReadUi 末尾（Normalize 之前）的配色回收：只有原来没有 UI 的行需要写回，
    /// 有原控件的颜色仍以原控件为准（镜像改值时会立即写进原控件，不会产生第二份值）。
    /// 写完后统一走 s.Normalize()，空串 / 非法值由 NormalizeColorToken 兜底。
    /// </summary>
    void ReadColorFields(Settings s)
    {
        if (s is null || s.Style is null) return;

        foreach (ColorField field in _colorFields)
        {
            if (field.Source is not null || field.Write is null) continue;
            field.Write(s.Style, (field.Row.Text ?? "").Trim());
        }
    }

    /// <summary>
    /// 颜色行取色器的皮肤：明暗 + 取色器窗口用的 <c>StyleSettings</c>（字体 / 危险色）。
    /// 取色器只在点击那一刻读这两项（<see cref="CardColorPicker.PickerButton"/> → HudColorPicker.Pick），
    /// 所以只在明暗 / 外观 / 回填的切换点统一同步一次，不挂到每行自己的 Loaded 上。
    /// 8 个原位置的颜色行与 15 行镜像都在这里收口，避免两处各写一份。
    /// Fixed248 布局下 ApplyStyle 只保存 StyleSettings、不改宿主控件视觉（见 CardColorPicker.ApplyStyle），
    /// 因此同步取色器字体不会扰动设置页的宿主样式。
    /// </summary>
    void SyncColorPickerSkin()
    {
        StyleSettings style = _working?.Style;
        ApplyColorPickerSkin(ThemePreviewBgBox, style);
        ApplyColorPickerSkin(FgBox, style);
        ApplyColorPickerSkin(BgBox, style);
        ApplyColorPickerSkin(OutlineColorBox, style);
        ApplyColorPickerSkin(EdgeBarColorBox, style);
        ApplyColorPickerSkin(SuccessColorBox, style);
        ApplyColorPickerSkin(WarningColorBox, style);
        ApplyColorPickerSkin(ProgressColorBox, style);
        foreach (ColorField field in _colorFields) ApplyColorPickerSkin(field.Row, style);
    }

    /// <summary>单行取色器皮肤；style 为空时只切明暗（窗口构造早期还没有设置副本）。</summary>
    void ApplyColorPickerSkin(CardColorPicker picker, StyleSettings style)
    {
        if (picker is null) return;
        picker.Dark = _settingsDark;
        if (style is not null) picker.ApplyStyle(style, 8);
    }
}
