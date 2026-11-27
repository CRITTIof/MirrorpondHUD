using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 外观 → 装饰 ====================

/// <summary>
/// 外观 ·「装饰」分区（阶段 2 M4c）：状态色（成功 / 警告）、进度条颜色、装饰纹样、
/// 纹样密度；等高线参数是紧随其后的独立分区（Order 50）。
///
/// 几何逐像素照抄迁移前 XAML：顶部「可选，默认关闭。」下边距 8、状态色行下边距 10
/// （内容列里 36px 宽「成功」标签 + 两个颜色框 + 3px 上间距的说明）、进度条颜色行 10、
/// 装饰纹样下拉 300 宽 / 下边距 10、纹样密度行下边距 10。
///
/// 写回全部走 <see cref="SettingsSectionContext.AppearanceChanged"/>。联动保持旧
/// <c>UpdateDecorationUiState</c> 语义：纹样选「等高线」时纹样密度行收起，并把
/// 「等高线」分区整段显示出来；其它纹样反之。分区之间没有直接引用，用页内
/// <see cref="SettingsSectionContext.VisibilityHub"/> 广播。
/// </summary>
internal sealed class AppearanceDecorationSection : SettingsSectionBase
{
    SettingsSectionContext _context;

    CardColorPicker _success;
    CardColorPicker _warning;
    CardColorPicker _progress;
    ComboBox _decoration;
    AppearanceNumberRow _density;
    CardFormRow _densityRow;

    /// <summary>正在程序化套值（Reload）：此时控件事件不是用户操作，不写树、不标脏。</summary>
    bool _syncing;

    public override string Id => "appearance.decoration";

    public override string Title => "装饰";

