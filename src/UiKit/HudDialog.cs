using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>对话框的按钮组合。</summary>
public enum HudDialogButtons
{
    Ok,
    OkCancel,
    YesNo,
    YesNoCancel
}

/// <summary>对话框左侧的方形状态标记；None 时不占位。</summary>
public enum HudDialogIcon
{
    None,
    Info,
    Warning,
    Error,
    Question
}

/// <summary>
/// 对话框结果，与 <c>MessageBoxResult</c> 一一对应：
/// Ok / Yes / No / Cancel；<see cref="None"/> 只表示“还没有结果”。
/// </summary>
public enum HudDialogResult
{
    None,
    Ok,
    Yes,
    No,
    Cancel
}

/// <summary>
/// 宿主与插件共用的自绘对话框：8 DIP 圆角，外观跟随当前外观包（设置窗内取窗口主题，
/// 无 owner 的启动 / 托盘 / 卡片提示取宿主注册的应用级外观），只在宿主未注册外观时回落中性黑白。
/// 弹窗表面始终不透明，避免卡片的透明度和图片干扰正文。
///
/// 用法：
/// <code>
/// HudDialogResult answer = HudDialog.Show(this, "删除卡片", "删除后保存并应用才生效。",
///                                        HudDialogButtons.YesNo, HudDialogIcon.Warning,
///                                        _working.Style);
/// if (answer == HudDialogResult.Yes) { ... }
/// </code>
/// </summary>
public static class HudDialog
{
    /// <summary>对话框宽度：规范要求 460–520，取中值保证中文正文每行 34–38 字。</summary>
    public const double DefaultWidth = 480;

    /// <summary>
    /// 外观 provider 的资源键：值必须是 <c>Func&lt;StyleSettings&gt;</c>。
    /// 窗口级（设置窗）写在 Window.Resources，应用级由宿主写在 Application.Resources 并随外观包 / 明暗刷新。
    /// 键集中在这里，避免宿主与 UiKit 各写一份字面量漂移。
    /// </summary>
    public const string ThemeProviderKey = "HudDialogStyleProvider";

