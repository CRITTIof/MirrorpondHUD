using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 文字 ====================

/// <summary>
/// 外观 ·「文字」分区（阶段 2 M4d）：字体 + 筛选、字号、加粗、等宽读数、文字颜色、
/// 图标字号、对齐、内边距、行高、文字描边（开关 + 颜色 + 粗细）。
///
/// 几何逐像素照抄迁移前 XAML：字体下拉 300 宽 + 右侧「筛选」提示 + 120 宽输入框，
/// 字号 / 图标字号 / 内边距 / 行高 / 描边粗细是「滑块 + 数字框」行，加粗 / 等宽读数 /
/// 文字描边三个复选框仍占 110px 标签列（下边距分别 12 / 12 / 8），描边选项整行
/// 只在开关打开时显示。
///
/// 字体表是进程级数据（S-18：后台枚举一次、所有设置窗共享），随本分区一起从窗口迁出；
/// 迁移前后行为不变：缓存命中同步装入，冷启动先禁用下拉并在后台枚举完成后回填，
/// 筛选只刷新同一个 <see cref="ICollectionView"/>，不换 ItemsSource、不重建列表。
///
/// 写回全部走 <see cref="SettingsSectionContext.AppearanceChanged"/>；文字颜色 / 描边颜色
/// 通过 <see cref="SettingsSectionContext.Colors"/> 与「配色方案」镜像行双向同步。
/// Reload 回填，未创建分区不提交。
/// </summary>
internal sealed class AppearanceTextSection : SettingsSectionBase, ISettingsSectionTransientState
{
    SettingsSectionContext _context;

    // ==================== 字体 ====================

    ComboBox _fontCombo;
    TextBox _fontFilter;
    List<FontItem> _allFonts;
    FontItem _selectedFont;

    /// <summary>
    /// S-18：字体下拉的筛选视图。整个分区生命周期只建一次，筛选时只 Refresh，
    /// 不再每次键入都换 ItemsSource（换源会让 ComboBox 重建全部项容器，几百项时输入明显发顿）。
    /// </summary>
    ICollectionView _fontView;

    /// <summary>当前筛选词；后台加载完成回填时要按它重新过滤，不能丢用户输入。</summary>
    string _fontKeyword = "";

    /// <summary>正在程序化套用字体列表 / 选中项：此时 SelectedItem 变化不是用户操作，不能标脏。</summary>
    bool _applyingFonts;

    /// <summary>窗口隐藏时已释放字体视图；再次 Reload 前不再往已摘掉的控件里回填。</summary>
    bool _released;

    // ==================== 文字令牌 ====================

    AppearanceNumberRow _fontSize;
    CardToggle _bold;
    CardToggle _monoReadouts;
    CardColorPicker _foreground;
    AppearanceNumberRow _iconScale;
    ComboBox _align;
    AppearanceNumberRow _padding;
    AppearanceNumberRow _lineHeight;

    CardToggle _outline;
    CardFormRow _outlineRow;
    CardColorPicker _outlineColor;
    AppearanceNumberRow _outlineThickness;

    /// <summary>正在程序化套值（Reload）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.text";

    public override string Title => "文字";

    /// <summary>
    /// 自下而上迁移：接在「卡片」（12）之后、「CLI 交互面板」（20）之前，与迁移前页面顺序一致。
    /// </summary>
    public override int Order => 15;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        // ==================== 字体 ====================

        var fontContent = new StackPanel { Orientation = Orientation.Horizontal };
        _fontCombo = SettingsSectionControls.HostCombo(300);
        _fontCombo.HorizontalAlignment = HorizontalAlignment.Left;
        _fontCombo.ItemTemplate = FontItemTemplate;
        _fontCombo.SelectionChanged += (sender, e) => WriteFont();
        fontContent.Children.Add(_fontCombo);

