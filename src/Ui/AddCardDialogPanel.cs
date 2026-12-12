using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 一种卡片在「添加卡片」弹窗里的条目：模块本身 + 当前已存在数量 + 是否不可再添加。
/// 说明文字由宿主按 Kind 映射（ICardModule 没有 Description 字段，也不打算为弹窗改契约）。
/// </summary>
internal sealed class AddCardEntry
{
    internal ICardModule Module;
    internal string Description = "";
    internal int ExistingCount;
    /// <summary>true = 已有交互卡，这一行不能再添加；行仍显示，但置灰并给出原因。</summary>
    internal bool Disabled;
    /// <summary>右侧状态文字；空 = 不显示徽标。</summary>
    internal string Status = "";
}

/// <summary>
/// 「添加卡片」弹窗的可视面板：标题、实时搜索、多选列表、底部动作。
///
/// 独立成面板（而不是直接写窗口）是为了让 --screenshot-dialog 能像 <see cref="HudDialogPanel"/>
/// 一样离屏渲染同一份布局：截图里的样子和用户看到的样子不会各写一套后慢慢分叉。
/// 窗口只负责模态、键盘与结果收尾，见 <see cref="AddCardDialog"/>。
/// </summary>
internal sealed class AddCardDialogPanel : Grid
{
    /// <summary>弹窗宽度：比系统对话框的 480 宽一档，容纳「图标 + 名称 + 说明 + 状态」四列。</summary>
    internal const double PanelWidth = 600;

    /// <summary>列表最多露出的高度（DIP）：模块多时内部滚动，弹窗不跟着无限长。</summary>
    const double ListMaxHeight = 352;

    internal Action ConfirmRequested;
    internal Action CancelRequested;
    internal Action DragRequested;

    readonly HudDialogTheme _theme;
    readonly StyleSettings _inputStyle;
    readonly FontFamily _iconFont;
    // 这几个控件在 Build* 里创建（不在构造函数体内），所以不能 readonly。
    CardInput _search;
    readonly StackPanel _listHost;
    readonly ScrollViewer _listScroll;
    readonly TextBlock _emptyText;
    TextBlock _summary;
    HudDialogButton _confirm;
    TextBlock _confirmLabel;
    readonly List<AddCardRow> _rows = new();
    readonly HashSet<ICardModule> _checked = new();

    /// <param name="modules">已注册模块（CardRegistry.Modules）。</param>
    /// <param name="existing">当前设置树里的卡片，只用来数「已有几张」与交互卡冲突。</param>
    /// <param name="preselected">截图样张用的预选集合；真实交互永远从零开始勾选。</param>
    internal AddCardDialogPanel(IEnumerable<ICardModule> modules, IList<CardSettings> existing,
                                StyleSettings style, bool dark, IEnumerable<ICardModule> preselected = null)
    {
        _theme = HudDialogTheme.Resolve(style, dark);
        // 搜索框直接吃宿主给的 StyleSettings（设置页外观包），和面板底色同源；
        // 中性弹窗（style == null）才从解析后的主题反推一份最小样式。
        _inputStyle = style ?? StyleOf(_theme);
        _iconFont = ResolveIconFont();

        Width = PanelWidth;
        Background = Brushes.Transparent;
        Focusable = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        // Tab 只在弹窗内部循环：焦点绝不能跑到背后的设置窗。
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid header = BuildHeader();
        layout.Children.Add(header);

        Grid search = BuildSearch();
        Grid.SetRow(search, 1);
        layout.Children.Add(search);

        _listHost = new StackPanel { Background = Brushes.Transparent };
        _listScroll = new ScrollViewer
        {
            Content = _listHost,
            MaxHeight = ListMaxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            // 列表本身不抢焦点：键盘走弹出层的 Up / Down 处理器，焦点只落在行上。
            Focusable = false,
            Padding = new Thickness(0, 0, 4, 0)
        };
        _emptyText = new TextBlock
        {
            Text = "没有匹配的卡片",
            FontFamily = _theme.Font,
            FontSize = 12,
            Foreground = CardPalette.Brush(_theme.Secondary),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 24, 0, 24),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        var listHost = new Grid();
        listHost.Children.Add(_listScroll);
        listHost.Children.Add(_emptyText);
        Grid.SetRow(listHost, 2);
        layout.Children.Add(listHost);

        Grid footer = BuildFooter(out _confirm, out _confirmLabel);
        Grid.SetRow(footer, 3);
        layout.Children.Add(footer);

        Children.Add(HudDialogSurface.Wrap(layout, _theme.Surface, _theme.Line, _theme.OuterLine,
                                           new Thickness(24, 20, 24, 20)));

        // CardRegistry.Modules 是 IList，这里统一成只读快照：面板之后不再看注册表的后续变化。
        BuildRows(modules is null ? Array.Empty<ICardModule>() : modules.Where(m => m is not null).ToList(),
                  existing, preselected);
        UpdateSelectionState();
    }