    /// <summary>
    /// 显示模态对话框并返回用户选择。owner 为 null（或不可见）时置顶居中于屏幕；
    /// 否则成为 owner 的模态子窗口，居中于 owner。
    /// </summary>
    /// <param name="okText">主行动文案；null 按按钮组合取默认（确定 / 是）。</param>
    /// <param name="cancelText">取消 / 否的文字；null 取默认（取消 / 否）。YesNoCancel 的“否”固定为“否”。</param>
    /// <param name="danger">内部危险确认使用主题危险色；外部仍使用黑色主按钮。</param>
    /// <param name="dark">只作为最后的中性兜底明暗；有外观包时由宿主 provider 决定，忽略此项。</param>
    /// <param name="showIcon">保留调用签名；弹窗不显示状态符号。</param>
    public static HudDialogResult Show(Window owner, string title, string message,
        HudDialogButtons buttons = HudDialogButtons.Ok,
        HudDialogIcon icon = HudDialogIcon.None,
        StyleSettings style = null,
        string okText = null,
        string cancelText = null,
        bool danger = false,
        bool dark = false,
        bool showIcon = false)
    {
        HudDialogWindow window = null;
        // 收起（Hide）或已关闭的设置窗不能当 Owner：WPF 会抛 InvalidOperationException，
        // 而调用方此时只想看到一个提示框，不该为宿主窗口状态买单。不可见时按“无 owner”处理。
        bool owned = owner is not null && owner.IsVisible;

        try
        {
            window = new HudDialogWindow(title, message, buttons, icon, HudDialogTheme.ForOwner(owned, style, dark, owner), okText, cancelText, danger,
                                         dark, showIcon);
            if (owned)
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                window.Topmost = true;
            }

            window.ShowDialog();
            return window.Result;
        }
        catch (Exception ex)
        {
            // 失败必须可见：自绘失败不能让提示消失（那等于把错误藏起来），
            // 退回系统窗口继续把话说给用户听，同时把技术原因写进日志。
            Log.Error($"自绘对话框显示失败（标题：{title ?? ""}；按钮：{buttons}），回退系统窗口", ex);
            if (window is not null) SafeRelease.Run(window.Close, "自绘对话框窗口");
            return ShowFallback(owner, title, message, buttons);
        }
    }

    /// <summary>错误提示（Error 图标 + 确定）。</summary>
    public static HudDialogResult ShowError(Window owner, string title, string message, StyleSettings style = null) =>
        Show(owner, title, message, HudDialogButtons.Ok, HudDialogIcon.Error, style, "确定");

    /// <summary>警告提示（Warning 图标 + 确定）。</summary>
    public static HudDialogResult ShowWarning(Window owner, string title, string message, StyleSettings style = null) =>
        Show(owner, title, message, HudDialogButtons.Ok, HudDialogIcon.Warning, style, "确定");

    /// <summary>
    /// 是 / 否确认。默认不带危险色：确认不一定具有破坏性，
    /// 删除一类操作由调用方显式传 <c>danger: true</c>。
    /// </summary>
    public static bool ShowConfirm(Window owner, string title, string message, StyleSettings style = null,
        string yesText = null, string noText = null, bool danger = false) =>
        Show(owner, title, message, HudDialogButtons.YesNo, HudDialogIcon.Question, style, yesText, noText, danger)
            == HudDialogResult.Yes;

    /// <summary>
    /// Esc / 右上关闭 / Alt+F4 的返回值：有 Cancel 就取消，YesNo 视为“否”，只有确定键时等于确认。
    /// 调用所有收尾路径共用它，避免系统关闭留下 None 让调用方自己猜。
    /// </summary>
    internal static HudDialogResult DismissResult(HudDialogButtons buttons) => buttons switch
    {
        HudDialogButtons.OkCancel => HudDialogResult.Cancel,
        HudDialogButtons.YesNo => HudDialogResult.No,
        HudDialogButtons.YesNoCancel => HudDialogResult.Cancel,
        _ => HudDialogResult.Ok
    };

    /// <summary>
    /// 自绘窗口彻底建不起来时的最小回退：普通系统窗口 + 原生按钮。
    /// 这里刻意不用任何自定义样式 —— 它能显示出来，就说明用户至少看到了失败。
    /// </summary>
    static HudDialogResult ShowFallback(Window owner, string title, string message, HudDialogButtons buttons)
    {
        Window window = null;
        var result = HudDialogResult.None;
        try
        {
            List<HudDialogButtonSpec> specs = BuildSpecs(buttons, null, null);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };

            var text = new TextBlock
            {
                Text = message ?? "",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420
            };

            foreach (HudDialogButtonSpec spec in specs)
            {
                var button = new Button
                {
                    Content = spec.Text,
                    MinWidth = 76,
                    Margin = new Thickness(8, 0, 0, 0),
                    Padding = new Thickness(12, 5, 12, 5),
                    IsDefault = spec.Primary,
                    IsCancel = spec.Cancel
                };
                HudDialogResult captured = spec.Result;
                button.Click += (s, e) =>
                {
                    result = captured;
                    window?.Close();
                };
                row.Children.Add(button);
            }

            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(text);
            panel.Children.Add(row);

            window = new Window
            {
                Title = string.IsNullOrWhiteSpace(title) ? "镜潭一览" : title,
                Width = 460,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true,
                Content = panel
            };

            if (owner is not null && owner.IsVisible)
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                window.Topmost = false;
            }

            window.ShowDialog();
            return result == HudDialogResult.None ? DismissResult(buttons) : result;
        }
        catch (Exception ex)
        {
            // 连系统窗口都建不起来（例如 UI 线程已经在撕裂状态）：只能力求“取消”/“否”，
            // 但必须把原因落日志，不能静默返回。
            Log.Error("对话框回退窗口也失败，按取消语义返回", ex);
            return DismissResult(buttons);
        }
        finally
        {
            if (window is not null) SafeRelease.Run(window.Close, "对话框回退窗口");
        }
    }

    /// <summary>
    /// 按钮顺序固定为「取消 / 否 → 否 → 主行动」：主行动始终在最右，
    /// 与设置窗、卡片按钮的排布一致；文字与结果由同一张表派生，面板与回退窗口不会各写一套。
    /// </summary>
    internal static List<HudDialogButtonSpec> BuildSpecs(HudDialogButtons buttons, string okText, string cancelText)
    {
        string ok = string.IsNullOrWhiteSpace(okText) ? null : okText.Trim();
        string cancel = string.IsNullOrWhiteSpace(cancelText) ? null : cancelText.Trim();

        var specs = new List<HudDialogButtonSpec>();
        switch (buttons)
        {
            case HudDialogButtons.OkCancel:
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.Cancel, Text = cancel ?? "取消", Cancel = true });
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.Ok, Text = ok ?? "确定", Primary = true });
                break;

            case HudDialogButtons.YesNo:
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.No, Text = cancel ?? "否", Cancel = true });
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.Yes, Text = ok ?? "是", Primary = true });
                break;

            case HudDialogButtons.YesNoCancel:
                // 三个按钮时“取消”与“否”语义不同：取消 = 继续编辑，否 = 放弃修改。
                // 因此 cancelText 只改取消，“否”保持固定文案，避免两个按钮同名。
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.Cancel, Text = cancel ?? "取消", Cancel = true });
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.No, Text = "否" });
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.Yes, Text = ok ?? "是", Primary = true });
                break;

            default:
                // 只有确定键：Esc / Alt+F4 也等于确认，否则调用方会收到一个不存在的“取消”。
                specs.Add(new HudDialogButtonSpec { Result = HudDialogResult.Ok, Text = ok ?? "确定", Primary = true, Cancel = true });
                break;
        }
        return specs;
    }

    /// <summary>按钮表的一条：结果、文案、是否主行动、是否承接 Esc。</summary>
    internal sealed class HudDialogButtonSpec
    {
        internal HudDialogResult Result;
        internal string Text;
        internal bool Primary;
        internal bool Cancel;
    }
}