        var filterLabel = new TextBlock
        {
            Text = "筛选",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 6, 0),
        };
        // 旧 XAML 用 DynamicResource TextSecondary；资源缺失时保持默认前景（测试环境没有 Application）。
        filterLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        fontContent.Children.Add(filterLabel);

        _fontFilter = SettingsSectionControls.HostText(120, new Thickness(0));
        _fontFilter.ToolTip = "输入关键字筛选字体，例如：雅黑 / Sim / Kai";
        _fontFilter.TextChanged += (sender, e) => FilterFonts(_fontFilter.Text);
        fontContent.Children.Add(_fontFilter);

        CardFormRow fontRow = form.AddRow("字体", fontContent);
        fontRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 字号 ====================
        // 旧滑块是 TickFrequency=1 但不吸附；AppearanceNumberRow.Add 的 tick 会把吸附打开，
        // 所以这里手工 Attach（几何与 Add 的默认行一致：260 滑杆 + 58 数字框）。

        var sizeContent = new StackPanel { Orientation = Orientation.Horizontal };
        Slider sizeSlider = SettingsSectionControls.HostSlider(260, 6, 96);
        sizeSlider.TickFrequency = 1;
        sizeSlider.IsSnapToTickEnabled = false;
        TextBox sizeBox = SettingsSectionControls.HostText(58, new Thickness(10, 0, 0, 0));
        sizeBox.TextAlignment = TextAlignment.Right;
        sizeContent.Children.Add(sizeSlider);
        sizeContent.Children.Add(sizeBox);
        _fontSize = AppearanceNumberRow.Attach(sizeSlider, sizeBox, "0",
            (value, notify) => WriteStyle(style => style.FontSize = Math.Round(value), notify));
        CardFormRow sizeRow = form.AddRow("字号", sizeContent);
        sizeRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 加粗 / 等宽读数 ====================

        _bold = SettingsSectionControls.HostToggle("加粗");
        _bold.Checked += (sender, e) => WriteBold();
        _bold.Unchecked += (sender, e) => WriteBold();
        SettingsSectionControls.AddWholeRow(form, _bold, new Thickness(110, 0, 0, 12));

        _monoReadouts = SettingsSectionControls.HostToggle("读数使用等宽数字");
        _monoReadouts.ToolTip = "指标数字刷新时不横跳；只改 0–9 的数字串。";
        _monoReadouts.Checked += (sender, e) => WriteMonoReadouts();
        _monoReadouts.Unchecked += (sender, e) => WriteMonoReadouts();
        SettingsSectionControls.AddWholeRow(form, _monoReadouts, new Thickness(110, 0, 0, 12));

        // ==================== 文字颜色 ====================

        _foreground = NewColorPicker(false, ColorTextMode.StrictRgb, null);
        _foreground.ValueChanged += value => WriteStyle(style => style.Foreground = (value ?? "").Trim(), true);
        var foregroundContent = new StackPanel { Orientation = Orientation.Horizontal };
        foregroundContent.Children.Add(_foreground);
        TextBlock foregroundHint = SettingsSectionControls.HostHint(
            "默认白；粒子聚字跟随此色", new Thickness(10, 0, 0, 0));
        foregroundHint.VerticalAlignment = VerticalAlignment.Center;
        foregroundContent.Children.Add(foregroundHint);
        CardFormRow foregroundRow = form.AddRow("文字颜色", foregroundContent);
        foregroundRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 图标字号 ====================

        TextBlock iconHint = SettingsSectionControls.HostHint(
            "× 正文字号。1.0 与文字等高，默认 1.15 略大一圈；按字形墨迹垂直居中",
            new Thickness(12, 0, 0, 0));
        iconHint.MaxWidth = 330;
        _iconScale = AppearanceNumberRow.Add(
            form, "图标字号", null, 0, 0.5, 3, 0, "0.00",
            (value, notify) => WriteStyle(style => style.IconScale = Math.Round(value, 2), notify),
            new Thickness(0, 0, 0, 10), inlineHint: iconHint);

        // ==================== 对齐 ====================

        _align = SettingsSectionControls.HostCombo(160);
        _align.HorizontalAlignment = HorizontalAlignment.Left;
        _align.Items.Add(SettingsSectionControls.HostItem("左对齐", "Left"));
        _align.Items.Add(SettingsSectionControls.HostItem("居中", "Center"));
        _align.Items.Add(SettingsSectionControls.HostItem("右对齐", "Right"));
        // W4-02：主题文件与渲染端都支持 Justify，设置页必须能显示与保存。
        _align.Items.Add(SettingsSectionControls.HostItem("两端对齐", "Justify"));
        _align.Items.Add(SettingsSectionControls.HostItem("跟随卡片对齐方式", "Card"));
        _align.SelectionChanged += (sender, e) => WriteAlign();
        CardFormRow alignRow = form.AddRow("对齐", _align);
        alignRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 内边距 / 行高 ====================

        _padding = AppearanceNumberRow.Add(
            form, "内边距", null, 0, 0, 80, 0, "0",
            (value, notify) => WriteStyle(style => style.Padding = Math.Round(value), notify),
            new Thickness(0, 0, 0, 10));

        _lineHeight = AppearanceNumberRow.Add(
            form, "行高", null, 0, 0, 120, 0, "0",
            (value, notify) => WriteStyle(style => style.LineHeight = Math.Round(value), notify),
            new Thickness(0, 0, 0, 10));

        // ==================== 文字描边 ====================

        _outline = SettingsSectionControls.HostToggle("文字描边");
        _outline.ToolTip = "亮色或花哨背景上也能看清";
        _outline.Checked += (sender, e) => WriteOutline();
        _outline.Unchecked += (sender, e) => WriteOutline();
        SettingsSectionControls.AddWholeRow(form, _outline, new Thickness(110, 4, 0, 8));

        var outlineContent = new StackPanel { Orientation = Orientation.Horizontal };
        _outlineColor = NewColorPicker(true, ColorTextMode.Flexible, "空 = 不描边");
        _outlineColor.ValueChanged += value =>
            WriteStyle(style => style.OutlineColor = (value ?? "").Trim(), true);
        outlineContent.Children.Add(_outlineColor);

        outlineContent.Children.Add(new TextBlock
        {
            Text = "粗细",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 8, 0),
        });
        Slider outlineSlider = SettingsSectionControls.HostSlider(120, 0.2, 10);
        TextBox outlineBox = SettingsSectionControls.HostText(58, new Thickness(8, 0, 0, 0));
        outlineBox.TextAlignment = TextAlignment.Right;
        outlineContent.Children.Add(outlineSlider);
        outlineContent.Children.Add(outlineBox);
        _outlineThickness = AppearanceNumberRow.Attach(outlineSlider, outlineBox, "0.0",
            (value, notify) => WriteStyle(style => style.OutlineThickness = Math.Round(value, 2), notify));

        _outlineRow = form.AddRow("描边颜色", outlineContent);
        _outlineRow.Margin = new Thickness(0, 0, 0, 10);

        Reload(context.Settings);

        // 配色方案的镜像行按标题找原控件；登记后双向同步（未登记时镜像行直接读写设置树）。
        context.Colors?.RegisterSource("文字颜色", _foreground, context.Settings, context.Dark);
        context.Colors?.RegisterSource("描边颜色", _outlineColor, context.Settings, context.Dark);
        return form;
    }

    // ==================== 写回 ====================

    void WriteFont()
    {
        if (_syncing || _applyingFonts) return;
        if (_fontCombo.SelectedItem is not FontItem font) return;

        _selectedFont = font;
        if (string.IsNullOrWhiteSpace(font.Family)) return;
        WriteStyle(style => style.FontFamily = font.Family, true);
    }

    void WriteBold()
    {
        if (_syncing) return;
        WriteStyle(style => style.Bold = _bold.IsChecked == true, true);
    }

    void WriteMonoReadouts()
    {
        if (_syncing) return;
        WriteStyle(style => style.MonoReadouts = _monoReadouts.IsChecked == true, true);
    }

    void WriteAlign()
    {
        if (_syncing) return;

        var item = _align.SelectedItem as ComboBoxItem;
        string align = Settings.NormalizeTextAlign(item?.Tag as string);
        WriteStyle(style => style.TextAlignment = align, true);
    }

    void WriteOutline()
    {
        if (_syncing) return;

        WriteStyle(style => style.TextOutline = _outline.IsChecked == true, true);
        ApplyOutlineRow();
    }

    void WriteStyle(Action<StyleSettings> write, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        write(style);
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    // ==================== 联动 / 回填 ====================

    /// <summary>描边颜色 / 粗细整行只在「文字描边」打开时显示（旧 <c>UpdateContextUiState</c> 的描边段）。</summary>
    void ApplyOutlineRow()
    {
        if (_outlineRow is null) return;
        _outlineRow.Visibility = _outline?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _fontCombo is null) return;

        _released = false;
        _syncing = true;
        try
        {
            _fontSize.SetValue(style.FontSize);
            _iconScale.SetValue(style.IconScale);
            _padding.SetValue(style.Padding);
            _lineHeight.SetValue(style.LineHeight);
            _bold.IsChecked = style.Bold;
            _monoReadouts.IsChecked = style.MonoReadouts;
            _foreground.Value = style.Foreground ?? "";
            _align.SelectedIndex = AlignmentIndex(style.TextAlignment);
            _outline.IsChecked = style.TextOutline;
            _outlineColor.Value = style.OutlineColor ?? "";
            _outlineThickness.SetValue(style.OutlineThickness);
        }
        finally
        {
            _syncing = false;
        }

        ApplyOutlineRow();
        // 字体表可能换族（导入主题 / 恢复默认）：只换选中项 + 视图筛选，不重建字体表（S-18）。
        LoadFontsIntoUi(style.FontFamily);
    }

    public override void RefreshAppearance(StyleSettings style)
    {
        if (_foreground is null) return;

        ApplyPickerSkin(_foreground, style);
        ApplyPickerSkin(_outlineColor, style);
    }

    public override void CommitPendingEdits()
    {
        _fontSize?.CommitPendingEdits();
        _iconScale?.CommitPendingEdits();
        _padding?.CommitPendingEdits();
        _lineHeight?.CommitPendingEdits();
        _outlineThickness?.CommitPendingEdits();
        _foreground?.CommitPendingEdits();
        _outlineColor?.CommitPendingEdits();
    }

    /// <summary>
    /// 窗口隐藏时释放字体视图（S-14）：字体表本身在进程级静态缓存里，重新打开只需重建视图。
    /// 不释放会一直持有几百个 <see cref="FontItem"/> 与 <see cref="ICollectionView"/>。
    /// </summary>
    public void ReleaseTransientState()
    {
        _released = true;
        _applyingFonts = true;
        try
        {
            if (_fontCombo is not null)
            {
                _fontCombo.ItemsSource = null;
                _fontCombo.SelectedItem = null;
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

    // ==================== 字体表 ====================

    /// <summary>
    /// 字体下拉项：显示中文名（有的话）并用自己的字体渲染。
    /// 从 <see cref="SettingsWindow"/> 的嵌套类型迁出（阶段 2 M4d），绑定字段名保持不变。
    /// </summary>
    internal sealed class FontItem
    {
        public string Family { get; set; }

        public string Display { get; set; }

        public bool Chinese { get; set; }

        public override string ToString() => Display;
    }

    /// <summary>
    /// 字体项模板（迁移前 XAML 的 <c>ItemTemplate</c>）：文本用 Display、字体用 Family、字号 14。
    /// 下拉项与合起后的选中框共用同一模板，与旧页观感一致。
    /// </summary>
    static readonly DataTemplate FontItemTemplate = BuildFontItemTemplate();

    static DataTemplate BuildFontItemTemplate()
    {
        var template = new DataTemplate();
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(FontItem.Display)));
        text.SetBinding(TextBlock.FontFamilyProperty, new Binding(nameof(FontItem.Family)));
        text.SetValue(TextBlock.FontSizeProperty, 14.0);
        template.VisualTree = text;
        return template;
    }

    /// <summary>
    /// S-18：系统字体表是进程级数据，后台枚举一次、所有设置窗实例共享。
    /// 旧实现在 UI 线程首次打开设置窗时全量枚举（还要取本地化名），中文字体多的机器会停顿数百毫秒。
    /// 宿主启动时用 <see cref="WarmFontCache"/> 预热。
    /// </summary>
    static readonly object FontGate = new();
    static List<FontItem> _fontCache;
    static Task<List<FontItem>> _fontLoad;

    /// <summary>启动时预热（宿主构造 OverlayController 时调用）：后台枚举字体，首次打开设置窗直接命中缓存。</summary>
    internal static void WarmFontCache() => _ = EnsureFontCacheAsync();

    static Task<List<FontItem>> EnsureFontCacheAsync()
    {
        lock (FontGate)
        {
            if (_fontCache is not null) return Task.FromResult(_fontCache);

            return _fontLoad ??= Task.Factory.StartNew(() =>
            {
                List<FontItem> fonts = LoadSystemFonts();
                lock (FontGate)
                {
                    // 空表代表枚举失败：不写入缓存，下次打开设置窗再试一次（失败原因已进日志）。
                    if (fonts.Count > 0) _fontCache = fonts;
                    _fontLoad = null;
                }
                return fonts;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
    }

    static bool TryGetFontCache(out List<FontItem> fonts)
    {
        lock (FontGate)
        {
            fonts = _fontCache;
            return fonts is not null;
        }
    }

    /// <summary>
    /// 独立 STA 线程枚举系统字体：WPF 的字体表 API 在部分系统上要求 STA，
    /// 直接扔进线程池（MTA）有踩坑风险；这里用一次性线程，读完只返回纯字符串数据，
    /// 不把任何 WPF 对象带出后台线程。
    /// </summary>
    static List<FontItem> LoadSystemFonts()
    {
        try
        {
            XmlLanguage zh = XmlLanguage.GetLanguage("zh-CN");
            var items = new List<FontItem>();

            foreach (FontFamily family in Fonts.SystemFontFamilies)
            {
                string name = family.Source;
                if (string.IsNullOrWhiteSpace(name)) continue;

                string local = null;
                try
                {
                    if (family.FamilyNames.ContainsKey(zh)) local = family.FamilyNames[zh];
                }
                catch (Exception ex)
                {
                    // 个别字体族读不到本地化名：退回英文名即可，不影响列表可用性。
                    Log.Debug($"读取字体本地化名失败({name}): {ex.Message}");
                }

                bool chinese = !string.IsNullOrWhiteSpace(local)
                               && !string.Equals(local, name, StringComparison.OrdinalIgnoreCase)
                               && HasCjk(local);

                string display = chinese ? $"{local} ({name})" : name;
                items.Add(new FontItem { Family = name, Display = display, Chinese = chinese });
            }

            // 2.45.6：嵌入的思源黑体不在 SystemFontFamilies 里，手动放在第一项；
            // 否则默认值 "Noto Sans SC" 在字体下拉中选不中，看起来像“空字体”。
            items.Insert(0, new FontItem
            {
                Family = HudFont.DefaultName,
                Display = HudFont.DisplayName,
                Chinese = true
            });

            List<FontItem> sorted = items
                .OrderBy(f => f.Chinese ? 0 : 1)
                .ThenBy(f => f.Display, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            Log.Info($"系统字体枚举完成：{sorted.Count} 项（后台线程）");
            return sorted;
        }
        catch (Exception ex)
        {
            // 字体表读不到属于环境故障：界面显示空列表并带提示，原因必须进日志。
            Log.Warn($"系统字体枚举失败: {ex.Message}");
            return new List<FontItem>();
        }
    }

    /// <summary>
    /// 把字体列表装进界面。缓存命中时同步完成；冷启动时先禁用下拉框，
    /// 后台枚举完成后回到 UI 线程回填 —— UI 线程不再做全量枚举（S-18）。
    /// </summary>
    void LoadFontsIntoUi(string family)
    {
        _fontKeyword = "";

        if (TryGetFontCache(out var cached))
        {
            ApplyFontList(cached, family);
            return;
        }

        _applyingFonts = true;
        try
        {
            _fontCombo.ItemsSource = null;
            _fontCombo.SelectedItem = null;
            _fontCombo.IsEnabled = false;
            _fontCombo.ToolTip = "正在后台加载系统字体…";
        }
        finally
        {
            _applyingFonts = false;
        }

        _ = EnsureFontCacheAsync().ContinueWith(task =>
        {
            if (task.Status != TaskStatus.RanToCompletion) return;
            _fontCombo.Dispatcher.BeginInvoke(new Action(() => ApplyFontList(task.Result, family)),
                DispatcherPriority.Background);
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// 装入字体视图并选中当前族。窗口隐藏后（<see cref="_released"/>）迟到的后台结果直接丢弃，
    /// 下次 Reload 会走缓存重建视图；<c>internal</c> 供测试注入合成字体表，避免依赖机器字体。
    /// </summary>
    internal void ApplyFontList(List<FontItem> fonts, string family)
    {
        if (_released || _fontCombo is null) return;

        // 整段都必须在「程序化应用」标记内：给 ComboBox 换 ItemsSource 会同步把选中项
        // 对齐到视图的 CurrentItem（第一项），那不是用户选择，绝不能写回 FontFamily。
        // 迁移前窗口只把选中项记进 _selectedFont、保存时才读，所以同一个同步不会改设置树；
        // 迁进分区后选择事件直接写树，必须把换源 / 刷新 / 选中三步一起罩住。
        bool wasApplying = _applyingFonts;
        _applyingFonts = true;
        try
        {
            // 缓存列表是共享的，视图必须按分区实例建；Reload 时复用同一个视图，保留筛选状态。
            if (!ReferenceEquals(_allFonts, fonts) || _fontView is null)
            {
                _allFonts = fonts;
                _fontView = new ListCollectionView(fonts) { Filter = FontPassesFilter };
            }
            // 冷启动时 LoadFontsIntoUi 会先摘掉 ItemsSource 摆「加载中」占位；后台结果回来时
            // 即使列表引用没变也要把同一个视图重新挂回去，否则下拉会一直空白。
            if (!ReferenceEquals(_fontCombo.ItemsSource, _fontView)) _fontCombo.ItemsSource = _fontView;

            _selectedFont = fonts.FirstOrDefault(
                                f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase))
                            // W4-05：兜底与 Settings.Normalize 的迁移方向一致（思源黑体），不再退回微软雅黑。
                            ?? fonts.FirstOrDefault(
                                f => string.Equals(f.Family, HudFont.DefaultName, StringComparison.OrdinalIgnoreCase))
                            ?? fonts.FirstOrDefault();

            _fontCombo.IsEnabled = true;
            _fontCombo.ToolTip = fonts.Count == 0 ? "系统字体枚举失败（详情见日志）" : null;

            _fontFilter.Text = _fontKeyword;
            _fontView.Refresh();
            _fontCombo.SelectedItem = _selectedFont;
        }
        finally
        {
            _applyingFonts = wasApplying;
        }

        // 字体表是后台枚举的：装好之后请宿主补一帧预览（旧实现由下拉选中同步副作用触发）。
        // 否则构造期渲染的缩略图会停在等高线等异步装饰就绪之前，预览与卡片实际观感不一致。
        _context?.RefreshPreview?.Invoke();
    }

    static bool HasCjk(string text)
    {
        foreach (char c in text)
            if (c >= 0x3400 && c <= 0x9FFF) return true;
        return false;
    }

    void FilterFonts(string keyword)
    {
        _fontKeyword = (keyword ?? "").Trim();

        // 字体还在后台枚举：加载完成后 ApplyFontList 会按这个关键字刷新视图。
        if (_fontView is null) return;

        // S-18：只刷新同一个视图的过滤结果，不换 ItemsSource、不重建 List。
        bool wasApplying = _applyingFonts;
        _applyingFonts = true;
        try
        {
            _fontView.Refresh();
            _fontCombo.SelectedItem = _selectedFont;
        }
        finally
        {
            _applyingFonts = wasApplying;
        }
    }

    bool FontPassesFilter(object item)
    {
        if (_fontKeyword.Length == 0) return true;
        if (item is not FontItem font) return false;

        return font.Family.IndexOf(_fontKeyword, StringComparison.CurrentCultureIgnoreCase) >= 0
               || font.Display.IndexOf(_fontKeyword, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }

    /// <summary>文字对齐：Left / Center / Right / Justify / Card，下标与迁移前 <c>AlignmentIndex</c> 一致。</summary>
    static int AlignmentIndex(string value)
    {
        string mode = Settings.NormalizeTextAlign(value);
        if (mode == "Center") return 1;
        if (mode == "Right") return 2;
        if (mode == "Justify") return 3;
        if (mode == "Card") return 4;
        return 0;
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
}
