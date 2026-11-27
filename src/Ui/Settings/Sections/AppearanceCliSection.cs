using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → CLI 交互面板 ====================

/// <summary>
/// 外观 ·「CLI 交互面板」分区（阶段 2 M4d）：面板最大宽 / 高、内部小面板最大高、最多保留条数。
/// AI 对话与命令行共用这套尺寸。
///
/// 几何逐像素照抄迁移前 XAML：顶部说明下边距 8、两行「110px 标签列 + 横排数字框」下边距 8、
/// 底部缩进 110 的说明下边距 10；数字框仍是「回车 / 失焦提交」，边打字边重建预览会抖。
///
/// 校验语义照搬迁移前的 <c>ApplyCliBoxesTo</c>（S-19）：非法输入就地标红 + ToolTip 并保留原文，
/// 超范围按区间钳制并在框上说明实际生效值，只有设置值真的变化才提交；两条区间互相约束
/// （单条记录高度不能大于面板最大高度）。写回走 <see cref="SettingsSectionContext.AppearanceChanged"/>。
/// </summary>
internal sealed class AppearanceCliSection : SettingsSectionBase, ISettingsSectionPendingEdits
{
    SettingsSectionContext _context;

    TextBox _width;
    TextBox _height;
    TextBox _entryHeight;
    TextBox _entries;

    /// <summary>正在程序化套值（Reload）：此时 TextChanged 不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.cli";

    public override string Title => "CLI 交互面板";

    /// <summary>
    /// 自下而上迁移：接在「文字」（15）之后、「背景」（30）之前，与迁移前页面顺序一致。
    /// </summary>
    public override int Order => 20;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        form.Children.Add(SettingsSectionControls.HostHint(
            "AI 对话与命令行共用这套尺寸。", new Thickness(0, 0, 0, 8)));

        // ==================== 面板尺寸 ====================

        var sizeContent = new WrapPanel { Orientation = Orientation.Horizontal };
        sizeContent.Children.Add(LineLabel("最大宽度"));
        _width = NumberBox(62, new Thickness(6, 0, 6, 0));
        sizeContent.Children.Add(_width);
        sizeContent.Children.Add(LineLabel("DIP · 最大高度"));
        _height = NumberBox(62, new Thickness(6, 0, 6, 0));
        sizeContent.Children.Add(_height);
        sizeContent.Children.Add(LineLabel("DIP"));
        CardFormRow sizeRow = form.AddRow("面板尺寸", sizeContent);
        sizeRow.Margin = new Thickness(0, 0, 0, 8);

        // ==================== 内部小面板 ====================

        var entryContent = new WrapPanel { Orientation = Orientation.Horizontal };
        entryContent.Children.Add(LineLabel("最大高度"));
        _entryHeight = NumberBox(62, new Thickness(6, 0, 6, 0));
        entryContent.Children.Add(_entryHeight);
        entryContent.Children.Add(LineLabel("DIP · 最多保留"));
        _entries = NumberBox(52, new Thickness(6, 0, 6, 0));
        entryContent.Children.Add(_entries);
        entryContent.Children.Add(LineLabel("条记录"));
        CardFormRow entryRow = form.AddRow("内部小面板", entryContent);
        entryRow.Margin = new Thickness(0, 0, 0, 8);

