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

// ==================== 外观 → 主题 ====================

/// <summary>
/// 外观 ·「主题」分区（阶段 2 M4e）：设置页外观（外观包）、卡片外观包、内置 / 导入主题、
/// 预览底色、导入 / 导出 / 还原默认，以及右侧的主题缩略预览。
///
/// 迁移前这些全部散在 <c>SettingsWindow.Theme.cs</c>：列表建设、下拉事件、主题套用、
/// 导入导出、还原默认、预览离屏渲染（OverlaySurface + 双 RenderTargetBitmap + 签名 + 防抖）
/// 与预览底色防抖。迁进分区后：
/// · 设置树字段（<c>Style.ThemeName</c> / <c>Style.AppearanceId</c> /
///   <c>Behavior.SettingsAppearanceId</c> / <c>Behavior.SettingsPreviewBg</c>）由本分区直接写；
///   <c>Behavior.SettingsTheme</c> 的明暗仍由左侧栏开关 + 保存链路负责，主题套用只在
///   「外观增量」里照抄克隆值（不主动改用户尚未保存的明暗）。
/// · 文件对话框走 <see cref="SettingsSectionContext.PickThemeImportFile"/> /
///   <see cref="SettingsSectionContext.PickThemeExportFile"/>；无头 / 离屏宿主没有回调用，
///   按钮禁用并给可见提示，不假装成功。
/// · 预览离屏缓存与防抖计时器归分区所有，窗口隐藏时由
///   <see cref="ISettingsAppearancePreview.ReleasePreviewCache"/> 释放（预览有专用契约，
///   不再实现 <see cref="ISettingsSectionTransientState"/>，避免同一份缓存被两条路径重复释放）。
///
/// 线程模型沿用 P2-7：导入时文件读取 + JSON 解析在后台线程完成（TryImport 内有 1 MB 硬上限），
/// 回到 UI 线程后先校验设置副本没被换过，再套用；过期结果只提示不写界面。
/// 主题预览失败只记 Warn，不挡设置窗。
/// </summary>
internal sealed class AppearanceThemeSection : SettingsSectionBase,
    ISettingsAppearancePreview, ISettingsThemeIdentity
{
    SettingsSectionContext _context;

    // ==================== 列表 ====================
    readonly List<ThemePreset> _themes = new();
    readonly List<AppearancePack> _appearances = new();
    readonly List<SettingsAppearancePack> _settingsAppearances = new();

    // ==================== 控件 ====================
    ComboBox _settingsAppearanceCombo;
    ComboBox _appearanceCombo;
    ComboBox _themeCombo;
    TextBlock _themeNameText;
    TextBlock _themeStatusText;
    CardColorPicker _previewBgBox;
    Image _previewImage;

    // ==================== 程序化回填守卫 ====================
    /// <summary>程序化套值（Reload / 列表重建 / 身份回落）期间，控件事件不是用户操作。</summary>
    bool _syncing;
    bool _applyingTheme;
    bool _applyingAppearance;
    bool _applyingSettingsAppearance;
    bool _importingTheme;

    // ==================== 主题预览的复用缓存（批次 B / P1-02） ====================
    // 过去每次预览都 new OverlaySurface（阴影开启时还带一个 DropShadowEffect）+ 2×
    // RenderTargetBitmap，一份一次性的几十毫秒。这里改成：
    // · 一个离屏 surface 在整个窗口生命周期内复用（尺寸由 Apply/Measure 决定，可重复套用）；
    // · 两张同尺寸位图交替用（前缓冲显示、后缓冲渲染）。为什么不是一张：RenderTargetBitmap
    //   不是变更通知源，同一实例重新 Render 后 Image 不会重绘，必须换一次引用才会换图；
    //   两张同尺寸位图 = 零分配 + 每次换图必然重绘 + 渲染完成后再换图，不会看到半成品。
    // · 主题签名（Style 全字段 + 圆角/阴影 + 尺寸 + DPI）没变就直接跳过，重复渲染同一主题
    //   不再新建 surface / 位图。

    /// <summary>离屏预览 surface（含阴影 Effect）；隐藏窗口时随 <see cref="ReleasePreviewCache"/> 释放。</summary>
    OverlaySurface _previewSurface;
    RenderTargetBitmap _previewBitmapA;
    RenderTargetBitmap _previewBitmapB;
    /// <summary>后缓冲：本次渲染的目标；渲染完成后再换到 <see cref="_previewImage"/>。</summary>
    RenderTargetBitmap _previewBackBuffer;
    int _previewPixelWidth;
    int _previewPixelHeight;
    double _previewDpi;
    /// <summary>上一次真正渲染过的主题签名；相同就跳过整次渲染。</summary>
    string _previewSignature;
    /// <summary>surface / 位图的新建次数：只用于日志里的计数证据（累积，不随释放归零）。</summary>
    int _previewSurfaceBuilds;
    int _previewBitmapBuilds;
    /// <summary>预览重绘防抖（S-10：拖动滑块 / 连续输入只渲染最后一帧）。</summary>
    DispatcherTimer _previewTimer;

    public override string Id => "appearance.theme";

    public override string Title => "主题";

    /// <summary>页面顺序：外观页第一个分区，接在「配色方案」（11）之前。</summary>
    public override int Order => 10;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        FrameworkElement view = BuildCard();
        BuildThemeList();
        // 列表建好后按当前工作副本回填主题名 / 外观包 / 预览底色（迁移前由 LoadUi 做）。
        Reload(context.Settings);
        ApplyPickerSkin();
        // 预览底色是「配色方案」第 15 行的原控件；主题分区先创建（Order 10），
        // 登记表先挂起，等配色方案分区建行后自动接线。
        context.Colors?.RegisterSource("预览底色", _previewBgBox, context.Settings, context.Dark,
            ThemePreviewBgChanged);
        // 装载时同步出第一帧（迁移前 LoadUi 末尾也是同步 RenderThemePreview：
        // 截图 / 首帧不能等 160ms 防抖计时器）。
        RenderPreviewNow();
        return view;
    }

    // ==================== 界面 ====================

    /// <summary>逐像素照抄迁移前 XAML 的主题卡片（Border + 两列 Grid + 右侧预览）。</summary>
    FrameworkElement BuildCard()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

        var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };

        // 设置页外观（外观包）：明暗 palette + 圆角 / 导航宽度 + 组件 recipe，只影响设置窗。
        left.Children.Add(InlineRow("设置页外观", out _settingsAppearanceCombo, 200,
            new Thickness(0, 0, 0, 8)));
        _settingsAppearanceCombo.SelectionChanged += SettingsAppearanceSelectionChanged;
        // 卡片外观包：主题令牌 + 卡片 chrome；选「自定义」保留手动微调。
        left.Children.Add(InlineRow("外观包", out _appearanceCombo, 200,
            new Thickness(0, 0, 0, 10)));
        _appearanceCombo.SelectionChanged += AppearanceSelectionChanged;
        var note = new TextBlock
        {
            Text = "只改当前设置副本，点“保存并应用”才生效。",
            TextWrapping = TextWrapping.Wrap,
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        left.Children.Add(note);

        // 内置主题下拉 + 当前主题名。
        var themeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 10, 0, 0),
        };
        _themeCombo = SettingsSectionControls.HostCombo(240);
        _themeCombo.SelectionChanged += ThemeSelectionChanged;
        themeRow.Children.Add(_themeCombo);
        _themeNameText = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        _themeNameText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        themeRow.Children.Add(_themeNameText);
        left.Children.Add(themeRow);

        // 主题操作反馈（导入 / 导出 / 还原 / 套用）。
        _themeStatusText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };
        _themeStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        left.Children.Add(_themeStatusText);

        // 预览底色：重置回默认深蓝。
        var previewBgRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        previewBgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        previewBgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        previewBgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var previewBgLabel = new TextBlock
        {
            Text = "预览底色",
            VerticalAlignment = VerticalAlignment.Center,
        };
        previewBgRow.Children.Add(previewBgLabel);

        _previewBgBox = new CardColorPicker(null, "")
        {
            Text = "",
            Layout = ColorFieldLayout.Fixed248,
            Mode = ColorTextMode.StrictRgb,
            VerticalAlignment = VerticalAlignment.Center,
            Dark = _context?.Dark == true,
        };
        _previewBgBox.ValueChanged += ThemePreviewBgChanged;
        Grid.SetColumn(_previewBgBox, 1);
        previewBgRow.Children.Add(_previewBgBox);

        var resetPreviewBg = new Button
        {
            Content = "重置",
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(8, 0, 0, 0),
        };
        resetPreviewBg.Click += ResetThemePreviewBgClick;
        Grid.SetColumn(resetPreviewBg, 2);
        previewBgRow.Children.Add(resetPreviewBg);
        left.Children.Add(previewBgRow);

        // 导入 / 导出 / 仅还原外观。无宿主回调时禁用（离屏 / 测试环境），并给按钮可见原因。
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var importButton = new Button
        {
            Content = "导入主题…",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
        };
        importButton.Click += ImportThemeClick;
        actions.Children.Add(importButton);

        var exportButton = new Button
        {
            Content = "导出当前外观…",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
        };
        exportButton.Click += ExportThemeClick;
        actions.Children.Add(exportButton);

        // 2.51.1：原底栏「恢复默认」只到外观字段，这里改名「仅还原外观」与新入口区分；
        // 文案变长但仍在左列（星号）内，不改变按钮几何与同排顺序。
        var resetButton = new Button { Content = "仅还原外观", Padding = new Thickness(12, 5, 12, 5) };
        resetButton.ToolTip = "只还原外观字段（主题 / 配色 / 卡片样式等），不改卡片、数据源、热键与行为。";
        resetButton.Click += ResetThemeClick;
        actions.Children.Add(resetButton);
        left.Children.Add(actions);

        // 2.51.1：完整恢复默认（原底栏按钮）放到第二行。四个按钮挤在同一行会把左列
        // 撑到预览缩略图下方，外观页截图会发生非预期位移；换行只增加 8px 上边距。
        var defaultsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var resetAllButton = new Button
        {
            Content = "恢复默认设置…",
            Padding = new Thickness(12, 5, 12, 5),
            ToolTip = "把全部设置恢复为默认值（含卡片、数据源、热键、行为），点“保存并应用”后生效。",
        };
        resetAllButton.Click += ResetAllDefaultsClick;
        defaultsRow.Children.Add(resetAllButton);
        left.Children.Add(defaultsRow);

        ImportButton = importButton;
        ExportButton = exportButton;

        if (_context?.PickThemeImportFile is null)
        {
            importButton.IsEnabled = false;
            importButton.ToolTip = "当前宿主不支持主题导入（缺少文件对话框）";
        }
        if (_context?.PickThemeExportFile is null)
        {
            exportButton.IsEnabled = false;
            exportButton.ToolTip = "当前宿主不支持主题导出（缺少文件对话框）";
        }
        if (_context?.ResetDefaults is null)
        {
            resetAllButton.IsEnabled = false;
            resetAllButton.ToolTip = "当前宿主不支持完整恢复默认设置";
        }

        left.SetValue(Grid.ColumnProperty, 0);
        grid.Children.Add(left);

        // 右侧缩略预览：衬底色跟随 PreviewBg 资源，图像是离屏渲染的卡片快照。
        var previewBorder = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(8) };
        previewBorder.SetResourceReference(Border.BackgroundProperty, "PreviewBg");
        _previewImage = new Image { Stretch = Stretch.Uniform };
        previewBorder.Child = _previewImage;
        Grid.SetColumn(previewBorder, 1);
        grid.Children.Add(previewBorder);

        var card = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 0, 18),
            Child = grid,
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBg");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderSoft");
        card.SetResourceReference(Border.CornerRadiusProperty, "SettingsCardRadius");
        return card;
    }

    /// <summary>旧 XAML 的「标签 + 固定宽度下拉」一行；标签列与间距逐像素照抄。</summary>
    static StackPanel InlineRow(string label, out ComboBox combo, double width, Thickness margin)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = margin };
        row.Children.Add(new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        });
        combo = SettingsSectionControls.HostCombo(width);
        row.Children.Add(combo);
        return row;
    }

    // ==================== 列表 ====================

    /// <summary>
    /// 清单建设（迁移前 <c>BuildThemeList</c>）：内置主题、卡片外观包、设置页外观包。
    /// 顺序与下拉显示一致：第 0 项永远是「自定义（当前外观）」。
    /// </summary>
    void BuildThemeList()
    {
        // 列表重建期间 Items.Clear / SelectedIndex 会触发 SelectionChanged：
        // 那时设置树已有值（与迁移前不同），必须整段静默，否则「自定义」首项会把
        // Style.AppearanceId / Behavior.SettingsAppearanceId 清掉。
        bool oldSyncing = _syncing;
        _syncing = true;
        try
        {
            BuildThemeListCore();
        }
        finally
        {
            _syncing = oldSyncing;
        }
    }

    void BuildThemeListCore()
    {
        _themes.Clear();
        _themes.AddRange(ThemeCatalog.Load());

        _themeCombo.Items.Clear();
        _themeCombo.Items.Add("自定义（当前外观）");
        foreach (ThemePreset preset in _themes) _themeCombo.Items.Add(preset.Name);
        if (_themeCombo.SelectedIndex < 0) _themeCombo.SelectedIndex = 0;

        _appearances.Clear();
        _appearances.AddRange(AppearanceCatalog.Load());
        _appearanceCombo.Items.Clear();
        _appearanceCombo.Items.Add("自定义（当前外观）");
        foreach (AppearancePack pack in _appearances) _appearanceCombo.Items.Add(pack.Name);
        if (_appearanceCombo.SelectedIndex < 0) _appearanceCombo.SelectedIndex = 0;

        _settingsAppearances.Clear();
        _settingsAppearances.AddRange(SettingsAppearanceCatalog.Load());
        _settingsAppearanceCombo.Items.Clear();
        foreach (SettingsAppearancePack pack in _settingsAppearances)
            _settingsAppearanceCombo.Items.Add(pack.Name);

        _applyingSettingsAppearance = true;
        try
        {
            _settingsAppearanceCombo.SelectedIndex =
                SettingsAppearanceIndexOf(CurrentSettingsAppearanceId());
        }
        finally { _applyingSettingsAppearance = false; }
    }

    string CurrentSettingsAppearanceId()
    {
        string id = _context?.Settings?.Behavior?.SettingsAppearanceId;
        return string.IsNullOrWhiteSpace(id) ? AppearanceCatalog.DefaultId : id;
    }

    int SettingsAppearanceIndexOf(string id)
    {
        for (int i = 0; i < _settingsAppearances.Count; i++)
            if (string.Equals(_settingsAppearances[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
        return 0;
    }

    int AppearanceIndexOf(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return 0;
        for (int i = 0; i < _appearances.Count; i++)
            if (string.Equals(_appearances[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    int ThemeIndexOf(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        for (int i = 0; i < _themes.Count; i++)
            if (string.Equals(_themes[i].Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(_themes[i].Id, name, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    // ==================== 事件 ====================

    /// <summary>设置页外观包：只换设置窗资源（明暗与预览底色不动）。</summary>
    void SettingsAppearanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _applyingSettingsAppearance) return;
        Settings settings = _context?.Settings;
        if (settings is null) return;

        int index = _settingsAppearanceCombo.SelectedIndex;
        if (index < 0 || index >= _settingsAppearances.Count) return;

        SettingsAppearancePack pack = _settingsAppearances[index];
        settings.Behavior ??= new BehaviorSettings();
        settings.Behavior.SettingsAppearanceId = pack.Id;
        _context.ReapplySettingsAppearance?.Invoke();
        _context.Changed?.Invoke();
        _themeStatusText.Text = $"设置页外观已切换为「{pack.Name}」，点“保存并应用”生效";
    }

    /// <summary>卡片外观包：套用后清空主题名（外观包身份由 AppearanceId 承担）。</summary>
    void AppearanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _applyingAppearance) return;
        Settings settings = _context?.Settings;
        if (settings is null) return;

        int index = _appearanceCombo.SelectedIndex;
        if (index <= 0)
        {
            // 手动改回「自定义」：解除外观包身份，但保留当前令牌，不覆盖用户微调。
            if (!string.IsNullOrEmpty(settings.Style?.AppearanceId))
            {
                settings.Style.AppearanceId = "";
                _context.Changed?.Invoke();
            }
            return;
        }
        if (index - 1 >= _appearances.Count) return;

        AppearancePack pack = _appearances[index - 1];
        if (!SettingsWindow.TryClone(settings, out Settings next, out string cloneError))
        {
            _themeStatusText.Text = $"套用外观包失败：{cloneError}";
            return;
        }

        if (!AppearanceRuntime.TryApply(next, pack, out string applyError))
        {
            _themeStatusText.Text = $"套用外观包失败：{applyError}";
            return;
        }

        next.Normalize();
        CardModel.Normalize(next);
        _applyingAppearance = true;
        try
        {
            ApplyAppearanceDelta(next, groupPackChanges: true);
            _themeStatusText.Text = $"已套用外观包「{pack.Name}」，点“保存并应用”生效";
            _context.Changed?.Invoke();
        }
        finally
        {
            _applyingAppearance = false;
        }
    }

    void ThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _applyingTheme) return;
        if (_context?.Settings is null) return;

        int index = _themeCombo.SelectedIndex;
        if (index <= 0 || index - 1 >= _themes.Count) return;

        ThemePreset preset = _themes[index - 1];
        ApplyThemeDocument(preset.Document, preset.Name);
    }

    void ApplyThemeDocument(ThemeDocument document, string name)
    {
        Settings settings = _context?.Settings;
        if (document is null || settings is null) return;

        _applyingTheme = true;
        try
        {
            if (!SettingsWindow.TryClone(settings, out Settings next, out string error))
            {
                _themeStatusText.Text = $"套用主题失败：{error}";
                return;
            }

            document.ApplyTo(next);
            next.Style.ThemeName = name ?? "";
            next.Style.AppearanceId = "";
            next.Normalize();
            CardModel.Normalize(next);
            ApplyAppearanceDelta(next);
            _themeStatusText.Text =
                $"已套用「{(string.IsNullOrEmpty(name) ? next.Style.ThemeName : name)}」，点“保存并应用”生效";
            _context.Changed?.Invoke();
        }
        finally
        {
            _applyingTheme = false;
        }
    }

    // ==================== 导入 / 导出 / 还原 ====================

    async void ImportThemeClick(object sender, RoutedEventArgs e)
    {
        if (_context?.PickThemeImportFile is null)
        {
            // 无头 / 换壳宿主没有文件对话框：给可见提示，不假装打开。
            Log.Warn("主题导入不可用：宿主没有提供文件选择回调");
            _themeStatusText.Text = "当前宿主不支持导入主题";
            return;
        }
        if (_importingTheme) return;

        string path;
        try
        {
            path = _context.PickThemeImportFile();
        }
        catch (Exception ex)
        {
            Log.Warn($"打开主题导入对话框失败: {ex.Message}");
            _themeStatusText.Text = "导入失败：无法打开文件对话框";
            return;
        }
        if (string.IsNullOrEmpty(path)) return;

        await ImportThemeAsync(path);
    }

    /// <summary>
    /// 导入主体（P2-7）：文件读取 + JSON 解析放到后台线程（TryImport 内部还有 1 MB 硬上限，
    /// 不会读无限流），慢盘 / 命名管道不再卡住 UI 线程；await 之后回到 UI 线程再套用。
    /// 独立成 internal 方法便于测试泵一次 Dispatcher 验证「过期结果丢弃」。
    /// </summary>
    internal async Task ImportThemeAsync(string path)
    {
        Settings settings = _context?.Settings;
        if (settings is null || string.IsNullOrEmpty(path)) return;

        Settings source = settings;
        if (!SettingsWindow.TryClone(source, out Settings snapshot, out string cloneError))
        {
            _themeStatusText.Text = $"导入失败：复制当前设置失败：{cloneError}";
            return;
        }

        _importingTheme = true;
        _themeStatusText.Text = "正在导入主题…";
        try
        {
            ThemeImportOutcome outcome = await Task.Run(() =>
            {
                bool ok = ThemeFile.TryImport(path, snapshot, out Settings imported, out string importError);
                return new ThemeImportOutcome { Ok = ok, Applied = imported, Error = importError };
            });

            if (!outcome.Ok)
            {
                _themeStatusText.Text = $"导入失败：{outcome.Error}";
                return;
            }

            // 后台读取期间窗口可能被重新加载 / 关闭，过期结果不要再写回界面。
            if (!ReferenceEquals(_context?.Settings, source))
            {
                _themeStatusText.Text = "导入已取消：设置已变化，请重新导入";
                return;
            }

            Settings applied = outcome.Applied;
            applied.Style.ThemeName = Path.GetFileNameWithoutExtension(path);

            _applyingTheme = true;
            try
            {
                CardModel.Normalize(applied);
                ApplyAppearanceDelta(applied);
                _themeStatusText.Text =
                    $"已导入「{applied.Style.ThemeName}」，点“保存并应用”生效";
            }
            finally
            {
                _applyingTheme = false;
            }
        }
        catch (Exception ex)
        {
            _themeStatusText.Text = $"导入失败：{ex.Message}";
            Log.Error("导入主题异常", ex);
        }
        finally
        {
            _importingTheme = false;
        }
    }

    void ExportThemeClick(object sender, RoutedEventArgs e)
    {
        Settings settings = _context?.Settings;
        if (settings is null) return;

        if (_context.PickThemeExportFile is null)
        {
            Log.Warn("主题导出不可用：宿主没有提供文件保存回调");
            _themeStatusText.Text = "当前宿主不支持导出主题";
            return;
        }

        string suggested = string.IsNullOrWhiteSpace(settings.Style.ThemeName)
            ? "mirrorpond" : settings.Style.ThemeName;
        string path;
        try
        {
            path = _context.PickThemeExportFile(suggested);
        }
        catch (Exception ex)
        {
            Log.Warn($"打开主题导出对话框失败: {ex.Message}");
            _themeStatusText.Text = "导出失败：无法打开文件对话框";
            return;
        }
        if (string.IsNullOrEmpty(path)) return;

        Settings current;
        try
        {
            // 导出前把还没失焦的输入收进来（迁移前是窗口 ReadUi()）。
            current = _context.ReadSettings?.Invoke() ?? settings;
        }
        catch (Exception ex)
        {
            _themeStatusText.Text = $"导出失败：{ex.Message}";
            return;
        }

        if (!ThemeFile.TryExport(current, path, out string error))
        {
            _themeStatusText.Text = $"导出失败：{error}";
            return;
        }

        _themeStatusText.Text = $"已导出到 {path}";
    }

    void ResetThemeClick(object sender, RoutedEventArgs e)
    {
        Settings settings = _context?.Settings;
        if (settings is null) return;

        _applyingTheme = true;
        try
        {
            if (!SettingsWindow.TryClone(settings, out Settings next, out string error))
            {
                _themeStatusText.Text = $"还原失败：{error}";
                return;
            }

            // 「还原默认外观」= 回到**默认包快照**，不是清空 Style（§9.2）。
            // 身份指向某个包时重放该包：用户可能已经从「现代」切到「武陵」又点还原，
            // 这时把值换成 modern 的会让下拉仍显示「武陵」而视觉变现代，身份与视觉脱节。
            // 身份为空（自定义）才回宿主基线 H，与旧行为一致。
            var defaults = new Settings();
            string identity = (next.Style?.AppearanceId ?? "").Trim();
            AppearancePack pack = identity.Length == 0
                ? null
                : AppearanceCatalog.Find(AppearanceCatalog.NormalizeId(identity));
            if (pack?.StyleSnapshot is not null)
            {
                AppearanceBaseline.Apply(next, pack.StyleSnapshot, pack.CliSnapshot, pack.CornerRadius, pack.Shadow);
                next.Style.AppearanceId = pack.Id;
                next.Style.ThemeName = pack.Name;
            }
            else
            {
                next.Style = defaults.Style;
                next.Overlay.CornerRadius = defaults.Overlay.CornerRadius;
                next.Overlay.Shadow = defaults.Overlay.Shadow;
                next.Cli = defaults.Cli;
            }
            next.Normalize();
            CardModel.Normalize(next);
            ApplyAppearanceDelta(next);
            _themeStatusText.Text = pack?.StyleSnapshot is not null
                ? $"已还原为外观包「{pack.Name}」，点“保存并应用”生效"
                : "已还原默认外观，点“保存并应用”生效";
        }
        finally
        {
            _applyingTheme = false;
        }
    }

    /// <summary>
    /// 2.51.1：完整恢复默认设置（原底栏按钮迁到这里）。重置整个工作副本并标脏，
    /// 只改草稿不落盘；实际重置由窗口的 <c>ResetAllDefaults</c> 做（分区拿不到工作副本以外的状态）。
    /// </summary>
    void ResetAllDefaultsClick(object sender, RoutedEventArgs e)
    {
        if (_context?.ResetDefaults is null)
        {
            _themeStatusText.Text = "当前宿主不支持恢复默认设置";
            return;
        }

        _context.ResetDefaults();
        _themeStatusText.Text = "已恢复默认设置，点“保存并应用”生效";
    }

    // ==================== 外观增量应用 ====================

    /// <summary>
    /// 换主题 / 换外观包 / 导入主题 / 还原默认外观的唯一落树入口：只做**外观增量应用**。
    ///
    /// 边界（为什么只搬这些字段）：Cards / Data / Hotkeys / 位置 / 毛玻璃 / 行为页字段都不动 ——
    /// 主题文档与外观包只写 Style / Overlay.CornerRadius / Overlay.Shadow / Cli / 设置页外观三元组；
    /// 绝不整树替换工作副本：卡片编辑器持有的是 Cards 里的 CardSettings 实例，
    /// 换树会让「内容」页上还没提交的编辑凭空消失；不清脏标记（标脏由具体事件负责）。
    /// 宿主侧的资源重建 / 分区刷新 / 边框与编辑器配色由 <see cref="SettingsSectionContext.ApplyAppearance"/>
    /// 收口，本方法只写树 + 驱动预览。
    /// </summary>
    void ApplyAppearanceDelta(Settings next, bool groupPackChanges = false)
    {
        Settings working = _context?.Settings;
        if (working is null || next?.Style is null) return;

        long started = Stopwatch.GetTimestamp();
        int surfaceBuildsBefore = _previewSurfaceBuilds;
        Settings before = groupPackChanges ? Json.Deserialize<Settings>(Json.Serialize(working)) : null;

        working.Style = next.Style;
        if (next.Cli is not null) working.Cli = next.Cli;
        working.Overlay ??= new OverlaySettings();
        if (next.Overlay is not null)
        {
            working.Overlay.CornerRadius = next.Overlay.CornerRadius;
            working.Overlay.Shadow = next.Overlay.Shadow;
        }
        if (next.Behavior is not null && working.Behavior is not null)
        {
            // 外观包可以顺带换设置页外观（AppearanceRuntime 会写 SettingsAppearanceId）；
            // 明暗与预览底色由主题 / 设置页自身决定，一起对齐，避免界面与树不一致。
            working.Behavior.SettingsAppearanceId = next.Behavior.SettingsAppearanceId;
            working.Behavior.SettingsTheme = next.Behavior.SettingsTheme;
            working.Behavior.SettingsPreviewBg = next.Behavior.SettingsPreviewBg;
        }
        _context.Style = working.Style;

        // 宿主收口：重写设置页资源（明暗 / 外观包 / 预览底色三元组）、刷新已创建分区、
        // 重算边框裁切与卡片编辑器配色。无头 / 测试宿主没有本回调，只写树。
        if (_context.ApplyAppearance is not null) _context.ApplyAppearance();
        else ApplyFallbackLocalRefresh();

        RenderPreviewNow();

        if (before is not null) _context.AppearancePackApplied?.Invoke(SettingsDraft.Diff(before, working));

        long elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000 / Stopwatch.Frequency;
        Log.Info($"外观增量应用完成：{elapsedMs} ms（未重载设备 / 卡片列表 / 热键面板；"
                 + $"预览 surface 新建 {_previewSurfaceBuilds - surfaceBuildsBefore} 次）");
    }

    /// <summary>
    /// 没有宿主收口时的最小刷新（分区单测 / 未来换壳）：同步组合框、名称、底色与取色器皮肤。
    /// 不能省掉——否则「套用主题后下拉还停在旧项」，模块自己就不自洽。
    /// </summary>
    void ApplyFallbackLocalRefresh()
    {
        Settings settings = _context?.Settings;
        if (settings is null) return;

        _syncing = true;
        try
        {
            _themeCombo.SelectedIndex = ThemeIndexOf(settings.Style?.ThemeName);
            _themeNameText.Text = string.IsNullOrWhiteSpace(settings.Style?.ThemeName)
                ? "自定义" : settings.Style.ThemeName;
            _appearanceCombo.SelectedIndex = AppearanceIndexOf(settings.Style?.AppearanceId);
            _settingsAppearanceCombo.SelectedIndex =
                SettingsAppearanceIndexOf(settings.Behavior?.SettingsAppearanceId);
            _previewBgBox.Text = settings.Behavior?.SettingsPreviewBg ?? "";
        }
        finally
        {
            _syncing = false;
        }
        ApplyPickerSkin();
        _context.Colors?.Reload(settings);
    }

    // ==================== 主题身份 ====================

    /// <summary>
    /// 用户手动改任一外观字段后，主题名 / 外观包身份回落到「自定义」。
    /// 迁移前这是窗口的 <c>ClearThemeName</c>；保存链路不经过它（保存不是「手动改外观」），
    /// 所以只有 <c>AppearanceChanged</c> 会转到这里，而它自己在套用 / 回填期间忽略。
    /// </summary>
    public void ClearThemeIdentity()
    {
        if (_syncing || _applyingTheme || _applyingAppearance) return;
        Settings settings = _context?.Settings;
        if (settings?.Style is null) return;

        // 手动改任一外观字段 = 不再是某个外观包；组合框同步回「自定义」，
        // 否则会显示「终末地·墨」而令牌已经被用户改过，身份与视觉不一致。
        if (!string.IsNullOrEmpty(settings.Style.AppearanceId))
        {
            settings.Style.AppearanceId = "";
            if (_appearanceCombo is not null && _appearanceCombo.SelectedIndex != 0)
            {
                _syncing = true;
                try { _appearanceCombo.SelectedIndex = 0; }
                finally { _syncing = false; }
            }

            // §9.4：手改后必须让用户知道微调不会被记住——否则下次切包/重启被快照覆盖时
            // 用户会以为是程序把他的设置弄丢了。
            _themeStatusText.Text = "已改为自定义外观；再次选择外观包会覆盖这些调整";
        }
        if (string.IsNullOrEmpty(settings.Style.ThemeName)) return;

        settings.Style.ThemeName = "";
        _themeNameText.Text = "自定义";
        if (_themeCombo.SelectedIndex != 0)
        {
            _syncing = true;
            try { _themeCombo.SelectedIndex = 0; }
            finally { _syncing = false; }
        }
    }

    // ==================== 预览底色 ====================

    /// <summary>
    /// 预览底色变化：CardColorPicker 只在归一化成功时回调，所以这里拿到的已经是
    /// 7 位 #RRGGBB；仍然保留一次 IsHexColor 守卫（例如脚本 / 测试直接调事件）。
    /// 写树 + 标脏 + 宿主 250ms 防抖重写 PreviewBg 资源；不重建缩略图、不清主题身份。
    /// </summary>
    void ThemePreviewBgChanged(string value)
    {
        if (_syncing) return;
        Settings settings = _context?.Settings;
        if (settings?.Behavior is null) return;

        string text = (value ?? "").Trim();
        if (!Settings.IsHexColor(text)) return;
        if (string.Equals(settings.Behavior.SettingsPreviewBg, text, StringComparison.OrdinalIgnoreCase))
            return;

        settings.Behavior.SettingsPreviewBg = text;
        _context.PreviewBackgroundChanged?.Invoke(text);
    }

    /// <summary>
    /// 「重置」把预览底色恢复成默认深蓝。程序化写值不会触发 CardColorPicker.ValueChanged
    /// （那是用户操作专用事件），所以显式调用同一处理：写树、标脏、防抖刷新设置页资源；
    /// 最后同步镜像行，否则「配色方案」里的预览底色会停在旧值。
    /// </summary>
    void ResetThemePreviewBgClick(object sender, RoutedEventArgs e)
    {
        _previewBgBox.Value = "#0B1020";
        ThemePreviewBgChanged("#0B1020");
        _context?.Colors?.Reload(_context.Settings);
        _context?.Colors?.ApplySkin(_context.Dark, _context.Settings?.Style);
    }

    // ==================== 预览 ====================

    /// <summary>
    /// S-10：主题预览防抖。拖动滑块会连续触发 UiChanged，过去每一次都整块离屏渲染
    /// （OverlaySurface + 2× RenderTargetBitmap）；这里合并到一次 Background 优先级的渲染。
    /// </summary>
    public void RequestPreview()
    {
        if (_syncing || _context?.Settings is null) return;

        if (_previewTimer is null)
        {
            _previewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(160)
            };
            _previewTimer.Tick += (sender, e) =>
            {
                _previewTimer.Stop();
                RenderThemePreview();
            };
        }

        _previewTimer.Stop();
        _previewTimer.Start();
    }

    /// <summary>立即重绘（装载 / 套用主题 / 测试）；同时取消待触发的防抖帧。</summary>
    public void RenderPreviewNow()
    {
        _previewTimer?.Stop();
        RenderThemePreview();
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
    /// 批次 B（P1-02）的可复用实现原样迁入：surface / 位图只在第一次（或尺寸、DPI 变化时）创建，
    /// 主题签名没变时整次渲染直接跳过。渲染完成后再换 <see cref="_previewImage"/> 的图源，
    /// 不会看到画了一半的中间态。
    /// </summary>
    void RenderThemePreview()
    {
        Settings settings = _context?.Settings;
        if (_previewImage is null || settings is null) return;

        long perfPreview = SettingsPerf.Begin(SettingsPerf.Stages.Preview);
        long started = Stopwatch.GetTimestamp();
        try
        {
            // 预览直接读工作副本：所有外观分区都在交互时即时写回设置树，
            // 不存在「控件值还没抄进树」的中间态。
            string signature = ThemePreviewSignature(settings);
            if (_previewSurface is not null &&
                string.Equals(signature, _previewSignature, StringComparison.Ordinal))
            {
                Log.Debug($"主题预览：主题未变，跳过渲染（surface 共新建 {_previewSurfaceBuilds} 次）");
                return;
            }

            if (_previewSurface is null)
            {
                _previewSurface = new OverlaySurface();
                _previewSurfaceBuilds++;
            }

            _previewSurface.Apply(settings, PreviewText);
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
            _previewImage.Source = target;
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
    /// 不拿整棵设置树做签名（P2-04 点名的正是整树 Json.Serialize）：Style 有几十个字段，
    /// 成本是亚毫秒级，而且不会漏字段——漏一个字段的后果是「改了设置，缩略图还是旧的」。
    /// </summary>
    string ThemePreviewSignature(Settings settings)
    {
        string style = Json.Serialize(settings?.Style ?? new StyleSettings());
        OverlaySettings overlay = settings?.Overlay ?? new OverlaySettings();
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
    public void ReleasePreviewCache()
    {
        _previewTimer?.Stop();
        if (_previewImage is not null) _previewImage.Source = null;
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

    // ==================== 生命周期 ====================

    /// <summary>
    /// 换树回填：主题 / 外观包 / 设置页外观下拉、主题名、预览底色、取色器皮肤。
    /// 迁移前由窗口 <c>LoadUi</c> + <c>PushAppearanceControls</c> 逐控件完成；现在归分区。
    /// 不碰主题状态文本（旧实现同样保留上一次操作的结果）。
    /// </summary>
    public override void Reload(Settings settings)
    {
        if (settings is null || _themeCombo is null) return;
        Settings styleSettings = settings;
        _context.Settings = styleSettings;

        _syncing = true;
        try
        {
            bool wasTheme = _applyingTheme;
            _applyingTheme = true;
            try
            {
                _themeCombo.SelectedIndex = ThemeIndexOf(styleSettings.Style?.ThemeName);
                _themeNameText.Text = string.IsNullOrWhiteSpace(styleSettings.Style?.ThemeName)
                    ? "自定义" : styleSettings.Style.ThemeName;
            }
            finally { _applyingTheme = wasTheme; }

            bool wasSettingsAppearance = _applyingSettingsAppearance;
            _applyingSettingsAppearance = true;
            try
            {
                _settingsAppearanceCombo.SelectedIndex =
                    SettingsAppearanceIndexOf(CurrentSettingsAppearanceId());
            }
            finally { _applyingSettingsAppearance = wasSettingsAppearance; }

            bool wasAppearance = _applyingAppearance;
            _applyingAppearance = true;
            try
            {
                int appearanceIndex = AppearanceIndexOf(styleSettings.Style?.AppearanceId);
                _appearanceCombo.SelectedIndex = appearanceIndex;
                // 离屏截图 / 首次布局时只改 SelectedIndex 偶尔不会刷新选中项文字；
                // 显式选回同一个 item，保证界面与持久化 id 一致。
                if (appearanceIndex >= 0 && appearanceIndex < _appearanceCombo.Items.Count)
                    _appearanceCombo.SelectedItem = _appearanceCombo.Items[appearanceIndex];
            }
            finally { _applyingAppearance = wasAppearance; }

            _previewBgBox.Text = styleSettings.Behavior?.SettingsPreviewBg ?? "";
        }
        finally
        {
            _syncing = false;
        }

        ApplyPickerSkin();
    }

    /// <summary>外观令牌变化：只同步取色器皮肤（组合框 / 文字走 DynamicResource）。</summary>
    public override void RefreshAppearance(StyleSettings style)
    {
        if (_previewBgBox is null || style is null) return;
        ApplyPickerSkin(style);
    }

    public override void CommitPendingEdits() => _previewBgBox?.CommitPendingEdits();

    /// <summary>取色器皮肤：明暗 + 取色器窗口用的 StyleSettings（字体 / 危险色）。</summary>
    void ApplyPickerSkin(StyleSettings style = null)
    {
        if (_previewBgBox is null) return;
        _previewBgBox.Dark = _context?.Dark == true;
        StyleSettings effective = style ?? _context?.Settings?.Style;
        if (effective is not null) _previewBgBox.ApplyStyle(effective, 8);
    }

    // ==================== 测试观测点 ====================

    /// <summary>预览 surface 新建次数（测试验证缓存复用；累积计数）。</summary>
    internal int PreviewSurfaceBuilds => _previewSurfaceBuilds;

    /// <summary>预览位图新建次数（一对 = +2）。</summary>
    internal int PreviewBitmapBuilds => _previewBitmapBuilds;

    /// <summary>上一次渲染的签名；null = 还没渲染 / 已释放。</summary>
    internal string PreviewSignature => _previewSignature;

    /// <summary>主题状态文本（测试验证导入 / 导出 / 错配提示）。</summary>
    internal string StatusText => _themeStatusText?.Text;

    /// <summary>主题下拉（测试选择内置主题）。</summary>
    internal ComboBox ThemeCombo => _themeCombo;

    /// <summary>当前主题名文字（「自定义」或内置主题名）。</summary>
    internal string ThemeName => _themeNameText?.Text;

    /// <summary>卡片外观包下拉（测试选择外观包）。</summary>
    internal ComboBox AppearanceCombo => _appearanceCombo;

    /// <summary>设置页外观下拉。</summary>
    internal ComboBox SettingsAppearanceCombo => _settingsAppearanceCombo;

    /// <summary>预览底色取色器。</summary>
    internal CardColorPicker PreviewBgBox => _previewBgBox;

    /// <summary>导入 / 导出按钮（测试无宿主回调时禁用）。</summary>
    internal Button ImportButton { get; private set; }

    /// <summary>导出按钮。</summary>
    internal Button ExportButton { get; private set; }

    /// <summary>P2-7：后台线程读取/解析主题文件的结果，回到 UI 线程再决定是否套用。</summary>
    sealed class ThemeImportOutcome
    {
        public bool Ok;
        public Settings Applied;
        public string Error;
    }
}