    /// <summary>有勾选才允许确定：0 张时主按钮置灰，Enter 也不会提交空批次。</summary>
    internal bool CanConfirm => _checked.Count > 0;

    /// <summary>按列表顺序返回勾选的模块（批量添加要稳定顺序，和用户看到的一致）。</summary>
    internal IReadOnlyList<ICardModule> CheckedModules =>
        _rows.Where(r => _checked.Contains(r.Entry.Module)).Select(r => r.Entry.Module).ToList();

    internal void FocusSearch() => _search.FocusInput();

    /// <summary>
    /// 上下移动列表焦点。<paramref name="delta"/> 为 ±1 时逐行移动；搜索框有焦点时，
    /// 第一次按 ↑ / ↓ 先落到最近的一端，再逐行走。返回 false 表示没有可移动的行。
    /// </summary>
    internal bool MoveRowFocus(int delta)
    {
        List<AddCardRow> visible = _rows
            .Where(r => r.Visibility == Visibility.Visible && !r.Entry.Disabled)
            .ToList();
        if (visible.Count == 0) return false;

        AddCardRow current = Keyboard.FocusedElement as AddCardRow;
        int index = current is null ? -1 : visible.IndexOf(current);
        if (index < 0) index = delta >= 0 ? -1 : visible.Count;

        int target = Math.Max(0, Math.Min(visible.Count - 1, index + delta));
        AddCardRow row = visible[target];
        if (ReferenceEquals(row, current)) return false;

        row.Focus();
        row.BringIntoView();
        return true;
    }

    /// <summary>Home / End：跳到第一行 / 最后一行。</summary>
    internal bool FocusEdgeRow(bool last)
    {
        List<AddCardRow> visible = _rows
            .Where(r => r.Visibility == Visibility.Visible && !r.Entry.Disabled)
            .ToList();
        if (visible.Count == 0) return false;

        AddCardRow row = last ? visible[visible.Count - 1] : visible[0];
        row.Focus();
        row.BringIntoView();
        return true;
    }

    /// <summary>按 Kind 数当前设置树里已有多少张：同一张卡允许重复添加，所以只标注不禁用。</summary>
    static Dictionary<string, int> CountByKind(IEnumerable<CardSettings> existing)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (existing is null) return counts;

