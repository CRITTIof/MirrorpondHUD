using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「外观」页的主题区：主题列表、套用、导入 / 导出、还原默认、缩略预览与色板取色。
/// 线程模型（P2-7）：导入时文件读取 + JSON 解析在后台线程完成（TryImport 内有 1 MB 硬上限），
/// 回到 UI 线程后先校验设置副本没被换过，再套用；过期结果只提示不写界面。主题预览走
/// OverlaySurface 离屏渲染，失败只记 Warn，不挡设置窗。
/// </summary>
public partial class SettingsWindow
{
    readonly List<ThemePreset> _themes = new();
    bool _applyingTheme;
    bool _importingTheme;
    bool _applyingAppearance;
    bool _applyingSettingsAppearance;
    readonly List<AppearancePack> _appearances = new();
    readonly List<SettingsAppearancePack> _settingsAppearances = new();

    // ==================== 主题预览的复用缓存（批次 B / P1-02） ====================
    // 过去每次预览都 new OverlaySurface（阴影开启时还带一个 DropShadowEffect）+ 2×
    // RenderTargetBitmap，一份一次性的几十毫秒。这里改成：
    // · 一个离屏 surface 在整个窗口生命周期内复用（尺寸由 Apply/Measure 决定，可重复套用）；
    // · 两张同尺寸位图交替用（前缓冲显示、后缓冲渲染）。为什么不是一张：RenderTargetBitmap
    //   不是变更通知源，同一实例重新 Render 后 Image 不会重绘，必须换一次引用才会换图；
    //   两张同尺寸位图 = 零分配 + 每次换图必然重绘 + 渲染完成后再换图，不会看到半成品。
    // · 主题签名（Style 全字段 + 圆角/阴影 + 尺寸 + DPI）没变就直接跳过，重复渲染同一主题
    //   不再新建 surface / 位图。

    /// <summary>离屏预览 surface（含阴影 Effect）；隐藏窗口时随 <see cref="ReleaseThemePreviewCache"/> 释放。</summary>
    OverlaySurface _previewSurface;
    RenderTargetBitmap _previewBitmapA;
    RenderTargetBitmap _previewBitmapB;
    /// <summary>后缓冲：本次渲染的目标；渲染完成后再换到 <see cref="ThemePreviewImage"/>。</summary>
    RenderTargetBitmap _previewBackBuffer;
    int _previewPixelWidth;
    int _previewPixelHeight;
    double _previewDpi;
    /// <summary>上一次真正渲染过的主题签名；相同就跳过整次渲染。</summary>
    string _previewSignature;
    /// <summary>surface / 位图的新建次数：只用于日志里的计数证据（累积，不随释放归零）。</summary>
    int _previewSurfaceBuilds;
    int _previewBitmapBuilds;
    /// <summary>预览底色输入防抖（P1-03：每敲一个字符都重写全局资源会逐字符整窗重排）。</summary>
    DispatcherTimer _previewBgTimer;

    // ==================== 主题 ====================

    void BuildThemeList()
    {
        _themes.Clear();
        _themes.AddRange(ThemeCatalog.Load());

        ThemeCombo.Items.Clear();
        ThemeCombo.Items.Add("自定义（当前外观）");
        foreach (ThemePreset preset in _themes) ThemeCombo.Items.Add(preset.Name);
        if (ThemeCombo.SelectedIndex < 0) ThemeCombo.SelectedIndex = 0;

        _appearances.Clear();
        _appearances.AddRange(AppearanceCatalog.Load());
        AppearanceCombo.Items.Clear();
        AppearanceCombo.Items.Add("自定义（当前外观）");
        foreach (AppearancePack pack in _appearances) AppearanceCombo.Items.Add(pack.Name);
        if (AppearanceCombo.SelectedIndex < 0) AppearanceCombo.SelectedIndex = 0;

        _settingsAppearances.Clear();
        _settingsAppearances.AddRange(SettingsAppearanceCatalog.Load());
        SettingsAppearanceCombo.Items.Clear();
        foreach (SettingsAppearancePack pack in _settingsAppearances)
            SettingsAppearanceCombo.Items.Add(pack.Name);
        _applyingSettingsAppearance = true;
        try
        {
            SettingsAppearanceCombo.SelectedIndex = SettingsAppearanceIndexOf(
                _settingsAppearancePack is null ? "endfield" : _settingsAppearancePack.Id);
        }
        finally { _applyingSettingsAppearance = false; }
    }

