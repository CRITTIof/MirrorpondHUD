using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 热键 ·「全局」分区（2.51.1 阶段 2 M2）：三个全局热键的录制 / 清空、卡片模块自己声明的
/// 动作热键面板、底部说明。每张卡片自己的「呼出热键」仍属于「内容」页，不在这里。
///
/// 为什么直接摆 Grid 而不是拆成 <c>CardFormRow</c>：迁移前这一块就是一张三行 Grid
/// （标签列 200 / 输入列 220 / 清空按钮 Auto），标签宽度按 200 固定；设置页表单的行标签列是 110，
/// 拆行会把整组控件左移、按钮贴到输入框旁，验收要求热键页截图与迁移前逐字节一致。
/// 分区外壳仍由 <see cref="SettingsSectionHost"/> 承担，这里只负责 body 内容。
///
/// 卡片动作面板的顺序沿用迁移前 XAML：三行全局热键 → 卡片面板 → 底部提示。
/// 旧页运行时把面板提到「全局」折叠组之外（<c>MoveCardHotkeyPanelOutOfGlobalGroup</c>），
/// 迁成单分区后它只能是分区 body 的子元素，所以嵌在「全局」组里；没有匹配卡片时整块隐藏，
/// 空面板不占位（否则会多出 8px，热键页截图就不再一致）。
/// </summary>
internal sealed class HotkeysGlobalSection : SettingsSectionBase
{
    const string ClearGlobalToolTip = "清除这个热键，留空表示不启用";
    const string ClearCardToolTip = "清除这个热键";

    SettingsSectionContext _context;
    TextBox _toggleOverlayBox;
    TextBox _openSettingsBox;
    TextBox _toggleLockBox;
    StackPanel _cardPanel;

    /// <summary>输入框 → 写回动作。写回时才读 <see cref="SettingsSectionContext.Settings"/>：
    /// 保存成功后页宿主会把工作副本换成新克隆，闭包不能捕获旧树（否则之后的录制写进已丢弃的设置）。</summary>
    readonly Dictionary<TextBox, Action<string>> _writers = new();

    /// <summary>本次卡片面板创建的输入框；重建前先把它们的写回动作摘掉。</summary>
    readonly List<TextBox> _cardBoxes = new();

    public override string Id => "hotkeys.global";

    public override string Title => "全局";

    public override int Order => 10;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;

        var body = new StackPanel { Orientation = Orientation.Vertical };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (int i = 0; i < 3; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _toggleOverlayBox = AddGlobalRow(grid, 0, "显示 / 隐藏全部",
            value => WriteGlobal(hotkeys => hotkeys.ToggleOverlay = value));
        _openSettingsBox = AddGlobalRow(grid, 1, "打开设置",
            value => WriteGlobal(hotkeys => hotkeys.OpenSettings = value));
        _toggleLockBox = AddGlobalRow(grid, 2, "锁定 / 解锁",
            value => WriteGlobal(hotkeys => hotkeys.ToggleLock = value));
        body.Children.Add(grid);

        _cardPanel = new StackPanel { Orientation = Orientation.Vertical };
        body.Children.Add(_cardPanel);

        // 旧页这条提示在「全局」组内容最末（Margin 16）；迁成分区后它仍是 body 的最后一项。
        var hint = new TextBlock
        {
            Text = "留空 = 不启用该热键。热键被其它程序占用时不会生效并记入日志；"
                 + "只填单个按键（不带修饰键）时，程序会再尝试一次 Ctrl+Alt+原键。",
            Margin = new Thickness(0, 16, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        };
        TryApplyStyleKey(hint, "Hint");
        body.Children.Add(hint);

        Reload(context.Settings);
        return body;
    }

    /// <summary>
    /// 写回全局热键。每次调用都现读 <see cref="SettingsSectionContext.Settings"/>：
    /// 保存成功后页宿主会把工作副本换成新克隆，不能捕获旧树。
    /// </summary>
    void WriteGlobal(Action<HotkeySettings> write)
    {
        HotkeySettings hotkeys = _context?.Settings?.Hotkeys;
        if (hotkeys is null || write is null) return;
        write(hotkeys);
    }

    /// <summary>
    /// 一行全局热键：标签 / 只读录制框 / 清空按钮。行距与迁移前 XAML 一致（前两行下边距 10，末行 0）。
    /// </summary>
    TextBox AddGlobalRow(Grid grid, int row, string label, Action<string> write)
    {
        double bottom = row < 2 ? 10 : 0;

        var caption = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, bottom),
        };
        Grid.SetRow(caption, row);
        Grid.SetColumn(caption, 0);

        TextBox box = CreateRecorderBox(new Thickness(0, 0, 0, bottom));
        Grid.SetRow(box, row);
        Grid.SetColumn(box, 1);

        Button clear = CreateClearButton(box, new Thickness(8, 0, 0, bottom), ClearGlobalToolTip);
        Grid.SetRow(clear, row);
        Grid.SetColumn(clear, 2);

