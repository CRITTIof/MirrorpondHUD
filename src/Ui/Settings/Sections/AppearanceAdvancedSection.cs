using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 高级 ====================

/// <summary>
/// 外观 ·「高级」分区（阶段 2 M4a，自下而上迁移的第一个分区）：毛玻璃开关、玻璃实现、
/// 模糊强度 / 刷新帧率与取图方式。
///
/// 几何照抄迁移前 XAML：110px 标签列、首行 6px 上边距、各段 10px 下边距、
/// 末段 12px 上边距；唯一的布局来源变化是旧页的 <c>SectionTitle</c> 会被自动包成 Expander，
/// 现在由 <see cref="SettingsSectionHost"/> 直接承载——两边组标题 / 组间距都来自
/// <c>SettingsSection</c> 样式，所以底部「高级」组的像素位置不变。
///
/// 写回：玻璃属于外观，改动走 <see cref="SettingsSectionContext.AppearanceChanged"/>
/// （标脏 + 清主题身份 + 重建预览），不能走 <c>Changed</c>（阶段 2 修复 C-1）。
///
/// 联动有两层：
/// · 分区内：毛玻璃关闭时整段选项隐藏；玻璃实现决定模糊 / 帧率是否可调与取图方式显隐；
/// · 页内：系统亚克力时「圆角」行要灰掉。圆角行已迁进「背景」分区，所以只通过
///   <see cref="SettingsSectionContext.VisibilityHub"/> 广播，让背景分区按设置树重算，
///   模块不直接摸别的分区控件。
/// </summary>
internal sealed class AppearanceAdvancedSection : SettingsSectionBase
{
    SettingsSectionContext _context;
    CardToggle _acrylic;
    StackPanel _options;
    ComboBox _mode;
    TextBlock _modeHint;
    CardFormRow _blurRow;
    Slider _blur;
    TextBox _blurValue;
    CardFormRow _fpsRow;
    Slider _fps;
    TextBox _fpsValue;
    CardFormRow _sourceRow;
    ComboBox _source;
    CardFormRow _lensRow;
    ComboBox _lens;

    /// <summary>正在程序化套值（Reload / 数字框回填）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.advanced";

    public override string Title => "高级";

    /// <summary>
    /// 外观页最后一个分区（迁移前页底位置）。M4e 起 11 个分区全部迁完，Order 90 仍排在
    /// 「卡片细节」（70）之后，留出 100 的余量给将来的新分区。
    /// </summary>
    public override int Order => 90;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // 旧页是裸 CheckBox + 下边距 4；沿用宿主开关（CardToggle + 清卡片本地取值），
        // 行容器承担 110 标签列与行距（行为 / 数据源页同一口径）。
        _acrylic = SettingsSectionControls.HostToggle("毛玻璃背景");
        _acrylic.Checked += (sender, e) => AcrylicChanged();
        _acrylic.Unchecked += (sender, e) => AcrylicChanged();
        SettingsSectionControls.AddWholeRow(form, _acrylic, new Thickness(0, 0, 0, 4));

        // 选项整段显隐由毛玻璃开关控制（旧 XAML 的 GlassOptionsPanel）。
        // 里面用嵌套表单而不是手摆 Grid：行容器就是旧页的 110px 标签列。
        _options = new StackPanel { Orientation = Orientation.Vertical };
        var options = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        _mode = SettingsSectionControls.HostCombo(300);
        _mode.HorizontalAlignment = HorizontalAlignment.Left;
        _mode.Items.Add(ModeItem("系统亚克力", "System", "accent 底板，不抓屏"));
        _mode.Items.Add(ModeItem("桌面取样", "DesktopFeed", "截屏 + 模糊，卡片不进截图"));
        _mode.Items.Add(ModeItem("兼容", "Compat", "截屏取样，CPU 模糊"));
        _mode.SelectionChanged += (sender, e) => ModeChanged();
        CardFormRow modeRow = options.AddRow("玻璃实现", _mode);
        modeRow.Margin = new Thickness(0, 6, 0, 10);

        // 这一条在旧页是 FontSize=12 + TextSecondary 的行内说明（不是 Hint 样式），
        // 保留本地字号与动态前景，避免外观包替换 Hint 时这条文案跟着漂移。
        _modeHint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        _modeHint.FontSize = 12;
        _modeHint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        options.Children.Add(_modeHint);