        foreach (CardSettings card in existing)
        {
            string kind = card?.Kind ?? "";
            counts.TryGetValue(kind, out int count);
            counts[kind] = count + 1;
        }
        return counts;
    }

    void BuildRows(IReadOnlyList<ICardModule> modules, IList<CardSettings> existing, IEnumerable<ICardModule> preselected)
    {
        if (modules is null) return;

        // 现在是弹窗列表而不是右键菜单：一次看到全部模块，顺序仍按 ICardModule.Order。
        List<ICardModule> ordered = modules
            .Where(m => m is not null)
            .OrderBy(m => m.Order)
            .ThenBy(m => m.DisplayName, StringComparer.CurrentCulture)
            .ToList();

        Dictionary<string, int> counts = CountByKind(existing);
        bool interactivePresent = CardModel.CountInteractive(existing) > 0;
        var preselectedSet = preselected is null
            ? new HashSet<ICardModule>()
            : new HashSet<ICardModule>(preselected.Where(m => m is not null));

        foreach (ICardModule module in ordered)
        {
            counts.TryGetValue(module.Kind ?? "", out int count);
            var entry = new AddCardEntry
            {
                Module = module,
                Description = AddCardDialog.Describe(module),
                ExistingCount = count
            };

            if (module.IsInteractive && interactivePresent)
            {
                // 交互卡（命令行）独占键盘：已有就整行置灰，而不是让用户点了才失败。
                entry.Disabled = true;
                entry.Status = "只能一张";
            }
            else if (count > 0)
            {
                // 同名 / 同类卡片本来就允许多张（媒体、中转站），所以这里是标注而不是禁用。
                entry.Status = count == 1 ? "已有 1 张" : "已有 " + count + " 张";
            }

            var row = new AddCardRow(entry, _theme, _iconFont);
            row.Click += OnRowClick;
            _rows.Add(row);
            _listHost.Children.Add(row);

            if (!entry.Disabled && preselectedSet.Contains(module))
            {
                _checked.Add(module);
                row.IsChecked = true;
            }
        }
    }

    void OnRowClick(object sender, RoutedEventArgs e)
    {
        AddCardRow row = sender as AddCardRow;
        if (row is null || row.Entry.Disabled) return;

        ICardModule module = row.Entry.Module;
        if (_checked.Remove(module))
        {
            row.IsChecked = false;
        }
        else
        {
            _checked.Add(module);
            row.IsChecked = true;
        }

        UpdateSelectionState();
    }

    void ApplyFilter(string raw)
    {
        string keyword = (raw ?? "").Trim();
        int visible = 0;
        foreach (AddCardRow row in _rows)
        {
            bool match = keyword.Length == 0
                         || Contains(row.Entry.Module.DisplayName, keyword)
                         || Contains(row.Entry.Description, keyword)
                         || Contains(row.Entry.Module.Kind, keyword);
            row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match) visible++;
        }

        _emptyText.Text = keyword.Length == 0 ? "没有可添加的卡片" : "没有匹配「" + keyword + "」的卡片";
        _emptyText.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;

        // 过滤会把焦点行藏起来：此时把焦点收回搜索框，避免按键落在不可见的行上。
        if (Keyboard.FocusedElement is AddCardRow focused && focused.Visibility != Visibility.Visible)
            _search.FocusInput();
    }

    static bool Contains(string text, string keyword) =>
        !string.IsNullOrEmpty(text) && text.IndexOf(keyword, StringComparison.CurrentCultureIgnoreCase) >= 0;

    void UpdateSelectionState()
    {
        int count = _checked.Count;
        _confirm.IsEnabled = count > 0;
        _confirm.Opacity = count > 0 ? 1.0 : 0.45;
        _confirmLabel.Text = count > 0 ? "添加 " + count + " 张" : "添加";
        _summary.Text = count > 0 ? "已选 " + count + " 张" : "可多选";
    }

    /// <summary>标题行：3px 信号黄竖条 + 标题 + 一行说明 + 关闭键；整行可拖动。</summary>
    Grid BuildHeader()
    {
        var header = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bar = new Border
        {
            Width = 3,
            Height = 18,
            Background = CardPalette.Brush(_theme.AccentOnSurface),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 10, 0),
            Visibility = _theme.IsNeutral ? Visibility.Collapsed : Visibility.Visible
        };
        header.Children.Add(bar);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "添加卡片",
            FontFamily = _theme.Font,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = CardPalette.Brush(_theme.Text),
            LineHeight = 18
        });
        titleStack.Children.Add(new TextBlock
        {
            // 只写用户从界面推不出来的后果：勾选走批量添加、已添加的仍可再加一张。
            Text = "勾选要添加的卡片，确定后一起加到列表末尾。",
            FontFamily = _theme.Font,
            FontSize = 11,
            Foreground = CardPalette.Brush(_theme.Secondary),
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(titleStack, 1);
        header.Children.Add(titleStack);

        var close = new HudDialogButton("×", HudDialogButtonTone.Ghost, _theme)
        {
            Width = 24,
            Height = 24,
            MinWidth = 24,
            MinHeight = 24,
            Padding = new Thickness(0),
            IsTabStop = false,
            ToolTip = "关闭（Esc）",
            Margin = new Thickness(8, 0, 0, 0)
        };
        close.Click += (s, e) => CancelRequested?.Invoke();
        Grid.SetColumn(close, 2);
        header.Children.Add(close);

        header.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragRequested?.Invoke();
        };
        return header;
    }

    /// <summary>搜索行：输入框 + 右侧实时勾选计数；输入即过滤，不需要按钮。</summary>
    Grid BuildSearch()
    {
        var grid = new Grid { Margin = new Thickness(0, 16, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _search = new CardInput();
        _search.Placeholder = "搜索卡片名称或说明";
        _search.ApplyStyle(_inputStyle, 6);
        _search.TextChanged += ApplyFilter;
        grid.Children.Add(_search);

        _summary = new TextBlock
        {
            FontFamily = _theme.Font,
            FontSize = 11,
            Foreground = CardPalette.Brush(_theme.Secondary),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            MinWidth = 54,
            TextAlignment = TextAlignment.Right
        };
        Grid.SetColumn(_summary, 1);
        grid.Children.Add(_summary);
        return grid;
    }

    /// <summary>底部：左侧快捷键提示，右侧取消 / 添加；主行动永远在最右。</summary>
    Grid BuildFooter(out HudDialogButton confirm, out TextBlock confirmLabel)
    {
        var footer = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        footer.Children.Add(new TextBlock
        {
            Text = "空格 勾选 · ↑↓ 移动 · 回车 添加 · Esc 取消",
            FontFamily = _theme.Font,
            FontSize = 11,
            Foreground = CardPalette.Brush(_theme.Secondary),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 12, 0)
        });

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(row, 1);

        var cancel = new HudDialogButton("取消", HudDialogButtonTone.Secondary, _theme)
        {
            IsCancel = true,
            MinWidth = 76
        };
        cancel.Click += (s, e) => CancelRequested?.Invoke();
        row.Children.Add(cancel);

        confirm = new HudDialogButton("添加", HudDialogButtonTone.Primary, _theme)
        {
            IsDefault = true,
            Margin = new Thickness(8, 0, 0, 0),
            MinWidth = 96
        };
        confirmLabel = confirm.Content as TextBlock;
        confirm.Click += (s, e) =>
        {
            if (CanConfirm) ConfirmRequested?.Invoke();
        };
        row.Children.Add(confirm);

        footer.Children.Add(row);
        return footer;
    }

    /// <summary>
    /// 搜索框沿用设置页控件的外观：面板颜色来自 <see cref="HudDialogTheme"/>，
    /// 但 CardInput 只吃 StyleSettings，这里用同一份主题反推一个最小样式，避免两套输入框配色。
    /// </summary>
    static StyleSettings StyleOf(HudDialogTheme theme) => new()
    {
        Background = Hex(theme.Surface),
        Foreground = Hex(theme.Text),
        Muted = Hex(theme.Secondary),
        Border = Hex(theme.Line),
        Panel = Hex(theme.Panel),
        Accent = Hex(theme.AccentColor),
        Danger = Hex(theme.DangerColor),
        FontFamily = theme.Font?.Source,
        FontSize = 13
    };

    static string Hex(Color color) => "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");

    /// <summary>Lucide 图标字体由设置页资源提供；资源缺失（单元测试 / 设计期）退到系统图标字体。</summary>
    static FontFamily ResolveIconFont()
    {
        FontFamily font = Application.Current?.TryFindResource("LucideFont") as FontFamily;
        return font ?? new FontFamily("Segoe Fluent Icons");
    }
}

