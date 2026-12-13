using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 行为 → 窗口 ====================

/// <summary>
/// 行为 ·「窗口」分区（M1 试点）：显示模式、锚点 / 位置、固定宽度。
///
/// 为什么显示模式 / 锚点两行用「整行 StackPanel + Grid 跨列」而不是 AddRow 的 110 标签列：
/// 迁移前这两行就是横向 StackPanel（标签宽度由文字自然决定），只有「固定宽度」是 110 标签列；
/// 验收要求行为页截图与迁移前逐字节一致，所以整行控件借用行容器但内容跨两列。
/// 固定宽度行走宿主档位的 110 标签列；它的提示在旧页是 Grid 外的独立元素（间距 2），
/// 也保留为独立元素，避免 Grid 分数行高在 UseLayoutRounding 下把提示顶高 1px。
/// </summary>
internal sealed class BehaviorWindowSection : SettingsSectionBase, ISettingsAnchorSync, ISettingsDeviceOptionsReceiver
{
    SettingsSectionContext _context;
    ComboBox _displayMode;
    ComboBox _backgroundSaving;
    CardToggle _sequentialMotion;
    ComboBox _monitor;
    StackPanel _anchorRow;
    TextBox _xBox;
    TextBox _yBox;
    Slider _fixedWidthSlider;
    TextBox _fixedWidthValue;
    bool _syncing;

    public override string Id => "behavior.window";

    public override string Title => "窗口";

    public override int Order => 10;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        SettingsSectionControls.AddWholeRow(form, BuildDisplayModeRow(), new Thickness(0, 0, 0, 8));
        SettingsSectionControls.AddWholeRow(form, BuildBackgroundSavingRow(), new Thickness(0, 0, 0, 8));

        // J4-A2 D4：逐卡串行。与「动效」总开关（外观 → 动效）是两层：总开关关掉则整叠不动，
        // 这里只决定多卡同时改位置时是一起动还是一张一张动；单卡还能用卡片页的「动效」静音。
        _sequentialMotion = SettingsSectionControls.HostToggle("逐卡动画");
        _sequentialMotion.ToolTip = "卡片换边或整体显隐时按顺序一张一张播放，不再同时动";
        _sequentialMotion.Checked += (sender, e) => WriteSequentialMotion();
        _sequentialMotion.Unchecked += (sender, e) => WriteSequentialMotion();
        SettingsSectionControls.AddWholeRow(form, _sequentialMotion, new Thickness(0, 0, 0, 8));

        SettingsSectionControls.AddWholeRow(form, BuildAnchorRow(), new Thickness(0, 4, 0, 0));
        TextBlock anchorHint = form.AddDescription("第一张卡片对齐锚点，其余按间距向下。");
        anchorHint.Margin = new Thickness(0, 6, 0, 0);

        BuildFixedWidthRow(form);

