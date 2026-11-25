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
            // 数据源页的设备枚举必须先于分区 Reload：分区按本轮快照状态填充占位项 / 真实列表。
            BeginDataDeviceEnumeration();
            // 已创建的分区跟随新的工作副本 / 外观令牌；首次构造时页宿主还没创建，由 CreateSettingsPageHosts 读取。
            SyncSectionAppearance();
            _appearancePage?.Reload(_working);
            _behaviorPage?.Reload(_working);
            _dataPage?.Reload(_working);
            _hotkeysPage?.Reload(_working);
            // 分区重新读过快照：安排后台回填并补失败提示（旧 LoadUi 的 Fill* + 失败位就是这一步）。
            RestartDataDeviceSnapshots();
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

            // 毛玻璃（高级分区）已迁进 appearance.advanced：LoadUi 不再直接读写玻璃控件，
            // 由页宿主转发 Reload；这里继续装载同一页 legacy 的文字 / 配色 / 圆角等控件。
            string align = Settings.NormalizeCardAlign(s.Style.CardAlign);
            CardAlignCombo.SelectedIndex = align == "Left" ? 1 : align == "Right" ? 2 : 0;

            CliWidthBox.Text = s.Cli.MaxWidth.ToString("0", CultureInfo.InvariantCulture);
            CliHeightBox.Text = s.Cli.MaxHeight.ToString("0", CultureInfo.InvariantCulture);
            CliEntryBox.Text = s.Cli.EntryMaxHeight.ToString("0", CultureInfo.InvariantCulture);
            CliEntriesBox.Text = s.Cli.MaxEntries.ToString(CultureInfo.InvariantCulture);

            FontSizeSlider.Value = s.Style.FontSize;
            IconScaleSlider.Value = s.Style.IconScale;
            BoldCheck.IsChecked = s.Style.Bold;
            FgBox.Text = s.Style.Foreground;
            AlignCombo.SelectedIndex = AlignmentIndex(s.Style.TextAlignment);
            PaddingSlider.Value = s.Style.Padding;
            LineHeightSlider.Value = s.Style.LineHeight;
            MonoReadoutsCheck.IsChecked = s.Style.MonoReadouts;
            // 背景 / 装饰 / 等高线与动效 / 终末地视觉 / 高级一样已迁到分区：窗口不再装载这些控件，
            // 由页宿主转发 Reload；窗口只留文字、CLI、主题等 legacy 字段。
            OutlineCheck.IsChecked = s.Style.TextOutline;
            OutlineColorBox.Text = s.Style.OutlineColor;
            OutlineSlider.Value = s.Style.OutlineThickness;

            // 颜色合法性已由 CardColorPicker 自己标红；这里只做镜像行回填（含程序化赋值后的同步）。
            LoadColorFields();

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
        UpdateContextUiState();
        RebuildCardList();
        RenderThemePreview();
        ClearDirty();
        CaptureCleanSnapshot();
        SettingsPerf.End(SettingsPerf.Stages.LoadUi, perfLoadUi);
        return true;
    }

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

    string AlignmentTag()
    {
        var item = AlignCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeTextAlign(item is null ? "Left" : item.Tag as string);
    }

    /// <summary>
    /// 外观里仍留在 legacy XAML 的「子设置只在父选项打开时才有意义」的显隐。
    /// 统一放在一处，避免每个事件各写一套、漏掉某个入口（LoadUi / 主题应用 / 手动切换）。
    ///
    /// 已迁分区不再由这里操作：数据源页 7 个分区、外观「高级」「动效」「终末地视觉」以及
    /// M4c 的「背景」「装饰」「等高线」都由模块自己维护显隐与启用关系；本方法只剩
    /// 「描边选项」这一块 legacy 控件（文字分区尚未迁移）。
    ///
    /// 注意：这里只控制显示与可用性，不改值。隐藏项仍在设置树里保留原值，
    /// 所以关掉父选项再打开，用户之前的子设置不会丢。
    /// </summary>
    void UpdateContextUiState()
    {
        if (OutlineOptionsRow is not null)
            OutlineOptionsRow.Visibility = OutlineCheck is not null && OutlineCheck.IsChecked == true
                ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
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
                // 行为页的 X / Y 与固定宽度数字框是延迟提交：保存前补一次，避免半截输入被丢掉。
                _behaviorPage?.CommitPendingEdits();
                // 数据源页：数字框是延迟提交；设备枚举失败的轮次还要在这里恢复 GPU / 网卡的
                // 保护值，磁盘只在快照不可用时恢复装载白名单（I-1），等价于旧 ReadUi 的分支（S-05）。
                _dataPage?.CommitPendingEdits();
                // 热键页目前没有延迟提交（录制 / 清空立即写树），保留这次转发是为了契约一致：
                // 以后加「失焦才提交」的输入时不用再想起来接这里。
                _hotkeysPage?.CommitPendingEdits();
                // 外观「高级」分区的模糊强度 / 刷新帧率数字框是延迟提交：直接点保存时补一次，
                // 避免半截输入被丢掉（旧页由 BindNumberBox 的失焦提交覆盖同一场景）。
                _appearancePage?.CommitPendingEdits();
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
            // 毛玻璃（appearance.advanced）、背景 / 装饰 / 等高线（M4c）、动效 / 终末地视觉（M4b）
            // 全部由分区直接写回设置树；窗口不再逐控件读取。
            s.Style.TextAlignment = AlignmentTag();
            s.Style.Padding = Math.Round(PaddingSlider.Value);
            s.Style.LineHeight = Math.Round(LineHeightSlider.Value);
            s.Style.MonoReadouts = MonoReadoutsCheck.IsChecked == true;

            s.Style.TextOutline = OutlineCheck.IsChecked == true;
            s.Style.OutlineColor = (OutlineColorBox.Text ?? "").Trim();
            s.Style.OutlineThickness = Math.Round(OutlineSlider.Value, 2);

            s.Behavior.SettingsTheme = _settingsDark ? "Dark" : "Light";
            s.Behavior.SettingsPreviewBg = _previewBg;

            s.Style.CardAlign = CardAlignCombo.SelectedIndex == 1 ? "Left"
                               : CardAlignCombo.SelectedIndex == 2 ? "Right" : "Auto";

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
        // 已迁分区的原位置颜色框由各自模块 CommitPendingEdits 提交（页宿主在 ReadUi 前转发）；
        // 这里只收仍留在窗口里的三行与全部配色镜像行。
        CardColorPicker[] originals = { ThemePreviewBgBox, FgBox, OutlineColorBox };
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
        // 背景 / 装饰的颜色框已迁进分区：这里先按「没有原控件」直接读写设置树，
        // 分区创建时会把自己的取色器登记回来（RegisterColorSource），再切换成双向同步。
        AddColorMirror("背景色", null, false, "7 位 #RRGGBB，透明度用背景不透明度",
                       s => s.Background, (s, v) => s.Background = v, ColorTextMode.StrictRgb);
        AddColorMirror("强调色", null, false, "#RRGGBB / #AARRGGBB；选中态、主按钮与强调元素",
                       s => s.Accent, (s, v) => s.Accent = v);
        AddColorMirror("危险色", null, false, "#RRGGBB / #AARRGGBB；错误文字与危险按钮",
                       s => s.Danger, (s, v) => s.Danger = v);
        AddColorMirror("成功色", null, true, "空 = 沿用强调色",
                       s => s.Success, (s, v) => s.Success = v);
        AddColorMirror("警告色", null, true, "空 = 前景色 90%",
                       s => s.Warning, (s, v) => s.Warning = v);
        AddColorMirror("进度条颜色", null, true, "空 = 跟随强调色",
                       s => s.Progress, (s, v) => s.Progress = v);
        AddColorMirror("弱化色", null, true, "空 = 前景色 45%", s => s.Muted, (s, v) => s.Muted = v);
        AddColorMirror("边框色", null, true, "空 = 前景色 10%", s => s.Border, (s, v) => s.Border = v);
        AddColorMirror("面板色", null, true, "空 = 前景色 4.5%", s => s.Panel, (s, v) => s.Panel = v);
        AddColorMirror("滚动条", null, true, "空 = 前景色 18%", s => s.Scrollbar, (s, v) => s.Scrollbar = v);
        AddColorMirror("滚动条悬停", null, true, "空 = 前景色 40%", s => s.ScrollbarHot, (s, v) => s.ScrollbarHot = v);
        AddColorMirror("描边颜色", OutlineColorBox, true, "空 = 不描边", null, null);
        AddColorMirror("边缘条颜色", null, true, "空 = 跟随强调色",
                       s => s.EdgeBarColor, (s, v) => s.EdgeBarColor = v);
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
        var field = new ColorField { Row = row, Source = source, Read = read, Write = write };
        _colorFields.Add(field);
        ColorsPanel.Children.Add(row);

        row.ValueChanged += value =>
        {
            if (_colorSyncing) return;

            // 原控件在分区里时才为空；未创建分区 / 纯令牌行按设置树直接写回。
            // ValueChanged 只给归一化后的合法值；空串在这里也合法（AllowEmpty），由 s.Normalize() 兜底。
            ColorField current = field;
            if (current.Source is null)
            {
                if (current.Write is not null && _working?.Style is not null)
                    current.Write(_working.Style, value);

                // 再补上原控件那条事件链：标脏、刷新预览、主题名失效。
                // LoadUi 回填时 _suppress 为真，UiChanged 会自己早退，不会误标脏。
                UiChanged();
                return;
            }

            // 镜像 → 原控件：写的是归一化后的合法值。CardColorPicker 的程序化赋值不会触发
            // 自己的 ValueChanged，所以这里显式补上原控件原先由 TextChanged 承担的那一步：
            // 已登记的颜色由分区自己写设置树，这里用 Write 兜底（普通颜色没有 Write）。
            // _colorSyncing 只是防御性保险，和迁移前 TextChanged 的做法一致。
            _colorSyncing = true;
            try { current.Source.Value = value; }
            finally { _colorSyncing = false; }

            if (current.Write is not null && _working?.Style is not null)
                current.Write(_working.Style, value);

            if (ReferenceEquals(current.Source, ThemePreviewBgBox))
                ThemePreviewBgChanged(value);
            else
                UiChanged();
        };

        if (source is null) return;

        // 原控件 → 镜像：只跟用户操作，程序化回填统一走 LoadColorFields（见下）。
        WireColorSource(field, source);
        row.Value = source.Value;
    }

    /// <summary>原控件 → 镜像的单项接线；分区登记自己的取色器时复用同一实现。</summary>
    void WireColorSource(ColorField field, CardColorPicker source) =>
        source.ValueChanged += value =>
        {
            if (_colorSyncing) return;
            _colorSyncing = true;
            try { field.Row.Value = value; }
            finally { _colorSyncing = false; }
        };

    /// <summary>
    /// 分区创建后登记原位置颜色框（阶段 2 M4c）：按镜像行标题找到同一颜色字段，切到双向同步，
    /// 并补一次取色器皮肤与初值。重复登记只记 Warn，不接第二份事件（避免一次输入同步两次）。
    /// </summary>
    void RegisterColorSource(string label, CardColorPicker picker)
    {
        if (picker is null || string.IsNullOrEmpty(label)) return;

        ColorField field = null;
        foreach (ColorField candidate in _colorFields)
        {
            if (candidate.Row is not null &&
                string.Equals(candidate.Row.Label, label, StringComparison.Ordinal))
            {
                field = candidate;
                break;
            }
        }

        if (field is null)
        {
            Log.Warn($"分区登记的颜色行「{label}」不在配色方案镜像里，已忽略");
            return;
        }

        if (field.Source is not null)
        {
            Log.Warn($"颜色行「{label}」已经登记过原控件，忽略重复登记");
            return;
        }

        field.Source = picker;
        WireColorSource(field, picker);

        string value = field.Read is not null && _working?.Style is not null
            ? field.Read(_working.Style)
            : picker.Value;
        _colorSyncing = true;
        try
        {
            picker.Value = value ?? "";
            field.Row.Value = picker.Value;
        }
        finally
        {
            _colorSyncing = false;
        }

        ApplyColorPickerSkin(picker, _working?.Style);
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
        ApplyColorPickerSkin(OutlineColorBox, style);
        // 背景 / 装饰分区的取色器由模块在 Reload / RefreshAppearance 里自己套皮肤。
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
