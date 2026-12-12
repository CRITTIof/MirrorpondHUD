using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Linq;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

public partial class SettingsWindow
{
    internal void PrepareExperienceCapture(bool changes)
    {
        if (!changes) { GlobalSearch.Text = "字号"; return; }
        GlobalSearch.Clear();
        DraftTarget target = SearchableRows().First(t => t.Title == "字号" && t.SectionTitle == "文字");
        TrackDraftTarget(target.Row);
        TextBox box = Descendants(target.Row).OfType<TextBox>().First();
        box.Text = (_working.Style.FontSize + 2).ToString(System.Globalization.CultureInfo.CurrentCulture);
        ReadUi();
        CaptureDraft();
        ShowDraftChanges(this, new RoutedEventArgs());
        StatusText.Text = "设置尚未保存。可在修改页继续调整，或逐项恢复到上次保存；这些操作都支持撤销和重做。";
    }

    internal void PrepareAppearanceChangesCapture(bool expanded)
    {
        if (!expanded)
        {
            NavList.SelectedIndex = 1;
            AppearancePackCombo().SelectedIndex = 2;
            CaptureDraft();
            ShowDraftChanges(this, new RoutedEventArgs());
        }
        _appearancePackExpanded = expanded;
        RefreshExperienceResults();
    }

    ComboBox AppearancePackCombo() => Descendants(_appearancePage).OfType<ComboBox>().Single(c =>
        LogicalTreeHelper.GetParent(c) is StackPanel parent
        && parent.Children.OfType<TextBlock>().Any(t => t.Text == "外观包"));