/// <summary>
/// 对话框窗口本身只负责模态、定位、键盘与结果收尾；
/// 视觉全部在 <see cref="HudDialogPanel"/> 里，截图模式可以脱离窗口单独渲染它。
/// </summary>
internal sealed class HudDialogWindow : Window
{
    readonly HudDialogButtons _buttons;
    readonly HudDialogPanel _panel;
    bool _finished;

    internal HudDialogResult Result { get; private set; } = HudDialogResult.None;

    internal HudDialogWindow(string title, string message, HudDialogButtons buttons, HudDialogIcon icon,
                             StyleSettings style, string okText, string cancelText, bool danger,
                             bool dark, bool showIcon)
    {
        _buttons = buttons;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        // Title 不显示（WindowStyle=None），但任务栏 / 辅助技术仍能读到；空标题给个宿主名。
        Title = string.IsNullOrWhiteSpace(title) ? "镜潭一览" : title;

        _panel = new HudDialogPanel(title, message, buttons, icon, style, okText, cancelText, danger,
                                    dark, showIcon);
        _panel.ResultSelected = Finish;
        _panel.CloseRequested = () => Finish(HudDialog.DismissResult(buttons));
        _panel.DragRequested = DragByTitle;
        Content = _panel;

        Loaded += (s, e) =>
        {
            PlayEntrance();
            _panel.FocusPrimary();
        };
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
    }

