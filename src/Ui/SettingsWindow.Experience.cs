using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

public partial class SettingsWindow
{
    readonly SettingsDraftHistory _draftHistory = new();
    readonly Dictionary<string, DraftTarget> _draftTargets = new(StringComparer.Ordinal);
    readonly Dictionary<CardFormRow, string> _rowLabels = new();
    readonly HashSet<string> _appearancePackPaths = new(StringComparer.Ordinal);
    DispatcherTimer _draftTimer;
    string _lastDraft;
    string _savedDraft;
    bool _experienceReady;
    bool _replayingDraft;
    DraftTarget _interactionTarget;
    Adorner _settingsFocus;
    bool _keyboardNavigation;
    internal Func<bool> BeginLayoutEdit { get; set; }

    sealed class DraftTarget
    {
        internal CardFormRow Row;
        internal FrameworkElement Section;
        internal string Title;
        internal string SectionTitle;
        internal string CardId;
        internal int Page;
    }

    void InitializeExperience()
    {
        _experienceReady = true;
        _draftTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _draftTimer.Tick += (s, e) => { _draftTimer.Stop(); CaptureDraft(); };
        PreviewKeyDown += ExperienceKeyDown;
        PreviewMouseDown += (s, e) => { _keyboardNavigation = false; ClearSettingsFocus(); TrackDraftTarget(e.OriginalSource as DependencyObject); };
        GotKeyboardFocus += (s, e) =>
        {
            TrackDraftTarget(e.NewFocus as DependencyObject);
            ClearSettingsFocus();
            if (!_keyboardNavigation || e.NewFocus is not UIElement element) return;
            AdornerLayer layer = AdornerLayer.GetAdornerLayer(element);
            if (layer is null) return;
            _settingsFocus = new SettingsFocusAdorner(element, TryFindResource("Accent") as Brush);
            layer.Add(_settingsFocus);
        };
        LostKeyboardFocus += (s, e) => { ClearSettingsFocus(); if (_showingChanges || ExperiencePane.Visibility == Visibility.Visible) QueueResultRefresh(); };
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) =>
        {
            if (e.OriginalSource != GlobalSearch && !_suppress && !_readingUi) QueueDraftCapture();
        }), true);
        IsVisibleChanged += (s, e) =>
        {
            if (!IsVisible) { StopLivePreview(); _draftTimer.Stop(); ExperiencePopup.IsOpen = false; }
        };
        ResetDraftExperience();
    }

    void ResetDraftExperience()
    {
        if (!_experienceReady || _replayingDraft) return;
        _draftTimer?.Stop();
        _savedDraft = _cleanSnapshot;
        _lastDraft = _cleanSnapshot;
        _draftHistory.Reset(_lastDraft);
        _draftTargets.Clear();
        _appearancePackPaths.Clear();
        _appearancePackExpanded = false;
        foreach (var pair in _rowLabels) SetRowMarker(pair.Key, pair.Value, false);
        _rowLabels.Clear();
        _interactionTarget = null;
        RefreshDraftMarkers();
    }

    void QueueDraftCapture()
    {
        if (!_experienceReady || _replayingDraft || _suppress || _readingUi) return;
        _draftTimer.Stop();
        _draftTimer.Start();
    }

    void CaptureDraft()
    {
        if (!_experienceReady || _replayingDraft || _working is null || _suppress) return;
        try
        {
            // 只读取探测副本，未失焦的密码和半截数字不在观察阶段提交。
            Settings probe = Json.Deserialize<Settings>(Json.Serialize(_working));
            ReadUiCore(probe, commitPending: false);
            string snapshot = Json.Serialize(probe);
            if (_lastDraft is not null && snapshot != _lastDraft)
            {
                foreach (string path in SettingsDraft.Diff(Json.Deserialize<Settings>(_lastDraft), probe))
                {
                    // 后续手工编辑同一字段时恢复独立展示，外观包回调会登记本次真实批量差异。
                    _appearancePackPaths.Remove(path);
                    if (_interactionTarget is not null) _draftTargets[path] = _interactionTarget;
                }
                _draftHistory.Record(snapshot, _appearancePackPaths);
                _lastDraft = snapshot;
            }
            RefreshDraftMarkers();
        }
        catch (Exception ex)
        {
            Log.Warn($"记录设置修改失败: {ex.Message}");
            StatusText.Text = "无法记录本次修改，详情见日志；仍可保存设置";
        }
    }

    void RecordAppearancePackChanges(IReadOnlyList<string> paths)
    {
        CaptureDraft();
        _appearancePackPaths.UnionWith(paths);
        _draftHistory.Record(_lastDraft, _appearancePackPaths);
        QueueResultRefresh();
    }

    void TrackDraftTarget(DependencyObject source)
    {
        if (!_experienceReady || _suppress) return;
        CardFormRow row = FindAncestor<CardFormRow>(source);
        if (row is null) { CaptureDraft(); _interactionTarget = null; return; }
        if (_interactionTarget?.Row == row) return;
        CaptureDraft();
        FrameworkElement section = _resultTargets.TryGetValue(row, out var projected) ? projected.Section : FindSection(row);
        if (!_rowLabels.ContainsKey(row)) _rowLabels[row] = row.Label;
        string label = DraftRowLabel(row);
        _interactionTarget = projected ?? new DraftTarget
        {
            Row = row,
            Title = label,
            Section = section,
            SectionTitle = SectionTitle(section),
            Page = Tabs.Items.IndexOf(FindAncestor<TabItem>(row)) is int page && page >= 0 ? page : Tabs.SelectedIndex,
            CardId = FindCardId(row),
        };
        if (row.ContextMenu is null)
        {
            var menu = new ContextMenu();
            var item = new MenuItem { Header = "恢复此项到上次保存" };
            item.Click += (s, e) => RestoreDraftGroup(row, section, wholeSection: false);
            menu.Items.Add(item);
            var sectionItem = new MenuItem { Header = "恢复本分区到上次保存" };
            sectionItem.Click += (s, e) => RestoreDraftGroup(row, section, wholeSection: true);
            menu.Items.Add(sectionItem);
            HudMenuStyle.Apply(menu, _settingsDark);
            menu.Opened += (s, e) => HudMenuStyle.Apply(menu, _settingsDark);
            row.ContextMenu = menu;
        }
    }

    void RestoreDraftGroup(CardFormRow row, FrameworkElement section, bool wholeSection)
    {
        ReadUi();
        CaptureDraft();
        string cardId = _resultTargets.TryGetValue(row, out var target) ? target.CardId : FindCardId(row);
        RestoreDraftPaths(_draftTargets.Where(p => wholeSection
            ? ReferenceEquals(p.Value.Section, section) && p.Value.CardId == cardId
            : p.Value.Row == row).Select(p => p.Key).ToArray());
    }

    List<string> CurrentDraftChanges() => _savedDraft is null || _lastDraft is null
        ? new List<string>()
        : SettingsDraft.Diff(Json.Deserialize<Settings>(_savedDraft), Json.Deserialize<Settings>(_lastDraft));

    void RefreshDraftMarkers()
    {
        if (!_experienceReady) return;
        List<string> changes = CurrentDraftChanges();
        ModificationCount.Text = changes.Count == 0 ? "" : changes.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        DraftUndoButton.IsEnabled = _draftHistory.CanUndo;
        DraftRedoButton.IsEnabled = _draftHistory.CanRedo;
        foreach (var pair in _rowLabels)
        {
            bool dirty = changes.Any(p => _draftTargets.TryGetValue(p, out DraftTarget target) && target.Row == pair.Key);
            SetRowMarker(pair.Key, pair.Value, dirty);
        }
        if (changes.Count > 0) { _dirty = true; if (!Title.EndsWith(" *", StringComparison.Ordinal)) Title += " *"; }
        else if (_appearancePage?.HasPendingEdits != true && !_editors.Any(e => e.HasPendingEdits)) ClearDirty();
        if (_showingChanges) QueueResultRefresh();
    }

    void RestoreDraftPaths(IEnumerable<string> paths)
    {
        ReadUi();
        CaptureDraft();
        if (_savedDraft is null) return;
        Settings saved = Json.Deserialize<Settings>(_savedDraft);
        Settings draft = Json.Deserialize<Settings>(Json.Serialize(ReadUi()));
        foreach (string path in paths) SettingsDraft.Restore(draft, saved, path);
        ApplyDraftSnapshot(Json.Serialize(draft));
        StatusText.Text = "已恢复所选设置，保存后生效；可撤销";
    }

    void ApplyDraftSnapshot(string snapshot, bool record = true)
    {
        if (snapshot is null) return;
        _replayingDraft = true;
        string clean = _cleanSnapshot;
        Settings runtimeBaseline = _runtimeBaseline;
        try
        {
            if (!LoadUi(Json.Deserialize<Settings>(snapshot))) return;
            _lastDraft = Json.Serialize(_working);
            RebindDraftTargets();
        }
        catch (Exception ex)
        {
            Log.Warn($"恢复设置草稿失败: {ex.Message}");
            StatusText.Text = "恢复设置草稿失败，详情见日志";
        }
        finally
        {
            _cleanSnapshot = clean;
            _runtimeBaseline = runtimeBaseline;
            _replayingDraft = false;
        }
        if (record) _draftHistory.Record(_lastDraft, _appearancePackPaths);
        RefreshDraftMarkers();
        RequestLivePreview();
    }

    void RebindDraftTargets()
    {
        foreach (var pair in _rowLabels) SetRowMarker(pair.Key, pair.Value, false);
        _rowLabels.Clear();
        foreach (DraftTarget target in _draftTargets.Values.Distinct())
        {
            if (target.Page < 0 || target.Page >= Tabs.Items.Count || Tabs.Items[target.Page] is not TabItem tab) continue;
            CardFormRow row = Descendants(tab).OfType<CardFormRow>().FirstOrDefault(r =>
                DraftRowLabel(r) == target.Title && SectionTitle(FindSection(r)) == target.SectionTitle && FindCardId(r) == target.CardId);
            if (row is null) continue;
            target.Row = row;
            target.Section = FindSection(row);
            _rowLabels[row] = row.Label;
        }
        _interactionTarget = null;
        QueueResultRefresh();
    }

    void DraftUndoClick(object sender, RoutedEventArgs e)
    {
        ReadUi(); CaptureDraft();
        ReplayDraftSnapshot(_draftHistory.Undo());
    }
    void DraftRedoClick(object sender, RoutedEventArgs e)
    {
        ReadUi(); CaptureDraft();
        ReplayDraftSnapshot(_draftHistory.Redo());
    }

    void ReplayDraftSnapshot(string snapshot)
    {
        if (snapshot is null) return;
        _appearancePackPaths.Clear();
        _appearancePackPaths.UnionWith(_draftHistory.AppearancePackPaths);
        ApplyDraftSnapshot(snapshot, record: false);
    }

    void ShowDraftChanges(object sender, RoutedEventArgs e)
    {
        NavList.SelectedIndex = Tabs.Items.Count;
        SelectExperiencePage(Tabs.Items.Count);
    }

    void GlobalSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_experienceReady || _changingResults) return;
        CaptureDraft();
        _changingResults = true;
        try
        {
            if (GlobalSearch.Text.Trim().Length > 0)
            {
                if (NavList.SelectedIndex >= 0) _searchOriginIndex = NavList.SelectedIndex;
                NavList.SelectedIndex = -1;
            }
            else NavList.SelectedIndex = _searchOriginIndex;
        }
        finally { _changingResults = false; }
        RefreshExperienceResults();
    }

    Button ResultButton(string title, Action action)
    {
        var button = new Button { Content = title, HorizontalContentAlignment = HorizontalAlignment.Left };
        button.SetResourceReference(StyleProperty, "DropdownRow");
        button.Click += (s, e) => { ExperiencePopup.IsOpen = false; action(); };
        return button;
    }

    void RevealSetting(int page, CardFormRow row)
        => RevealElement(page, row);

    void RevealElement(int page, FrameworkElement element)
    {
        Tabs.SelectedIndex = page;
        for (DependencyObject p = element; p is not null; p = ExperienceParent(p))
            if (p is Expander expander) expander.IsExpanded = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            element.BringIntoView();
            if (element is CardFormRow row)
            {
                if (row.ContentElement?.Focus() != true) row.ContentElement?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
            else element.Focus();
            // 使用现有强调令牌，延时清掉本地值，后续换肤仍由样式接管。
            DependencyProperty background = element is Panel ? Panel.BackgroundProperty : Control.BackgroundProperty;
            element.SetResourceReference(background, "BadgeBg");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, e) => { timer.Stop(); element.ClearValue(background); };
            timer.Start();
        }), DispatcherPriority.Loaded);
    }

    void ExperienceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab) _keyboardNavigation = true;
        // 录制框拥有组合键处理权，窗口命令不能抢先保存或切走焦点。
        if (FindAncestor<TextBox>(e.OriginalSource as DependencyObject) is TextBox { IsReadOnly: true }) return;
        if (e.Key == Key.Escape)
        {
            if (GlobalSearch.Text.Length > 0) { GlobalSearch.Focus(); GlobalSearch.Clear(); e.Handled = true; }
            else if (GlobalSearch.IsKeyboardFocusWithin && GlobalSearch.Text.Length > 0) { GlobalSearch.Clear(); e.Handled = true; }
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.F) { GlobalSearch.Focus(); GlobalSearch.SelectAll(); e.Handled = true; }
        else if (e.Key == Key.S) { TrySaveSettings(); e.Handled = true; }
        // 文本控件继续使用自己的撤销栈，避免正在输入时回滚整页。
        else if (FindAncestor<TextBoxBase>(e.OriginalSource as DependencyObject) is null && e.OriginalSource is not PasswordBox)
        {
            if (e.Key == Key.Z) { DraftUndoClick(this, e); e.Handled = true; }
            else if (e.Key == Key.Y) { DraftRedoClick(this, e); e.Handled = true; }
        }
    }

    void BeginLayoutClick(object sender, RoutedEventArgs e)
    {
        if (BeginLayoutEdit is null) { StatusText.Text = "当前预览环境无法编辑桌面布局"; return; }
        if (IsDirty() && !TrySaveSettings()) return;
        StopLivePreview();
        // 工具窗成功显示后才能隐藏设置；失败时保留可见的重试入口。
        if (!BeginLayoutEdit()) { StatusText.Text = "无法打开位置编辑，详情见日志"; return; }
        Hide();
        ReleaseTransientState();
    }

    static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
    {
        for (DependencyObject p = source; p is not null; p = ExperienceParent(p)) if (p is T result) return result;
        return null;
    }
    static DependencyObject ExperienceParent(DependencyObject value) => value is Visual
        ? VisualTreeHelper.GetParent(value) ?? LogicalTreeHelper.GetParent(value)
        : LogicalTreeHelper.GetParent(value);
    static FrameworkElement FindSection(DependencyObject row)
    {
        for (DependencyObject p = row; p is not null; p = ExperienceParent(p))
            if (p is ISettingsSectionHost && p is FrameworkElement element) return element;
        return null;
    }
    static string SectionTitle(FrameworkElement section) => section is ISettingsSectionHost host ? host.Section.Title : "卡片内容";
    static string FindCardId(DependencyObject row)
    {
        for (DependencyObject p = row; p is not null; p = ExperienceParent(p))
            if (p is FrameworkElement { DataContext: CardEditor editor }) return editor.Config.Id;
        return null;
    }
    internal static bool SearchMatches(string title, string query) => SettingsSearch.Matches(title, query);
    static string DraftRowLabel(CardFormRow row)
    {
        string label = row.Label;
        if (string.IsNullOrWhiteSpace(label))
            label = row.ContentElement is CardToggle toggle ? toggle.Text
                : Descendants(row).OfType<CardToggle>().Select(t => t.Text).FirstOrDefault() ?? "设置项";
        return label.StartsWith("● ", StringComparison.Ordinal) ? label.Substring(2) : label;
    }
    static void SetRowMarker(CardFormRow row, string original, bool dirty)
    {
        if (!string.IsNullOrWhiteSpace(original)) { row.Label = dirty ? "● " + original : original; return; }
        CardToggle toggle = row.ContentElement as CardToggle ?? Descendants(row).OfType<CardToggle>().FirstOrDefault();
        if (toggle is not null)
        {
            string text = toggle.Text.StartsWith("● ", StringComparison.Ordinal) ? toggle.Text.Substring(2) : toggle.Text;
            toggle.Text = dirty ? "● " + text : text;
        }
    }
    void ClearSettingsFocus()
    {
        if (_settingsFocus is null) return;
        AdornerLayer.GetAdornerLayer(_settingsFocus.AdornedElement)?.Remove(_settingsFocus);
        _settingsFocus = null;
    }
    sealed class SettingsFocusAdorner : Adorner
    {
        readonly Pen _pen;
        internal SettingsFocusAdorner(UIElement element, Brush brush) : base(element)
        {
            IsHitTestVisible = false;
            _pen = new Pen(brush ?? SystemColors.HighlightBrush, 2);
        }
        protected override void OnRender(DrawingContext drawingContext)
        {
            Size size = AdornedElement.RenderSize;
            if (size.Width > 2 && size.Height > 2)
                drawingContext.DrawRoundedRectangle(null, _pen, new Rect(1, 1, size.Width - 2, size.Height - 2), 3, 3);
        }
    }
    static IEnumerable<DependencyObject> Descendants(DependencyObject root) =>
        Descendants(root, new HashSet<DependencyObject> { root });
    static IEnumerable<DependencyObject> Descendants(DependencyObject root, HashSet<DependencyObject> visited)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node || !visited.Add(node)) continue;
            yield return node;
            foreach (DependencyObject descendant in Descendants(node, visited)) yield return descendant;
        }
        if (root is not Visual) yield break;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject node = VisualTreeHelper.GetChild(root, i);
            if (!visited.Add(node)) continue;
            yield return node;
            foreach (DependencyObject descendant in Descendants(node, visited)) yield return descendant;
        }
    }
}
