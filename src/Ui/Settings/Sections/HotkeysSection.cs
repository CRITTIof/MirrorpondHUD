using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 热键页两个分区的公共行为：录制框 / 清空按钮 / 键盘录制 / 就地校验 / 写回上下文。
///
/// 为什么抽基类：全局热键与卡片动作的录制语义必须完全一致（组合键文本由
/// <see cref="HotkeyManager.Format"/> 生成、解析只走 <see cref="HotkeyManager.TryParse"/>、
/// Esc 清空、纯修饰键忽略）。拆成两个分区后如果各写一份，下一次改热键格式就会有一半页面漏改。
///
/// 为什么直接用 Grid 而不是 <c>CardFormRow</c>（像素例外登记）：迁移前热键页就是
/// 「标签 200 / 输入 220 / 按钮 Auto」的三列 Grid，设置页表单的 110px 标签列会让控件整体左移；
/// 验收要求空面板热键页与迁移前逐字节一致，因此这里保留旧页的手摆 Grid。
/// 该例外只限热键分区，新增设置行仍必须用 <c>CardSettingsForm</c> / <c>Card*</c> 控件。
/// </summary>
internal abstract class HotkeysSectionBase : SettingsSectionBase
{
    const string ClearGlobalToolTip = "清除这个热键，留空表示不启用";
    const string ClearCardToolTip = "清除这个热键";

    /// <summary>当前分区上下文；<see cref="Settings"/> 在保存换副本后由页宿主重绑，闭包不能捕获旧树。</summary>
    protected SettingsSectionContext Context { get; private set; }

    /// <summary>输入框 → 写回动作。写回时才读 <see cref="SettingsSectionContext.Settings"/>。</summary>
    readonly Dictionary<TextBox, Action<string>> _writers = new();
    readonly Dictionary<TextBox, TextBlock> _feedback = new();

    /// <summary>子类在 <see cref="CreateView"/> 开头绑定上下文。</summary>
    protected void BindContext(SettingsSectionContext context)
    {
        Context = context;
        if (context is not null)
            context.VisibilityHub.Changed += (s, e) =>
            {
                foreach (TextBox recorder in _writers.Keys) ValidateBox(recorder);
            };
    }

    /// <summary>
    /// 录制框：只读、单行；没有显式 Style —— 迁移前 XAML 也没挂样式，靠设置窗的窗口级隐式 TextBox
    /// 样式出圆角与底色，挂具名样式反而会改变角部抗锯齿（与 <see cref="SettingsSectionControls.HostCombo"/> 同一取舍）。
    /// </summary>
    protected TextBox CreateRecorderBox(Thickness margin)
    {
        var box = new TextBox
        {
            IsReadOnly = true,
            Margin = margin,
        };
        box.PreviewKeyDown += HotkeyBoxPreviewKeyDown;
        box.TextChanged += (s, e) => ValidateBox(box);
        return box;
    }

    /// <summary>登记输入框的写回动作；<paramref name="write"/> 每次调用时现读当前设置树。</summary>
    protected void SetWriter(TextBox box, Action<string> write)
    {
        if (box is not null) _writers[box] = write;
    }

    /// <summary>重建卡片面板前摘掉旧框的写回动作，避免字典一直持有已脱离界面的控件。</summary>
    protected void RemoveWriter(TextBox box)
    {
        if (box is not null) { _writers.Remove(box); _feedback.Remove(box); }
    }