    /// <summary>
    /// 弹窗入场：120ms 淡入 + 6px 上浮（C1/M2，见 docs/design/motion-audit-动效盘点.md §5）。
    /// 只动面板的 Opacity 与 RenderTransform：不缩放窗口、不改 SizeToContent，也不做整窗透明，
    /// 避免每帧重合成带透明层的整扇窗（P2-02 已为此删除设置窗整窗淡入）。
    /// 退场仍是瞬时：弹窗挡路，关闭不该让用户等一段动画。
    /// </summary>
    void PlayEntrance()
    {
        if (!UiKitMotion.Play) return;

        var offset = new TranslateTransform(0, UiKitMotion.RevealOffset);
        _panel.RenderTransform = offset;
        // 先把基础值写到终态，再用 FillBehavior=Stop 的动画从起点走来，结束时自动落回终态。
        _panel.Opacity = 1;
        offset.Y = 0;

        _panel.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(UiKitMotion.RevealMs))
            {
                EasingFunction = UiKitMotion.Ease,
                FillBehavior = FillBehavior.Stop
            });
        offset.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(UiKitMotion.RevealOffset, 0, TimeSpan.FromMilliseconds(UiKitMotion.RevealMs))
            {
                EasingFunction = UiKitMotion.Ease,
                FillBehavior = FillBehavior.Stop
            });
    }

    /// <summary>
    /// Esc 统一在窗口层处理：不等某个按钮自己响应，这样 YesNo（没有 Cancel 键）
    /// 也能稳定映射成“否”，与 MessageBox 的语义一致。
    /// </summary>
    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finish(HudDialog.DismissResult(_buttons));
    }

    /// <summary>标题区拖动：窗口没有系统边框，只剩这一条可拖动的区域。</summary>
    void DragByTitle()
    {
        try
        {
            DragMove();
        }
        catch (InvalidOperationException ex)
        {
            // DragMove 要求按下鼠标左键；快速点击 / 合成输入会落在这里，不是故障但值得留痕。
            Log.Warn($"对话框拖动未生效（鼠标状态已变化）: {ex.Message}");
        }
    }

    void OnClosing(object sender, CancelEventArgs e)
    {
        if (_finished) return;
        // Alt+F4 / 程序化 Close：没有走按钮时必须给出与 Esc 一致的结果，不能留下 None。
        _finished = true;
        Result = HudDialog.DismissResult(_buttons);
    }

    void Finish(HudDialogResult result)
    {
        if (_finished) return;
        _finished = true;
        Result = result;
        Close();
    }
}

/// <summary>
/// 对话框的视觉面板：离屏渲染（--screenshot-dialog）与真实窗口共用同一份布局，
/// 避免“截图里的样子”和“用户看到的样子”各写一套后慢慢分叉。
/// </summary>
internal sealed class HudDialogPanel : Grid
{
    internal Action DragRequested;
    internal Action<HudDialogResult> ResultSelected;
    internal Action CloseRequested;

    internal Button PrimaryButton { get; private set; }

    internal HudDialogPanel(string title, string message, HudDialogButtons buttons, HudDialogIcon icon,
                            StyleSettings style, string okText, string cancelText, bool danger,
                            bool dark = false, bool showIcon = false)
    {
        HudDialogTheme theme = HudDialogTheme.Resolve(style, dark);
        List<HudDialog.HudDialogButtonSpec> specs = HudDialog.BuildSpecs(buttons, okText, cancelText);

        Width = HudDialog.DefaultWidth;
        Background = Brushes.Transparent;
        Focusable = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        // 对话框内 Tab / Shift+Tab 只在自己的按钮间循环，不能把焦点放回背后的卡片或设置窗。
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid header = BuildHeader(theme, title, buttons);
        Grid.SetRow(header, 0);
        layout.Children.Add(header);

        // 2.45.5：用户要求所有弹窗都不再显示“？”“！”等状态符号；参数保留只为兼容调用签名。
        Grid body = BuildBody(theme, message, HudDialogIcon.None);
        Grid.SetRow(body, 1);
        layout.Children.Add(body);

        Grid footer = BuildFooter(theme, buttons, specs, danger);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        // 弹窗圆角独立于卡片外形，使用 DWM 普通窗口的 8 DIP 规格。
        // 上下各留 20px，3px 强调竖条落在弧线之内，不会被圆角吃掉。
        Children.Add(HudDialogSurface.Wrap(layout, theme.Surface, theme.Line, theme.OuterLine,
                                           new Thickness(24, 20, 24, 20)));
    }