    int SettingsAppearanceIndexOf(string id)
    {
        for (int i = 0; i < _settingsAppearances.Count; i++)
            if (string.Equals(_settingsAppearances[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
        return 0;
    }

    void SettingsAppearanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || _applyingSettingsAppearance || _working is null) return;
        int index = SettingsAppearanceCombo.SelectedIndex;
        if (index < 0 || index >= _settingsAppearances.Count) return;

        SettingsAppearancePack pack = _settingsAppearances[index];
        _settingsAppearancePack = pack;
        _working.Behavior.SettingsAppearanceId = pack.Id;
        ApplySettingsAppearance();
        MarkDirty();
        StatusText.Text = $"设置页外观已切换为「{pack.Name}」，点“保存并应用”生效";
    }

    int AppearanceIndexOf(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return 0;
        for (int i = 0; i < _appearances.Count; i++)
            if (string.Equals(_appearances[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    void AppearanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || _applyingAppearance || _working is null) return;

        int index = AppearanceCombo.SelectedIndex;
        if (index <= 0)
        {
            // 手动改回“自定义”：解除外观包身份，但保留当前令牌，不覆盖用户微调。
            if (!string.IsNullOrEmpty(_working.Style.AppearanceId))
            {
                _working.Style.AppearanceId = "";
                MarkDirty();
            }
            return;
        }
        if (index - 1 >= _appearances.Count) return;

        AppearancePack pack = _appearances[index - 1];
        if (!TryClone(_working, out var next, out var cloneError))
        {
            ThemeStatusText.Text = $"套用外观包失败：{cloneError}";
            return;
        }

        if (!AppearanceRuntime.TryApply(next, pack, out var applyError))
        {
            ThemeStatusText.Text = $"套用外观包失败：{applyError}";
            return;
        }

        next.Normalize();
        CardModel.Normalize(next);
        _applyingAppearance = true;
        try
        {
            ApplyAppearanceDelta(next);
            ThemeStatusText.Text = $"已套用外观包「{pack.Name}」，点“保存并应用”生效";
            MarkDirty();
        }
        finally
        {
            _applyingAppearance = false;
        }
    }

    int ThemeIndexOf(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        for (int i = 0; i < _themes.Count; i++)
            if (string.Equals(_themes[i].Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(_themes[i].Id, name, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    /// <summary>手动改外观后主题名失效（显示「自定义」），避免显示成某个主题却已经不一致。</summary>
    void ClearThemeName()
    {
        // ReadUi 会调 ApplyCliBoxes → UiChanged；保存不是“用户手动改外观”，
        // 这里清掉 ThemeName 会让刚套用的主题在每次保存时丢失（L-1）。
        if (_readingUi || _applyingTheme || _applyingAppearance) return;
        if (_working is null) return;

        // 手动改任一外观字段 = 不再是某个外观包；组合框同步回“自定义”，
        // 否则会显示“终末地·墨”但令牌已经被用户改过，身份与视觉不一致。
        if (!string.IsNullOrEmpty(_working.Style.AppearanceId))
        {
            _working.Style.AppearanceId = "";
            if (AppearanceCombo is not null && AppearanceCombo.SelectedIndex != 0)
            {
                _applyingAppearance = true;
                try { AppearanceCombo.SelectedIndex = 0; }
                finally { _applyingAppearance = false; }
            }
        }
        if (string.IsNullOrEmpty(_working.Style.ThemeName)) return;

        _working.Style.ThemeName = "";
        ThemeNameText.Text = "自定义";
        if (ThemeCombo.SelectedIndex != 0) ThemeCombo.SelectedIndex = 0;
    }

    void ThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || _applyingTheme || _working is null) return;

        int index = ThemeCombo.SelectedIndex;
        if (index <= 0 || index - 1 >= _themes.Count) return;

        ThemePreset preset = _themes[index - 1];
        ApplyThemeDocument(preset.Document, preset.Name);
    }

    void ApplyThemeDocument(ThemeDocument document, string name)
    {
        if (document is null || _working is null) return;

        _applyingTheme = true;
        try
        {
            if (!TryClone(_working, out var next, out var error))
            {
                ThemeStatusText.Text = $"套用主题失败：{error}";
                return;
            }

            document.ApplyTo(next);
            next.Style.ThemeName = name ?? "";
            next.Style.AppearanceId = "";
            next.Normalize();
            CardModel.Normalize(next);
            ApplyAppearanceDelta(next);
            ThemeStatusText.Text = $"已套用「{(string.IsNullOrEmpty(name) ? next.Style.ThemeName : name)}」，点“保存并应用”生效";
            MarkDirty();
        }
        finally
        {
            _applyingTheme = false;
        }
    }

    async void ImportThemeClick(object sender, RoutedEventArgs e)
    {
        if (_working is null || _importingTheme) return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入主题",
            Filter = "主题文件 (*.mptheme;*.json)|*.mptheme;*.json|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;

        // P2-7：文件读取 + JSON 解析放到后台线程（TryImport 内部还有 1 MB 硬上限，不会读无限流），
        // 慢盘 / 命名管道不再卡住 UI 线程；await 之后回到 UI 线程再套用。
        Settings source = _working;
        string path = dialog.FileName;

        if (!TryClone(source, out var snapshot, out var cloneError))
        {
            ThemeStatusText.Text = $"导入失败：复制当前设置失败：{cloneError}";
            return;
        }

        _importingTheme = true;
        ThemeStatusText.Text = "正在导入主题…";
        try
        {
            ThemeImportOutcome outcome = await Task.Run(() =>
            {
                bool ok = ThemeFile.TryImport(path, snapshot, out var imported, out var importError);
                return new ThemeImportOutcome { Ok = ok, Applied = imported, Error = importError };
            });

            if (!outcome.Ok)
            {
                ThemeStatusText.Text = $"导入失败：{outcome.Error}";
                return;
            }

            // 后台读取期间窗口可能被重新加载/关闭，过期结果不要再写回界面。
            if (!ReferenceEquals(_working, source) || _loadFailed)
            {
                ThemeStatusText.Text = "导入已取消：设置已变化，请重新导入";
                return;
            }

            Settings applied = outcome.Applied;
            applied.Style.ThemeName = Path.GetFileNameWithoutExtension(path);

            _applyingTheme = true;
            try
            {
                CardModel.Normalize(applied);
                ApplyAppearanceDelta(applied);
                ThemeStatusText.Text = $"已导入「{applied.Style.ThemeName}」，点“保存并应用”生效";
            }
            finally
            {
                _applyingTheme = false;
            }
        }
        catch (Exception ex)
        {
            ThemeStatusText.Text = $"导入失败：{ex.Message}";
            Log.Error("导入主题异常", ex);
        }
        finally
        {
            _importingTheme = false;
        }
    }

    void ExportThemeClick(object sender, RoutedEventArgs e)
    {
        if (_working is null) return;

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出当前外观",
            Filter = "主题文件 (*.mptheme)|*.mptheme",
            DefaultExt = ".mptheme",
            FileName = string.IsNullOrWhiteSpace(_working.Style.ThemeName)
                ? "mirrorpond" : _working.Style.ThemeName
        };
        if (dialog.ShowDialog(this) != true) return;

        Settings current;
        try
        {
            current = ReadUi();   // 把还没失焦的输入收进来
        }
        catch (Exception ex)
        {
            ThemeStatusText.Text = $"导出失败：{ex.Message}";
            return;
        }

        if (!ThemeFile.TryExport(current, dialog.FileName, out var error))
        {
            ThemeStatusText.Text = $"导出失败：{error}";
            return;
        }

        ThemeStatusText.Text = $"已导出到 {dialog.FileName}";
    }

    void ResetThemeClick(object sender, RoutedEventArgs e)
    {
        if (_working is null) return;

        _applyingTheme = true;
        try
        {
            if (!TryClone(_working, out var next, out var error))
            {
                ThemeStatusText.Text = $"还原失败：{error}";
                return;
            }

            var defaults = new Settings();
            next.Style = defaults.Style;
            next.Overlay.CornerRadius = defaults.Overlay.CornerRadius;
            next.Overlay.Shadow = defaults.Overlay.Shadow;
            next.Cli = defaults.Cli;
            next.Normalize();
            CardModel.Normalize(next);
            ApplyAppearanceDelta(next);
            ThemeStatusText.Text = "已还原默认外观，点“保存并应用”生效";
        }
        finally
        {
            _applyingTheme = false;
        }
    }

    // ==================== 外观增量应用（批次 B / P0-02） ====================

    /// <summary>
    /// 换主题 / 换外观包 / 导入主题 / 还原默认外观的唯一入口：只做**外观增量应用**。
    ///
    /// 过去这四条路径全部走 <see cref="LoadUi"/>，而 LoadUi 的重活都在外观之外：
    /// 设备枚举（断网盘实测 0–8 秒）、<c>GetGpuCount</c> 的 PdhQuery、9 个 CardEditor 重建、
    /// 卡片热键面板重建、清脏标记与整树 JSON 快照。换肤真正需要的只有
    /// 「外观页那几十个控件 + 设置页资源 + 预览图」。
    ///
    /// 边界（为什么只搬这些字段）：
    /// · Cards / Data / Hotkeys / 位置 / 毛玻璃 / 行为页字段都不动 —— 主题文档与外观包
    ///   只写 Style / Overlay.CornerRadius / Overlay.Shadow / Cli / 设置页外观三元组；
    /// · 绝不整树替换 _working：卡片编辑器持有的是 Cards 里的 CardSettings 实例，
    ///   换树会让「内容」页上还没提交的编辑凭空消失；
    /// · 不清脏标记、不重拍快照 —— 换肤是用户编辑，脏标记由调用方 MarkDirty。
    /// </summary>
    void ApplyAppearanceDelta(Settings next)
    {
        if (_working is null || next?.Style is null) return;

        long started = Stopwatch.GetTimestamp();
        int surfaceBuildsBefore = _previewSurfaceBuilds;

        _working.Style = next.Style;
        if (next.Cli is not null) _working.Cli = next.Cli;
        _working.Overlay ??= new OverlaySettings();
        if (next.Overlay is not null)
        {
            _working.Overlay.CornerRadius = next.Overlay.CornerRadius;
            _working.Overlay.Shadow = next.Overlay.Shadow;
        }
        if (next.Behavior is not null && _working.Behavior is not null)
        {
            // 外观包可以顺带换设置页外观（AppearanceRuntime 会写 SettingsAppearanceId）；
            // 明暗与预览底色由主题/设置页自身决定，一起对齐，避免界面与树不一致。
            _working.Behavior.SettingsAppearanceId = next.Behavior.SettingsAppearanceId;
            _working.Behavior.SettingsTheme = next.Behavior.SettingsTheme;
            _working.Behavior.SettingsPreviewBg = next.Behavior.SettingsPreviewBg;
        }

        // 设置页资源（明暗 / 外观包 / 预览底色）：内部按三元组去重，没有变化就什么都不写。
        UpdateSettingsTheme(_working);

        _suppress = true;
        try
        {
            PushAppearanceControls();
        }
        finally
        {
            _suppress = false;
        }

        UpdateSwatches();
        UpdateDecorationUiState();
        UpdateLoopUiState();
        UpdateContextUiState();
        // 圆角令牌可能变了：边框裁切与卡片编辑器标题圆角同源，一起重算（几何已复用，不重建）。
        UpdateFrameClip();
        foreach (CardEditor editor in _editors) editor.RefreshHeaderCorner();
        // 编辑器配色按「设置页外观」派生，签名没变时这里直接返回，不会重建卡片列表。
        RefreshEditorThemes();
        RenderThemePreview();

        long elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000 / Stopwatch.Frequency;
        Log.Info($"外观增量应用完成：{elapsedMs} ms（未重载设备 / 卡片列表 / 热键面板；"
                 + $"预览 surface 新建 {_previewSurfaceBuilds - surfaceBuildsBefore} 次）");
    }

    /// <summary>
    /// 把外观页控件按设置树重刷一遍。
    ///
    /// 顺序照抄 <see cref="LoadUi"/> 的外观段（下拉框先选、数字框随后、颜色框最后校验），
    /// 差别只有一处：这里不碰设备下拉、卡片列表、卡片热键面板与位置输入框。
    /// 全程在 <c>_suppress</c> 内，控件的 TextChanged / ValueChanged 不会再触发 UiChanged。
    /// </summary>
    void PushAppearanceControls()
    {
        StyleSettings style = _working.Style;
        OverlaySettings overlay = _working.Overlay ?? new OverlaySettings();
        BehaviorSettings behavior = _working.Behavior ?? new BehaviorSettings();

        bool wasApplyingTheme = _applyingTheme;
        _applyingTheme = true;
        try
        {
            ThemeCombo.SelectedIndex = ThemeIndexOf(style.ThemeName);
            ThemeNameText.Text = string.IsNullOrWhiteSpace(style.ThemeName) ? "自定义" : style.ThemeName;
        }
        finally
        {
            _applyingTheme = wasApplyingTheme;
        }

        bool wasApplyingSettingsAppearance = _applyingSettingsAppearance;
        _applyingSettingsAppearance = true;
        try
        {
            SettingsAppearanceCombo.SelectedIndex = SettingsAppearanceIndexOf(behavior.SettingsAppearanceId);
        }
        finally
        {
            _applyingSettingsAppearance = wasApplyingSettingsAppearance;
        }

        bool wasApplyingAppearance = _applyingAppearance;
        _applyingAppearance = true;
        try
        {
            int appearanceIndex = AppearanceIndexOf(style.AppearanceId);
            AppearanceCombo.SelectedIndex = appearanceIndex;
            // 离屏截图/首次布局时只改 SelectedIndex 偶尔不会刷新选中项文字；
            // 显式选回同一个 item，保证界面与持久化 id 一致。
            if (appearanceIndex >= 0 && appearanceIndex < AppearanceCombo.Items.Count)
                AppearanceCombo.SelectedItem = AppearanceCombo.Items[appearanceIndex];
        }
        finally
        {
            _applyingAppearance = wasApplyingAppearance;
        }

        ThemePreviewBgBox.Text = behavior.SettingsPreviewBg;

        // 主题可以换字体族：只换选中项 + 视图筛选，不重建字体表（进程级缓存，S-18）。
        LoadFontsIntoUi(style.FontFamily);

        // 毛玻璃有三条实现：accent 底板（系统）/ 桌面取样（DesktopFeed）/ 兼容取样（Compat）。
        string align = Settings.NormalizeCardAlign(style.CardAlign);
        CardAlignCombo.SelectedIndex = align == "Left" ? 1 : align == "Right" ? 2 : 0;

        string glassMode = Settings.NormalizeGlassMode(style.GlassMode);
        GlassModeCombo.SelectedIndex = glassMode == "Compat" ? 2 : glassMode == "DesktopFeed" ? 1 : 0;
        GlassSourceCombo.SelectedIndex = GlassSourceIndex(style.GlassSource);
        AcrylicCheck.IsChecked = style.Acrylic;
        GlassBlurSlider.Value = style.BlurRadius;
        GlassFpsSlider.Value = style.BlurFps;
        UpdateGlassUiState();

        CliSettings cli = _working.Cli ?? new CliSettings();
        CliWidthBox.Text = cli.MaxWidth.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        CliHeightBox.Text = cli.MaxHeight.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        CliEntryBox.Text = cli.EntryMaxHeight.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        CliEntriesBox.Text = cli.MaxEntries.ToString(System.Globalization.CultureInfo.InvariantCulture);

        FontSizeSlider.Value = style.FontSize;
        IconScaleSlider.Value = style.IconScale;
        BoldCheck.IsChecked = style.Bold;
        FgBox.Text = style.Foreground;
        BgBox.Text = style.Background;
        BgOpacitySlider.Value = style.BackgroundOpacity;
        AlignCombo.SelectedIndex = AlignmentIndex(style.TextAlignment);
        PaddingSlider.Value = style.Padding;
        LineHeightSlider.Value = style.LineHeight;
        CornerSlider.Value = overlay.CornerRadius;
        CornerStyleCombo.SelectedIndex = string.Equals(style.CornerStyle, "Cut", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        ProgressShapeCombo.SelectedIndex = ShapeIndex(style.ProgressShape);
        RingShapeCombo.SelectedIndex = ShapeIndex(style.RingShape);
        EdgeBarCheck.IsChecked = style.EdgeBar;
        EdgeBarWidthSlider.Value = style.EdgeBarWidth;
        EdgeBarWidthValue.Text = style.EdgeBarWidth.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        EdgeBarColorBox.Text = style.EdgeBarColor ?? "";
        EdgeBarWipeCheck.IsChecked = style.EdgeBarWipe;
        EdgeBarWipeCheck.IsEnabled = style.EdgeBar;
        ProgressColorBox.Text = style.Progress ?? "";
        ShadowCheck.IsChecked = overlay.Shadow;
        MonoReadoutsCheck.IsChecked = style.MonoReadouts;
        LoadEndfieldUi(style);
        DecorationCombo.SelectedIndex = DecorationIndex(style.Decoration);
        DecorationDensitySlider.Value = style.DecorationDensity;
        ContourLevelsSlider.Value = style.ContourLevels;
        ContourEveningSlider.Value = style.ContourEvening;
        ContourReliefSlider.Value = style.ContourRelief;
        ContourSmoothSlider.Value = style.ContourSmooth;
        ContourMinLoopSlider.Value = style.ContourMinLoopArea;
        MotionProfileCombo.SelectedIndex = MotionProfileIndex(style.MotionProfile);
        TextEffectCombo.SelectedIndex = TextEffectIndex(style.TextEffect);
        TextParticleSizeSlider.Value = style.TextParticleSize;
        TextParticleCountSlider.Value = style.TextParticleCount;
        TextParticleSpeedSlider.Value = style.TextParticleSpeed;
        TextParticleNearestCheck.IsChecked = style.TextParticleNearest;
        TextParticleGeometryCheck.IsChecked = style.TextParticleGeometry;
        LoopEffectCombo.SelectedIndex = LoopEffectIndex(style.LoopEffect);
        ContourSpeedSlider.Value = style.ContourSpeed;
        LoopDurationSlider.Value = style.LoopDurationMs;
        LoopAmplitudeSlider.Value = style.LoopAmplitude;
        PulseThicknessSlider.Value = style.LoopPulseThickness;
        ScanlineThicknessSlider.Value = style.LoopScanlineThickness;
        SuccessColorBox.Text = style.Success ?? "";
        WarningColorBox.Text = style.Warning ?? "";

        OutlineCheck.IsChecked = style.TextOutline;
        OutlineColorBox.Text = style.OutlineColor;
        OutlineSlider.Value = style.OutlineThickness;
        ImagePathBox.Text = style.BackgroundImage ?? "";
        ImageOpacitySlider.Value = style.ImageOpacity;
        StretchCombo.SelectedIndex = StretchIndex(style.ImageStretch);
        FixedWidthSlider.Value = style.FixedWidth;

        ValidateColorBox(FgBox, false);
        ValidateColorBox(BgBox, false);
        ValidateColorBox(ThemePreviewBgBox, false);
        ValidateColorBox(OutlineColorBox, true);
        ValidateColorBox(SuccessColorBox, true);
        ValidateColorBox(WarningColorBox, true);
        ValidateColorBox(ProgressColorBox, true);
        LoadColorFields();
    }

    // ==================== 预览 ====================

    /// <summary>把外观控件的当前值抄进 _working，预览才能跟手（不触发卡片校验 / 加密等副作用）。</summary>
    void SyncPreviewStyle()
    {
        if (_working is null) return;

        StyleSettings style = _working.Style;
        FontItem font = FontCombo.SelectedItem as FontItem ?? _selectedFont;
        if (font is not null && !string.IsNullOrWhiteSpace(font.Family)) style.FontFamily = font.Family;

        style.FontSize = Math.Round(FontSizeSlider.Value);
        style.IconScale = Math.Round(IconScaleSlider.Value, 2);
        style.Bold = BoldCheck.IsChecked == true;
        style.Foreground = (FgBox.Text ?? "").Trim();
        style.Background = (BgBox.Text ?? "").Trim();
        style.BackgroundOpacity = BgOpacitySlider.Value;
        style.TextAlignment = AlignmentTag();
        style.Padding = Math.Round(PaddingSlider.Value);
        style.LineHeight = Math.Round(LineHeightSlider.Value);
        style.TextOutline = OutlineCheck.IsChecked == true;
        style.OutlineColor = (OutlineColorBox.Text ?? "").Trim();
        style.OutlineThickness = Math.Round(OutlineSlider.Value, 2);

        _working.Overlay.CornerRadius = Math.Round(CornerSlider.Value);
        _working.Overlay.Shadow = ShadowCheck.IsChecked == true;
    }

    /// <summary>
    /// S-10：主题预览防抖。拖动滑块会连续触发 UiChanged，过去每一次都整块离屏渲染
    /// （OverlaySurface + 2× RenderTargetBitmap），保存/关闭读回控件时也会白渲染一次。
    /// 这里合并到一次 Background 优先级的渲染；读取控件期间（_readingUi）直接跳过。
    /// </summary>
    void RequestThemePreview()
    {
        if (_suppress || _readingUi || _working is null) return;

        if (_previewTimer is null)
        {
            _previewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(160)
            };
            _previewTimer.Tick += (s, e) =>
            {
                _previewTimer.Stop();
                RenderThemePreview();
            };
        }

        _previewTimer.Stop();
        _previewTimer.Start();
    }

    /// <summary>预览卡片的示例文本；同一窗口内不变，抽成常量避免每次渲染重新拼字符串。</summary>
    const string PreviewText = "12:34  CPU 12.4%\nRAM 8.2G / 31.9G\n↓ 1.8 MB/s   ↑ 96 KB/s";

    /// <summary>预览宽度（DIP）；高度由内容量决定。</summary>
    const double PreviewWidth = 280;

    /// <summary>预览位图像素倍率：2 倍屏下也清晰，又不至于把缩略图做成几 MB。</summary>
    const double PreviewScale = 2;

    /// <summary>
    /// 用 OverlaySurface 离屏渲染一张缩略卡：颜色、字体、圆角、投影、内边距都跟着主题走。
    ///
    /// 批次 B（P1-02）改成可复用：surface / 位图只在第一次（或尺寸、DPI 变化时）创建，
    /// 主题签名没变时整次渲染直接跳过。渲染完成后再换 <see cref="ThemePreviewImage"/> 的图源，
    /// 不会看到画了一半的中间态。
    /// </summary>
    void RenderThemePreview()
    {
        if (ThemePreviewImage is null || _working is null) return;

        long perfPreview = SettingsPerf.Begin(SettingsPerf.Stages.Preview);
        long started = Stopwatch.GetTimestamp();
        try
        {
            // 先把控件里的即时值抄进 _working：签名与渲染必须基于同一份数据。
            SyncPreviewStyle();

            string signature = ThemePreviewSignature();
            if (_previewSurface is not null && string.Equals(signature, _previewSignature, StringComparison.Ordinal))
            {
                Log.Debug($"主题预览：主题未变，跳过渲染（surface 共新建 {_previewSurfaceBuilds} 次）");
                return;
            }

            if (_previewSurface is null)
            {
                _previewSurface = new OverlaySurface();
                _previewSurfaceBuilds++;
            }

            _previewSurface.Apply(_working, PreviewText);
            _previewSurface.Width = PreviewWidth;
            _previewSurface.Measure(new Size(PreviewWidth, double.PositiveInfinity));
            double height = Math.Max(60, _previewSurface.DesiredSize.Height);
            _previewSurface.Arrange(new Rect(0, 0, PreviewWidth, height));
            _previewSurface.UpdateLayout();

            double pixelDpi = 96 * PreviewScale;
            int pixelWidth = (int)Math.Ceiling(PreviewWidth * PreviewScale);
            int pixelHeight = (int)Math.Ceiling(height * PreviewScale);
            RenderTargetBitmap target = EnsurePreviewBitmaps(pixelWidth, pixelHeight, pixelDpi);

            // 高度变化时上一帧的残留必须清掉，否则会在底部留一条旧卡片。
            target.Clear();
            target.Render(_previewSurface);
            ThemePreviewImage.Source = target;
            _previewBackBuffer = ReferenceEquals(target, _previewBitmapA) ? _previewBitmapB : _previewBitmapA;
            _previewSignature = signature;

            long elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000 / Stopwatch.Frequency;
            Log.Debug($"主题预览渲染完成：{elapsedMs} ms，尺寸 {pixelWidth}×{pixelHeight}，"
                      + $"surface 新建 {_previewSurfaceBuilds} 次 / 位图新建 {_previewBitmapBuilds} 次");
        }
        catch (Exception ex)
        {
            Log.Warn($"主题预览渲染失败: {ex.Message}");
        }
        finally
        {
            SettingsPerf.End(SettingsPerf.Stages.Preview, perfPreview);
            // 预览是静态图：渲染完立即停掉 surface 上的循环动画/定时器（B-02）。
            _previewSurface?.StopPreviewAnimations();
        }
    }

    /// <summary>
    /// 主题签名：只序列化 Style 子树（单个对象）+ 影响缩略图的圆角/阴影 + 位图尺寸与 DPI。
    ///
    /// 不拿整棵设置树做签名（P2-04 点名的正是整树 Json.Serialize）：Style 有几十个字段，
    /// 成本是亚毫秒级，而且不会漏字段——漏一个字段的后果是「改了设置，缩略图还是旧的」。
    /// </summary>
    string ThemePreviewSignature()
    {
        string style = Json.Serialize(_working?.Style ?? new StyleSettings());
        OverlaySettings overlay = _working?.Overlay ?? new OverlaySettings();
        return string.Join('|',
            style,
            overlay.CornerRadius.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            overlay.Shadow ? "1" : "0",
            _previewPixelWidth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _previewPixelHeight.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _previewDpi.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 准备后缓冲位图：尺寸 + DPI 都没变时复用同一对位图（零分配），否则重建一对。
    /// 返回调用方应当渲染进去的那一张（后缓冲）。
    /// </summary>
    RenderTargetBitmap EnsurePreviewBitmaps(int pixelWidth, int pixelHeight, double pixelDpi)
    {
        if (_previewBitmapA is not null && _previewBitmapB is not null
            && _previewPixelWidth == pixelWidth && _previewPixelHeight == pixelHeight
            && Math.Abs(_previewDpi - pixelDpi) < 0.01)
        {
            return _previewBackBuffer;
        }

        _previewPixelWidth = pixelWidth;
        _previewPixelHeight = pixelHeight;
        _previewDpi = pixelDpi;
        _previewBitmapA = new RenderTargetBitmap(pixelWidth, pixelHeight, pixelDpi, pixelDpi, PixelFormats.Pbgra32);
        _previewBitmapB = new RenderTargetBitmap(pixelWidth, pixelHeight, pixelDpi, pixelDpi, PixelFormats.Pbgra32);
        _previewBitmapBuilds += 2;
        _previewBackBuffer = _previewBitmapB;
        return _previewBackBuffer;
    }

    /// <summary>
    /// 释放预览缓存（S-14 隐藏期间不占内存）：位图与离屏 surface（含阴影 Effect）都放掉，
    /// 下次 Reload / 打开窗口重新建。签名一并清空，保证重建后一定会重新渲染。
    /// </summary>
    void ReleaseThemePreviewCache()
    {
        if (ThemePreviewImage is not null) ThemePreviewImage.Source = null;
        // B-02：释放前兜底停掉预览 surface 的定时器/动画（渲染完成时已停一次）。
        _previewSurface?.StopPreviewAnimations();
        _previewSurface = null;
        _previewBitmapA = null;
        _previewBitmapB = null;
        _previewBackBuffer = null;
        _previewSignature = null;
        _previewPixelWidth = 0;
        _previewPixelHeight = 0;
        _previewDpi = 0;
    }

    // ==================== 色板 / 取色 ====================

    void ThemePreviewBgChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppress || _readingUi || _working is null) return;

        string text = (ThemePreviewBgBox.Text ?? "").Trim();
        ValidateColorBox(ThemePreviewBgBox, false);
        if (!Settings.IsHexColor(text)) return;
        if (string.Equals(_previewBg, text, StringComparison.OrdinalIgnoreCase)) return;

        // P1-03：先把值记进设置树（判脏、保存都看它），资源改写推迟到 250ms 防抖之后。
        // 每敲一个合法字符就重写全局资源，会让设置窗 101 处 DynamicResource 全部失效、
        // 逐字符整窗重排，输入框光标都会跳。
        _previewBg = text;
        _working.Behavior.SettingsPreviewBg = text;
        MarkDirty();
        RequestPreviewBgApply();
    }

    /// <summary>
    /// 预览底色输入的防抖（P1-03）：停手 250ms 才真正写资源。
    /// 只影响设置页资源（PreviewBg 一个键），不碰设置树里的值，也不改脏标记。
    /// </summary>
    void RequestPreviewBgApply()
    {
        if (_previewBgTimer is null)
        {
            _previewBgTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _previewBgTimer.Tick += (s, e) =>
            {
                _previewBgTimer.Stop();
                ApplySettingsAppearance();
            };
        }

        _previewBgTimer.Stop();
        _previewBgTimer.Start();
    }

    void CornerStyleChanged(object sender, SelectionChangedEventArgs e) => UiChanged();

    /// <summary>全局进度条 / 圆环形状下拉：只改 Style 字符串，由卡片控件在下次绘制时读取。</summary>
    void ProgressShapeChanged(object sender, SelectionChangedEventArgs e) => UiChanged();

    void RingShapeChanged(object sender, SelectionChangedEventArgs e) => UiChanged();

    void PickEdgeBarColorClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(EdgeBarColorBox.Text);
        if (picked is not null) EdgeBarColorBox.Text = picked;
    }

    void PickProgressColorClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(ProgressColorBox.Text);
        if (picked is not null) ProgressColorBox.Text = picked;
    }

    void PickThemePreviewBgClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(ThemePreviewBgBox.Text);
        if (picked is not null) ThemePreviewBgBox.Text = picked;
    }

    void ResetThemePreviewBgClick(object sender, RoutedEventArgs e) =>
        ThemePreviewBgBox.Text = "#0B1020";

    void PickForegroundClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(FgBox.Text);
        if (picked is not null) FgBox.Text = picked;
    }

