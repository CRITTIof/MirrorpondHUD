using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 动效 ====================

/// <summary>
/// 外观 ·「动效」分区（阶段 2 M4b，自下而上迁移的第二个分区）：启动动画与欢迎语、减少动效、
/// 整体动效、卡片滑入方向、文字粒子（大小 / 数量 / 速度 / 就近分配 / 几何采样）、动效档位、
/// 循环效果（时长 / 呼吸幅度 / 脉冲粗细 / 扫描线粗细 / 等高线速度）。
///
/// 几何逐像素照抄迁移前 XAML：三个整行复选框（下边距 8）、110px 标签列的下拉 / 滑块行、
/// 两处 110 缩进提示、粒子面板（下边距 8、内部行距 8、两个 110 缩进的复选框）、
/// 动效档位 / 循环效果两行（下边距 10）、五个循环参数行（None 全收起，Contour 只显示变化速度）、
/// 末条 110 缩进提示（下边距 10）与启动动画选项组（欢迎语 / 速度 / 光标样式 / 闪烁）。
///
/// 写回按旧页证据分流，不按「动效 = 外观」一刀切。设置树字段仍是两类：
/// <c>Style.*</c>（MotionProfile / TextEffect / TextParticle* / LoopEffect / Loop* / ContourSpeed）
/// 与 <c>Behavior.*</c>（IntroEnabled / ReduceMotion / OverallMotion / CardSlide / WelcomeText /
/// TypeSpeedMs / CursorStyle / CursorBlink）。
/// · 旧页订阅过 <c>UiChanged</c> 的控件走 <see cref="SettingsSectionContext.AppearanceChanged"/>
///   （标脏 + 清主题身份）；除欢迎语 / 速度外的全部控件都属于这一类。
/// · 旧页没有任何事件订阅、只在保存 <c>ReadUi</c> 时读取的「欢迎语 / 速度」走
///   <see cref="SettingsSectionContext.Changed"/> 只标脏：输入文案不该清掉用户已选主题
///   （阶段 2 修复 round 1）。窗口不再逐控件 Load / Read 这些字段。
///
/// 联动（迁移前散在 <c>UpdateContextUiState</c> / <c>UpdateTextEffectUiState</c> /
/// <c>UpdateLoopUiState</c> 三个方法里，按事件被分别调用）：粒子聚字与启动打字动画互斥；
/// 减少动效 / 动效档位「无」会停用循环效果与整体动效（灰掉而不是隐藏，用户仍看得到之前的选择）；
/// 循环效果决定五个参数行里哪几个可见。本分区把三处合成一次重算，输入没变时结果与旧入口一致。
/// </summary>
internal sealed class AppearanceMotionSection : SettingsSectionBase, ISettingsSectionPendingEdits
{
    SettingsSectionContext _context;

    CardToggle _dataMotion;
    CardFormRow _dataDurationRow;
    NumberRow _dataDurationNumber;
    CardToggle _intro;
    CardFormRow _introRow;
    CardToggle _reduceMotion;
    CardToggle _settingsPageMotion;
    CardToggle _overallMotion;
    ComboBox _cardSlide;

    ComboBox _textEffect;
    StackPanel _particlePanel;

    ComboBox _motionProfile;
    ComboBox _loopEffect;
    CardFormRow _loopDurationRow;
    CardFormRow _pulseThicknessRow;
    CardFormRow _scanlineThicknessRow;
    CardFormRow _loopAmplitudeRow;
    CardFormRow _contourSpeedRow;

    /// <summary>启动动画选项组（旧 IntroOptionsPanel）：打字动画关掉或粒子聚字生效时整段收起。</summary>
    StackPanel _introOptions;
    TextBox _welcome;
    TextBox _typeSpeed;
    ComboBox _cursorStyle;
    CardToggle _cursorBlink;

    /// <summary>滑块 + 数字框行；保存前要逐个提交未失焦的输入。</summary>
    sealed class NumberRow
    {
        public Slider Slider;
        public TextBox Box;
        public string Format;
        public Action<double, bool> Write;
    }

    readonly List<NumberRow> _numberRows = new();

    // 显式字段而不是按 _numberRows 下标回填：以后插入新行时不会悄悄错位。
    NumberRow _particleSizeRow;
    NumberRow _particleCountRow;
    NumberRow _particleSpeedRow;
    NumberRow _loopDurationNumber;
    NumberRow _pulseThicknessNumber;
    NumberRow _scanlineThicknessNumber;
    NumberRow _loopAmplitudeNumber;
    NumberRow _contourSpeedNumber;