    /// <summary>「清空」按钮：Tag 指向要清空的录制框（与迁移前 XAML 的 ElementName 绑定等价）。</summary>
    protected Button CreateClearButton(TextBox box, Thickness margin, string toolTip)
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
        Context?.Changed?.Invoke();
        Context?.VisibilityHub.Notify();
        foreach (TextBox recorder in _writers.Keys) ValidateBox(recorder);
    }

    /// <summary>
    /// 就地校验：空串 = 不启用，合法；其余必须能被 <see cref="HotkeyManager.TryParse"/> 解析。
    /// 红框用 DynamicResource 引用 <c>Danger</c>（与迁移前 <c>FindResource</c> 取同一画刷），
    /// 未连接进可视化树时也不会抛资源异常。
    /// </summary>
    protected void ValidateBox(TextBox box)
    {
        string text = (box.Text ?? "").Trim();
        if (_feedback.TryGetValue(box, out TextBlock status))
            status.Text = HotkeyFeedback.Describe(Context?.Settings, text);
        bool ok = text.Length == 0 || HotkeyManager.TryParse(text, out _, out _);

        if (ok)
        {
            box.ClearValue(Control.BorderBrushProperty);
            if (!string.IsNullOrWhiteSpace(text) && !HotkeyManager.CheckAvailable(text))
                box.SetResourceReference(Control.BorderBrushProperty, "Danger");
            // 与迁移前一致：合法值不挂 ToolTip（清空按钮的说明 ToolTip 在按钮上，不在输入框）。
            box.ToolTip = null;
            return;
        }

        box.SetResourceReference(Control.BorderBrushProperty, "Danger");
        box.ToolTip = "无法识别的组合键；支持 Ctrl / Alt / Shift / Win + 键";
        // 输入框本身已经把错误显示成红框 + ToolTip；这里再留一条 Debug，排查「存进去的旧值非法」时有据可查。
        Log.Debug($"热键输入无法解析: {text}，已标红");
    }

    /// <summary>
    /// 具名样式统一走 UiKit 的 <see cref="CardFormRow.TryInstallStyleKey"/>：资源缺失时它保持隐式样式，
    /// 不会像固定 Style 那样把外观包替换后的 key 焊死。缺失原因进日志，避免热键页悄悄退化成默认字体/颜色。
    /// </summary>
    protected void AddFeedback(Grid grid, TextBox box, int row)
    {
        if (grid.ColumnDefinitions.Count == 3)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var status = new TextBlock { Margin = new Thickness(12, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 230 };
        ApplyStyleKey(status, "Hint");
        Grid.SetRow(status, row);
        Grid.SetColumn(status, 3);
        void Refresh() => status.Text = HotkeyFeedback.Describe(Context?.Settings, box.Text);
        box.TextChanged += (s, e) => Refresh();
        box.Loaded += (s, e) => Refresh();
        grid.Children.Add(status);
        _feedback[box] = status;
        Refresh();
    }

    protected static void ApplyStyleKey(FrameworkElement element, string key)
    {
        if (element is null || string.IsNullOrEmpty(key)) return;
        if (element.TryFindResource(key) is null && Application.Current is not null)
            Log.Warn($"热键分区缺少样式「{key}」，使用默认样式");
        CardFormRow.TryInstallStyleKey(element, key);
    }

    /// <summary>清空按钮提示文案：全局与卡片动作各沿用迁移前旧文案，不合并。</summary>
    protected static string GlobalClearToolTip => ClearGlobalToolTip;

    protected static string CardClearToolTip => ClearCardToolTip;
}

/// <summary>
/// 热键 ·「全局」分区（2.51.1 阶段 2 M2 / 修复 round 1）：只保留三行全局热键的录制 / 清空。
///
/// 卡片动作面板在修复 round 1 拆到同级扁平分区 <see cref="HotkeysCardsSection"/>：
/// 迁移前它被 <c>MoveCardHotkeyPanelOutOfGlobalGroup</c> 提到「全局」折叠组之外，折叠「全局」
/// 不会连带收起卡片热键。把面板放回「全局」body 会丢掉这层页面级语义（I-1）。
///
/// 为什么直接摆 Grid：见 <see cref="HotkeysSectionBase"/> 的像素例外说明。
/// </summary>
internal sealed class HotkeysGlobalSection : HotkeysSectionBase
{
    TextBox _toggleOverlayBox;
    TextBox _openSettingsBox;
    TextBox _toggleLockBox;

    public override string Id => "hotkeys.global";

    public override string Title => "全局";

    public override int Order => 10;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        BindContext(context);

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

        // 迁移前底部提示在「全局」body 最末；卡片面板被搬到同级后，提示仍留在全局组内。
        // 折叠「全局」会同时隐藏提示与三行输入，卡片组保持可见（I-1 的旧行为）。
        var body = new StackPanel { Orientation = Orientation.Vertical };
        body.Children.Add(grid);
        var hint = new TextBlock
        {
            Text = "留空 = 不启用该热键。设置窗口在前台时，全局快捷键暂停；切到其它窗口后自动恢复。"
                 + "留空表示停用。每行右侧显示格式、共享及系统占用状态。",
            Margin = new Thickness(0, 16, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        };
        ApplyStyleKey(hint, "Hint");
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
        HotkeySettings hotkeys = Context?.Settings?.Hotkeys;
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

        Button clear = CreateClearButton(box, new Thickness(8, 0, 0, bottom), GlobalClearToolTip);
        Grid.SetRow(clear, row);
        Grid.SetColumn(clear, 2);

        grid.Children.Add(caption);
        grid.Children.Add(box);
        grid.Children.Add(clear);
        AddFeedback(grid, box, row);
        SetWriter(box, write);
        return box;
    }

    /// <summary>
    /// 设置被外部替换（保存后换副本 / 恢复默认 / 导入主题 / Reload）时回填三个全局框。
    /// 卡片动作面板由同页的 <see cref="HotkeysCardsSection"/> 自己刷新。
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
}

