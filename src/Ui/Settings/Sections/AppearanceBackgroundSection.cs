using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 背景 ====================

/// <summary>
/// 外观 ·「背景」分区（阶段 2 M4c，自下而上迁移的第三个分区）：背景色 / 不透明度 / 图片路径与
/// 选择清除、拉伸 / 图片不透明度、角处理（圆角或切角 + 半径）、进度条 / 圆环形状、边缘条
/// （开关 / 粗细 / 颜色 / 擦入出场）、投影（关闭 / 标准 / 柔和）。
///
/// 几何逐像素照抄迁移前 XAML：110px 标签列、各行 10px 下边距、两处 110 缩进提示、
/// 「边缘条」复选框仍占标签列；图片行多一行 8px 上间距的选项组。
///
/// 写回全部走 <see cref="SettingsSectionContext.AppearanceChanged"/>（外观字段：标脏 + 清主题身份 +
/// 重建预览），只写当前 <c>context.Settings</c>；Reload 回填，未创建分区不提交。
///
/// 两处联动：
/// · 背景图路径非空时展开「拉伸 / 不透明度」选项组（旧 <c>UpdateContextUiState</c> 的背景图段）；
/// · 系统亚克力时「角处理」整行灰掉并显示提示（旧 <c>UpdateContextUiState</c> 的玻璃段）。
///   毛玻璃开关在「高级」分区，跨分区联动走 <see cref="SettingsSectionContext.VisibilityHub"/>。
/// </summary>
internal sealed class AppearanceBackgroundSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    CardColorPicker _background;
    AppearanceNumberRow _backgroundOpacity;

    TextBox _imagePath;
    StackPanel _imageOptions;
    ComboBox _stretch;
    AppearanceNumberRow _imageOpacity;

    CardFormRow _cornerRow;
    ComboBox _cornerStyle;
    AppearanceNumberRow _cornerRadius;
    TextBlock _cornerHint;
    CardToggle _glassEdge;

    ComboBox _progressShape;
    ComboBox _ringShape;

    CardToggle _edgeBar;
    AppearanceNumberRow _edgeWidth;
    CardColorPicker _edgeColor;
    CardToggle _edgeWipe;
    ComboBox _edgeSide;
    CardFormRow _edgeSideRow;

    ComboBox _projection;

    /// <summary>正在程序化套值（Reload）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.background";

    public override string Title => "背景";

    /// <summary>
    /// 自下而上迁移：接在 legacy 的「CLI 交互面板」之后、「装饰」（40）之前，
    /// 与迁移前页面顺序一致；动效 / 卡片细节 / 高级仍排在后面。
    /// </summary>
    public override int Order => 30;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // ==================== 背景色 / 不透明度 ====================

        _background = NewColorPicker(false, ColorTextMode.StrictRgb, null);
        _background.ValueChanged += value => WriteBackground(value);
        CardFormRow backgroundRow = form.AddRow("背景色", _background);
        backgroundRow.Margin = new Thickness(0, 0, 0, 10);

        _backgroundOpacity = AppearanceNumberRow.Add(
            form, "背景不透明度", null, 0, 0, 1, 0, "0.00",
            (value, notify) => WriteStyle(style => style.BackgroundOpacity = value, notify),
            new Thickness(0, 0, 0, 10));

        // ==================== 背景图片 ====================

        var imageContent = new StackPanel();
        var imageLine = new StackPanel { Orientation = Orientation.Horizontal };
        _imagePath = SettingsSectionControls.HostText(320, new Thickness(0));
        _imagePath.TextChanged += (sender, e) => WriteImagePath();
        imageLine.Children.Add(_imagePath);

        var choose = new Button { Content = "选择…", Margin = new Thickness(8, 0, 0, 0) };
        choose.Click += (sender, e) => ChooseImage();
        imageLine.Children.Add(choose);

        var clear = new Button { Content = "清除", Margin = new Thickness(8, 0, 0, 0) };
        clear.Click += (sender, e) => ClearImage();
        imageLine.Children.Add(clear);
        imageContent.Children.Add(imageLine);

        // 旧 ImageOptionsRow：只有填了图片路径才展开，收起时不影响行高（整段 Visibility）。
        _imageOptions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        _imageOptions.Children.Add(new TextBlock
        {
            Text = "拉伸",
            VerticalAlignment = VerticalAlignment.Center,
        });
        _stretch = SettingsSectionControls.HostCombo(150);
        _stretch.Margin = new Thickness(8, 0, 18, 0);
        _stretch.Items.Add(SettingsSectionControls.HostItem("裁剪填满", "UniformToFill"));
        _stretch.Items.Add(SettingsSectionControls.HostItem("完整显示", "Uniform"));
        _stretch.Items.Add(SettingsSectionControls.HostItem("拉伸填满", "Fill"));
        _stretch.Items.Add(SettingsSectionControls.HostItem("原始大小", "None"));
        _stretch.SelectionChanged += (sender, e) => WriteStretch();
        _imageOptions.Children.Add(_stretch);
        _imageOptions.Children.Add(new TextBlock
        {
            Text = "不透明度",
            VerticalAlignment = VerticalAlignment.Center,
        });

        Slider imageOpacitySlider = SettingsSectionControls.HostSlider(130, 0, 1);
        imageOpacitySlider.Margin = new Thickness(8, 0, 0, 0);
        TextBox imageOpacityBox = SettingsSectionControls.HostText(58, new Thickness(8, 0, 0, 0));
        imageOpacityBox.TextAlignment = TextAlignment.Right;
        _imageOpacity = AppearanceNumberRow.Attach(imageOpacitySlider, imageOpacityBox, "0.00",
            (value, notify) => WriteStyle(style => style.ImageOpacity = value, notify));
        _imageOptions.Children.Add(imageOpacitySlider);
        _imageOptions.Children.Add(imageOpacityBox);

        imageContent.Children.Add(_imageOptions);
        CardFormRow imageRow = form.AddRow("背景图片", imageContent);
        imageRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 角处理 ====================

        var cornerContent = new StackPanel { Orientation = Orientation.Horizontal };
        _cornerStyle = SettingsSectionControls.HostCombo(92);
        _cornerStyle.Margin = new Thickness(0, 0, 10, 0);
        _cornerStyle.Items.Add(SettingsSectionControls.HostItem("圆角", "Round"));
        _cornerStyle.Items.Add(SettingsSectionControls.HostItem("Apple 圆角", "Apple"));
        _cornerStyle.Items.Add(SettingsSectionControls.HostItem("切角", "Cut"));
        _cornerStyle.SelectionChanged += (sender, e) => WriteCornerStyle();
        cornerContent.Children.Add(_cornerStyle);

        Slider cornerSlider = SettingsSectionControls.HostSlider(220, 0, 60);
        TextBox cornerBox = SettingsSectionControls.HostText(58, new Thickness(10, 0, 0, 0));
        cornerBox.TextAlignment = TextAlignment.Right;
        _cornerRadius = AppearanceNumberRow.Attach(cornerSlider, cornerBox, "0",
            (value, notify) => WriteOverlay(overlay => overlay.CornerRadius = Math.Round(value), notify));
        cornerContent.Children.Add(cornerSlider);
        cornerContent.Children.Add(cornerBox);

        _cornerHint = SettingsSectionControls.HostHint(
            "圆角由系统绘制。", new Thickness(10, 0, 0, 0));
        _cornerHint.VerticalAlignment = VerticalAlignment.Center;
        _cornerHint.Visibility = Visibility.Collapsed;
        cornerContent.Children.Add(_cornerHint);

        _cornerRow = form.AddRow("角处理", cornerContent);
        _cornerRow.Margin = new Thickness(0, 0, 0, 10);

        // C8 G0：不抓屏的玻璃边缘光。
        _glassEdge = SettingsSectionControls.HostToggle("启用");
        _glassEdge.ToolTip = "玻璃边缘的高光与内阴影。";
        _glassEdge.Checked += (sender, e) => WriteGlassEdge();
        _glassEdge.Unchecked += (sender, e) => WriteGlassEdge();
        CardFormRow glassEdgeRow = form.AddRow("边缘光", _glassEdge);
        glassEdgeRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 进度条 / 圆环 ====================

        var progressContent = new StackPanel { Orientation = Orientation.Horizontal };
        _progressShape = SettingsSectionControls.HostCombo(92);
        _progressShape.Items.Add(SettingsSectionControls.HostItem("自动", "Auto"));
        _progressShape.Items.Add(SettingsSectionControls.HostItem("直角", "Square"));
        _progressShape.Items.Add(SettingsSectionControls.HostItem("圆角", "Round"));
        _progressShape.Items.Add(SettingsSectionControls.HostItem("分段", "Segmented"));
        _progressShape.SelectionChanged += (sender, e) => WriteShapes();
        progressContent.Children.Add(_progressShape);

        progressContent.Children.Add(new TextBlock
        {
            Text = "圆环",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20, 0, 10, 0),
        });
        _ringShape = SettingsSectionControls.HostCombo(92);
        _ringShape.Items.Add(SettingsSectionControls.HostItem("自动", "Auto"));
        _ringShape.Items.Add(SettingsSectionControls.HostItem("直角", "Square"));
        _ringShape.Items.Add(SettingsSectionControls.HostItem("圆角", "Round"));
        _ringShape.Items.Add(SettingsSectionControls.HostItem("分段", "Segmented"));
        _ringShape.SelectionChanged += (sender, e) => WriteShapes();
        progressContent.Children.Add(_ringShape);

        CardFormRow progressRow = form.AddRow("进度条", progressContent);
        progressRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 边缘条 ====================

        // 旧行是「复选框占 110px 标签列 + 内容列横排」：CardFormRow 的标签列是 TextBlock，
        // 复刻不了，所以这里单独摆两列 Grid（控件本身仍走宿主工厂，棘轮不新增裸控件）。
        // allow-settings-control: 仅此一处两列 Grid，用于复刻旧 XAML 的「标签列复选框」行；
        // CardFormRow 无法把 CardToggle 放进 110px 标签列，拆成两行会改动像素基线。
        var edgeRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        edgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        edgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _edgeBar = SettingsSectionControls.HostToggle("边缘条");
        _edgeBar.VerticalAlignment = VerticalAlignment.Center;
        _edgeBar.Checked += (sender, e) => WriteEdgeBar();
        _edgeBar.Unchecked += (sender, e) => WriteEdgeBar();
        Grid.SetColumn(_edgeBar, 0);
        edgeRow.Children.Add(_edgeBar);

        var edgeContent = new StackPanel { Orientation = Orientation.Horizontal };
        edgeContent.Children.Add(new TextBlock
        {
            Text = "粗细",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        });
        Slider edgeWidthSlider = SettingsSectionControls.HostSlider(120, 1, 10);
        TextBox edgeWidthBox = SettingsSectionControls.HostText(46, new Thickness(8, 0, 18, 0));
        edgeWidthBox.TextAlignment = TextAlignment.Right;
        _edgeWidth = AppearanceNumberRow.Attach(edgeWidthSlider, edgeWidthBox, "0",
            (value, notify) => WriteStyle(style => style.EdgeBarWidth = Math.Round(value), notify));
        edgeContent.Children.Add(edgeWidthSlider);
        edgeContent.Children.Add(edgeWidthBox);

        edgeContent.Children.Add(new TextBlock
        {
            Text = "颜色",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        _edgeColor = NewColorPicker(true, ColorTextMode.Flexible, "空 = 跟随强调色");
        _edgeColor.ValueChanged += value => WriteStyle(style => style.EdgeBarColor = (value ?? "").Trim(), true);
        edgeContent.Children.Add(_edgeColor);

        _edgeWipe = SettingsSectionControls.HostToggle("擦入出场");
        _edgeWipe.Margin = new Thickness(14, 0, 0, 0);
        _edgeWipe.VerticalAlignment = VerticalAlignment.Center;
        _edgeWipe.ToolTip = "边缘条专属：呼出时从边缘条一侧把内容擦出来；关闭边缘条时不生效";
        _edgeWipe.Checked += (sender, e) => WriteEdgeWipe();
        _edgeWipe.Unchecked += (sender, e) => WriteEdgeWipe();
        edgeContent.Children.Add(_edgeWipe);

        Grid.SetColumn(edgeContent, 1);
        edgeRow.Children.Add(edgeContent);
        form.Children.Add(edgeRow);

        // C5：边缘条方向。默认「跟随布局」，只有手动选过一次才固定；
        // 行只在边缘条开启时出现（关掉边缘条就没有方向可言）。
        _edgeSide = SettingsSectionControls.HostCombo(120);
        _edgeSide.HorizontalAlignment = HorizontalAlignment.Left;
        RebuildEdgeSideItems(context.Settings?.Overlay);
        _edgeSide.SelectionChanged += (sender, e) => WriteEdgeSide();
        _edgeSideRow = form.AddRow("方向", _edgeSide);
        _edgeSideRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 投影 ====================

        // 关闭 / 标准 / 柔和：总开关与投影样式合成一个下拉，避免两个勾选框各说一半。
        // 「柔和」= 零偏移的环境阴影（原来的「环境阴影」开关），「标准」= 从上方打光的投影。
        _projection = SettingsSectionControls.HostCombo(150);
        _projection.HorizontalAlignment = HorizontalAlignment.Left;
        _projection.Items.Add(SettingsSectionControls.HostItem("关闭", "Off"));
        _projection.Items.Add(SettingsSectionControls.HostItem("标准", "Standard"));
        _projection.Items.Add(SettingsSectionControls.HostItem("柔和", "Soft"));
        _projection.SelectionChanged += (sender, e) => WriteProjection();
        CardFormRow projectionRow = form.AddRow("投影", _projection);
        projectionRow.Margin = new Thickness(0, 0, 0, 10);

        // 毛玻璃开关在「高级」分区：系统亚克力变化后由页内枢纽通知本分区重算角处理行。
        SettingsSectionVisibilityHub hub = context.VisibilityHub;
        if (hub is not null) hub.Changed += OnPageVisibilityChanged;

        Reload(context.Settings);

        // 配色方案的镜像行按标题找原控件；登记后双向同步（未登记时镜像行直接读写设置树）。
        // M4e 起登记表挂在上下文上，配色方案分区是镜像行的唯一拥有者。
        context.Colors?.RegisterSource("背景色", _background, context.Settings, context.Dark,
            key: "Style.Background");
        context.Colors?.RegisterSource("边缘色", _edgeColor, context.Settings, context.Dark,
            key: "Style.EdgeBarColor");
        return form;
    }

    // ==================== 写回 ====================

    void WriteBackground(string value)
    {
        if (_syncing) return;
        WriteStyle(style => style.Background = (value ?? "").Trim(), true);
    }

    void WriteImagePath()
    {
        if (_syncing) return;

        // 旧 ReadUi 在保存时 Trim；直接写回后逐次 Trim，落盘值一致。
        WriteStyle(style => style.BackgroundImage = (_imagePath.Text ?? "").Trim(), true);
        ApplyImageOptions();
    }

    void ChooseImage()
    {
        if (_context?.PickImageFile is null)
        {
            // 宿主没给文件选择器（无头测试 / 未来换壳）：给出可见提示，不假装成功。
            Log.Warn("背景图片选择不可用：宿主没有提供文件选择回调");
            _context?.SetStatus?.Invoke("当前宿主不支持选择背景图片");
            return;
        }

        string picked = _context.PickImageFile((_imagePath.Text ?? "").Trim());
        if (string.IsNullOrEmpty(picked)) return;   // 取消 / 失败（回调已记日志）

        _imagePath.Text = picked;
        _context.SetStatus?.Invoke("已选择背景图片，点击“保存并应用”生效");
    }

    void ClearImage()
    {
        _imagePath.Text = "";
        _context?.SetStatus?.Invoke("已清除背景图片");
    }

    void WriteStretch()
    {
        if (_syncing) return;

        var item = _stretch.SelectedItem as ComboBoxItem;
        string stretch = Settings.NormalizeStretch(item?.Tag as string);
        WriteStyle(style => style.ImageStretch = stretch, true);
    }

    void WriteGlassEdge()
    {
        if (_syncing) return;
        WriteStyle(style => style.GlassEdge = _glassEdge.IsChecked == true, true);
    }

    void WriteCornerStyle()
    {
        if (_syncing) return;

        var item = _cornerStyle.SelectedItem as ComboBoxItem;
        WriteStyle(style => style.CornerStyle = item?.Tag as string ?? "Round", true);
    }

    void WriteShapes()
    {
        if (_syncing) return;

        string progress = ShapeTag(_progressShape);
        string ring = ShapeTag(_ringShape);
        WriteStyle(style =>
        {
            style.ProgressShape = progress;
            style.RingShape = ring;
        }, true);
    }

    void WriteEdgeBar()
    {
        if (_syncing) return;

        bool enabled = _edgeBar.IsChecked == true;
        WriteStyle(style => style.EdgeBar = enabled, true);
        ApplyEdgeWipeState();
    }

    void WriteEdgeWipe()
    {
        if (_syncing) return;
        WriteStyle(style => style.EdgeBarWipe = _edgeWipe.IsChecked == true, true);
    }

    /// <summary>
    /// 方向选项随布局方式重建（设计 D11）：自由布局下没有整齐的「左/右/上/下边条」语义，
    /// 多加「自动（左右）/ 自动（上下）」两档，由卡片中心到工作区四边的距离逐卡决定；
    /// 非自由布局只列五档，两个自动值保留在字段里但不显示、也不写回。
    /// </summary>
    void RebuildEdgeSideItems(OverlaySettings overlay)
    {
        if (_edgeSide is null) return;
        bool free = Settings.IsFreeLayout(Settings.NormalizeLayoutMode(overlay?.LayoutMode));
        bool wasSyncing = _syncing;
        _syncing = true;
        try
        {
            _edgeSide.Items.Clear();
            if (free)
            {
                _edgeSide.Items.Add(SettingsSectionControls.HostItem("自动（左右）", Settings.EdgeBarSideAutoHorizontal));
                _edgeSide.Items.Add(SettingsSectionControls.HostItem("自动（上下）", Settings.EdgeBarSideAutoVertical));
            }
            else
            {
                _edgeSide.Items.Add(SettingsSectionControls.HostItem("跟随布局", Settings.EdgeBarSideAuto));
            }
            _edgeSide.Items.Add(SettingsSectionControls.HostItem("左", Settings.EdgeBarSideLeft));
            _edgeSide.Items.Add(SettingsSectionControls.HostItem("右", Settings.EdgeBarSideRight));
            _edgeSide.Items.Add(SettingsSectionControls.HostItem("上", Settings.EdgeBarSideTop));
            _edgeSide.Items.Add(SettingsSectionControls.HostItem("下", Settings.EdgeBarSideBottom));
        }
        finally
        {
            _syncing = wasSyncing;
        }
    }

    void WriteEdgeSide()
    {
        if (_syncing) return;
        string side = Settings.NormalizeEdgeBarSideFull((_edgeSide?.SelectedItem as ComboBoxItem)?.Tag as string);
        WriteStyle(style => style.EdgeBarSide = side, true);
    }

    void WriteProjection()
    {
        if (_syncing) return;

        // 0 关闭 / 1 标准 / 2 柔和：总开关落在 Overlay.Shadow，样式落在 Endfield.Shadow。
        int index = _projection?.SelectedIndex ?? 1;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        style.Endfield ??= new EndfieldStyleSettings();
        style.Endfield.Shadow = index == 2;
        _context.Settings.Overlay ??= new OverlaySettings();
        _context.Settings.Overlay.Shadow = index != 0;
        _context.AppearanceChanged?.Invoke();
    }

    void WriteStyle(Action<StyleSettings> write, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        write(style);
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteOverlay(Action<OverlaySettings> write, bool notify)
    {
        Settings settings = _context?.Settings;
        if (settings is null) return;

        settings.Overlay ??= new OverlaySettings();
        write(settings.Overlay);
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    // ==================== 联动 / 回填 ====================

    /// <summary>背景图路径为空时整组选项收起（旧 UpdateContextUiState 的背景图段）。</summary>
    void ApplyImageOptions()
    {
        if (_imageOptions is null) return;
        _imageOptions.Visibility = !string.IsNullOrWhiteSpace(_imagePath?.Text)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>系统亚克力的圆角由 DWM 底板决定：整行灰掉并显示提示（旧 UpdateContextUiState 的玻璃段）。</summary>
    void ApplyCornerState()
    {
        if (_cornerRow is null) return;

        StyleSettings style = _context?.Settings?.Style;
        bool systemAcrylic = style is not null
            && style.Acrylic
            && string.Equals(Settings.NormalizeGlassMode(style.GlassMode), "System",
                             StringComparison.OrdinalIgnoreCase);

        _cornerRow.IsEnabled = !systemAcrylic;
        _cornerRow.Opacity = systemAcrylic ? 0.55 : 1.0;
        _cornerHint.Visibility = systemAcrylic ? Visibility.Visible : Visibility.Collapsed;
    }

    void ApplyEdgeWipeState()
    {
        bool enabled = _edgeBar?.IsChecked == true;
        if (_edgeWipe is not null) _edgeWipe.IsEnabled = enabled;
        if (_edgeSideRow is not null)
            _edgeSideRow.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnPageVisibilityChanged(object sender, EventArgs e) => ApplyCornerState();

    static int EdgeSideIndex(string side, bool free) => free ? side switch
    {
        Settings.EdgeBarSideLeft => 2,
        Settings.EdgeBarSideRight => 3,
        Settings.EdgeBarSideTop => 4,
        Settings.EdgeBarSideBottom => 5,
        string value when string.Equals(value, Settings.EdgeBarSideAutoVertical, StringComparison.Ordinal) => 1,
        _ => 0
    } : side switch
    {
        Settings.EdgeBarSideLeft => 1,
        Settings.EdgeBarSideRight => 2,
        Settings.EdgeBarSideTop => 3,
        Settings.EdgeBarSideBottom => 4,
        _ => 0
    };

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _background is null) return;

        OverlaySettings overlay = settings.Overlay;
        _syncing = true;
        try
        {
            _background.Value = style.Background ?? "";
            _backgroundOpacity.SetValue(style.BackgroundOpacity);
            _imagePath.Text = style.BackgroundImage ?? "";
            _stretch.SelectedIndex = StretchIndex(style.ImageStretch);
            _imageOpacity.SetValue(style.ImageOpacity);
            _cornerStyle.SelectedIndex = string.Equals(style.CornerStyle, "Cut", StringComparison.OrdinalIgnoreCase)
                ? 2 : string.Equals(style.CornerStyle, "Apple", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _cornerRadius.SetValue(overlay?.CornerRadius ?? 0);
            _glassEdge.IsChecked = style.GlassEdge;
            _progressShape.SelectedIndex = ShapeIndex(style.ProgressShape);
            _ringShape.SelectedIndex = ShapeIndex(style.RingShape);
            _edgeBar.IsChecked = style.EdgeBar;
            _edgeWidth.SetValue(style.EdgeBarWidth);
            _edgeColor.Value = style.EdgeBarColor ?? "";
            _edgeWipe.IsChecked = style.EdgeBarWipe;
            bool freeEdge = Settings.IsFreeLayout(Settings.NormalizeLayoutMode(overlay?.LayoutMode));
            RebuildEdgeSideItems(overlay);
            _edgeSide.SelectedIndex = EdgeSideIndex(Settings.NormalizeEdgeBarSideFull(style.EdgeBarSide), freeEdge);
            // 关闭 / 标准 / 柔和：总开关关掉时一律显示「关闭」，否则看投影样式。
            _projection.SelectedIndex = overlay?.Shadow != true
                ? 0 : style.Endfield?.Shadow == true ? 2 : 1;
        }
        finally
        {
            _syncing = false;
        }

        ApplyImageOptions();
        ApplyCornerState();
        ApplyEdgeWipeState();
    }

    public override void RefreshAppearance(StyleSettings style)
    {
        if (_background is null) return;

        ApplyPickerSkin(_background, style);
        ApplyPickerSkin(_edgeColor, style);
        ApplyCornerState();
    }

    public override void CommitPendingEdits()
    {
        _background?.CommitPendingEdits();
        _backgroundOpacity?.CommitPendingEdits();
        _imageOpacity?.CommitPendingEdits();
        _cornerRadius?.CommitPendingEdits();
        _edgeWidth?.CommitPendingEdits();
        _edgeColor?.CommitPendingEdits();
    }

    // ==================== 小工具 ====================

    CardColorPicker NewColorPicker(bool allowEmpty, ColorTextMode mode, string hint) =>
        new(null, "")
        {
            Layout = ColorFieldLayout.Fixed248,
            AllowEmpty = allowEmpty,
            Hint = hint,
            Mode = mode,
            Dark = _context?.Dark == true,
        };

    void ApplyPickerSkin(CardColorPicker picker, StyleSettings style)
    {
        if (picker is null) return;
        picker.Dark = _context?.Dark == true;
        if (style is not null) picker.ApplyStyle(style, 8);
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

    /// <summary>Auto=0 / Square=1 / Round=2 / Segmented=3，与迁移前 ShapeIndex 一致。</summary>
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
        var item = combo?.SelectedItem as ComboBoxItem;
        return Settings.NormalizeShape(item?.Tag as string);
    }
}