        _blurRow = BuildNumberRow(options, "模糊强度", "像素", 0, 60,
                                  out _blur, out _blurValue, BlurChanged);
        _fpsRow = BuildNumberRow(options, "刷新帧率", "帧/秒", 2, 30,
                                 out _fps, out _fpsValue, FpsChanged);

        _source = SettingsSectionControls.HostCombo(300);
        _source.HorizontalAlignment = HorizontalAlignment.Left;
        _source.Items.Add(ModeItem("自动", "Auto", "能拿到桌面复制就用"));
        _source.Items.Add(ModeItem("GPU 加速", "Gpu", "DXGI 桌面复制"));
        _source.Items.Add(ModeItem("CPU 读屏", "Cpu", "GDI，兼容性最好"));
        _source.SelectionChanged += (sender, e) => SourceChanged();
        _sourceRow = options.AddRow("取图方式", _source);
        _sourceRow.Margin = new Thickness(0, 12, 0, 10);

        // G1 边缘折射：默认关闭，只对桌面取样有意义。GPU 与 CPU 是同一个边带算法的
        // 两种后端；GPU 失败会自动退回 CPU（日志留一条 Warn），所以不暴露第三个「自动」项。
        _lens = SettingsSectionControls.HostCombo(300);
        _lens.HorizontalAlignment = HorizontalAlignment.Left;
        _lens.Items.Add(ModeItem("关闭", "Off", "卡片边缘保持普通模糊"));
        _lens.Items.Add(ModeItem("CPU", "Cpu", "边带折射，占用一些 CPU"));
        _lens.Items.Add(ModeItem("GPU", "Gpu", "计算着色器处理边带，失败时退回 CPU"));
        _lens.SelectionChanged += (sender, e) => LensChanged();
        _lensRow = options.AddRow("边缘折射", _lens);
        _lensRow.Margin = new Thickness(0, 12, 0, 10);

        _options.Children.Add(options);
        // 直接挂进表单，不套 AddWholeRow：行容器即使内容折叠也保留 19px 的空标签行高，
        // 会让「毛玻璃关闭」时页面比迁移前高 19px；旧页这里本来就是裸 StackPanel。
        form.Children.Add(_options);