/// <summary>
/// 热键 ·「卡片动作」扁平分区（2.51.1 阶段 2 修复 round 1）：卡片模块自己声明的动作热键。
///
/// 为什么单独成区：迁移前卡片面板是「全局」折叠组的页面级同级节点；放进「全局」body 后
/// 折叠「全局」会连卡片热键一起消失（I-1）。扁平分区没有 Expander 外壳，页宿主把 body
/// 直接平铺在「全局」Expander 之后，折叠行为恢复旧页语义。
///
/// 底部提示已放回「全局」body（迁移前它就在全局组内容最末）；cards body 只放卡片组，
/// 卡片组之间的 8px 间距由 `_cardPanel.Margin` 给。折叠「全局」时提示与三行输入一起隐藏，
/// 卡片组仍可见，与旧页一致。
/// </summary>
internal sealed class HotkeysCardsSection : HotkeysSectionBase
{
    StackPanel _cardPanel;

    /// <summary>本次卡片面板创建的输入框；重建前先把它们的写回动作摘掉。</summary>
    readonly List<TextBox> _cardBoxes = new();

    public override string Id => "hotkeys.cards";

    /// <summary>扁平分区没有可见标题；保留标题供日志 / 状态行定位分区。</summary>
    public override string Title => "卡片动作";

    public override int Order => 20;

    public override bool IsFlat => true;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        BindContext(context);

        var body = new StackPanel { Orientation = Orientation.Vertical };
        _cardPanel = new StackPanel { Orientation = Orientation.Vertical };
        body.Children.Add(_cardPanel);

        RebuildCardPanel(context.Settings, CardRegistry.Modules);
        return body;
    }

    /// <summary>
    /// 按「当前配置里有这种卡片」的模块重建动作面板（与迁移前 <c>BuildCardHotkeyPanel</c> 等价）：
    /// 每组前面一条标题，组内动作由模块自己声明（媒体卡播控、AI 对话切换等）。
    ///
    /// <paramref name="modules"/> 允许测试注入假模块：真实模块在插件程序集里，测试进程没有插件加载器，
    /// 无法用 <see cref="CardRegistry.Modules"/> 覆盖「按 Kind 过滤 / 写回 SetCardAction」这两条规则。
    ///
    /// 重建会保留同名卡片分组的展开状态（保存后 Reload 不把用户展开的组重置回全展开）；
    /// 输入焦点仍会丢——保存后宿主换的是新设置树，旧控件已脱离可视树，焦点恢复留给后续页壳统一处理。
    /// </summary>
    internal void RebuildCardPanel(Settings settings, IList<ICardModule> modules)
    {
        if (_cardPanel is null) return;

        // 先记下旧组的展开状态，再清空；按 Kind 匹配（卡片 Id 会随导入/恢复默认变化）。
        var expanded = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (UIElement child in _cardPanel.Children)
        {
            if (child is Expander previous && previous.Tag is string kind && !string.IsNullOrEmpty(kind))
                expanded[kind] = previous.IsExpanded;
        }

        foreach (TextBox stale in _cardBoxes) RemoveWriter(stale);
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
                ApplyStyleKey(title, "Hint");
                _cardPanel.Children.Add(title);
                // 与迁移前面板一致：8px 上边距把卡片组与上方「全局」组分开。
                _cardPanel.Margin = new Thickness(0, 8, 0, 0);
                any = true;
            }

            _cardPanel.Children.Add(CreateCardGroup(module, source, settings, expanded));
        }
    }

    Expander CreateCardGroup(ICardModule module, ICardHotkeySource source, Settings settings,
                             IDictionary<string, bool> expanded)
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

            Button clear = CreateClearButton(box, new Thickness(8, 0, 0, 10), CardClearToolTip);
            Grid.SetRow(clear, row);
            Grid.SetColumn(clear, 2);

            grid.Children.Add(label);
            grid.Children.Add(box);
            grid.Children.Add(clear);
            AddFeedback(grid, box, row);

            // 写回动作捕获动作名，但每次调用都读当前上下文：保存后上下文指向新克隆也能写对。
            string actionName = action.Action;
            SetWriter(box, value => Context?.Settings?.Hotkeys?.SetCardAction(actionName, value));
            _cardBoxes.Add(box);
            ValidateBox(box);
            row++;
        }

        bool isExpanded = !expanded.TryGetValue(module.Kind, out bool previous) || previous;
        var section = new Expander
        {
            Header = $"{module.DisplayName}卡片",
            Content = grid,
            IsExpanded = isExpanded,
            // Kind 用于重建时恢复展开状态；动作名在输入框 Tag 上，不混用。
            Tag = module.Kind,
        };
        ApplyStyleKey(section, "SettingsSection");
        return section;
    }

    /// <summary>设置被外部替换时按当前卡片 Kind 重建面板（展开状态保留，焦点不保留）。</summary>
    public override void Reload(Settings settings) => RebuildCardPanel(settings, CardRegistry.Modules);

    /// <summary>分区内没有延迟提交：录制 / 清空都立即写回 <c>context.Settings</c>。</summary>
    public override void CommitPendingEdits()
    {
    }

    /// <summary>外观走 DynamicResource / 具名样式自动跟色，不重建面板（会丢展开 / 焦点）。</summary>
    public override void RefreshAppearance(StyleSettings style)
    {
    }
}