    /// <summary>正在程序化套值（Reload / 数字框回填）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public bool HasPendingEdits
    {
        get
        {
            foreach (NumberRow row in _numberRows)
            {
                if (double.TryParse(row.Box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
                    && double.IsFinite(value)
                    && Math.Clamp(value, row.Slider.Minimum, row.Slider.Maximum) != row.Slider.Value)
                    return true;
            }
            return false;
        }
    }

    public override string Id => "appearance.motion";

    public override string Title => "动效";

    /// <summary>
    /// 自下而上迁移：排在「卡片细节」（70）之前、「等高线」等仍在 legacy 子树里的分组之后，
    /// 与迁移前页面顺序一致；「高级」保持 100。
    /// </summary>
    public override int Order => 60;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // 三个整行复选框：旧页就是 StackPanel 的直接子元素，借用行容器只为拿到统一的
        // 110px 标签列 / 行距口径；行高由复选框自身（19.2）决定，不会被空标签行顶高。
        _intro = SettingsSectionControls.HostToggle("启动时播放打字动画");
        _intro.Checked += (sender, e) => WriteBehaviorFlags();
        _intro.Unchecked += (sender, e) => WriteBehaviorFlags();
        // 显隐落在行容器上：只收起 CheckBox 会留下 CardFormRow 的空标签行（19.2px + 行距），
        // 迁移前这里是页面 StackPanel 里唯一的 CheckBox，收起时整行消失。
        _introRow = SettingsSectionControls.AddWholeRow(form, _intro, new Thickness(0, 0, 0, 8));

        _reduceMotion = SettingsSectionControls.HostToggle("减少动效");
        _reduceMotion.Checked += (sender, e) => ReduceMotionChanged();
        _reduceMotion.Unchecked += (sender, e) => ReduceMotionChanged();
        SettingsSectionControls.AddWholeRow(form, _reduceMotion, new Thickness(0, 0, 0, 8));

        // C15：设置窗自己的动效（导航滑块 / 切页位移 / 分区展开 / 状态行淡入 / 换肤起伏 / 关窗淡出）
        // 原来只能靠「减少动效」连卡片一起关。这里给它一条独立开关，默认开 = 与迁移前一致。
        _settingsPageMotion = SettingsSectionControls.HostToggle("设置窗动效");
        _settingsPageMotion.ToolTip = "只影响这个设置窗口；卡片的呼出与数值动效由「减少动效」和「动效档位」决定";
        _settingsPageMotion.Checked += (sender, e) => SettingsPageMotionChanged();
        _settingsPageMotion.Unchecked += (sender, e) => SettingsPageMotionChanged();
        SettingsSectionControls.AddWholeRow(form, _settingsPageMotion, new Thickness(0, 0, 0, 8));

        _overallMotion = SettingsSectionControls.HostToggle("显示和隐藏全部时播放整体动效");
        _overallMotion.Checked += (sender, e) => WriteBehaviorFlags();
        _overallMotion.Unchecked += (sender, e) => WriteBehaviorFlags();
        SettingsSectionControls.AddWholeRow(form, _overallMotion, new Thickness(0, 0, 0, 8));

        _cardSlide = BuildCombo(form, "卡片滑入方向", 180, new Thickness(0, 0, 0, 8), CardSlideChanged,
                                Item("无", "None"),
                                Item("从左侧", "Left"),
                                Item("从右侧", "Right"),
                                Item("跟随对齐", "Follow", "整叠左对齐就从左侧滑入，右对齐就从右侧滑入"));
        _textEffect = BuildCombo(form, "文字动效", 180, new Thickness(0, 0, 0, 8), TextEffectChanged,
                                 Item("无", "None"),
                                 Item("粒子聚字", "Particle", "仅信息与文本卡；文字骨架变化时粒子收拢，数字刷新不重播"));

        _particlePanel = BuildParticlePanel();
        form.Children.Add(_particlePanel);

        _motionProfile = BuildCombo(form, "动效档位", 300, new Thickness(0, 0, 0, 10), MotionProfileChanged,
                                    Item("优雅", "Current", "160 / 180ms，8 DIP"),
                                    Item("标准", "Industrial", "110 / 120ms，2 DIP"),
                                    Item("简短", "Cut", "80 / 90ms，无位移"),
                                    Item("无", "Off", "瞬时"));

        _loopEffect = BuildCombo(form, "循环效果", 300, new Thickness(0, 0, 0, 10), LoopEffectChanged,
                                 Item("无", "None"),
                                 Item("呼吸", "Breath", "整卡明暗"),
                                 Item("扫描线", "Scanline", "横线扫过"),
                                 Item("脉冲", "Pulse", "描边明暗"),
                                 Item("等高线变化", "Contour", "原地形变"));

        _loopDurationRow = BuildNumberRow(form, "循环时长", "ms", 6, 600, 20000, 0, "0",
                                          (value, notify) => WriteLoopDuration(value, notify),
                                          out _loopDurationNumber);
        _loopDurationRow.Margin = new Thickness(0, 0, 0, 10);

        _pulseThicknessRow = BuildNumberRow(form, "脉冲粗细", "px", 6, 1, 8, 1, "0",
                                            (value, notify) => WriteLoopPulseThickness(value, notify),
                                            out _pulseThicknessNumber);
        _pulseThicknessRow.Margin = new Thickness(0, 0, 0, 10);
        _pulseThicknessRow.Visibility = Visibility.Collapsed;

        _scanlineThicknessRow = BuildNumberRow(form, "扫描线粗细", "px", 6, 1, 10, 1, "0",
                                               (value, notify) => WriteLoopScanlineThickness(value, notify),
                                               out _scanlineThicknessNumber);
        _scanlineThicknessRow.Margin = new Thickness(0, 0, 0, 10);
        _scanlineThicknessRow.Visibility = Visibility.Collapsed;

        _loopAmplitudeRow = BuildNumberRow(form, "呼吸幅度", null, 0, 0.02, 0.8, 0, "0.00",
                                           (value, notify) => WriteLoopAmplitude(value, notify),
                                           out _loopAmplitudeNumber);
        _loopAmplitudeRow.Margin = new Thickness(0, 0, 0, 10);

        // 旧页这一行在单位「×」之后还有一条行内说明，仍放同一个横向 StackPanel 里。
        _contourSpeedRow = BuildNumberRow(form, "变化速度", "×", 8, 0.1, 4.0, 0, "0.00",
                                          (value, notify) => WriteContourSpeed(value, notify),
                                          out _contourSpeedNumber,
                                          SettingsSectionControls.HostHint("1.0 = 10 秒一个形变周期",
                                                                           new Thickness(8, 0, 0, 0)));
        _contourSpeedRow.Margin = new Thickness(0, 0, 0, 10);
        _contourSpeedRow.Visibility = Visibility.Collapsed;

        form.Children.Add(SettingsSectionControls.HostHint(
            "循环效果持续占用 GPU；减少动效时自动停。",
            new Thickness(110, 0, 0, 10)));

        _introOptions = BuildIntroOptions();
        form.Children.Add(_introOptions);

        _dataMotion = SettingsSectionControls.HostToggle("数据卡片数值平滑过渡");
        _dataMotion.Checked += (sender, e) => DataMotionChanged();
        _dataMotion.Unchecked += (sender, e) => DataMotionChanged();
        SettingsSectionControls.AddWholeRow(form, _dataMotion, new Thickness(0, 0, 0, 8));
        _dataDurationRow = BuildNumberRow(form, "数据过渡时长", "ms", 6, 80, 1000, 10, "0",
            (value, notify) =>
            {
                BehaviorSettings behavior = _context?.Settings?.Behavior;
                if (behavior is null) return;
                int duration = (int)Math.Round(value);
                if (behavior.DataMeterDurationMs == duration) return;
                behavior.DataMeterDurationMs = duration;
                if (notify) _context.Changed?.Invoke();
            }, out _dataDurationNumber);

        Reload(context.Settings);
        return form;
    }

