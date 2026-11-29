using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Linq;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

public partial class SettingsWindow
{
    /// <summary>在已加载应用资源的自检中检查真实设置树；不显示窗口，不写盘。</summary>
    internal static bool ProbeExperience()
    {
        SettingsWindow window = null;
        try
        {
            var settings = new Settings();
            settings.Normalize();
            CardModel.Normalize(settings);
            window = new SettingsWindow(settings, s => true, (x, y, m) => { }, () => { }, null, null, s => true);
            window.GlobalSearch.Text = "开机启动";
            bool wholeRow = window.ExperienceResults.Children.Count > 0 && window.ExperienceResults.Children[0] is Button;
            window.GlobalSearch.Text = "打开设置";
            bool hotkey = window.ExperienceResults.Children.Count > 0 && window.ExperienceResults.Children[0] is Button;
            window.GlobalSearch.Text = "字号";
            bool search = window.ExperienceResults.Children.Count > 0 && window.ExperienceResults.Children[0] is Button;
            if (search) ((Button)window.ExperienceResults.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            search &= window.Tabs.SelectedIndex == 1;
            window.ExperiencePopup.IsOpen = false;
            window.GlobalSearch.Clear();

            double savedSize = window._working.Style.FontSize;
            window._working.Style.FontSize = savedSize + 2;
            window._appearancePage.Reload(window._working);
            window.MarkDirty();
            window.CaptureDraft();
            bool dirty = window.CurrentDraftChanges().Contains("Style.FontSize");
            window.DraftUndoClick(window, new RoutedEventArgs());
            bool undo = window._working.Style.FontSize == savedSize && window._draftHistory.CanRedo;
            // 防抖尚未到期的新分支也必须废弃旧重做，不能覆盖新修改。
            window._working.Behavior.ReduceMotion = !settings.Behavior.ReduceMotion;
            window.DraftRedoClick(window, new RoutedEventArgs());
            bool branch = window._working.Style.FontSize == savedSize
                && window._working.Behavior.ReduceMotion != settings.Behavior.ReduceMotion && !window._draftHistory.CanRedo;
            window._working.Style.FontSize = savedSize + 3;
            window._appearancePage.Reload(window._working);
            window.RestoreDraftPaths(new[] { "Style.FontSize" });
            bool restore = window._working.Style.FontSize == savedSize
                && window._working.Behavior.ReduceMotion != settings.Behavior.ReduceMotion;
            CardFormRow durationRow = Descendants(window._motionPage).OfType<CardFormRow>().First(r => DraftRowLabel(r).Contains("循环时长", StringComparison.Ordinal));
            TextBox durationBox = Descendants(durationRow).OfType<TextBox>().First();
            double savedDuration = window._working.Style.LoopDurationMs;
            window.TrackDraftTarget(durationRow);
            durationBox.Text = (savedDuration + 500).ToString(System.Globalization.CultureInfo.CurrentCulture);
            window.RestoreDraftGroup(durationRow, FindSection(durationRow), wholeSection: false);
            bool pendingRestore = window._working.Style.LoopDurationMs == savedDuration;
            string original = DraftRowLabel(durationRow);
            SetRowMarker(durationRow, original, true);
            SetRowMarker(durationRow, original, true);
            bool marker = durationRow.Label == "● " + original && DraftRowLabel(durationRow) == original;
            SetRowMarker(durationRow, original, false);
            bool position = ProbeLayoutHandoff(window);
            bool clearance = ProbeScrollClearance(window);
            bool ok = wholeRow && hotkey && search && dirty && undo && branch && restore && pendingRestore && position && marker && clearance;
            Log.Info($"设置体验自检：整行搜索={wholeRow} 热键搜索={hotkey} 定位={search} 判脏={dirty} 撤销={undo} 新分支={branch} 单项恢复={restore} 未失焦恢复={pendingRestore} 位置编辑={position} 前置圆点={marker} 底部留白={clearance}");
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("设置体验自检异常", ex);
            return false;
        }
        finally { window?.CloseForReal(); }
    }

    static bool ProbeLayoutHandoff(SettingsWindow window)
    {
        // 使用真实窗口和按钮路由检查交接；不注入输入、不写用户配置。
        ScreenInfo screen = ScreenGeometry.Get(0);
        if (screen is null) return false;
        window.TrySaveSettings();
        bool ok = true;
        foreach (bool save in new[] { true, false })
        {
            window.Show();
            bool previewRan = false;
            window._livePreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1) };
            window._livePreviewTimer.Tick += (s, e) => { previewRan = true; window._livePreviewTimer.Stop(); };
            window._livePreviewTimer.Start();
            // 失败必须保留设置窗，成功交接必须停止预览，不能在下一拍取消编辑。
            window.BeginLayoutEdit = () => false;
            window.BeginLayoutClick(window, new RoutedEventArgs());
            ok &= window.IsVisible && !window.IsLivePreviewPending;
            window._livePreviewTimer.Start();
            bool? result = null;
            int returned = 0;
            using var editor = new LayoutEditController(window._working.Style, screen, value => result = value, () => returned++);
            window.BeginLayoutEdit = () => { editor.Show(); return true; };
            window.BeginLayoutClick(window, new RoutedEventArgs());
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.RequestLivePreview();
            ok &= !window.IsVisible && !window.IsLivePreviewPending && !previewRan && editor.IsVisible;
            editor.FinishFromButton(save);
            ok &= result == save && !editor.IsVisible && returned == 1;
            editor.Dispose();
            ok &= returned == 1;
        }
        int unexpectedReturn = 0;
        using var aborted = new LayoutEditController(window._working.Style, screen, value => { }, () => unexpectedReturn++);
        aborted.Show();
        aborted.Dispose();
        ok &= unexpectedReturn == 0 && !aborted.IsVisible;
        return ok;
    }

    static bool ProbeScrollClearance(SettingsWindow window)
    {
        window.Tabs.SelectedIndex = 1;
        window.Show();
        window.UpdateLayout();
        var scroll = (ScrollViewer)window._appearancePage.Content;
        scroll.ScrollToEnd();
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        CardFormRow last = Descendants(window._appearancePage).OfType<CardFormRow>().Last();
        double bottom = last.TransformToAncestor(scroll).Transform(new Point(0, last.ActualHeight)).Y;
        var bar = (ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar", scroll);
        return scroll.ScrollableHeight > 0 && Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) < 1
            && bottom <= scroll.ActualHeight - 100 && bar.IsVisible && Grid.GetColumn(bar) == 1 && Panel.GetZIndex(bar) > 1;
    }
}
