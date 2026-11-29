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
    bool _finished;
    string _guideDevice;

    internal LayoutEditController(StyleSettings style, ScreenInfo screen, Action<bool> finish)
    {
        _finish = finish;
        _guideDevice = screen.DeviceName;
        ThemeTokens tokens = ThemeResolver.Resolve(style);
        var foreground = new SolidColorBrush(tokens.Accent);
        var background = new SolidColorBrush(ThemeResolver.WithAlpha(tokens.Panel, 1));
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "布局编辑 · 拖动卡片边框或角手柄移动整叠", Foreground = foreground, FontSize = style.FontSize, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "参考线吸附 · 工作区安全边距 16 · Esc 取消", Foreground = new SolidColorBrush(tokens.Muted), FontSize = style.FontSize, Margin = new Thickness(0, 0, 0, 12) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var confirm = new Button { Content = "确认保存", Padding = new Thickness(16, 6, 16, 6), IsDefault = true };
        var cancel = new Button { Content = "取消", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(10, 0, 0, 0), IsCancel = true };
        confirm.Click += (s, e) => Complete(true);
        cancel.Click += (s, e) => Complete(false);
        buttons.Children.Add(confirm);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        _tools = new Window { Title = "布局编辑", Content = panel, Background = background, Foreground = foreground, FontSize = style.FontSize, FontFamily = new FontFamily(style.FontFamily), SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.ToolWindow, Topmost = true, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        _tools.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Complete(false); } };
        _tools.Closed += (s, e) => Complete(false);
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

    internal void Show() { _guides.Show(); _tools.Show(); }
    internal void MoveGuides(ScreenInfo screen)
    {
        if (_finished || screen is null || string.Equals(_guideDevice, screen.DeviceName, StringComparison.Ordinal)) return;
        _guideDevice = screen.DeviceName;
        _guides.Width = screen.WorkWidth / screen.ScaleX;
        _guides.Height = screen.WorkHeight / screen.ScaleY;
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(_guides).Handle;
        if (handle != IntPtr.Zero && !Native.SetWindowPos(handle, IntPtr.Zero, screen.WorkLeft, screen.WorkTop,
            screen.WorkWidth, screen.WorkHeight, Native.SwpNoZorder | Native.SwpNoActivate))
            Log.Warn("切换布局参考线显示器失败");
    }

    void Complete(bool save)
    {
        if (_finished) return;
        _finished = true;
        try
        {
            SafeRelease.Run(_guides.Close, "布局参考线窗口");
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
            double inset = LayoutEditGeometry.Margin;
            dc.DrawRectangle(null, _pen, new Rect(inset, inset, Math.Max(0, ActualWidth - inset * 2), Math.Max(0, ActualHeight - inset * 2)));
            dc.DrawLine(_pen, new Point(ActualWidth / 2, 0), new Point(ActualWidth / 2, ActualHeight));
            dc.DrawLine(_pen, new Point(0, ActualHeight / 2), new Point(ActualWidth, ActualHeight / 2));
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