    /// <summary>粒子参数面板：三个滑块行 + 两个 110 缩进的复选框，整段由「文字动效」显隐。</summary>
    StackPanel BuildParticlePanel()
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 8) };
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        CardFormRow sizeRow = BuildNumberRow(form, "粒子大小", "px", 6, 0.8, 4.0, 0, "0.0",
                                             (value, notify) => WriteTextParticleSize(value, notify),
                                             out _particleSizeRow);
        sizeRow.Margin = new Thickness(0, 0, 0, 8);

        CardFormRow countRow = BuildNumberRow(form, "粒子数量", null, 0, 200, 3000, 50, "0",
                                              (value, notify) => WriteTextParticleCount(value, notify),
                                              out _particleCountRow);
        countRow.Margin = new Thickness(0, 0, 0, 8);

        CardFormRow speedRow = BuildNumberRow(form, "运动速度", "×", 6, 0.2, 4.0, 0, "0.0",
                                              (value, notify) => WriteTextParticleSpeed(value, notify),
                                              out _particleSpeedRow);
        speedRow.Margin = new Thickness(0, 0, 0, 8);

        CardToggle nearest = SettingsSectionControls.HostToggle("就近分配目标");
        nearest.ToolTip = "默认开；只改一个字符时，大部分粒子留在原位，不会整句重新散开";
        nearest.Checked += (sender, e) => WriteTextParticleFlags();
        nearest.Unchecked += (sender, e) => WriteTextParticleFlags();
        SettingsSectionControls.AddWholeRow(form, nearest, new Thickness(110, 0, 0, 6));

        CardToggle geometry = SettingsSectionControls.HostToggle("几何采样");
        geometry.ToolTip = "沿字形轮廓取点；关闭时按文字填充区域取点";
        geometry.Checked += (sender, e) => WriteTextParticleFlags();
        geometry.Unchecked += (sender, e) => WriteTextParticleFlags();
        SettingsSectionControls.AddWholeRow(form, geometry, new Thickness(110, 0, 0, 8));

        _particleNearest = nearest;
        _particleGeometry = geometry;

        panel.Children.Add(form);
        panel.Visibility = Visibility.Collapsed;
        return panel;
    }

    CardToggle _particleNearest;
    CardToggle _particleGeometry;

    /// <summary>启动动画选项组（旧 IntroOptionsPanel）：欢迎语 / 速度 / 光标样式 / 光标闪烁。</summary>
    StackPanel BuildIntroOptions()
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Visibility = Visibility.Collapsed };

        var welcomeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        welcomeRow.Children.Add(CenteredText("欢迎语"));
        _welcome = SettingsSectionControls.HostText(220, new Thickness(8, 0, 16, 0));
        _welcome.TextChanged += (sender, e) => WriteIntroText();
        welcomeRow.Children.Add(_welcome);
        welcomeRow.Children.Add(CenteredText("速度"));
        _typeSpeed = SettingsSectionControls.HostText(64, new Thickness(8, 0, 0, 0));
        _typeSpeed.TextChanged += (sender, e) => WriteIntroText();
        welcomeRow.Children.Add(_typeSpeed);
        welcomeRow.Children.Add(CenteredText("毫秒 / 字", new Thickness(8, 0, 0, 0)));
        panel.Children.Add(welcomeRow);

        var cursorRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        cursorRow.Children.Add(CenteredText("光标样式"));
        _cursorStyle = SettingsSectionControls.HostCombo(140);
        _cursorStyle.Margin = new Thickness(8, 0, 20, 0);
        _cursorStyle.Items.Add(Item("不显示", "None"));
        _cursorStyle.Items.Add(Item("方块", "Block"));
        _cursorStyle.Items.Add(Item("竖线", "Bar"));
        _cursorStyle.Items.Add(Item("下划线", "Underline"));
        _cursorStyle.Items.Add(Item("空心框", "Outline"));
        _cursorStyle.SelectionChanged += (sender, e) => CursorStyleChanged();
        cursorRow.Children.Add(_cursorStyle);
        _cursorBlink = SettingsSectionControls.HostToggle("光标闪烁");
        _cursorBlink.Checked += (sender, e) => WriteBehaviorFlags();
        _cursorBlink.Unchecked += (sender, e) => WriteBehaviorFlags();
        cursorRow.Children.Add(_cursorBlink);
        panel.Children.Add(cursorRow);

        return panel;
    }

    // ==================== 构建小工具 ====================

    static ComboBoxItem Item(string text, string tag, string toolTip = null) =>
        new() { Content = text, Tag = tag, ToolTip = toolTip };

    static TextBlock CenteredText(string text, Thickness? margin = null) =>
        new()
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = margin ?? new Thickness(0),
        };

    /// <summary>110px 标签列 + 固定宽度宿主下拉；行距由调用方给（旧页 8 / 10 两种）。</summary>
    ComboBox BuildCombo(CardSettingsForm form, string label, double width, Thickness margin,
                        Action changed, params ComboBoxItem[] items)
    {
        ComboBox combo = SettingsSectionControls.HostCombo(width);
        combo.HorizontalAlignment = HorizontalAlignment.Left;
        foreach (ComboBoxItem item in items) combo.Items.Add(item);
        combo.SelectionChanged += (sender, e) => changed();
        CardFormRow row = form.AddRow(label, combo);
        row.Margin = margin;
        return combo;
    }

    /// <summary>
    /// 一行「滑块 + 数字框 + 单位」（+ 可选行内说明）：与旧 XAML 的横向 StackPanel 完全一致，
    /// 110px 标签列由 <see cref="CardFormRow"/> 提供。
    /// </summary>
    CardFormRow BuildNumberRow(CardSettingsForm form, string label, string unit, double unitMargin,
                               double minimum, double maximum, double tick, string format,
                               Action<double, bool> write, out NumberRow numberRow,
                               TextBlock inlineHint = null)
    {
        Slider slider = SettingsSectionControls.HostSlider(260, minimum, maximum);
        if (tick > 0)
        {
            // 旧页脉冲 / 扫描线 / 粒子数量是整数刻度：拖动与数字框提交都会吸附到刻度。
            slider.IsSnapToTickEnabled = true;
            slider.TickFrequency = tick;
        }

        var box = SettingsSectionControls.HostText(58, new Thickness(10, 0, 0, 0));
        box.TextAlignment = TextAlignment.Right;

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(slider);
        content.Children.Add(box);
        if (!string.IsNullOrEmpty(unit))
            content.Children.Add(CenteredText(unit, new Thickness(unitMargin, 0, 0, 0)));
        if (inlineHint is not null)
        {
            // 旧 XAML 的行内说明是 VerticalAlignment="Center"：横向 StackPanel 里若用默认 Stretch，
            // 文字会贴在行顶，与迁移前差 1px 基线（截图逐字节对比能看出来）。
            inlineHint.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(inlineHint);
        }

        CardFormRow row = form.AddRow(label, content);
        // out 参数不能被 lambda 捕获：先落到局部再交给事件 / 提交路径。
        var built = new NumberRow { Slider = slider, Box = box, Format = format, Write = write };
        numberRow = built;
        _numberRows.Add(built);

        Slider capturedSlider = slider;
        TextBox capturedBox = box;
        capturedSlider.ValueChanged += (sender, e) => SliderChanged(built);
        BindNumberBox(built);
        capturedBox.Text = capturedSlider.Value.ToString(format, CultureInfo.InvariantCulture);
        return row;
    }

    // ==================== 数字框 ====================

    /// <summary>
    /// 滑块 → 数字框同步 + 写树。Reload 套值期间 <see cref="_syncing"/> 为真，不触发写回；
    /// 数字框正在输入时不覆盖用户没敲完的文本（与旧 <c>BindNumberBox</c> 同一口径）。
    /// </summary>
    void SliderChanged(NumberRow row)
    {
        if (_syncing) return;

        _syncing = true;
        try
        {
            if (!row.Box.IsKeyboardFocusWithin)
                row.Box.Text = row.Slider.Value.ToString(row.Format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }

        row.Write(row.Slider.Value, true);
    }

    /// <summary>
    /// 数字框 → 滑块：可点击直接输入，回车 / 失焦生效；非法输入回落到滑块当前值。
    /// 复用旧 <c>BindNumberBox</c> 的行为，但提交目标是分区自己的设置字段，而不是窗口 UiChanged。
    /// </summary>
    void BindNumberBox(NumberRow row)
    {
        void Commit()
        {
            if (ApplyNumberText(row) is not double value) return;
            row.Write(value, true);
        }

        row.Box.LostFocus += (sender, e) => Commit();
        row.Box.KeyDown += (sender, e) =>
        {
            if (e.Key != Key.Enter) return;
            Commit();
            e.Handled = true;
            Keyboard.ClearFocus();
        };
        row.Box.GotFocus += (sender, e) => row.Box.SelectAll();
    }

    /// <summary>
    /// 保存前把尚未失焦 / 回车的数字框输入提交进滑块与设置树。
    ///
    /// 提交时不再触发 <see cref="SettingsSectionContext.AppearanceChanged"/>：保存链路正在
    /// <c>_readingUi</c> 里读树，若顺手标脏 / 清主题名，会把用户选的主题身份在保存这一刻清掉。
    /// </summary>
    public override void CommitPendingEdits()
    {
        if (_context?.Settings?.Style is null) return;

        foreach (NumberRow row in _numberRows) CommitNumberBox(row);
    }

    /// <summary>把数字框文本按滑块区间钳制后写进滑块（不触发标脏）。</summary>
    void CommitNumberBox(NumberRow row)
    {
        if (ApplyNumberText(row) is not double value) return;
        row.Write(value, false);
    }

    /// <summary>
    /// 数字框文本 → 滑块（两条提交路径共用）：解析失败时把框内文本回落到滑块当前值并返回 null，
    /// 成功则钳制到滑块区间、同步滑块与格式化文本（<see cref="_syncing"/> 抑制滑块事件），
    /// 返回值交给调用方决定是否写树。抽成一处是为了失焦 / 回车与保存前提交不出现两套钳制口径。
    /// </summary>
    double? ApplyNumberText(NumberRow row)
    {
        if (row?.Box is null || row.Slider is null) return null;

        if (!double.TryParse((row.Box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.CurrentCulture, out double value))
        {
            row.Box.Text = row.Slider.Value.ToString(row.Format, CultureInfo.InvariantCulture);
            return null;
        }

        value = Math.Max(row.Slider.Minimum, Math.Min(row.Slider.Maximum, value));
        _syncing = true;
        try
        {
            row.Slider.Value = value;
            row.Box.Text = row.Slider.Value.ToString(row.Format, CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }

        return value;
    }

    // ==================== 写回 ====================
    //
    // 口径来自旧 SettingsWindow.xaml.cs 的事件订阅（修复 round 1 逐条核对）：本分区除欢迎语 / 速度外的
    // 每个控件在旧页都挂了 UiChanged（标脏 + 清主题身份），因此保留 AppearanceChanged；
    // 只有 WelcomeBox / TypeSpeedBox 没有任何订阅，改走 Changed。不能按「Behavior 字段 = 只标脏」
    // 一刀切，否则会改变旧页清理主题身份的时机。

    /// <summary>
    /// 启动动画 / 整体动效 / 光标闪烁三个开关。旧页 <c>IntroCheck</c> / <c>OverallMotionCheck</c> /
    /// <c>CursorBlinkCheck</c> 都订阅了 <c>UiChanged</c>，所以保留
    /// <see cref="SettingsSectionContext.AppearanceChanged"/>；只有欢迎语 / 速度是例外，见
    /// <see cref="WriteIntroText"/>。
    /// </summary>
    void WriteBehaviorFlags()
    {
        if (_syncing) return;
        BehaviorSettings behavior = _context?.Settings?.Behavior;
        if (behavior is null) return;

        behavior.IntroEnabled = _intro?.IsChecked == true;
        behavior.OverallMotion = _overallMotion?.IsChecked == true;
        behavior.CursorBlink = _cursorBlink?.IsChecked == true;
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    void DataMotionChanged()
    {
        if (_syncing || _context?.Settings?.Behavior is null) return;
        _context.Settings.Behavior.DataMeterMotion = _dataMotion.IsChecked == true;
        _context.Changed?.Invoke();
        ApplyMotionState();
    }

    void SettingsPageMotionChanged()
    {
        if (_syncing) return;
        BehaviorSettings behavior = _context?.Settings?.Behavior;
        if (behavior is null) return;

        behavior.SettingsPageMotion = _settingsPageMotion?.IsChecked == true;
        // 走 AppearanceChanged 与其它外观项一致；实际静音由 ApplyMotionState 现算一次同步给 SettingsMotion。
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    void ReduceMotionChanged()
    {
        if (_syncing) return;
        BehaviorSettings behavior = _context?.Settings?.Behavior;
        if (behavior is null) return;

        behavior.ReduceMotion = _reduceMotion?.IsChecked == true;
        // 迁移前这条订阅在 SettingsWindow.HookSettingsMotion 里：勾选后本窗口动效立即停，
        // 不必等保存。模块化后分区自己通知，语义与原窗口一致；旧页同时还挂了 UiChanged，
        // 所以写回仍走 AppearanceChanged。
        SettingsMotion.SyncReduceMotion(behavior.ReduceMotion);
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    void WriteIntroText()
    {
        if (_syncing) return;
        BehaviorSettings behavior = _context?.Settings?.Behavior;
        if (behavior is null) return;

        // 旧 ReadUi 的口径：欢迎语去空白、空串回落默认；速度非法时保留旧值并至少 8ms。
        string welcome = (_welcome?.Text ?? "").Trim();
        behavior.WelcomeText = welcome.Length == 0 ? "Welcome Back" : welcome;
        behavior.TypeSpeedMs = Math.Max(8, ParseInt(_typeSpeed?.Text, behavior.TypeSpeedMs));
        // 这两个框在旧页没有任何事件订阅（保存时才 ReadUi）：只标脏，不能走 AppearanceChanged，
        // 否则输入欢迎语就会把用户的 Style.ThemeName / Style.AppearanceId 清空并随保存落盘
        // （阶段 2 修复 round 1）。
        _context.Changed?.Invoke();
    }

    /// <summary>旧页 <c>CardSlideCombo.SelectionChanged</c> 订阅 UiChanged，保留外观语义。</summary>
    void CardSlideChanged()
    {
        if (_syncing) return;
        BehaviorSettings behavior = _context?.Settings?.Behavior;
        if (behavior is null) return;

        behavior.CardSlide = Settings.NormalizeCardSlide(SelectedTag(_cardSlide));
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    /// <summary>旧页 <c>CursorStyleCombo.SelectionChanged</c> 订阅 UiChanged，保留外观语义。</summary>
    void CursorStyleChanged()
    {
        if (_syncing) return;
        BehaviorSettings behavior = _context?.Settings?.Behavior;
        if (behavior is null) return;

        // 旧 CursorTag 口径：项缺失时回落 Block。
        string tag = SelectedTag(_cursorStyle);
        behavior.CursorStyle = tag is null ? "Block" : Settings.NormalizeCursor(tag);
        _context.AppearanceChanged?.Invoke();
    }

    void TextEffectChanged()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        style.TextEffect = Settings.NormalizeTextEffect(SelectedTag(_textEffect));
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    void MotionProfileChanged()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        style.MotionProfile = Settings.NormalizeMotionProfile(SelectedTag(_motionProfile));
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    void LoopEffectChanged()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        style.LoopEffect = Settings.NormalizeLoopEffect(SelectedTag(_loopEffect), false);
        _context.AppearanceChanged?.Invoke();
        ApplyMotionState();
    }

    void WriteTextParticleFlags()
    {
        if (_syncing) return;
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        style.TextParticleNearest = _particleNearest?.IsChecked == true;
        style.TextParticleGeometry = _particleGeometry?.IsChecked == true;
        _context.AppearanceChanged?.Invoke();
    }

    void WriteTextParticleSize(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        double size = Math.Round(value, 2);
        if (style.TextParticleSize == size) return;
        style.TextParticleSize = size;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteTextParticleCount(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        int count = (int)Math.Round(value);
        if (style.TextParticleCount == count) return;
        style.TextParticleCount = count;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteTextParticleSpeed(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        double speed = Math.Round(value, 2);
        if (style.TextParticleSpeed == speed) return;
        style.TextParticleSpeed = speed;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteLoopDuration(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        int duration = (int)Math.Round(value);
        if (style.LoopDurationMs == duration) return;
        style.LoopDurationMs = duration;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteLoopPulseThickness(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        int thickness = (int)Math.Round(value);
        if (style.LoopPulseThickness == thickness) return;
        style.LoopPulseThickness = thickness;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteLoopScanlineThickness(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        int thickness = (int)Math.Round(value);
        if (style.LoopScanlineThickness == thickness) return;
        style.LoopScanlineThickness = thickness;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteLoopAmplitude(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        double amplitude = Math.Round(value, 2);
        if (style.LoopAmplitude == amplitude) return;
        style.LoopAmplitude = amplitude;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void WriteContourSpeed(double value, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;
        double speed = Math.Round(value, 2);
        if (style.ContourSpeed == speed) return;
        style.ContourSpeed = speed;
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    /// <summary>
    /// 旧 <c>UpdateContextUiState</c> 的动效段 + <c>UpdateTextEffectUiState</c> + <c>UpdateLoopUiState</c>
    /// 合并成一次重算：三个入口的输入（减少动效 / 动效档位 / 文字动效 / 循环效果）都在本分区，
    /// 合成后每次变更都得到与旧页面相同的终态，也不会漏掉某条联动。
    /// </summary>
    void ApplyMotionState()
    {
        if (_intro is null) return;

        bool reduceMotion = _reduceMotion?.IsChecked == true;
        string motionTag = Settings.NormalizeMotionProfile(SelectedTag(_motionProfile));
        bool motionOff = string.Equals(motionTag, "Off", StringComparison.OrdinalIgnoreCase);
        // 粒子聚字与启动打字动画互斥：选了粒子就把打字动画入口整段收起，
        // 不留下“勾着却不生效”的控件；切回“无”后原值和入口都回来。
        bool particleText = IsParticleText() && !reduceMotion && !motionOff;

        _introRow.Visibility = particleText ? Visibility.Collapsed : Visibility.Visible;
        _introOptions.Visibility = !particleText && _intro.IsChecked == true
            ? Visibility.Visible : Visibility.Collapsed;

        // 减少动效 / 动效档位关闭时，循环效果不会运行：灰掉而不是隐藏，
        // 让用户看得到自己之前选的效果，关掉覆盖后还能原样恢复。
        bool loopUsable = !reduceMotion && !motionOff;
        _motionProfile.IsEnabled = !reduceMotion;
        _loopEffect.IsEnabled = loopUsable;
        _loopDurationRow.IsEnabled = loopUsable;
        _loopAmplitudeRow.IsEnabled = loopUsable;
        _pulseThicknessRow.IsEnabled = loopUsable;
        _scanlineThicknessRow.IsEnabled = loopUsable;
        _contourSpeedRow.IsEnabled = loopUsable;

        bool motionUsable = !reduceMotion && !motionOff;
        _dataMotion.IsEnabled = motionUsable;
        _dataDurationRow.IsEnabled = motionUsable;
        _dataDurationRow.Visibility = _dataMotion.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        _overallMotion.IsEnabled = motionUsable;
        _cardSlide.IsEnabled = motionUsable;
        _textEffect.IsEnabled = motionUsable;

        // 设置窗动效：与卡片动效同一套否决条件（减少动效 / 档位=无），再叠自己的开关。
        // 现算一次同步给 SettingsMotion，保证「开关灰掉的时机」和「真的不播」是同一个判断。
        if (_settingsPageMotion is not null)
        {
            _settingsPageMotion.IsEnabled = motionUsable;
            // 只同步用户原值：减少动效 / 空档位由 SettingsMotion 的纯判定统一否决，
            // 免得「灰掉的时机」和「真的不播」各写一份判断后慢慢分叉。
            SettingsMotion.SyncSettingsPageMotion(_settingsPageMotion.IsChecked == true);
        }

        ApplyTextEffectState();
        ApplyLoopState();
    }

    /// <summary>旧 <c>UpdateTextEffectUiState</c>：粒子面板只在选中「粒子聚字」时显示。</summary>
    void ApplyTextEffectState()
    {
        bool particle = IsParticleText();
        if (_particlePanel is not null)
        {
            _particlePanel.Visibility = particle ? Visibility.Visible : Visibility.Collapsed;
            // 减少动效 / 档位「无」时「文字动效」不可选，粒子面板也一起禁用（仍显示之前的选择）。
            _particlePanel.IsEnabled = _textEffect is null || _textEffect.IsEnabled;
        }
    }

    /// <summary>
    /// 旧 <c>UpdateLoopUiState</c>：循环时长用于 Breath / Scanline / Pulse；呼吸幅度只在 Breath 出现；
    /// Contour 是原地形变，用“变化速度”而不是时长 / 幅度。
    /// </summary>
    void ApplyLoopState()
    {
        if (_loopDurationRow is null || _loopAmplitudeRow is null || _contourSpeedRow is null) return;

        string effect = Settings.NormalizeLoopEffect(SelectedTag(_loopEffect), false);
        bool timed = effect == "Breath" || effect == "Scanline" || effect == "Pulse";
        _loopDurationRow.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
        _loopAmplitudeRow.Visibility = effect == "Breath" ? Visibility.Visible : Visibility.Collapsed;
        _pulseThicknessRow.Visibility = effect == "Pulse" ? Visibility.Visible : Visibility.Collapsed;
        _scanlineThicknessRow.Visibility = effect == "Scanline" ? Visibility.Visible : Visibility.Collapsed;
        _contourSpeedRow.Visibility = effect == "Contour" ? Visibility.Visible : Visibility.Collapsed;
    }

    bool IsParticleText() =>
        string.Equals(Settings.NormalizeTextEffect(SelectedTag(_textEffect)), "Particle",
                      StringComparison.OrdinalIgnoreCase);

    // ==================== 回填 ====================

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _intro is null) return;
        BehaviorSettings behavior = settings.Behavior ?? new BehaviorSettings();

        _syncing = true;
        try
        {
            _dataMotion.IsChecked = behavior.DataMeterMotion;
            SetNumberRow(_dataDurationNumber, behavior.DataMeterDurationMs);
            _intro.IsChecked = behavior.IntroEnabled;
            _reduceMotion.IsChecked = behavior.ReduceMotion;
            _settingsPageMotion.IsChecked = behavior.SettingsPageMotion;
            _overallMotion.IsChecked = behavior.OverallMotion;
            _cardSlide.SelectedIndex = CardSlideIndex(behavior.CardSlide);
            _textEffect.SelectedIndex = TextEffectIndex(style.TextEffect);
            _motionProfile.SelectedIndex = MotionProfileIndex(style.MotionProfile);
            _loopEffect.SelectedIndex = LoopEffectIndex(style.LoopEffect);

            // 滑块 / 数字框按旧 LoadUi 的同一组字段回填；吸附刻度由滑块自身处理。
            SetNumberRow(_particleSizeRow, style.TextParticleSize);
            SetNumberRow(_particleCountRow, style.TextParticleCount);
            SetNumberRow(_particleSpeedRow, style.TextParticleSpeed);
            SetNumberRow(_loopDurationNumber, style.LoopDurationMs);
            SetNumberRow(_pulseThicknessNumber, style.LoopPulseThickness);
            SetNumberRow(_scanlineThicknessNumber, style.LoopScanlineThickness);
            SetNumberRow(_loopAmplitudeNumber, style.LoopAmplitude);
            SetNumberRow(_contourSpeedNumber, style.ContourSpeed);

            _particleNearest.IsChecked = style.TextParticleNearest;
            _particleGeometry.IsChecked = style.TextParticleGeometry;

            // 旧 LoadUi：空欢迎语显示默认文案；速度按 InvariantCulture 显示。
            _welcome.Text = string.IsNullOrEmpty(behavior.WelcomeText) ? "Welcome Back" : behavior.WelcomeText;
            _typeSpeed.Text = behavior.TypeSpeedMs.ToString(CultureInfo.InvariantCulture);
            _cursorStyle.SelectedIndex = CursorIndex(behavior.CursorStyle);
            _cursorBlink.IsChecked = behavior.CursorBlink;
        }
        finally
        {
            _syncing = false;
        }

        ApplyMotionState();
    }

    /// <summary>套一个数字行的滑块值并同步框内文本（Reload 期间 _syncing 为真，滑块事件不写树）。</summary>
    static void SetNumberRow(NumberRow row, double value)
    {
        if (row is null) return;
        row.Slider.Value = Math.Max(row.Slider.Minimum, Math.Min(row.Slider.Maximum, value));
        row.Box.Text = row.Slider.Value.ToString(row.Format, CultureInfo.InvariantCulture);
    }

    // ==================== 取值辅助（照抄迁移前 LoadUi 的索引口径） ====================

    static string SelectedTag(ComboBox combo) =>
        combo?.SelectedItem is ComboBoxItem item ? item.Tag as string : null;

    static int ParseInt(string text, int fallback) =>
        int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value)
            ? value : fallback;

    static int CardSlideIndex(string value)
    {
        switch (Settings.NormalizeCardSlide(value))
        {
            case "Left": return 1;
            case "Right": return 2;
            case "Follow": return 3;
            default: return 0;
        }
    }

    static int CursorIndex(string value)
    {
        switch (Settings.NormalizeCursor(value))
        {
            case "None": return 0;
            case "Bar": return 2;
            case "Underline": return 3;
            case "Outline": return 4;
            default: return 1;
        }
    }

    static int TextEffectIndex(string value) =>
        string.Equals(Settings.NormalizeTextEffect(value), "Particle", StringComparison.Ordinal) ? 1 : 0;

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
}
