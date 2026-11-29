using System;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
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
            window = new SettingsWindow(settings, s => true, (x, y, m) => { }, () => { });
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
            bool ok = wholeRow && hotkey && search && dirty && undo && branch && restore && pendingRestore;
            Log.Info($"设置体验自检：整行搜索={wholeRow} 热键搜索={hotkey} 定位={search} 判脏={dirty} 撤销={undo} 新分支={branch} 单项恢复={restore} 未失焦恢复={pendingRestore}");
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("设置体验自检异常", ex);
            return false;
        }
        finally { window?.CloseForReal(); }
    }
}