    /// <summary>标题行：3px 信号黄竖条 + 14 SemiBold 标题 + 可选关闭键；整行是拖动区。</summary>
    Grid BuildHeader(HudDialogTheme theme, string title, HudDialogButtons buttons)
    {
        var header = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bar = new Border
        {
            Width = 3,
            Height = 16,
            Background = CardPalette.Brush(theme.AccentOnSurface),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            Visibility = theme.IsNeutral ? Visibility.Collapsed : Visibility.Visible
        };
        header.Children.Add(bar);

        var titleBlock = new TextBlock
        {
            FontFamily = theme.Font,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = CardPalette.Brush(theme.Text),
            LineHeight = 18,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        HudTypography.Apply(titleBlock, title);
        Grid.SetColumn(titleBlock, 1);
        header.Children.Add(titleBlock);

        // 只有确定键的提示不需要关闭键（Esc 就是确定）；有多选项时才给右上角小 ×。
        if (buttons != HudDialogButtons.Ok)
        {
            var close = new HudDialogButton("×", HudDialogButtonTone.Ghost, theme)
            {
                Width = 24,
                Height = 24,
                MinWidth = 24,
                MinHeight = 24,
                Padding = new Thickness(0),
                FontSize = 14,
                IsTabStop = false,
                ToolTip = "关闭（Esc）",
                Margin = new Thickness(8, 0, 0, 0)
            };
            close.Click += (s, e) => CloseRequested?.Invoke();
            Grid.SetColumn(close, 2);
            header.Children.Add(close);
        }

        header.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragRequested?.Invoke();
        };
        return header;
    }

    /// <summary>正文行：方形状态标记（颜色 + 字形）+ 12.5 正文，行高 1.5。</summary>
    Grid BuildBody(HudDialogTheme theme, string message, HudDialogIcon icon)
    {
        var body = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (icon != HudDialogIcon.None)
        {
            (Color role, string glyph) = HudDialogTheme.IconOf(icon);
            var marker = new Border
            {
                Width = 24,
                Height = 24,
                BorderThickness = new Thickness(1),
                BorderBrush = CardPalette.Brush(role),
                Background = CardPalette.Brush(role, 0.14),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 12, 0),
                // 方形标记：状态不能只靠颜色，字形与方框一起表达“这是什么状态”。
                Child = new TextBlock
                {
                    Text = glyph,
                    FontFamily = theme.Font,
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = CardPalette.Brush(role),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(marker, 0);
            body.Children.Add(marker);
        }

        var text = new TextBlock
        {
            FontFamily = theme.Font,
            FontSize = 12.5,
            Foreground = CardPalette.Brush(theme.Text),
            LineHeight = 18.75,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top
        };
        HudTypography.Apply(text, message);
        Grid.SetColumn(text, 1);
        body.Children.Add(text);
        return body;
    }

    /// <summary>底部：左侧快捷键提示（小号次级字），右侧按钮组；主行动永远在最右。</summary>
    Grid BuildFooter(HudDialogTheme theme, HudDialogButtons buttons,
                     List<HudDialog.HudDialogButtonSpec> specs, bool danger)
    {
        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hint = new TextBlock
        {
            FontFamily = theme.Font,
            FontSize = 11,
            Foreground = CardPalette.Brush(theme.Secondary),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 12, 0)
        };
        HudTypography.Apply(hint, HintOf(buttons));
        footer.Children.Add(hint);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(row, 1);

        for (int i = 0; i < specs.Count; i++)
        {
            HudDialog.HudDialogButtonSpec spec = specs[i];
            HudDialogButtonTone tone = spec.Primary
                ? (danger && !theme.IsNeutral ? HudDialogButtonTone.Danger : HudDialogButtonTone.Primary)
                : HudDialogButtonTone.Secondary;

            var button = new HudDialogButton(spec.Text, tone, theme)
            {
                Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                IsDefault = spec.Primary,
                IsCancel = spec.Cancel
            };

            HudDialogResult captured = spec.Result;
            button.Click += (s, e) => ResultSelected?.Invoke(captured);
            if (spec.Primary) PrimaryButton = button;
            row.Children.Add(button);
        }

        footer.Children.Add(row);
        return footer;
    }

    internal void FocusPrimary()
    {
        if (PrimaryButton is not null) PrimaryButton.Focus();
    }

    static string HintOf(HudDialogButtons buttons) => buttons switch
    {
        HudDialogButtons.Ok => "Enter / Esc 关闭",
        HudDialogButtons.YesNo => "Enter 确认 · Esc 否",
        _ => "Enter 确认 · Esc 取消"
    };
}

/// <summary>对话框按钮的形态：主行动、次级行动、危险确认、无框关闭键。</summary>
internal enum HudDialogButtonTone
{
    Primary,
    Secondary,
    Danger,
    Ghost
}