/// <summary>
/// 列表行：左侧自绘勾选框 + 图标 + 名称 / 说明 + 右侧状态徽标。
///
/// 继承 <see cref="ButtonBase"/> 而不是拼 Border + 鼠标事件：空格 / 鼠标点击的切换语义、
/// 键盘焦点与 IsEnabled 禁用态都由基类统一处理，弹窗只需要关心“选中集合怎么变”。
/// </summary>
internal sealed class AddCardRow : ButtonBase
{
    readonly HudDialogTheme _theme;
    readonly Border _checkBox;
    readonly Path _checkMark;
    readonly TextBlock _name;

    internal AddCardEntry Entry { get; }

    internal AddCardRow(AddCardEntry entry, HudDialogTheme theme, FontFamily iconFont)
    {
        Entry = entry;
        _theme = theme;

        Focusable = !entry.Disabled;
        IsTabStop = !entry.Disabled;
        IsEnabled = !entry.Disabled;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        MinHeight = 56;
        Cursor = entry.Disabled ? Cursors.No : Cursors.Hand;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Margin = new Thickness(0, 0, 0, 4);
        ToolTip = entry.Disabled ? "只能有一张交互卡片（键盘独占）：先删掉现有的命令行卡" : null;
        // 模板只留内容呈现：底形 / 勾选 / 焦点环全部在 OnRender 里画，避免系统按钮灰底透出来。
        Template = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"ButtonBase\" " +
            "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            "<ContentPresenter/></ControlTemplate>");

        var grid = new Grid { Margin = new Thickness(10, 8, 12, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _checkMark = new Path
        {
            Data = Geometry.Parse("M 3,8.2 L 6.6,11.8 L 13,5"),
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };
        _checkBox = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _checkMark
        };
        grid.Children.Add(_checkBox);

        var icon = new TextBlock
        {
            Text = entry.Module.Icon ?? "",
            FontFamily = iconFont,
            FontSize = 17,
            Foreground = CardPalette.Brush(entry.Disabled ? theme.Secondary : theme.AccentOnSurface),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            IsHitTestVisible = false
        };
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 12, 0) };
        _name = new TextBlock
        {
            Text = entry.Module.DisplayName ?? "",
            FontFamily = theme.Font,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = CardPalette.Brush(entry.Disabled ? theme.Secondary : theme.Text),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        text.Children.Add(_name);
        text.Children.Add(new TextBlock
        {
            Text = entry.Description,
            FontFamily = theme.Font,
            FontSize = 11.5,
            Foreground = CardPalette.Brush(theme.Secondary),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(text, 2);
        grid.Children.Add(text);

        if (!string.IsNullOrEmpty(entry.Status))
        {
            var status = new Border
            {
                Background = CardPalette.Brush(theme.Panel),
                BorderBrush = CardPalette.Brush(entry.Disabled ? theme.DangerColor : theme.Line),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 1, 7, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = entry.Status,
                    FontFamily = theme.Font,
                    FontSize = 10.5,
                    Foreground = CardPalette.Brush(entry.Disabled ? theme.DangerColor : theme.Secondary)
                }
            };
            Grid.SetColumn(status, 3);
            grid.Children.Add(status);
        }

        Content = grid;
        RefreshVisual();
    }

    internal bool IsChecked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            RefreshVisual();
        }
    }
    bool _checked;

    void RefreshVisual()
    {
        _checkBox.BorderBrush = CardPalette.Brush(_checked ? _theme.AccentColor : _theme.Line);
        _checkBox.Background = _checked ? CardPalette.Brush(_theme.AccentColor) : Brushes.Transparent;
        _checkMark.Stroke = CardPalette.Brush(_theme.AccentInk);
        _checkMark.Visibility = _checked ? Visibility.Visible : Visibility.Collapsed;
        _name.Foreground = CardPalette.Brush(Entry.Disabled ? _theme.Secondary : _theme.Text);
        Opacity = Entry.Disabled ? 0.72 : 1.0;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w > 0 && h > 0)
        {
            // 底形与焦点环都画在行内侧：ScrollViewer 会裁掉越界内容，外描边可能整条消失。
            if (_checked)
            {
                DrawRound(dc, new Rect(0, 0, w, h), CardPalette.Brush(_theme.AccentColor, 0.12), null);
            }
            else if (IsMouseOver && IsEnabled)
            {
                DrawRound(dc, new Rect(0, 0, w, h), CardPalette.Brush(_theme.Panel), null);
            }

            if (_checked)
            {
                // 选中态的第二个信号（不只靠勾选框颜色）：左侧 2px 强调竖条。
                var bar = new Rect(0, 8, 2, Math.Max(0, h - 16));
                dc.DrawRectangle(CardPalette.Brush(_theme.AccentOnSurface), null, bar);
            }

            if (IsKeyboardFocused)
            {
                var ring = new Pen(CardPalette.Brush(_theme.AccentOnSurface), 2);
                ring.Freeze();
                DrawRound(dc, new Rect(1, 1, Math.Max(0, w - 2), Math.Max(0, h - 2)), null, ring);
            }
        }

        base.OnRender(dc);
    }

    static void DrawRound(DrawingContext dc, Rect rect, Brush fill, Pen pen)
    {
        var geometry = new RectangleGeometry(rect, 6, 6);
        geometry.Freeze();
        dc.DrawGeometry(fill, pen, geometry);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        InvalidateVisual();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }
}