        Reload(context.Settings);
        return form;
    }

    FrameworkElement BuildDisplayModeRow()
    {
        _displayMode = SettingsSectionControls.HostCombo(160);
        // 顺序即语义：0 仅桌面 / 1 普通 / 2 置顶。字符串枚举落盘，避免三态再退化成 bool。
        _displayMode.Items.Add(SettingsSectionControls.HostItem("仅桌面"));
        _displayMode.Items.Add(SettingsSectionControls.HostItem("普通"));
        _displayMode.Items.Add(SettingsSectionControls.HostItem("置顶"));
        _displayMode.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Overlay is null) return;
            _context.Settings.Overlay.DisplayMode = _displayMode.SelectedIndex switch
            {
                0 => Settings.DisplayModeDesktop,
                1 => Settings.DisplayModeNormal,
                _ => Settings.DisplayModeTopmost
            };
            _context.Changed?.Invoke();
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = "显示模式",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        });
        row.Children.Add(_displayMode);
        return row;
    }

    FrameworkElement BuildBackgroundSavingRow()
    {
        _backgroundSaving = SettingsSectionControls.HostCombo(160);
        _backgroundSaving.Items.Add(SettingsSectionControls.HostItem("关闭"));
        _backgroundSaving.Items.Add(SettingsSectionControls.HostItem("仅动效"));
        _backgroundSaving.Items.Add(SettingsSectionControls.HostItem("全部"));
        _backgroundSaving.ToolTip = "卡片被其他窗口完全遮住时：仅动效停动画，全部连视频与数据刷新一起停。";
        _backgroundSaving.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Behavior is null) return;
            _context.Settings.Behavior.BackgroundSaving = _backgroundSaving.SelectedIndex switch
            {
                1 => Settings.BackgroundSavingAnimations,
                2 => Settings.BackgroundSavingAll,
                _ => Settings.BackgroundSavingOff
            };
            _context.Changed?.Invoke();
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = "后台节省",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        });
        row.Children.Add(_backgroundSaving);
        return row;
    }

    void WriteSequentialMotion()
    {
        if (_syncing || _context?.Settings?.Behavior is null) return;
        _context.Settings.Behavior.SequentialCardMotion = _sequentialMotion.IsChecked == true;
        _context.Changed?.Invoke();
    }

    FrameworkElement BuildAnchorRow()
    {
        _monitor = SettingsSectionControls.HostCombo(180);
        _monitor.Margin = new Thickness(8, 0, 16, 0);
        _monitor.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Overlay is null) return;
            int monitor = Math.Max(0, _monitor.SelectedIndex);
            _context.Settings.Overlay.Monitor = monitor;
            // G-14：序号会随显示器拓扑变化，落盘同时记设备名作为持久身份。
            _context.Settings.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);
            _context.Changed?.Invoke();
        };

        _xBox = SettingsSectionControls.HostText(70, new Thickness(8, 0, 16, 0));
        _yBox = SettingsSectionControls.HostText(70, new Thickness(8, 0, 16, 0));
        // X / Y 只标脏，真正提交在 CommitPendingEdits（与旧页「保存时解析」语义一致，避免半截数字写进设置树）。
        _xBox.TextChanged += (sender, e) => MarkTextEdited();
        _yBox.TextChanged += (sender, e) => MarkTextEdited();

        var apply = new Button { Content = "应用位置" };
        apply.Click += ApplyPositionClick;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = "锚点", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_monitor);
        row.Children.Add(new TextBlock { Text = "X", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_xBox);
        row.Children.Add(new TextBlock { Text = "Y", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_yBox);
        row.Children.Add(apply);
        _anchorRow = row;
        return row;
    }

    void BuildFixedWidthRow(CardSettingsForm form)
    {
        _fixedWidthSlider = SettingsSectionControls.HostSlider(260, 0, 4000);
        _fixedWidthValue = SettingsSectionControls.HostText(58, new Thickness(10, 0, 0, 0));
        _fixedWidthValue.TextAlignment = TextAlignment.Right;
        // 滑块只有一个 ValueChanged 出口（BindFixedWidthValue 内挂），避免两次写树 / 两次标脏。
        BindFixedWidthValue();

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_fixedWidthSlider);
        row.Children.Add(_fixedWidthValue);

        CardFormRow formRow = form.AddRow("固定宽度", row);
        // 旧页这一行的上边距是 12、下边距 0。
        formRow.Margin = new Thickness(0, 12, 0, 0);
        // 提示在旧页是独立于 Grid 的兄弟元素；放进行容器会让 Grid 的分数行高按未取整值
        // 参与 UseLayoutRounding，提示比迁移前高 1px。保留独立元素复刻像素（间距仍是 2）。
        TextBlock widthHint = form.AddDescription("0 = 自适应。");
        widthHint.Margin = new Thickness(110, 2, 0, 0);
    }

    /// <summary>
    /// 滑块旁的数字框：可点击直接输入，回车/失焦生效（复刻宿主 BindNumberBox 的口径）。
    /// 滑块与数字框共用 <see cref="OnFixedWidthSliderChanged"/> 一个出口：过去滑块同时挂两个
    /// ValueChanged（一个同步文本、一个写树），拖动一次会写两遍设置树并标脏两次（阶段 2 修复 M-3）。
    /// </summary>
    void BindFixedWidthValue()
    {
        _fixedWidthSlider.ValueChanged += OnFixedWidthSliderChanged;

        void Commit()
        {
            if (_syncing) return;
            if (!double.TryParse((_fixedWidthValue.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.CurrentCulture, out double value))
            {
                _fixedWidthValue.Text = _fixedWidthSlider.Value.ToString("0", CultureInfo.InvariantCulture);
                return;
            }

            value = Math.Max(_fixedWidthSlider.Minimum, Math.Min(_fixedWidthSlider.Maximum, value));
            _syncing = true;
            try
            {
                _fixedWidthSlider.Value = value;
                _fixedWidthValue.Text = _fixedWidthSlider.Value.ToString("0", CultureInfo.InvariantCulture);
            }
            finally
            {
                _syncing = false;
            }
            WriteFixedWidth();
        }

        _fixedWidthValue.LostFocus += (sender, e) => Commit();
        _fixedWidthValue.KeyDown += (sender, e) =>
        {
            if (e.Key != Key.Enter) return;
            Commit();
            e.Handled = true;
            Keyboard.ClearFocus();
        };
        _fixedWidthValue.GotFocus += (sender, e) => _fixedWidthValue.SelectAll();
        _fixedWidthValue.Text = _fixedWidthSlider.Value.ToString("0", CultureInfo.InvariantCulture);
    }

    void OnFixedWidthSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing) return;

        _syncing = true;
        try
        {
            if (!_fixedWidthValue.IsKeyboardFocusWithin)
                _fixedWidthValue.Text = _fixedWidthSlider.Value.ToString("0", CultureInfo.InvariantCulture);
            WriteFixedWidth();
        }
        finally
        {
            _syncing = false;
        }
    }

    void WriteFixedWidth()
    {
        if (_context?.Settings?.Style is null) return;
        _context.Settings.Style.FixedWidth = Math.Round(_fixedWidthSlider.Value);
        _context.Changed?.Invoke();
    }

    void MarkTextEdited()
    {
        if (_syncing) return;
        _context?.Changed?.Invoke();
    }

    void ApplyPositionClick(object sender, RoutedEventArgs e)
    {
        // A3-06：解析口径收口到 CardNumberInput.TryParseNumber（当前区域 + 不变区域两遍）；
        // 解析失败不再拿 48 这类兜底值硬移窗口，而是把原因写进状态行。
        bool xOk = TryReadPosition(_xBox, "X", out double x);
        bool yOk = TryReadPosition(_yBox, "Y", out double y);
        if (!xOk || !yOk)
        {
            _context?.SetStatus?.Invoke("叠层锚点需要数字，未移动；请检查 X / Y 输入");
            return;
        }

        int monitor = Math.Max(0, _monitor.SelectedIndex);

        _context?.OnPosition?.Invoke(x, y, monitor);
        if (_context?.Settings?.Overlay is not null)
        {
            // 旧页点击后设置树要等保存才更新；模块直接写回，保存时不再依赖逐控件读取。
            _context.Settings.Overlay.Monitor = monitor;
            _context.Settings.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);
            _context.Settings.Overlay.X = x;
            _context.Settings.Overlay.Y = y;
        }
        _context?.SetStatus?.Invoke($"叠层已移动到 X={x} Y={y}");
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Overlay is null || settings.Style is null || _displayMode is null || _sequentialMotion is null) return;

        _syncing = true;
        try
        {
            string mode = Settings.NormalizeDisplayMode(settings.Overlay.DisplayMode);
            _displayMode.SelectedIndex = mode switch
            {
                Settings.DisplayModeDesktop => 0,
                Settings.DisplayModeNormal => 1,
                _ => 2
            };
            _backgroundSaving.SelectedIndex = Settings.NormalizeBackgroundSaving(settings.Behavior.BackgroundSaving) switch
            {
                Settings.BackgroundSavingAnimations => 1,
                Settings.BackgroundSavingAll => 2,
                _ => 0
            };
            _sequentialMotion.IsChecked = settings.Behavior is null || settings.Behavior.SequentialCardMotion;
            FillMonitors(settings.Overlay.Monitor);
            // DPI 换算后的锚点包含小数；回填必须能无损读回，否则首次预览就会制造位置修改。
            _xBox.Text = settings.Overlay.X.ToString("R", CultureInfo.CurrentCulture);
            _yBox.Text = settings.Overlay.Y.ToString("R", CultureInfo.CurrentCulture);
            _fixedWidthSlider.Value = settings.Style.FixedWidth;
            _fixedWidthValue.Text = settings.Style.FixedWidth.ToString("0", CultureInfo.InvariantCulture);

            // 自由布局的位置由每张卡的 Placement 决定，叠层 X/Y/显示器不再有语义（设计 §6）：
            // 整行置灰，值保留在树里不写回、不迁移，切回纵向 / 横向时原样可用。
            bool free = Settings.IsFreeLayout(Settings.NormalizeLayoutMode(settings.Overlay.LayoutMode));
            if (_anchorRow is not null)
            {
                _anchorRow.IsEnabled = !free;
                _anchorRow.Opacity = free ? 0.5 : 1.0;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    public override void CommitPendingEdits()
    {
        Settings settings = _context?.Settings;
        if (settings?.Overlay is null || settings.Style is null || _xBox is null) return;

        // 自由布局下锚点行是只读的：别把上一次遗留的 X/Y 文本写回设置树。
        if (!Settings.IsFreeLayout(Settings.NormalizeLayoutMode(settings.Overlay.LayoutMode)))
        {
            // A3-06：同口径复用共享解析器；某轴解析失败就保留原值并把原因写进状态行，
            // 不再静默回落到旧值（保存看起来成功、实际没生效的来源）。
            bool xOk = TryReadPosition(_xBox, "X", out double x);
            bool yOk = TryReadPosition(_yBox, "Y", out double y);
            if (xOk) settings.Overlay.X = x;
            if (yOk) settings.Overlay.Y = y;
            if (!xOk || !yOk)
                _context?.SetStatus?.Invoke("叠层锚点有非数字输入，已保留原值；请检查 X / Y");
            int monitor = Math.Max(0, _monitor.SelectedIndex);
            settings.Overlay.Monitor = monitor;
            settings.Overlay.MonitorDevice = ScreenGeometry.DeviceNameOf(monitor);
        }

        // 数字框可能还没失焦就被点了「保存」：这里补一次钳制与回填，别把半截输入丢掉。
        if (double.TryParse((_fixedWidthValue.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.CurrentCulture, out double width))
        {
            width = Math.Max(_fixedWidthSlider.Minimum, Math.Min(_fixedWidthSlider.Maximum, width));
            settings.Style.FixedWidth = Math.Round(width);
            _syncing = true;
            try
            {
                _fixedWidthSlider.Value = width;
                _fixedWidthValue.Text = width.ToString("0", CultureInfo.InvariantCulture);
            }
            finally
            {
                _syncing = false;
            }
        }
        else
        {
            // 半截输入（"-" / "abc"）不写设置树，但要把数字框恢复成滑块当前值，
            // 与旧 BindNumberBox 的非法输入处理一致。
            _fixedWidthValue.Text = _fixedWidthSlider.Value.ToString("0", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// 外观令牌变化与本分区无关：窗口几何 / 固定宽度 / 锚点都不参与外观预览，
    /// 这里刻意保持空实现，绝不走 <c>Reload</c>（那会覆盖用户尚未失焦的 X/Y 输入）。
    /// </summary>
    public override void RefreshAppearance(StyleSettings style)
    {
    }

    /// <summary>
    /// 把叠层的实时锚点同步到「显示器 / X / Y」输入框（旧 <c>SettingsWindow.SyncAnchor</c> 的模块版本）。
    /// 拖动叠层和保存设置之后都会调用；这里只更新界面，写设置树走 CommitPendingEdits / 保存链路。
    /// </summary>
    public void SyncAnchor(double x, double y, int monitor)
    {
        if (_xBox is null) return;

        bool old = _syncing;
        _syncing = true;
        try
        {
            _xBox.Text = x.ToString("R", CultureInfo.CurrentCulture);
            _yBox.Text = y.ToString("R", CultureInfo.CurrentCulture);
            if (_monitor.Items.Count > 0)
            {
                // G-14：序号越界不能静默钳到最后一台（那是另一台显示器）。这里只是显示同步，
                // 回退到主屏并留一条日志，持久身份仍由设备名决定。
                if (monitor < 0 || monitor >= _monitor.Items.Count)
                {
                    Log.Warn($"同步显示器下拉框时序号 {monitor} 越界（共 {_monitor.Items.Count} 台），显示为主屏");
                    monitor = 0;
                }
                _monitor.SelectedIndex = monitor;
            }
        }
        finally
        {
            _syncing = old;
        }
    }

    /// <summary>后台显示器快照到位：只重填选项，不重读 X / Y（用户可能正在输入）。</summary>
    public void RefreshDeviceOptions()
    {
        if (_monitor is null) return;

        bool old = _syncing;
        _syncing = true;
        try
        {
            FillMonitors(_context?.Settings?.Overlay?.Monitor ?? 0);
        }
        finally
        {
            _syncing = old;
        }
    }

    void FillMonitors(int current)
    {
        (IReadOnlyList<string> items, int index) = _context.Devices.GetMonitorOptions(current);
        _monitor.ItemsSource = items;
        _monitor.SelectedIndex = index;
    }

    /// <summary>
    /// 读锚点输入框：解析口径统一走 <see cref="CardNumberInput.TryParseNumber"/>（A3-06），
    /// 失败只记日志，状态行文案由调用方按场景决定，避免各处再写一套 CultureInfo 回落。
    /// </summary>
    bool TryReadPosition(TextBox box, string axis, out double value)
    {
        if (CardNumberInput.TryParseNumber(box?.Text, out value)) return true;
        Log.Warn($"叠层锚点 {axis} 不是数字（「{box?.Text}」），本次输入被忽略");
        return false;
    }
}

// ==================== 行为 → 启动 ====================

/// <summary>
/// 行为 ·「启动」分区：开机自启、启动最小化、托盘图标。
/// 三个开关沿用迁移前的整行文案与 8px 下边距；托盘关闭时「启动后最小化」不可用（值保留）。
/// </summary>
internal sealed class BehaviorStartupSection : SettingsSectionBase
{
    SettingsSectionContext _context;
    CardToggle _autoStart;
    CardToggle _startMin;
    CardToggle _tray;
    bool _syncing;

    public override string Id => "behavior.startup";

    public override string Title => "启动";

    public override int Order => 20;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _autoStart = SettingsSectionControls.HostToggle("开机自动启动");
        _autoStart.Checked += (sender, e) => WriteAutoStart();
        _autoStart.Unchecked += (sender, e) => WriteAutoStart();
        SettingsSectionControls.AddWholeRow(form, _autoStart, new Thickness(0, 0, 0, 8));

        _startMin = SettingsSectionControls.HostToggle("启动后最小化到托盘");
        _startMin.Checked += (sender, e) => WriteStartMin();
        _startMin.Unchecked += (sender, e) => WriteStartMin();
        SettingsSectionControls.AddWholeRow(form, _startMin, new Thickness(0, 0, 0, 8));

        _tray = SettingsSectionControls.HostToggle("显示托盘图标");
        _tray.Checked += (sender, e) => WriteTray();
        _tray.Unchecked += (sender, e) => WriteTray();
        SettingsSectionControls.AddWholeRow(form, _tray, new Thickness(0, 0, 0, 8));

        Reload(context.Settings);
        return form;
    }

    void WriteAutoStart()
    {
        if (_syncing || _context?.Settings?.Behavior is null) return;
        _context.Settings.Behavior.AutoStart = _autoStart.IsChecked == true;
        _context.Changed?.Invoke();
    }

    void WriteStartMin()
    {
        if (_syncing || _context?.Settings?.Behavior is null) return;
        _context.Settings.Behavior.StartMinimized = _startMin.IsChecked == true;
        _context.Changed?.Invoke();
    }

    void WriteTray()
    {
        if (_context?.Settings?.Behavior is null) return;

        // 托盘关闭时「启动后最小化到托盘」无处可去：只禁用不隐藏，值保留，重新开托盘即可复用。
        _startMin.IsEnabled = _tray.IsChecked == true;
        if (_syncing) return;
        _context.Settings.Behavior.TrayEnabled = _tray.IsChecked == true;
        _context.Changed?.Invoke();
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Behavior is null || _autoStart is null) return;

        _syncing = true;
        try
        {
            _autoStart.IsChecked = settings.Behavior.AutoStart;
            _startMin.IsChecked = settings.Behavior.StartMinimized;
            _tray.IsChecked = settings.Behavior.TrayEnabled;
            _startMin.IsEnabled = _tray.IsChecked == true;
        }
        finally
        {
            _syncing = false;
        }
    }
}

// ==================== 行为 → 诊断 ====================

/// <summary>
/// 行为 ·「诊断」分区：日志等级。下拉项顺序与迁移前一致；提示保持 110 缩进 + 4px 间距。
/// </summary>
internal sealed class BehaviorDiagnosticsSection : SettingsSectionBase
{
    SettingsSectionContext _context;
    ComboBox _logLevel;
    bool _syncing;

    public override string Id => "behavior.diagnostics";

    public override string Title => "诊断";

    public override int Order => 30;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _logLevel = SettingsSectionControls.HostCombo(180);
        _logLevel.HorizontalAlignment = HorizontalAlignment.Left;
        _logLevel.Items.Add(SettingsSectionControls.HostItem("调试", "Debug"));
        _logLevel.Items.Add(SettingsSectionControls.HostItem("常规", "Info"));
        _logLevel.Items.Add(SettingsSectionControls.HostItem("警告", "Warn"));
        _logLevel.Items.Add(SettingsSectionControls.HostItem("错误", "Error"));
        _logLevel.SelectionChanged += (sender, e) =>
        {
            if (_syncing || _context?.Settings?.Behavior is null) return;
            _context.Settings.Behavior.LogLevel = SelectedLogLevel();
            _context.Changed?.Invoke();
        };

        CardFormRow row = form.AddRow(
            "日志等级", _logLevel,
            "调试会记录取图、媒体、插件加载等详细过程；日常用常规，排查问题再临时调低。",
            4);
        // 旧页这一行没有上下外边距（组间距由折叠头承担）；提示间距 4 由 hintSpacing 复刻。
        row.Margin = new Thickness(0);

        Reload(context.Settings);
        return form;
    }

    string SelectedLogLevel()
    {
        var item = _logLevel.SelectedItem as ComboBoxItem;
        return Settings.NormalizeLogLevel(item is null ? null : item.Tag as string);
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Behavior is null || _logLevel is null) return;

        _syncing = true;
        try
        {
            _logLevel.SelectedIndex = LogLevelIndex(settings.Behavior.LogLevel);
        }
        finally
        {
            _syncing = false;
        }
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
}

// ==================== 行为 → 文件 ====================

/// <summary>
/// 行为 ·「文件」分区：配置文件路径 + 打开配置目录 / 日志。
/// 路径是只读展示；按钮沿用宿主 Button 隐式样式与迁移前的 0/8 边距。
/// </summary>
internal sealed class BehaviorFilesSection : SettingsSectionBase
{
    SettingsSectionContext _context;
    TextBlock _pathText;

    public override string Id => "behavior.files";

    public override string Title => "文件";

    public override int Order => 40;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        var pathRow = new StackPanel { Orientation = Orientation.Horizontal };
        pathRow.Children.Add(new TextBlock { Text = "配置文件：", VerticalAlignment = VerticalAlignment.Center });
        _pathText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        _pathText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        pathRow.Children.Add(_pathText);
        SettingsSectionControls.AddWholeRow(form, pathRow, new Thickness(0));

        var openConfig = new Button { Content = "打开配置目录", Margin = new Thickness(0, 0, 8, 0) };
        openConfig.Click += (sender, e) => OpenWithExplorer("", ConfigStore.Path);
        var openLog = new Button { Content = "打开日志" };
        openLog.Click += (sender, e) => OpenWithExplorer("/select,", Log.FilePath);

        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal };
        buttonRow.Children.Add(openConfig);
        buttonRow.Children.Add(openLog);
        SettingsSectionControls.AddWholeRow(form, buttonRow, new Thickness(0, 8, 0, 0));

        Reload(context.Settings);
        return form;
    }

    public override void Reload(Settings settings)
    {
        if (_pathText is null) return;
        _pathText.Text = ConfigStore.Path;
    }

    /// <summary>打开资源管理器；失败要同时进日志与状态行，否则按钮看起来像「点了没反应」。</summary>
    void OpenWithExplorer(string arguments, string path)
    {
        try
        {
            if (arguments.Length == 0)
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{System.IO.Path.GetDirectoryName(path)}\"")
                {
                    UseShellExecute = true,
                });
            else
                Process.Start(new ProcessStartInfo("explorer.exe", $"{arguments}\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"打开资源管理器失败: {ex.Message}");
            _context?.SetStatus?.Invoke($"打开资源管理器失败：{ex.Message}");
        }
    }
}