/// <summary>
/// 自绘按钮：模板只留内容呈现，底形 / 描边 / 圆角 / 悬停 / 焦点环全部在 OnRender 里画。
/// 这样按钮不会被 WPF 默认模板再套一层灰色边框，也不用为每种语气拼一套 XAML。
/// </summary>
internal sealed class HudDialogButton : Button
{
    // 6px 圆角：与设置窗控件（Theme.xaml 按钮 4–6px、色块 4px）同档。
    // 按钮半径小于弹窗外框，避免小尺寸控件变成胶囊。
    const double Radius = 6;
    const double MinHeightValue = 32;

    readonly HudDialogTheme _theme;
    readonly HudDialogButtonTone _tone;

    internal HudDialogButton(string text, HudDialogButtonTone tone, HudDialogTheme theme)
    {
        _theme = theme;
        _tone = tone;

        Color textColor = tone switch
        {
            HudDialogButtonTone.Primary => theme.AccentInk,
            HudDialogButtonTone.Danger => theme.DangerColor,
            HudDialogButtonTone.Ghost => theme.Secondary,
            _ => theme.Text
        };

        Content = new TextBlock
        {
            Text = text ?? "",
            FontFamily = theme.Font,
            FontSize = 12.5,
            FontWeight = FontWeights.Normal,
            Foreground = CardPalette.Brush(textColor),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        FontFamily = theme.Font;
        FontSize = 12.5;
        MinHeight = MinHeightValue;
        MinWidth = 68;
        Padding = new Thickness(14, 5, 14, 5);
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = true;
        Template = SharedTemplate;
    }

    static ControlTemplate SharedTemplate =>
        CardTemplates.Get("HudDialog.Button", CreateTemplate, "对话框按钮模板");

    static ControlTemplate CreateTemplate() =>
        (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType=\"Button\" " +
            "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            "<ContentPresenter Margin=\"{TemplateBinding Padding}\" " +
            "HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\" RecognizesAccessKey=\"True\"/>" +
            "</ControlTemplate>");

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w > 0 && h > 0)
        {
            Color fill;
            Color border;

            switch (_tone)
            {
                case HudDialogButtonTone.Primary:
                    // 信号黄只作填充，字是墨色：对比 16.6:1（endfield.md §3.2）。
                    fill = IsPressed
                        ? CardPalette.Blend(_theme.AccentColor, Colors.Black, 0.12)
                        : IsMouseOver ? CardPalette.Blend(_theme.AccentColor, Colors.White, 0.12) : _theme.AccentColor;
                    border = Colors.Transparent;
                    break;

                case HudDialogButtonTone.Danger:
                    // 危险确认统一“红描边 + 红字”，不做红填充：与主行动的实心黄保持两套清晰语气。
                    fill = IsMouseOver ? ThemeResolver.WithAlpha(_theme.DangerColor, 0.12) : Colors.Transparent;
                    border = _theme.DangerColor;
                    break;

                case HudDialogButtonTone.Ghost:
                    fill = IsMouseOver ? _theme.Panel : Colors.Transparent;
                    border = Colors.Transparent;
                    break;

                default:
                    // 次级行动：透明底 + 1px 线 + 主文字，悬停只抬一档中性底。
                    fill = IsMouseOver ? _theme.Panel : Colors.Transparent;
                    border = _theme.Line;
                    break;
            }

            Geometry shape = BuildShape(new Rect(0, 0, w, h), Radius);
            Pen pen = null;
            if (border.A > 0)
            {
                pen = new Pen(CardPalette.Brush(border), 1);
                pen.Freeze();
            }
            dc.DrawGeometry(CardPalette.Brush(fill), pen, shape);

            if (IsKeyboardFocused)
            {
                // 2.45.3 修复：旧环画在按钮外侧 2px，颜色按“按钮填充”取墨色——
                // 暗色下外侧是深色表面，墨色环与背景同色；外侧绘制还可能被布局裁切。
                // 改为在按钮内侧留 1.5px 画环：任何宿主都不会裁掉，且按“环所在的底色”取对比色。
                double inset = 1.5;
                double rw = Math.Max(1, w - inset * 2);
                double rh = Math.Max(1, h - inset * 2);
                Geometry ring = BuildShape(new Rect(inset, inset, rw, rh), Math.Max(2, Radius - 1));
                Color ringColor = _tone == HudDialogButtonTone.Primary
                    ? _theme.AccentInk          // 环压在黄色填充上
                    : _theme.AccentOnSurface;   // 环压在面板底色上
                var ringPen = new Pen(CardPalette.Brush(ringColor), 2);
                ringPen.Freeze();
                dc.DrawGeometry(null, ringPen, ring);
            }
        }

