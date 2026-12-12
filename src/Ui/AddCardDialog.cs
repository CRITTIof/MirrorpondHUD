using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 「添加卡片」弹窗：模态、零第三方依赖，替代 2.51 之前的右键菜单。
///
/// 为什么改成弹窗：菜单只能一次点一种，插件变多后一长串菜单既难找也没有“说明”。
/// 弹窗给每个模块一行说明 + 已存在数量 + 实时搜索 + 多选批量添加，
/// 键盘（↑↓ / 空格 / 回车 / Esc）与高 DPI 都和系统对话框 (HudDialog) 保持同一套口径。
///
/// 设置契约不变：这里只返回“用户勾了哪些模块”，真正建卡仍由
/// <see cref="SettingsWindow"/> 用 CardModel.Create 写当前设置树。
/// </summary>
internal static class AddCardDialog
{
    /// <summary>
    /// 弹出模态选择框；取消 / 关闭返回空列表（调用方按“什么都没发生”处理）。
    /// </summary>
    internal static IReadOnlyList<ICardModule> Pick(Window owner, IEnumerable<ICardModule> modules,
                                                   IList<CardSettings> existing, StyleSettings style, bool dark)
    {
        List<ICardModule> list = modules is null
            ? new List<ICardModule>()
            : modules.Where(m => m is not null).ToList();
        if (list.Count == 0) return Array.Empty<ICardModule>();

        var window = new AddCardDialogWindow(owner, list, existing, style, dark);
        bool? ok = window.ShowDialog();
        return ok == true ? window.Picked : Array.Empty<ICardModule>();
    }

    /// <summary>
    /// 每个模块一行说明。ICardModule 没有 Description 字段（也不为一次弹窗改插件契约），
    /// 所以内置卡在这里给一句“这张卡是干什么的”；第三方插件走通用描述，绝不臆造功能。
    /// </summary>
    internal static string Describe(ICardModule module)
    {
        string kind = (module?.Kind ?? "").Trim();
        switch (kind.ToLowerInvariant())
        {
            case "infotext": return "系统信息、时钟、按键与自定文本，四种预设";
            case "data": return "进度条、圆环与数值面板";
            case "media": return "显示图片、动图或视频";
            case "lyrics": return "跟随播放器显示滚动歌词";
            case "command": return "内置命令行，独占键盘输入";
            case "chat": return "OpenAI 兼容接口的多轮对话";
            case "dropstation": return "拖入文件暂存，可引用 / 复制 / 移动";
            case "audio-visualizer": return "采集系统音频，画柱状 / 波形 / 环形";
            case "account": return "多游戏账号状态与签到";
        }

        // 插件卡：只说契约里能确定的事，不替插件编功能。
        if (module is null) return "插件卡片";
        if (module.IsInteractive) return "插件卡片 · 独占键盘输入";
        return module.SupportsContent ? "插件卡片 · 内容可编辑" : "插件卡片 · 使用自带界面";
    }
}

/// <summary>
/// 弹窗窗口本身只负责模态、定位、键盘与结果收尾；视觉全在 <see cref="AddCardDialogPanel"/>，
/// 截图模式因此能离屏渲染同一份布局（与 HudDialogWindow / HudDialogPanel 的分工一致）。
/// </summary>
internal sealed class AddCardDialogWindow : Window
{
    readonly AddCardDialogPanel _panel;
    bool _finished;

    /// <summary>确认后勾选的模块；取消 / 关闭为空列表。</summary>
    internal IReadOnlyList<ICardModule> Picked { get; private set; } = Array.Empty<ICardModule>();

    internal AddCardDialogWindow(Window owner, IReadOnlyList<ICardModule> modules, IList<CardSettings> existing,
                                 StyleSettings style, bool dark)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        ShowInTaskbar = false;
        // 无边框窗口没有可见标题，但任务栏 / 辅助技术仍应读到窗口名。
        Title = "添加卡片";
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        // 高 DPI / 小屏：面板高度不超过工作区，超出部分由列表自己滚动。
        MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 80);

        bool owned = owner is not null && owner.IsVisible && PresentationSource.FromVisual(owner) is not null;
        WindowStartupLocation = owned ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        if (owned) Owner = owner;

        _panel = new AddCardDialogPanel(modules, existing, style, dark)
        {
            ConfirmRequested = Confirm,
            CancelRequested = Cancel,
            DragRequested = DragByTitle
        };
        Content = _panel;

        Loaded += (s, e) => _panel.FocusSearch();
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
    }

    /// <summary>
    /// 键盘统一走窗口层的隧道路由：Tab 焦点在搜索框 / 行 / 按钮之间怎么跑，
    /// 上下移动和回车确认都不受影响，也不依赖某个子控件当前是否吃了按键。
    /// </summary>
    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // 输入法正在组字时回车是“上屏”，不能当成确认，否则中文搜索会提前提交。
        if (e.Key == Key.ImeProcessed) return;

        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Cancel();
                break;

            case Key.Enter:
                e.Handled = true;
                Confirm();
                break;

            case Key.Up:
                e.Handled = _panel.MoveRowFocus(-1);
                break;

            case Key.Down:
                e.Handled = _panel.MoveRowFocus(1);
                break;

            case Key.PageUp:
                e.Handled = _panel.MoveRowFocus(-5);
                break;

            case Key.PageDown:
                e.Handled = _panel.MoveRowFocus(5);
                break;

            case Key.Home:
                // 搜索框里的 Home / End 是光标归位，不能抢。
                if (Keyboard.FocusedElement is AddCardRow) e.Handled = _panel.FocusEdgeRow(false);
                break;

            case Key.End:
                if (Keyboard.FocusedElement is AddCardRow) e.Handled = _panel.FocusEdgeRow(true);
                break;
        }
    }

    void Confirm()
    {
        if (_finished || !_panel.CanConfirm) return;
        _finished = true;
        Picked = _panel.CheckedModules;
        Finish(true);
    }

    void Cancel()
    {
        if (_finished) return;
        _finished = true;
        Picked = Array.Empty<ICardModule>();
        Finish(false);
    }

    void Finish(bool accepted)
    {
        try
        {
            DialogResult = accepted;
        }
        catch (InvalidOperationException ex)
        {
            // 不是 ShowDialog 打开的窗口没有 DialogResult：直接关闭并留日志，别把窗口卡在屏幕上。
            Log.Warn($"添加卡片弹窗未以模态方式打开，改为直接关闭: {ex.Message}");
            Close();
        }
    }

    /// <summary>标题区拖动：无边框窗口只剩这一条可拖动区域。</summary>
    void DragByTitle()
    {
        try
        {
            DragMove();
        }
        catch (InvalidOperationException ex)
        {
            // DragMove 要求按下鼠标左键；快速点击 / 合成输入会落在这里，不是故障但值得留痕。
            Log.Warn($"添加卡片弹窗拖动未生效（鼠标状态已变化）: {ex.Message}");
        }
    }

    void OnClosing(object sender, CancelEventArgs e)
    {
        if (_finished) return;
        // Alt+F4 / 程序化 Close：没走按钮时按取消处理，不能留下“已勾选”的错觉结果。
        _finished = true;
        Picked = Array.Empty<ICardModule>();
    }
}