    /// <summary>在已加载应用资源的自检中检查真实设置树；不显示窗口，不写盘。</summary>
    internal static bool ProbeExperience()
    {
        SettingsWindow window = null;
        try
        {
            var settings = new Settings();
            settings.Overlay.X = 1985.333333333333;
            settings.Overlay.Y = 706.6666666666666;
            settings.Normalize();
            CardModel.Normalize(settings);
            window = new SettingsWindow(settings, s => true, (x, y, m) => { }, () => { }, null, null, s => true);
            window.ReadUi();
            window.CaptureDraft();
            bool cleanStartup = window.CurrentDraftChanges().Count == 0 && !window.IsDirty()
                && window._working.Overlay.X == settings.Overlay.X && window._working.Overlay.Y == settings.Overlay.Y;
            window.GlobalSearch.Text = "开机启动";
            bool wholeRow = window.ExperiencePane.Visibility == Visibility.Visible
                && Descendants(window.ExperienceResults).OfType<CardFormRow>().Any()
                && !window.ExperiencePopup.IsOpen;
            window.GlobalSearch.Text = "打开设置";
            bool hotkey = Descendants(window.ExperienceResults).OfType<TextBox>().Any(b => b.IsReadOnly);
            window.GlobalSearch.Text = "字号";
            bool search = Descendants(window.ExperienceResults).OfType<CardFormRow>().Any()
                && Descendants(window.ExperienceResults).OfType<TextBlock>().Any(b => b.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.FontWeight == FontWeights.Bold));
            window.GlobalSearch.Clear();
            search &= window.ExperiencePane.Visibility == Visibility.Collapsed && window._resultTargets.Count == 0;

            double savedSize = window._working.Style.FontSize;
            window._working.Style.FontSize = savedSize + 2;
            window._appearancePage.Reload(window._working);
            window.MarkDirty();
            window.CaptureDraft();
            bool dirty = window.CurrentDraftChanges().Contains("Style.FontSize");
            window.ShowDraftChanges(window, new RoutedEventArgs());
            bool changedPage = window.NavList.SelectedItem == window.DraftChangesButton
                && window.ExperiencePane.Visibility == Visibility.Visible && window.ExperienceResults.Children.Count == window.CurrentDraftChanges().Count;
            window.NavList.SelectedIndex = 1;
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
            int savedDuration = window._working.Style.LoopDurationMs;
            window.TrackDraftTarget(durationRow);
            durationBox.Text = (savedDuration + 500).ToString(System.Globalization.CultureInfo.CurrentCulture);
            window.RestoreDraftGroup(durationRow, FindSection(durationRow), wholeSection: false);
            bool pendingRestore = window._working.Style.LoopDurationMs == savedDuration;
            window._working.Style.LoopEffect = "Pulse";
            window._working.Style.LoopMotion = true;
            window._motionPage.Reload(window._working);
            window.CaptureDraft();
            window.GlobalSearch.Text = "循环时长";
            CardFormRow projectedRow = Descendants(window.ExperienceResults).OfType<CardFormRow>().First(r => DraftRowLabel(r).Contains("循环时长", StringComparison.Ordinal));
            window.TrackDraftTarget(projectedRow);
            TextBox projectedBox = Descendants(projectedRow).OfType<TextBox>().First();
            projectedBox.Text = (savedDuration + 600).ToString(System.Globalization.CultureInfo.CurrentCulture);
            window.ReadUi();
            window.CaptureDraft();
            window.GlobalSearch.Clear();
            bool resultEditing = window._working.Style.LoopDurationMs == savedDuration + 600
                && ReferenceEquals(FindSection(projectedRow), window._draftTargets["Style.LoopDurationMs"].Section);
            window.ShowDraftChanges(window, new RoutedEventArgs());
            resultEditing &= Descendants(window.ExperienceResults).OfType<CardFormRow>().Contains(projectedRow);
            window.DraftUndoClick(window, new RoutedEventArgs());
            resultEditing &= window._working.Style.LoopDurationMs == savedDuration;
            window.NavList.SelectedIndex = 2;
            window._working.Style.LoopDurationMs = savedDuration + 800;
            window._working.Style.LoopEffect = "None";
            window._motionPage.Reload(window._working);
            window.CaptureDraft();
            window.ShowDraftChanges(window, new RoutedEventArgs());
            resultEditing &= !Descendants(window.ExperienceResults).OfType<CardFormRow>().Any(r => DraftRowLabel(r) == "循环时长")
                && Descendants(window.ExperienceResults).OfType<Button>().Any(b => (string)b.Content == "恢复到上次保存");
            window.NavList.SelectedIndex = 2;
            string original = DraftRowLabel(durationRow);
            SetRowMarker(durationRow, original, true);
            SetRowMarker(durationRow, original, true);
            bool marker = durationRow.Label == "● " + original && DraftRowLabel(durationRow) == original;
            SetRowMarker(durationRow, original, false);
            window.Show();
            window.GlobalSearch.Text = "字号";
            TextBox searchInput = Descendants(window.ExperienceResults).OfType<TextBox>().First();
            searchInput.Focus();
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            window.ExperienceKeyDown(searchInput, escape);
            bool searchExit = window.GlobalSearch.Text.Length == 0 && window.ExperiencePane.Visibility == Visibility.Collapsed;
            bool position = ProbeLayoutHandoff(window);
            bool clearance = ProbeScrollClearance(window);
            bool appearanceGroup = ProbeAppearancePackGrouping(window, settings);
            bool aboutIsolation = ProbeAboutIsolation(window);
            bool ok = cleanStartup && appearanceGroup && wholeRow && hotkey && search && changedPage && resultEditing && searchExit && dirty && undo && branch && restore && pendingRestore && position && marker && clearance && aboutIsolation;
            Log.Info($"设置修改回归自检：启动无修改={cleanStartup} 外观包折叠与恢复={appearanceGroup}");
            Log.Info($"设置体验自检：整行搜索={wholeRow} 热键搜索={hotkey} 高亮与归还={search} 修改页={changedPage} 结果内编辑={resultEditing} Esc退出={searchExit} 判脏={dirty} 撤销={undo} 新分支={branch} 单项恢复={restore} 未失焦恢复={pendingRestore} 位置编辑={position} 前置圆点={marker} 底部留白={clearance} 关于页隔离与跳转={aboutIsolation}");
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("设置体验自检异常", ex);
            return false;
        }
        finally { window?.CloseForReal(); }
    }

    /// <summary>
    /// 关于页的两条运行时契约（J2 C12/C13），靠真实窗口而不是注释保证：
    /// 1) 全局设置搜索扫不到关于页——页内没有 CardFormRow，旧式「Grid 标签 + 只读框」行也没有，
    ///    所以 <see cref="SearchableRows"/> 的结果里不会出现该页；用只属于关于页的 "Apache" 验证。
    /// 2) 配色分区的「到关于查看」真的切到关于页并预填搜索（不是原地展开），定位后条目被过滤。
    /// 任何一条改回普通设置行，这里都会红，不需要靠审阅者记性。
    /// </summary>
    static bool ProbeAboutIsolation(SettingsWindow window)
    {
        int aboutIndex = window.PageIndexOf(window.AboutPageContent);
        bool structure = aboutIndex >= 0
            && aboutIndex == window.Tabs.Items.Count - 1
            && window.NavList.Items.Count == window.Tabs.Items.Count + 1
            && !Descendants(window.AboutPageContent).OfType<CardFormRow>().Any();

        bool rowsExcluded = structure && window.SearchableRows().All(t => t.Page != aboutIndex);

        // 先把焦点挪出结果区：RefreshExperienceResults 在结果区有焦点时会主动跳过，
        // 否则这里看到的是上一轮结果页的残留，断言会变成假绿。
        window.GlobalSearch.Focus();

        // "镜潭一览" 只出现在关于页的产品简介条目里；命中即说明隔离契约破了。
        // 不用 "Apache"：全局搜索是逐字符子序列匹配，短英文串容易在别的提示文案里凑巧命中。
        window.GlobalSearch.Text = "镜潭一览";
        bool notSearchable = window._resultTargets.Count == 0
            && !Descendants(window.ExperienceResults).OfType<CardFormRow>().Any();
        window.GlobalSearch.Clear();

        int collapsedBefore = Descendants(window.AboutPageContent)
            .OfType<FrameworkElement>().Count(e => e.Visibility == Visibility.Collapsed);
        window.NavigateToAboutTopic("配色");
        TextBox aboutSearch = Descendants(window.AboutPageContent).OfType<TextBox>().FirstOrDefault(t => !t.IsReadOnly);
        int collapsedAfter = Descendants(window.AboutPageContent)
            .OfType<FrameworkElement>().Count(e => e.Visibility == Visibility.Collapsed);
        bool jump = aboutSearch is not null
            && aboutSearch.Text == "配色"
            && window.Tabs.SelectedIndex == aboutIndex
            && collapsedAfter > collapsedBefore;
        if (aboutSearch is not null) aboutSearch.Clear();

        return structure && rowsExcluded && notSearchable && jump;
    }

    static bool ProbeAppearancePackGrouping(SettingsWindow window, Settings settings)
    {
        window.GlobalSearch.Clear();
        window.NavList.SelectedIndex = 1;
        window.LoadUi(settings);
        window._working.Behavior.ReduceMotion = !settings.Behavior.ReduceMotion;
        window.CaptureDraft();
        ComboBox combo = window.AppearancePackCombo();
        window.TrackDraftTarget(combo);
        combo.SelectedIndex = combo.SelectedIndex == 2 ? 1 : 2;
        window.CaptureDraft();
        window.ShowDraftChanges(window, new RoutedEventArgs());
        Expander group = window.ExperienceResults.Children.OfType<Expander>().SingleOrDefault();
        string[] paths = window.CurrentDraftChanges().Where(window._appearancePackPaths.Contains).ToArray();
        bool ok = paths.Length > 1 && group is { IsExpanded: false }
            && window.ExperienceResults.Children.Count == 2 && !paths.Contains("Behavior.ReduceMotion");
        if (group is null) return false;
        group.IsExpanded = true;
        window.RefreshExperienceResults();
        ok &= window.ExperienceResults.Children.OfType<Expander>().Single().IsExpanded;
        window.RestoreDraftPaths(paths);
        ok &= window.CurrentDraftChanges().SequenceEqual(new[] { "Behavior.ReduceMotion" });
        window.DraftUndoClick(window, new RoutedEventArgs());
        ok &= paths.All(window.CurrentDraftChanges().Contains);
        // 外观包之后的手工改动应脱离批量分组，避免藏进已折叠的列表。
        window._working.Style.FontSize += 1;
        window._appearancePage.Reload(window._working);
        window.CaptureDraft();
        ok &= !window._appearancePackPaths.Contains("Style.FontSize");
        window.DraftUndoClick(window, new RoutedEventArgs());
        ok &= window._appearancePackPaths.Contains("Style.FontSize") == paths.Contains("Style.FontSize");
        window.DraftRedoClick(window, new RoutedEventArgs());
        ok &= !window._appearancePackPaths.Contains("Style.FontSize");
        return ok;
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