        base.OnRender(dc);
    }

    /// <summary>6px 圆角矩形；半径按较短边折半收口，避免小按钮（关闭键 24px）画成胶囊。</summary>
    static Geometry BuildShape(Rect rect, double radius)
    {
        double r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2);
        var geometry = new RectangleGeometry(rect, r, r);
        geometry.Freeze();
        return geometry;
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

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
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

/// <summary>
/// 对话框表面：最外层采用 DWM 普通窗口的 8 DIP 圆角。
///
/// 为什么必须自己裁切：<see cref="Border"/> 的 CornerRadius 只影响背景与描边，
/// 不会剪掉子元素 —— 悬停底、色块、输入框都会在弧线外露出直角，圆角就只“画”了一半。
/// </summary>
internal static class HudDialogSurface
{
    internal const double Radius = 8;

    /// <summary>把内容放进圆角表面；内容按缩进后的矩形裁切，圆角本身由 Border 画。</summary>
    internal static Border Wrap(FrameworkElement content, Color background, Color line, Color outerLine,
                               Thickness padding)
    {
        var surface = new Border
        {
            CornerRadius = new CornerRadius(Radius - 2),
            BorderThickness = new Thickness(1),
            BorderBrush = CardPalette.Brush(line),
            Background = CardPalette.Brush(background),
            Padding = padding
        };

        // 内容区被 padding 缩进到弧线之内（缩进 ≥ 圆角半径时内层无需再倒角），
        // 内层半径按「外圆角 − 缩进」计算：padding 变小也不会突然露出直角。
        var clip = new RectangleGeometry();
        content.Clip = clip;
        content.SizeChanged += (s, e) =>
        {
            clip.Rect = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
            double inset = Math.Min(padding.Left, padding.Top);
            clip.RadiusX = clip.RadiusY = Math.Max(0, Radius - 2 - inset);
        };

        surface.Child = content;

        // 2.45.5：外侧再加 1px 描边（2px 的呼吸），与表面 1px 线形成双线；
        // 深色/浅色各用一档中性色，足够把对话框从背景里“拎出来”又不抢内容。
        var outline = new Border
        {
            CornerRadius = new CornerRadius(Radius),
            BorderThickness = new Thickness(1),
            BorderBrush = CardPalette.Brush(outerLine),
            Padding = new Thickness(2),
            Background = Brushes.Transparent
        };
        outline.Child = surface;
        return outline;
    }
}

/// <summary>
/// 解析弹窗颜色：窗口级 provider → 调用方显式样式 → 应用级 provider → 中性黑白兜底。
/// 颜色集中由 StyleSettings / ThemeResolver 提供；只有真正取不到外观包时才走中性样式，
/// 且兜底原因必须进日志（静默降级会让“弹窗没跟随外观”变成无从排查的现象）。
/// </summary>
internal sealed class HudDialogTheme
{
    internal bool IsNeutral;
    internal Color Surface;
    internal Color Panel;
    internal Color Field;
    internal Color Text;
    internal Color Secondary;
    internal Color Line;
    /// <summary>2.45.5：表面外侧 1px 描边，用来把对话框和背后的设置页/桌面区分开。</summary>
    internal Color OuterLine;
    internal Color AccentColor;
    // 浅色行动面上的强调色：亮黄在浅底几乎不可见，按 paper 版换成暗金 #B7A400。
    internal Color AccentOnSurface;
    internal Color AccentInk;
    internal Color DangerColor;
    internal FontFamily Font;