    void PickBackgroundClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(BgBox.Text);
        if (picked is not null) BgBox.Text = picked;
    }

    void PickOutlineColorClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(OutlineColorBox.Text);
        if (picked is not null) OutlineColorBox.Text = picked;
    }

    void PickSuccessColorClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(SuccessColorBox.Text);
        if (picked is not null) SuccessColorBox.Text = picked;
    }

    void PickWarningColorClick(object sender, RoutedEventArgs e)
    {
        string picked = PickColor(WarningColorBox.Text);
        if (picked is not null) WarningColorBox.Text = picked;
    }

    // ==================== 卡片内部：AI 对话 ====================
    // （历史分区注释保留：那一节的输入框加密逻辑已迁到 CardEditor.cs。）

    /// <summary>
    /// 取色：走 UiKit 自绘取色器（与对话框同一套 22px 圆角 / 明暗令牌），
    /// 不再用 <c>System.Windows.Forms.ColorDialog</c> —— 系统面板白底直角，在暗色设置窗里像外来窗口。
    /// 返回 null = 用户取消；非法输入由取色器自己红框提示，不静默写回设置。
    /// </summary>
    string PickColor(string current) =>
        HudColorPicker.Pick(this, current, _settingsDark, _working is null ? null : _working.Style);

    /// <summary>P2-7：后台线程读取/解析主题文件的结果，回到 UI 线程再决定是否套用。</summary>
    sealed class ThemeImportOutcome
    {
        public bool Ok;
        public Settings Applied;
        public string Error;
    }
}