        TextBox[] boxes = { _width, _height, _entryHeight, _entries };
        foreach (TextBox box in boxes)
        {
            // 旧 BindCliBoxes：失焦或回车时提交（边打字边重建预览会抖）。
            box.LostFocus += (sender, e) => CommitBoxes(notify: true);
            box.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                CommitBoxes(notify: true);
            };
        }

        form.Children.Add(SettingsSectionControls.HostHint(
            "每轮问答、每条命令都是一块小面板，各自滚动；整块超过最大高度再用外层滑块。",
            new Thickness(110, 0, 0, 10)));

        Reload(context.Settings);
        return form;
    }

    // ==================== 写回 ====================

    /// <summary>
    /// 四个 CLI 尺寸框逐个校验、逐个提交（旧 <c>ApplyCliBoxesTo</c> 的等价实现）。
    ///
    /// 旧实现把解析失败静默换回旧值，然后无条件重写四个框：既吃掉用户输入，又会覆盖另一个
    /// 框里尚未失焦的半截内容，而且每次失焦都触发一次全量 UiChanged（标脏 + 重建预览）。
    /// 现在：非法 → 就地标红 + ToolTip（保留原文让用户改）；超范围 → 按区间钳制并在框上说明；
    /// 只有设置值真的变化才提交，只有真的要规范化时才回写那一个框。
    /// </summary>
    void CommitBoxes(bool notify)
    {
        if (_syncing) return;

        Settings settings = _context?.Settings;
        if (settings is null) return;

        CliSettings cli = settings.Cli ??= new CliSettings();
        bool markUi = notify;
        bool changed = false;

        changed |= CommitDoubleBox(_width, 240, 1600, markUi,
                                   () => cli.MaxWidth, v => cli.MaxWidth = v, "面板宽度");
        changed |= CommitDoubleBox(_height, 140, 3000, markUi,
                                   () => cli.MaxHeight, v => cli.MaxHeight = v, "面板最大高度");
        changed |= CommitDoubleBox(_entryHeight, 60, 2000, markUi,
                                   () => cli.EntryMaxHeight, v => cli.EntryMaxHeight = v, "单条记录最大高度");
        changed |= CommitIntBox(_entries, 1, 100, markUi,
                                () => cli.MaxEntries, v => cli.MaxEntries = v, "最多保留条数");

        // 两条区间互相约束（与 CliSettings.Normalize 同义）：单条高度不能超过面板最大高度。
        // 只有真的越界才回写这一个框，并说明原因。
        if (cli.EntryMaxHeight > cli.MaxHeight)
        {
            cli.EntryMaxHeight = cli.MaxHeight;
            changed = true;
            if (markUi)
            {
                _entryHeight.Text = FormatCliValue(cli.EntryMaxHeight);
                MarkFieldHint(_entryHeight, $"不能大于面板最大高度，已按 {FormatCliValue(cli.MaxHeight)} 生效");
            }
        }

        if (notify && changed) _context?.AppearanceChanged?.Invoke();
    }

    /// <summary>读一个浮点尺寸框；返回设置值是否真的变化。</summary>
    bool CommitDoubleBox(TextBox box, double min, double max, bool markUi,
                         Func<double> get, Action<double> set, string what)
    {
        string text = (box.Text ?? "").Trim();
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var parsed))
        {
            if (markUi) MarkFieldInvalid(box, $"{what}需要数字（{FormatCliValue(min)}–{FormatCliValue(max)}）");
            return false;
        }

        double value = Math.Max(min, Math.Min(max, parsed));
        if (markUi)
        {
            if (Math.Abs(value - parsed) > 0.001)
            {
                // 超范围不是格式错误：提交钳制值，并把「实际生效值」写回这个框。
                box.Text = FormatCliValue(value);
                MarkFieldHint(box, $"{what}超出范围，按 {FormatCliValue(value)} 生效（{FormatCliValue(min)}–{FormatCliValue(max)}）");
            }
            else
            {
                ClearFieldValidation(box);
            }
        }

        if (Math.Abs(get() - value) < 0.0001) return false;
        set(value);
        return true;
    }

    /// <summary>读一个整数尺寸框；返回设置值是否真的变化。</summary>
    bool CommitIntBox(TextBox box, int min, int max, bool markUi,
                      Func<int> get, Action<int> set, string what)
    {
        string text = (box.Text ?? "").Trim();
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var parsed))
        {
            if (markUi) MarkFieldInvalid(box, $"{what}需要整数（{min}–{max}）");
            return false;
        }

        int value = Math.Max(min, Math.Min(max, parsed));
        if (markUi)
        {
            if (value != parsed)
            {
                box.Text = value.ToString(CultureInfo.CurrentCulture);
                MarkFieldHint(box, $"{what}超出范围，按 {value} 生效（{min}–{max}）");
            }
            else
            {
                ClearFieldValidation(box);
            }
        }

        if (get() == value) return false;
        set(value);
        return true;
    }

    /// <summary>就地标记非法输入：红框 + ToolTip（与 CardColorPicker 的非法态同一套视觉语言）。</summary>
    void MarkFieldInvalid(TextBox box, string message)
    {
        box.BorderBrush = box.TryFindResource("Danger") as Brush;
        box.ToolTip = message;
    }

    /// <summary>值合法但被钳制：不标红（值会生效），只用 ToolTip 说明真实生效值。</summary>
    void MarkFieldHint(TextBox box, string message)
    {
        box.ClearValue(Control.BorderBrushProperty);
        box.ToolTip = message;
    }

    void ClearFieldValidation(TextBox box)
    {
        box.ClearValue(Control.BorderBrushProperty);
        box.ToolTip = null;
    }

    static string FormatCliValue(double value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    // ==================== 判脏 / 回填 ====================

    /// <summary>
    /// 延迟提交的输入还没进设置树时也要算「有未保存修改」：旧 <c>IsDirty</c> 把四个框的值
    /// 读进探测副本再比较，迁到分区后窗口读不到这些框，改由本分区报告。
    /// 非法输入不算（与旧 <c>ApplyCliBoxesTo(markUi:false)</c> 一致：解析失败保持旧值）。
    /// </summary>
    public bool HasPendingEdits
    {
        get
        {
            CliSettings cli = _context?.Settings?.Cli;
            if (cli is null || _width is null) return false;

            if (Differs(_width, cli.MaxWidth, 240, 1600)) return true;
            if (Differs(_height, cli.MaxHeight, 140, 3000)) return true;
            if (Differs(_entryHeight, cli.EntryMaxHeight, 60, 2000)) return true;
            // 单条高度被面板最大高度压住时，即使最大高度框没动也要算一次未保存修改。
            if (cli.EntryMaxHeight > cli.MaxHeight) return true;

            string text = (_entries.Text ?? "").Trim();
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int entries)
                   && Math.Max(1, Math.Min(100, entries)) != cli.MaxEntries;
        }
    }

    static bool Differs(TextBox box, double current, double min, double max)
    {
        string text = (box.Text ?? "").Trim();
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed))
            return false;
        return Math.Abs(Math.Max(min, Math.Min(max, parsed)) - current) > 0.0001;
    }

    public override void Reload(Settings settings)
    {
        CliSettings cli = settings?.Cli;
        if (cli is null || _width is null) return;

        _syncing = true;
        try
        {
            // 旧 LoadUi / PushAppearanceControls 的显示口径：整数位按 "0" 格式化，条数按 InvariantCulture。
            _width.Text = cli.MaxWidth.ToString("0", CultureInfo.InvariantCulture);
            _height.Text = cli.MaxHeight.ToString("0", CultureInfo.InvariantCulture);
            _entryHeight.Text = cli.EntryMaxHeight.ToString("0", CultureInfo.InvariantCulture);
            _entries.Text = cli.MaxEntries.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }
    }

    public override void CommitPendingEdits() => CommitBoxes(notify: false);

    // ==================== 小工具 ====================

    static TextBlock LineLabel(string text) =>
        new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    TextBox NumberBox(double width, Thickness margin)
    {
        TextBox box = SettingsSectionControls.HostText(width, margin);
        box.TextAlignment = TextAlignment.Right;
        return box;
    }
}