    internal static StyleSettings ForOwner(bool owned, StyleSettings style, bool dark, Window owner = null)
    {
        // C10：弹窗必须自动跟随外观包，owner 为 null（启动早期、托盘、卡片没有可见窗口）时同样如此。
        // 原实现「没有可见 owner 就直接返回 null」会把调用方显式传入的样式一起丢掉，
        // 于是启动失败 / 托盘提示永远落回固定中性色，切外观包和暗色模式都不生效。
        //
        // 只认窗口自己的 Resources：Window.TryFindResource 会一路摸到 Application.Resources，
        // 那是应用级 provider，必须排在调用方显式样式之后，否则卡片自带的样式会被全局外观盖掉。
        if (owned && owner is not null && owner.Resources.Contains(HudDialog.ThemeProviderKey))
        {
            if (owner.Resources[HudDialog.ThemeProviderKey] is Func<StyleSettings> windowProvider
                && windowProvider() is StyleSettings windowStyle)
                return windowStyle;
        }

        if (style is not null) return style;

        // 应用级 provider 由宿主在启动最早期注册；截图 / 自检等没有宿主的进程取不到，继续往下兜底。
        if (Application.Current?.TryFindResource(HudDialog.ThemeProviderKey) is Func<StyleSettings> appProvider
            && appProvider() is StyleSettings appStyle)
            return appStyle;

        Log.Warn($"对话框取不到外观样式，回落中性黑白：owner={(owned ? "可见" : "无")}，" +
                 $"显式样式={(style is null ? "无" : "有")}，应用级 provider={(Application.Current is null ? "无 Application" : "未注册或返回空")}，" +
                 $"中性兜底明暗={(dark ? "暗" : "亮")}");
        return null;
    }

    static StyleSettings NeutralStyle() => new()
    {
        Background = "#FFFFFF", Foreground = "#000000", Accent = "#000000",
        Danger = "#000000", Muted = "#626262", Border = "#E0E0E0",
        Panel = "#F2F2F2", FontFamily = "Microsoft YaHei UI"
    };

    internal static HudDialogTheme Resolve(StyleSettings style, bool dark)
    {
        // null 只可能是调用链最后的中性兜底（宿主未注册 provider），这个边界要能被断言认出来。
        bool neutral = style is null;
        StyleSettings s = style ?? NeutralStyle();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color surface = ThemeResolver.WithAlpha(CardPalette.TryColor(s.Background,
            dark ? Colors.Black : Colors.White), 1);
        Color text = CardPalette.TryColor(s.Foreground, dark ? Colors.White : Colors.Black);
        Color accent = Composite(tokens.Accent, surface);
        Color ink = Contrast(accent, Colors.Black) >= Contrast(accent, Colors.White) ? Colors.Black : Colors.White;
        return new HudDialogTheme
        {
            IsNeutral = neutral,
            Surface = surface,
            Panel = Composite(tokens.Panel, surface),
            Field = surface,
            Text = text,
            Secondary = Composite(tokens.Muted, surface),
            Line = Composite(tokens.Border, surface),
            OuterLine = Composite(tokens.Border, surface),
            AccentColor = accent,
            // 亮黄等低对比强调色仍可用于按钮填充，标题条和焦点环则用可读的前景色。
            AccentOnSurface = Contrast(accent, surface) >= 3 ? accent : text,
            AccentInk = ink,
            DangerColor = Composite(tokens.Danger, surface),
            Font = CardPalette.ResolveFont(s.FontFamily)
        };
    }

    static Color Composite(Color color, Color surface) =>
        ThemeResolver.WithAlpha(CardPalette.Blend(surface, color, color.A / 255.0), 1);

    static double Contrast(Color first, Color second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    static double Luminance(Color color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    internal static (Color Role, string Glyph) IconOf(HudDialogIcon icon) => icon switch
    {
        HudDialogIcon.Info => (Color.FromRgb(0x2A, 0x84, 0xB4), "i"),
        HudDialogIcon.Warning => (Color.FromRgb(0xFC, 0x6C, 0x00), "!"),
        HudDialogIcon.Error => (Color.FromRgb(0xF6, 0x2A, 0x2A), "×"),
        HudDialogIcon.Question => (Color.FromRgb(0x2A, 0x84, 0xB4), "?"),
        _ => (Colors.Transparent, "")
    };
}