    /// <summary>接在「背景」（30）之后、「等高线」（50）之前，与迁移前页面顺序一致。</summary>
    public override int Order => 40;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };

        form.Children.Add(SettingsSectionControls.HostHint(
            "可选，默认关闭。", new Thickness(0, 0, 0, 8)));

        // ==================== 状态色 ====================

        var statusContent = new StackPanel();
        var statusLine = new StackPanel { Orientation = Orientation.Horizontal };
        statusLine.Children.Add(new TextBlock
        {
            Text = "成功",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 36,
        });
        _success = NewColorPicker("空 = 沿用强调色；支持 #RRGGBB / #AARRGGBB");
        _success.ValueChanged += value => WriteStyle(style => style.Success = (value ?? "").Trim(), true);
        statusLine.Children.Add(_success);

        statusLine.Children.Add(new TextBlock
        {
            Text = "警告",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 6, 0),
        });
        _warning = NewColorPicker("空 = 前景色 90%；支持 #RRGGBB / #AARRGGBB");
        _warning.ValueChanged += value => WriteStyle(style => style.Warning = (value ?? "").Trim(), true);
        statusLine.Children.Add(_warning);

        statusContent.Children.Add(statusLine);
        statusContent.Children.Add(SettingsSectionControls.HostHint(
            "成功 / 警告只建议用在状态点与进度条上，不做大面积色块。",
            new Thickness(0, 3, 0, 0)));

        CardFormRow statusRow = form.AddRow("状态色", statusContent);
        statusRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 进度条颜色 ====================

        var progressLine = new StackPanel { Orientation = Orientation.Horizontal };
        _progress = NewColorPicker("空 = 跟随强调色；支持 #RRGGBB / #AARRGGBB");
        _progress.ValueChanged += value => WriteStyle(style => style.Progress = (value ?? "").Trim(), true);
        progressLine.Children.Add(_progress);

        TextBlock progressHint = SettingsSectionControls.HostHint(
            "媒体 / 歌词 / 中转站共用；成功、错误状态仍会覆盖", new Thickness(10, 0, 0, 0));
        progressHint.VerticalAlignment = VerticalAlignment.Center;
        progressLine.Children.Add(progressHint);

        CardFormRow progressRow = form.AddRow("进度条颜色", progressLine);
        progressRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 装饰纹样 ====================

        _decoration = SettingsSectionControls.HostCombo(300);
        _decoration.HorizontalAlignment = HorizontalAlignment.Left;
        _decoration.Items.Add(DecorationItem("无", "None"));
        _decoration.Items.Add(DecorationItem("网格", "Grid", "坐标系底纹"));
        _decoration.Items.Add(DecorationItem("扫描线", "Scanline", "终端底纹"));
        _decoration.Items.Add(DecorationItem("45° 斜纹", "Hatch", "危险或施工标记"));
        _decoration.Items.Add(DecorationItem("半调网点", "Halftone", "标题条渐隐"));
        _decoration.Items.Add(DecorationItem("等高线", "Contour", "地形图"));
        _decoration.Items.Add(DecorationItem("武陵纸纹", "Wuling", "宣纸纤维 + 淡墨短笔触"));
        _decoration.SelectionChanged += (sender, e) => WriteDecoration();
        CardFormRow decorationRow = form.AddRow("装饰纹样", _decoration);
        decorationRow.Margin = new Thickness(0, 0, 0, 10);

        // ==================== 纹样密度 ====================

        _density = AppearanceNumberRow.Add(
            form, "纹样密度", null, 0, 0, 2, 0, "0.00",
            (value, notify) => WriteStyle(style => style.DecorationDensity = Math.Round(value, 2), notify),
            new Thickness(0, 0, 0, 10));
        // 数字行没有直接暴露行容器；密度行需要整行显隐，按标题找回同一实例。
        _densityRow = FindRow(form, "纹样密度");

        Reload(context.Settings);

        // 配色方案的镜像行按标题找原控件；登记后双向同步（M4e：登记表在上下文上）。
        context.Colors?.RegisterSource("成功色", _success, context.Settings, context.Dark);
        context.Colors?.RegisterSource("警告色", _warning, context.Settings, context.Dark);
        context.Colors?.RegisterSource("进度条颜色", _progress, context.Settings, context.Dark);
        return form;
    }

    // ==================== 写回 ====================

    void WriteDecoration()
    {
        if (_syncing) return;

        var item = _decoration.SelectedItem as ComboBoxItem;
        string decoration = Settings.NormalizeDecoration(item?.Tag as string);
        WriteStyle(style => style.Decoration = decoration, true);

        ApplyLocalState();
        // 「等高线」分区按纹样显隐：父开关变化由页内枢纽广播（子分区自己求值）。
        _context?.VisibilityHub?.Notify();
    }

    void WriteStyle(Action<StyleSettings> write, bool notify)
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null) return;

        write(style);
        if (notify) _context.AppearanceChanged?.Invoke();
        ApplyDerivedColorPreviews();
    }

    // ==================== 联动 / 回填 ====================

    /// <summary>纹样选「等高线」时密度行收起（旧 UpdateDecorationUiState 的另一半在等高线分区）。</summary>
    void ApplyLocalState()
    {
        if (_densityRow is null) return;
        _densityRow.Visibility = IsContourSelected()
            ? Visibility.Collapsed : Visibility.Visible;
    }

    bool IsContourSelected()
    {
        StyleSettings style = _context?.Settings?.Style;
        return style is not null &&
               string.Equals(Settings.NormalizeDecoration(style.Decoration), "Contour",
                             StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>状态色留空时由 CardColorPicker 显示派生色（旧 SetEmptyPreview 的原位置版本）。</summary>
    void ApplyDerivedColorPreviews()
    {
        StyleSettings style = _context?.Settings?.Style;
        if (style is null || _success is null) return;

        ThemeTokens tokens = ThemeResolver.Resolve(style);
        _success.EmptyPreviewBrush = CardPalette.Brush(tokens.Success);
        _warning.EmptyPreviewBrush = CardPalette.Brush(tokens.Warning);
        _progress.EmptyPreviewBrush = CardPalette.Brush(tokens.Progress);
    }

    public override void Reload(Settings settings)
    {
        StyleSettings style = settings?.Style;
        if (style is null || _success is null) return;

        _syncing = true;
        try
        {
            _success.Value = style.Success ?? "";
            _warning.Value = style.Warning ?? "";
            _progress.Value = style.Progress ?? "";
            _decoration.SelectedIndex = DecorationIndex(style.Decoration);
            _density.SetValue(style.DecorationDensity);
        }
        finally
        {
            _syncing = false;
        }

        ApplyLocalState();
        ApplyDerivedColorPreviews();
    }

    public override void RefreshAppearance(StyleSettings style)
    {
        if (_success is null) return;

        ApplyPickerSkin(_success, style);
        ApplyPickerSkin(_warning, style);
        ApplyPickerSkin(_progress, style);
        ApplyDerivedColorPreviews();
    }

    public override void CommitPendingEdits()
    {
        _success?.CommitPendingEdits();
        _warning?.CommitPendingEdits();
        _progress?.CommitPendingEdits();
        _density?.CommitPendingEdits();
    }

    // ==================== 小工具 ====================

    CardColorPicker NewColorPicker(string hint) => new(null, "")
    {
        Layout = ColorFieldLayout.Fixed248,
        AllowEmpty = true,
        Hint = hint,
        Dark = _context?.Dark == true,
    };

    void ApplyPickerSkin(CardColorPicker picker, StyleSettings style)
    {
        if (picker is null) return;
        picker.Dark = _context?.Dark == true;
        if (style is not null) picker.ApplyStyle(style, 8);
    }

    static ComboBoxItem DecorationItem(string text, string tag, string toolTip = null) =>
        new() { Content = text, Tag = tag, ToolTip = toolTip };

    /// <summary>Auto=0 / Grid=1 / Scanline=2 / Hatch=3 / Halftone=4 / Contour=5 / Wuling=6。</summary>
    static int DecorationIndex(string value)
    {
        switch (Settings.NormalizeDecoration(value))
        {
            case "Grid": return 1;
            case "Scanline": return 2;
            case "Hatch": return 3;
            case "Halftone": return 4;
            case "Contour": return 5;
            // 2.50：武陵纸纹（宣纸纤维 + 淡墨短笔触）；顺序与迁移前 DecorationCombo 一致。
            case "Wuling": return 6;
            default: return 0;
        }
    }

    /// <summary>
    /// AppearanceNumberRow 不直接暴露行容器；密度行需要整行显隐，所以从表单里按标题
    /// 找回同一实例（与测试 RowByLabel 口径一致）。
    /// </summary>
    static CardFormRow FindRow(CardSettingsForm form, string label)
    {
        foreach (object child in form.Children)
        {
            if (child is CardFormRow row &&
                string.Equals(row.Label, label, StringComparison.Ordinal))
                return row;
        }
        return null;
    }
}