        grid.Children.Add(caption);
        grid.Children.Add(box);
        grid.Children.Add(clear);
        _writers[box] = write;
        return box;
    }

    /// <summary>
    /// 录制框：只读、单行；没有显式 Style —— 迁移前 XAML 也没挂样式，靠设置窗的窗口级隐式 TextBox
    /// 样式出圆角与底色，挂具名样式反而会改变角部抗锯齿（与 <see cref="SettingsSectionControls.HostCombo"/> 同一取舍）。
    /// </summary>
    TextBox CreateRecorderBox(Thickness margin)
    {
        var box = new TextBox
        {
            IsReadOnly = true,
            Margin = margin,
        };
        box.PreviewKeyDown += HotkeyBoxPreviewKeyDown;
        return box;
    }

    /// <summary>「清空」按钮：Tag 指向要清空的录制框（与迁移前 XAML 的 ElementName 绑定等价）。</summary>
    Button CreateClearButton(TextBox box, Thickness margin, string toolTip)
    {
        var button = new Button
        {
            Content = "清空",
            Tag = box,
            Padding = new Thickness(10, 2, 10, 2),
            Margin = margin,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = toolTip,
        };
        button.Click += ClearHotkeyBoxClick;
        return button;
    }

    // ==================== 录制 / 清空 ====================

    /// <summary>
    /// 录制组合键：Esc 清空，纯修饰键忽略（等真正的主键），其余键格式化后立即写回设置树。
    /// 组合键文本统一由 <see cref="HotkeyManager.Format"/> 生成，解析统一走
    /// <see cref="HotkeyManager.TryParse"/>（就地红框 / ToolTip），不在模块里复制一套规则。
    /// </summary>
    void HotkeyBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;

        // 录制期间吞掉所有按键：设置窗别把 F10 / F8 这类键当成快捷键处理。
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            ApplyHotkey(box, "");
            return;
        }

        // 只有 Ctrl / Alt / Shift / Win 时不是完整组合键：保留输入框原值，等物理主键。
        if (HotkeyManager.IsModifierKey(key)) return;

        ApplyHotkey(box, HotkeyManager.Format(key, Keyboard.Modifiers));
    }

    /// <summary>「清空」按钮入口。</summary>
    void ClearHotkeyBoxClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement button || button.Tag is not TextBox box) return;
        ApplyHotkey(box, "");
        box.CaretIndex = 0;
    }

    /// <summary>
    /// 录制 / 清空的唯一写入口：先改输入框，再写设置树 + 只标脏，最后就地校验。
    /// 内部可见以便单测直接驱动「写入 / 清空 / 回填」三条路径，不必合成真实键盘事件。
    /// </summary>
    internal void ApplyHotkey(TextBox box, string combination)
    {
        if (box is null) return;

        string text = combination ?? "";
        box.Text = text;
        box.CaretIndex = text.Length;

        if (_writers.TryGetValue(box, out Action<string> write)) write(text);
        _context?.Changed?.Invoke();
        ValidateBox(box);
    }

    /// <summary>
    /// 就地校验：空串 = 不启用，合法；其余必须能被 <see cref="HotkeyManager.TryParse"/> 解析。
    /// 红框用 DynamicResource 引用 <c>Danger</c>（与迁移前 <c>FindResource</c> 取同一画刷），
    /// 未连接进可视化树时也不会抛资源异常。
    /// </summary>
    void ValidateBox(TextBox box)
    {
        string text = (box.Text ?? "").Trim();
        bool ok = text.Length == 0 || HotkeyManager.TryParse(text, out _, out _);

        if (ok)
        {
            box.ClearValue(Control.BorderBrushProperty);
            // 与迁移前一致：合法值不挂 ToolTip（清空按钮的说明 ToolTip 在按钮上，不在输入框）。
            box.ToolTip = null;
            return;
        }

        box.SetResourceReference(Control.BorderBrushProperty, "Danger");
        box.ToolTip = "无法识别的组合键；支持 Ctrl / Alt / Shift / Win + 键";
        // 输入框本身已经把错误显示成红框 + ToolTip；这里再留一条 Debug，排查「存进去的旧值非法」时有据可查。
        Log.Debug($"热键输入无法解析: {text}，已标红");
    }

    // ==================== 卡片动作面板 ====================

    /// <summary>
    /// 按「当前配置里有这种卡片」的模块重建动作面板（与迁移前 <c>BuildCardHotkeyPanel</c> 等价）：
    /// 每组前面一条分割线 + 标题，组内动作由模块自己声明（媒体卡播控、AI 对话切换等）。
    ///
    /// <paramref name="modules"/> 允许测试注入假模块：真实模块在插件程序集里，测试进程没有插件加载器，
    /// 无法用 <see cref="CardRegistry.Modules"/> 覆盖「按 Kind 过滤 / 写回 SetCardAction」这两条规则。
    /// </summary>
    internal void RebuildCardPanel(Settings settings, IList<ICardModule> modules)
    {
        if (_cardPanel is null) return;

        foreach (TextBox stale in _cardBoxes) _writers.Remove(stale);
        _cardBoxes.Clear();
        _cardPanel.Children.Clear();
        _cardPanel.Margin = new Thickness(0);

        if (settings?.Cards is null || modules is null || modules.Count == 0) return;

        var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CardSettings card in settings.Cards)
        {
            if (card is not null && !string.IsNullOrWhiteSpace(card.Kind)) kinds.Add(card.Kind);
        }

        bool any = false;
        foreach (ICardModule module in modules)
        {
            if (module is not ICardHotkeySource source) continue;
            if (source.HotkeyActions is null || source.HotkeyActions.Count == 0) continue;
            if (!kinds.Contains(module.Kind)) continue;

            if (!any)
            {
                var title = new TextBlock
                {
                    Text = "卡片定义的热键",
                    Margin = new Thickness(0, 10, 0, 4),
                };
                TryApplyStyleKey(title, "Hint");
                _cardPanel.Children.Add(title);
                // 迁移前面板是「全局」折叠组的兄弟节点，靠 8px 上边距与上方内容分开。
                _cardPanel.Margin = new Thickness(0, 8, 0, 0);
                any = true;
            }

            _cardPanel.Children.Add(CreateCardGroup(module, source, settings));
        }
    }

    Expander CreateCardGroup(ICardModule module, ICardHotkeySource source, Settings settings)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        int row = 0;
        foreach (CardHotkeyAction action in source.HotkeyActions)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock
            {
                Text = action.Label,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10),
            };
            Grid.SetRow(label, row);
            Grid.SetColumn(label, 0);

            TextBox box = CreateRecorderBox(new Thickness(0, 0, 0, 10));
            box.Text = settings?.Hotkeys?.GetCardAction(action.Action) ?? "";
            // 动作名放在 Tag 上，与迁移前卡片框一致；重建 / 测试按 Tag 定位动作。
            box.Tag = action.Action;
            Grid.SetRow(box, row);
            Grid.SetColumn(box, 1);

            Button clear = CreateClearButton(box, new Thickness(8, 0, 0, 10), ClearCardToolTip);
            Grid.SetRow(clear, row);
            Grid.SetColumn(clear, 2);

            grid.Children.Add(label);
            grid.Children.Add(box);
            grid.Children.Add(clear);

            // 写回动作捕获动作名，但每次调用都读当前上下文：保存后上下文指向新克隆也能写对。
            string actionName = action.Action;
            _writers[box] = value => _context?.Settings?.Hotkeys?.SetCardAction(actionName, value);
            _cardBoxes.Add(box);
            ValidateBox(box);
            row++;
        }

        var section = new Expander
        {
            Header = $"{module.DisplayName}卡片",
            Content = grid,
            IsExpanded = true,
        };
        TryApplyStyleKey(section, "SettingsSection");
        return section;
    }

    // ==================== 回填 / 提交 ====================

    /// <summary>
    /// 设置被外部替换（保存后换副本 / 恢复默认 / 导入主题 / Reload）时回填：
    /// 三个全局框读 <c>Settings.Hotkeys</c>，卡片面板按当前卡片 Kind 重建。
    /// </summary>
    public override void Reload(Settings settings)
    {
        if (_toggleOverlayBox is null) return;

        _toggleOverlayBox.Text = settings?.Hotkeys?.ToggleOverlay ?? "";
        _openSettingsBox.Text = settings?.Hotkeys?.OpenSettings ?? "";
        _toggleLockBox.Text = settings?.Hotkeys?.ToggleLock ?? "";
        ValidateBox(_toggleOverlayBox);
        ValidateBox(_openSettingsBox);
        ValidateBox(_toggleLockBox);

        RebuildCardPanel(settings, CardRegistry.Modules);
    }

    /// <summary>
    /// 分区内没有延迟提交：录制 / 清空都立即写回 <c>context.Settings</c>，保存时不必再读控件。
    /// </summary>
    public override void CommitPendingEdits()
    {
    }

    /// <summary>
    /// 外观令牌变化与本分区无关（热键框 / 按钮走 DynamicResource 自动跟色），
    /// 刻意保持空实现，绝不整页 <see cref="Reload"/> 覆盖尚未保存的输入。
    /// </summary>
    public override void RefreshAppearance(StyleSettings style)
    {
    }

    /// <summary>宿主设置窗资源里的具名样式；元素还没挂进窗口时 <c>TryFindResource</c> 仍能查到应用级主题。</summary>
    static void TryApplyStyleKey(FrameworkElement element, string key)
    {
        if (element.TryFindResource(key) is Style style) element.Style = style;
    }
}