        Reload(context.Settings);
        return form;
    }

    /// <summary>一行「滑块 + 数字框 + 单位」：110px 标签列与旧 XAML 的 Grid 完全一致。</summary>
    CardFormRow BuildNumberRow(CardSettingsForm form, string label, string unit, double minimum, double maximum,
                               out Slider slider, out TextBox box, Action write)
    {
        slider = SettingsSectionControls.HostSlider(260, minimum, maximum);
        box = SettingsSectionControls.HostText(58, new Thickness(10, 0, 0, 0));
        box.TextAlignment = TextAlignment.Right;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(slider);
        row.Children.Add(box);
        row.Children.Add(new TextBlock
        {
            Text = unit,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        });

        CardFormRow formRow = form.AddRow(label, row);
        formRow.Margin = new Thickness(0, 0, 0, 10);

        Slider capturedSlider = slider;
        TextBox capturedBox = box;
        capturedSlider.ValueChanged += (sender, e) => SliderChanged(capturedBox, capturedSlider, write);
        BindNumberBox(capturedBox, capturedSlider, write);
        capturedBox.Text = capturedSlider.Value.ToString("0", CultureInfo.InvariantCulture);
        return formRow;
    }

    /// <summary>
    /// 滑块 → 数字框同步 + 写树。Reload 套值期间 <see cref="_syncing"/> 为真，不触发写回；
    /// 数字框正在输入时不覆盖用户没敲完的文本（与旧 <c>BindNumberBox</c> 同一口径）。
    /// </summary>
    void SliderChanged(TextBox box, Slider slider, Action write)
    {
        if (_syncing) return;

        _syncing = true;
        try
        {
            if (!box.IsKeyboardFocusWithin)
                box.Text = slider.Value.ToString("0", CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }

        write();
    }

    /// <summary>
    /// 数字框 → 滑块：可点击直接输入，回车 / 失焦生效；非法输入回落到滑块当前值。
    /// 复用旧 <c>BindNumberBox</c> 的行为，但提交目标是分区自己的设置字段，而不是窗口 UiChanged。
    /// </summary>
    void BindNumberBox(TextBox box, Slider slider, Action write)
    {
        void Commit()
        {
            if (!double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.CurrentCulture, out double value))
            {
                box.Text = slider.Value.ToString("0", CultureInfo.InvariantCulture);
                return;
            }

            value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, value));
            _syncing = true;
            try
            {
                slider.Value = value;
                box.Text = slider.Value.ToString("0", CultureInfo.InvariantCulture);
            }
            finally
            {
                _syncing = false;
            }

            write();
        }

        box.LostFocus += (sender, e) => Commit();
        box.KeyDown += (sender, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            Commit();
            e.Handled = true;
            System.Windows.Input.Keyboard.ClearFocus();
        };
        box.GotFocus += (sender, e) => box.SelectAll();
    }

    void AcrylicChanged()
    {
        if (_syncing || _context?.Settings?.Style is null) return;

        _context.Settings.Style.Acrylic = _acrylic.IsChecked == true;
        _context.AppearanceChanged?.Invoke();
        ApplyContextState();
        ApplyModeState();
    }

    void ModeChanged()
    {
        if (_syncing || _context?.Settings?.Style is null) return;

        _context.Settings.Style.GlassMode = SelectedTag(_mode);
        _context.AppearanceChanged?.Invoke();
        // 系统亚克力会改「圆角」行可用性，所以模式变化也算一次页内上下文变化。
        ApplyContextState();
        ApplyModeState();
    }

    void SourceChanged()
    {
        if (_syncing || _context?.Settings?.Style is null) return;

        _context.Settings.Style.GlassSource = SelectedTag(_source);
        _context.AppearanceChanged?.Invoke();
        ApplyModeState();
    }

    void LensChanged()
    {
        if (_syncing || _context?.Settings?.Style is null) return;

        _context.Settings.Style.GlassLens = Settings.NormalizeGlassLens(SelectedTag(_lens));
        _context.AppearanceChanged?.Invoke();
        ApplyModeState();
    }

    void BlurChanged() => WriteBlurRadius(notify: true);

    void FpsChanged() => WriteBlurFps(notify: true);

    void WriteBlurRadius(bool notify)
    {
        if (_context?.Settings?.Style is null || _blur is null) return;

        int value = (int)Math.Round(_blur.Value);
        if (_context.Settings.Style.BlurRadius == value) return;
        _context.Settings.Style.BlurRadius = value;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteBlurFps(bool notify)
    {
        if (_context?.Settings?.Style is null || _fps is null) return;

        int value = (int)Math.Round(_fps.Value);
        if (_context.Settings.Style.BlurFps == value) return;
        _context.Settings.Style.BlurFps = value;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    /// <summary>
    /// 选项整段显隐 + 通知页内联动（系统亚克力 → 圆角行灰掉）。
    /// 在旧页这两件事分别住在 <c>UpdateContextUiState</c> 的玻璃段与整段联动里。
    /// </summary>
    void ApplyContextState()
    {
        if (_options is not null)
            _options.Visibility = _acrylic?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        // 「圆角」行已随外观·背景分区迁走（M4c）：跨分区联动走页内可见性枢纽，
        // 背景分区订阅后按当前树重算「系统亚克力 → 圆角行灰掉」。
        // 描边选项也已随「文字」分区迁走（M4d），窗口不再有需要按树重算的 legacy 联动。
        _context?.VisibilityHub?.Notify();
    }

    /// <summary>
    /// 旧 <c>UpdateGlassUiState</c> 的等价实现：三种实现共用一组「模糊强度 / 刷新帧率」，
    /// 系统亚克力的模糊由系统决定（隐藏可调项）；「取图方式」只对桌面取样有意义。
    /// 末尾追加运行时「当前实际」，用户才看得出自己选的实现有没有被降级。
    /// </summary>
    void ApplyModeState()
    {
        if (_modeHint is null) return;

        string mode = SelectedTag(_mode);
        bool system = string.Equals(mode, "System", StringComparison.OrdinalIgnoreCase);
        bool desktop = string.Equals(mode, "DesktopFeed", StringComparison.OrdinalIgnoreCase);

        _blurRow.Visibility = system ? Visibility.Collapsed : Visibility.Visible;
        _fpsRow.Visibility = system ? Visibility.Collapsed : Visibility.Visible;

        // 「取图方式」只对桌面取样有意义：系统亚克力不抓屏，兼容实现走自己的拼图路线。
        _sourceRow.Visibility = desktop ? Visibility.Visible : Visibility.Collapsed;
        if (_source is not null) _source.IsEnabled = desktop;

        // 边缘折射同样只挂在桌面取样上：系统亚克力没有取样图，兼容实现是拼接图。
        _lensRow.Visibility = desktop ? Visibility.Visible : Visibility.Collapsed;
        if (_lens is not null) _lens.IsEnabled = desktop;

        // 每次从基础文案重建，再按需追加「当前实际」——切来切去时不会把同一句重复叠上去。
        string hint;
        if (desktop)
        {
            hint = "卡片后方取样；此模式下截图与录屏看不到卡片。";
        }
        else if (system)
        {
            hint = "由系统绘制，模糊与帧率不可调。";
        }
        else
        {
            hint = "抓取卡片后方画面并模糊；压在桌面时取壁纸。";
        }

        GlassRuntimeState state = _context?.GlassState?.Invoke();
        if (state is not null && state.Kind != GlassBackdropKind.None)
            hint += $" 当前实际：{state.Describe()}";

        _modeHint.Text = hint;
    }

    /// <summary>
    /// 保存前把两个数字框里尚未失焦 / 回车的输入提交进滑块与设置树。
    ///
    /// 提交时不再触发 <see cref="SettingsSectionContext.AppearanceChanged"/>：保存链路正在
    /// <c>_readingUi</c> 里读树，旧页的玻璃 ReadUi 也从不经过 UiChanged；这里若顺手标脏 /
    /// 清主题名，会把用户选的主题身份在保存这一刻清掉。
    /// </summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Style is null || _blur is null) return;

        CommitNumberBox(_blurValue, _blur, () => WriteBlurRadius(notify: false));
        CommitNumberBox(_fpsValue, _fps, () => WriteBlurFps(notify: false));
    }

    /// <summary>把数字框文本按滑块区间钳制后写进滑块（不写文本以外的控件，不触发标脏）。</summary>
    void CommitNumberBox(TextBox box, Slider slider, Action write)
    {
        if (box is null || slider is null) return;

        if (!double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.CurrentCulture, out double value))
        {
            box.Text = slider.Value.ToString("0", CultureInfo.InvariantCulture);
            return;
        }

        value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, value));
        _syncing = true;
        try
        {
            slider.Value = value;
            box.Text = slider.Value.ToString("0", CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }

        write();
    }

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _acrylic is null) return;

        _syncing = true;
        try
        {
            // 玻璃实现 / 取图方式按迁移前 LoadUi 的索引口径回选：旧值（含 v6 遗留值）由
            // Settings.NormalizeGlassMode / NormalizeGlassSource 归一后落进固定三项。
            _acrylic.IsChecked = style.Acrylic;
            _mode.SelectedIndex = GlassModeIndex(style.GlassMode);
            _source.SelectedIndex = GlassSourceIndex(style.GlassSource);
            _lens.SelectedIndex = GlassLensIndex(style.GlassLens);
            _blur.Value = style.BlurRadius;
            _fps.Value = style.BlurFps;
            _blurValue.Text = _blur.Value.ToString("0", CultureInfo.InvariantCulture);
            _fpsValue.Text = _fps.Value.ToString("0", CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }

        ApplyContextState();
        ApplyModeState();
    }

    // ==================== 小工具 ====================

    static ComboBoxItem ModeItem(string text, string tag, string toolTip) =>
        new() { Content = text, Tag = tag, ToolTip = toolTip };

    static string SelectedTag(ComboBox combo)
    {
        var item = combo?.SelectedItem as ComboBoxItem;
        return item?.Tag as string;
    }

    static int GlassModeIndex(string mode)
    {
        switch (Settings.NormalizeGlassMode(mode))
        {
            case "Compat": return 2;
            case "DesktopFeed": return 1;
            default: return 0;
        }
    }

    static int GlassSourceIndex(string source)
    {
        switch (Settings.NormalizeGlassSource(source))
        {
            case "Gpu": return 1;
            case "Cpu": return 2;
            default: return 0;
        }
    }

    static int GlassLensIndex(string lens)
    {
        switch (Settings.NormalizeGlassLens(lens))
        {
            case "Cpu": return 1;
            case "Gpu": return 2;
            default: return 0;
        }
    }
}
