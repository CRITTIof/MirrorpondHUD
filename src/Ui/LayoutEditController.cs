using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>编辑模式使用独立工具窗，关闭、Esc 与取消统一回滚，只有确认调用保存。</summary>
internal sealed class LayoutEditController : IDisposable
{
    readonly Window _tools;
    readonly Window _guides;
    readonly Action<bool> _finish;
    readonly Action _returnToSettings;
    bool _finished;
    string _guideDevice;

    internal LayoutEditController(StyleSettings style, ScreenInfo screen, Action<bool> finish, Action returnToSettings = null)
        : this(style, screen, false, finish, returnToSettings) { }

    internal LayoutEditController(StyleSettings style, ScreenInfo screen, bool freeLayout, Action<bool> finish, Action returnToSettings = null)
    {
        _finish = finish;
        _returnToSettings = returnToSettings;
        _guideDevice = screen.DeviceName;
        ThemeTokens tokens = ThemeResolver.Resolve(style);
        var foreground = new SolidColorBrush(tokens.Accent);
        var background = new SolidColorBrush(ThemeResolver.WithAlpha(tokens.Panel, 1));
        var panel = new StackPanel { Margin = new Thickness(16) };
        // 自由布局是逐卡拖动 + 网格吸附（设计 O8），没有「整叠」与 5 条对齐线语义。
        panel.Children.Add(new TextBlock { Text = freeLayout ? "布局编辑 · 拖动卡片放置自由位置" : "布局编辑 · 拖动卡片边框或角手柄移动整叠", Foreground = foreground, FontSize = style.FontSize, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = freeLayout ? "松手吸附网格 · 至少保留 1 格间距 · Esc 取消" : "横纵各 5 条对齐线 · 边缘与中心吸附 · Esc 取消", Foreground = new SolidColorBrush(tokens.Muted), FontSize = style.FontSize, Margin = new Thickness(0, 0, 0, 12) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var confirm = new Button { Content = "确认保存", Padding = new Thickness(16, 6, 16, 6), IsDefault = true };
        var cancel = new Button { Content = "取消", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(10, 0, 0, 0), IsCancel = true };
        confirm.Click += (s, e) => FinishFromUser(true);
        cancel.Click += (s, e) => FinishFromUser(false);
        buttons.Children.Add(confirm);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        _tools = new Window { Title = "布局编辑", Content = panel, Background = background, Foreground = foreground, FontSize = style.FontSize, FontFamily = new FontFamily(style.FontFamily), SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.ToolWindow, Topmost = true, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        _tools.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; FinishFromUser(false); } };
        _tools.Closed += (s, e) => FinishFromUser(false);
        if (freeLayout) return;
        _guides = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowActivated = false, ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false, Width = screen.WorkWidth / screen.ScaleX, Height = screen.WorkHeight / screen.ScaleY, Content = new LayoutGuides(tokens.Accent) };
        _guides.SourceInitialized += (s, e) =>
        {
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(_guides).Handle;
            if (!Native.SetExStyle(handle, Native.GetExStyle(handle) | Native.WsExTransparent | Native.WsExNoActivate))
                Log.Warn("布局参考线穿透设置失败");
            if (!Native.SetWindowPos(handle, IntPtr.Zero, screen.WorkLeft, screen.WorkTop, screen.WorkWidth, screen.WorkHeight, Native.SwpNoZorder | Native.SwpNoActivate))
                Log.Warn("布局参考线定位失败");
        };
    }

    internal void Show() { _guides?.Show(); _tools.Show(); }
    internal bool IsVisible => !_finished && _tools.IsVisible && (_guides?.IsVisible ?? true);
    internal void FinishFromButton(bool save)
    {
        var panel = (StackPanel)_tools.Content;
        var buttons = (StackPanel)panel.Children[panel.Children.Count - 1];
        ((Button)buttons.Children[save ? 0 : 1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    internal void MoveGuides(ScreenInfo screen)
    {
        if (_finished || _guides is null || screen is null || string.Equals(_guideDevice, screen.DeviceName, StringComparison.Ordinal)) return;
        _guideDevice = screen.DeviceName;
        _guides.Width = screen.WorkWidth / screen.ScaleX;
        _guides.Height = screen.WorkHeight / screen.ScaleY;
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(_guides).Handle;
        if (handle != IntPtr.Zero && !Native.SetWindowPos(handle, IntPtr.Zero, screen.WorkLeft, screen.WorkTop,
            screen.WorkWidth, screen.WorkHeight, Native.SwpNoZorder | Native.SwpNoActivate))
            Log.Warn("切换布局参考线显示器失败");
    }

    void FinishFromUser(bool save)
    {
        if (_finished) return;
        Complete(save);
        _returnToSettings?.Invoke();
    }

    void Complete(bool save)
    {
        if (_finished) return;
        _finished = true;
        try
        {
            if (_guides is not null) SafeRelease.Run(_guides.Close, "布局参考线窗口");
            if (_tools.IsVisible) SafeRelease.Run(_tools.Close, "布局编辑工具窗");
        }
        finally { _finish(save); }
    }
    public void Dispose() => Complete(false);

    sealed class LayoutGuides : FrameworkElement
    {
        readonly Pen _pen;
        internal LayoutGuides(Color color) => _pen = new Pen(new SolidColorBrush(color), 1) { DashStyle = DashStyles.Dash };
        protected override void OnRender(DrawingContext dc)
        {
            foreach (double x in LayoutEditGeometry.Guides(ActualWidth))
                dc.DrawLine(_pen, new Point(x, 0), new Point(x, ActualHeight));
            foreach (double y in LayoutEditGeometry.Guides(ActualHeight))
                dc.DrawLine(_pen, new Point(0, y), new Point(ActualWidth, y));
        }
    }
}

/// <summary>所有其它持久化动作先结束临时位置事务，避免把尚未确认的位置合并进磁盘设置。</summary>
internal static class LayoutEditPersistence
{
    internal static T Run<T>(IDisposable editor, Func<T> persist)
    {
        editor?.Dispose();
        return persist();
    }
}
