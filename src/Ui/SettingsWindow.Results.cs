using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

public partial class SettingsWindow
{
    readonly SettingsResultProjection _resultProjection = new();
    readonly Dictionary<CardFormRow, DraftTarget> _resultTargets = new();
    bool _changingResults;
    bool _resultsQueued;
    bool _showingChanges;
    string _resultViewKey;
    int _searchOriginIndex;
    bool _appearancePackExpanded;

    void RestoreResultControls()
    {
        _resultProjection.Restore();
        _resultTargets.Clear();
    }

    void QueueResultRefresh()
    {
        if (!_experienceReady || _resultsQueued) return;
        _resultsQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _resultsQueued = false;
            if (!_reallyClose) RefreshExperienceResults();
        }), DispatcherPriority.Background);
    }

    void SelectExperiencePage(int index)
    {
        if (!_experienceReady || _changingResults) return;
        if (ExperienceResults.IsKeyboardFocusWithin) GlobalSearch.Focus();
        CaptureDraft();
        _changingResults = true;
        try
        {
            GlobalSearch.Clear();
            _showingChanges = index == Tabs.Items.Count;
            RestoreResultControls();
            if (!_showingChanges && index >= 0 && index < Tabs.Items.Count) Tabs.SelectedIndex = index;
        }
        finally { _changingResults = false; }
        RefreshExperienceResults();
    }

    void RefreshExperienceResults()
    {
        if (!_experienceReady || _changingResults) return;
        // 正在结果页输入时不能重挂整棵树，否则会丢焦点、候选窗和半截数字。
        if (ExperienceResults.IsKeyboardFocusWithin) return;
        double offset = ExperienceScroll.VerticalOffset;
        RestoreResultControls();
        ExperienceResults.Children.Clear();
        string query = GlobalSearch.Text.Trim();
        bool searching = query.Length > 0;
        bool active = searching || _showingChanges;
        ExperiencePane.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        Tabs.Visibility = active ? Visibility.Hidden : Visibility.Visible;
        if (!active) return;

        ExperienceTitle.Text = searching ? "搜索设置" : "修改";
        int count = searching ? PopulateSearchResults(query) : PopulateChangedResults();
        ExperienceSummary.Text = searching ? $"找到 {count} 项匹配设置，可直接在此编辑"
            : $"共 {CurrentDraftChanges().Count} 处未保存修改，按设置项归组；可继续编辑或逐项恢复";
        if (count == 0) ExperienceResults.Children.Add(ResultText(searching
            ? "没有匹配的设置，试试字号、热键或动效" : "所有设置均已保存", "TextSecondary"));
        string key = searching ? "搜索:" + query : "修改";
        if (_resultViewKey == key) ExperienceScroll.ScrollToVerticalOffset(offset);
        else ExperienceScroll.ScrollToTop();
        _resultViewKey = key;
    }

    IEnumerable<DraftTarget> SearchableRows()
    {
        for (int page = 0; page < Tabs.Items.Count; page++)
        {
            if (Tabs.Items[page] is not TabItem tab) continue;
            foreach (CardFormRow row in Descendants(tab).OfType<CardFormRow>())
            {
                if (FindAncestor<CardFormRow>(ExperienceParent(row)) is not null) continue;
                FrameworkElement section = FindSection(row);
                yield return new DraftTarget
                {
                    Row = row,
                    Section = section,
                    Title = DraftRowLabel(row),
                    SectionTitle = SectionTitle(section),
                    Page = page,
                    CardId = FindCardId(row),
                };
            }
        }
    }

    int PopulateSearchResults(string query)
    {
        int count = 0;
        // 先冻结候选集合，再搬控件，避免枚举过程中改变页面树。
        DraftTarget[] rows = SearchableRows().ToArray();
        foreach (DraftTarget target in rows)
        {
            if (!SettingsResultProjection.IsAvailable(target.Row)) continue;
            string title = ResultTitle(target);
            if (!SearchMatches($"{title} {target.Row.Hint}", query)) continue;
            AddSettingResult(target, query, null);
            count++;
        }
        for (int page = 0; page < Tabs.Items.Count; page++)
        {
            if (Tabs.Items[page] is not TabItem tab) continue;
            foreach (TextBlock caption in Descendants(tab).OfType<TextBlock>().ToArray())
            {
                if (FindAncestor<CardFormRow>(caption) is not null || string.IsNullOrWhiteSpace(caption.Text)) continue;
                if (LogicalTreeHelper.GetParent(caption) is not Grid grid || Grid.GetColumn(caption) != 0) continue;
                int rowNumber = Grid.GetRow(caption);
                TextBox input = grid.Children.OfType<TextBox>().FirstOrDefault(b => Grid.GetRow(b) == rowNumber && b.IsReadOnly);
                if (input is null || !SettingsResultProjection.IsAvailable(input)) continue;
                string title = $"{tab.Header} › {SectionTitle(FindSection(caption))} › {caption.Text}";
                if (!SearchMatches(title, query)) continue;
                StackPanel panel = AddResultPanel(title, query);
                _resultProjection.Move(input, panel);
                count++;
            }
        }
        foreach (CardEditor editor in _editors)
        {
            string title = "内容 › " + editor.Config.Name;
            if (!SearchMatches(title, query)) continue;
            var panel = AddResultPanel(title, query);
            var button = ResultButton("打开卡片设置", () =>
            {
                NavList.SelectedIndex = 0;
                SelectExperiencePage(0);
                SearchBox.Clear();
                editor.IsExpanded = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (CardList.ItemContainerGenerator.ContainerFromItem(editor) is FrameworkElement container) container.BringIntoView();
                }), DispatcherPriority.Loaded);
            });
            panel.Children.Add(button);
            count++;
        }
        return count;
    }

    int PopulateChangedResults()
    {
        List<string> changes = CurrentDraftChanges();
        string[] packPaths = changes.Where(_appearancePackPaths.Contains).ToArray();
        if (packPaths.Length > 0)
        {
            var body = new StackPanel();
            var group = new Expander
            {
                Header = $"切换外观包 · {packPaths.Length} 项修改",
                Content = body,
                IsExpanded = _appearancePackExpanded,
            };
            group.SetResourceReference(StyleProperty, "SettingsSection");
            group.Expanded += (s, e) => _appearancePackExpanded = true;
            group.Collapsed += (s, e) => _appearancePackExpanded = false;
            AddRestoreButton(body, packPaths);
            // 批量字段只展示说明与恢复；原编辑行保留在外观页，避免一行跨多个分组重复借用。
            foreach (string path in packPaths)
            {
                StackPanel panel = AddResultPanel(ChangedSettingTitle(path), "", parent: body);
                AddRestoreButton(panel, new[] { path });
            }
            ExperienceResults.Children.Add(group);
        }
        var shown = new HashSet<CardFormRow>();
        var currentRows = new HashSet<CardFormRow>(SearchableRows().Select(t => t.Row));
        foreach (string path in changes)
        {
            if (_appearancePackPaths.Contains(path)) continue;
            _draftTargets.TryGetValue(path, out DraftTarget target);
            bool current = target?.Row is not null && currentRows.Contains(target.Row) && SettingsResultProjection.IsAvailable(target.Row);
            if (current)
            {
                if (!shown.Add(target.Row)) continue;
                string[] paths = changes.Where(p => !_appearancePackPaths.Contains(p)
                    && _draftTargets.TryGetValue(p, out var other) && other.Row == target.Row).ToArray();
                AddSettingResult(target, "", paths);
            }
            else
            {
                string title = target is not null ? ResultTitle(target) : ChangedSettingTitle(path);
                StackPanel panel = AddResultPanel(title, "");
                AddRestoreButton(panel, new[] { path });
            }
        }
        return ExperienceResults.Children.Count;
    }

    void AddSettingResult(DraftTarget target, string query, string[] paths)
    {
        StackPanel panel = AddResultPanel(ResultTitle(target), query, target.Row.Hint);
        _resultTargets[target.Row] = target;
        _resultProjection.Move(target.Row, panel);
        if (paths is not null) AddRestoreButton(panel, paths);
    }

    void AddRestoreButton(Panel panel, string[] paths)
    {
        var button = ResultButton("恢复到上次保存", () =>
        {
            RestoreDraftPaths(paths);
            RefreshExperienceResults();
        });
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.ToolTip = "只恢复这一项，其它修改保留；恢复后仍可撤销";
        panel.Children.Add(button);
    }

    StackPanel AddResultPanel(string title, string query, string hint = "", Panel parent = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(HighlightedResultText(title, query));
        if (!string.IsNullOrWhiteSpace(hint)) panel.Children.Add(HighlightedResultText(hint, query));
        var border = new Border
        {
            Child = panel,
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 0, 12),
            BorderThickness = new Thickness(1),
        };
        border.SetResourceReference(Border.BackgroundProperty, "CardBg");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderSoft");
        border.SetResourceReference(Border.CornerRadiusProperty, "SettingsCardRadius");
        (parent ?? ExperienceResults).Children.Add(border);
        return panel;
    }

    static TextBlock ResultText(string text, string resource)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, resource);
        return block;
    }

    static TextBlock HighlightedResultText(string text, string query)
    {
        var block = ResultText("", "TextSecondary");
        block.Margin = new Thickness(0, 0, 0, 10);
        // 多词可分散命中标题和说明；每词单独标记，最终是否命中由完整候选判断。
        var positions = new HashSet<int>();
        foreach (string word in query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            positions.UnionWith(SettingsSearch.MatchPositions(text, word));
        for (int start = 0; start < text.Length;)
        {
            bool matched = positions.Contains(start);
            int end = start + 1;
            while (end < text.Length && positions.Contains(end) == matched) end++;
            var run = new Run(text[start..end]);
            if (matched)
            {
                run.SetResourceReference(TextElement.BackgroundProperty, "BadgeBg");
                run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                run.FontWeight = FontWeights.Bold;
            }
            block.Inlines.Add(run);
            start = end;
        }
        return block;
    }

    string ResultTitle(DraftTarget target)
    {
        string page = (Tabs.Items[target.Page] as TabItem)?.Header?.ToString() ?? "设置";
        string card = _working.Cards.FirstOrDefault(c => c.Id == target.CardId)?.Name;
        return $"{page} › {card ?? target.SectionTitle} › {target.Title}";
    }

    string ChangedSettingTitle(string path)
    {
        if (path == "Cards") return "内容 › 卡片列表与顺序";
        string field = path.Split('.')[^1];
        string label = field switch
        {
            "Name" => "名称",
            "Resident" => "常驻",
            "Hotkey" => "呼出热键",
            "Spacing" => "与上方卡片间距",
            "Content" => "内容",
            "Kind" => "类型",
            "Extras" => "卡片专有设置",
            "ToggleOverlay" => "显示或隐藏叠层",
            "OpenSettings" => "打开设置",
            "ToggleLock" => "锁定切换",
            "CardActions" => "卡片动作热键",
            "FontSize" => "字号",
            "FontFamily" => "字体",
            "ReduceMotion" => "减少动效",
            "ThemeId" => "主题",
            "AppearanceId" => "外观包",
            "ThemeName" => "主题名称",
            "BackgroundOpacity" => "背景透明度",
            "Danger" => "危险色",
            "Success" => "成功色",
            "Warning" => "警告色",
            "Muted" => "次要文字颜色",
            "Border" => "边框颜色",
            "Panel" => "面板颜色",
            "Scrollbar" => "滚动条颜色",
            "ScrollbarHot" => "滚动条悬停颜色",
            "Progress" => "进度颜色",
            "MonoFont" => "等宽字体",
            "Bold" => "加粗",
            "IconScale" => "图标比例",
            "LineHeight" => "行高",
            "TextAlign" => "文字对齐",
            "Padding" => "内边距",
            "CornerRadius" => "圆角半径",
            "Shadow" => "阴影",
            "ProgressShape" => "进度条形状",
            "RingShape" => "圆环形状",
            "TextOutline" => "文字描边",
            "OutlineColor" => "文字描边颜色",
            "OutlineThickness" => "文字描边粗细",
            "MaxWidth" => "面板最大宽度",
            "MaxHeight" => "面板最大高度",
            "EntryMaxHeight" => "单条记录最大高度",
            "MaxEntries" => "记录数量上限",
            "MonoReadouts" => "等宽读数",
            "Decoration" => "装饰纹样",
            "DecorationDensity" => "纹样密度",
            "ContourLevels" => "等高线级数",
            "ContourEvening" => "等高线疏密均衡",
            "ContourRelief" => "等高线起伏",
            "ContourSmooth" => "等高线平滑",
            "ContourMinLoopArea" => "最小闭环面积",
            "MotionProfile" => "动效档位",
            "TextEffect" => "文字动效",
            "TextParticleSize" => "粒子大小",
            "TextParticleCount" => "粒子数量",
            "TextParticleSpeed" => "聚字速度",
            "TextParticleNearest" => "就近配对",
            "TextParticleGeometry" => "几何采样",
            "LoopEffect" => "循环效果",
            "LoopMotion" => "循环动效",
            "LoopDurationMs" => "循环时长",
            "LoopAmplitude" => "循环幅度",
            "LoopPulseThickness" => "脉冲粗细",
            "LoopScanlineThickness" => "扫描线粗细",
            "ContourSpeed" => "等高线变化速度",
            "Foreground" => "文字颜色",
            "Background" => "背景颜色",
            "Accent" => "强调色",
            "SettingsTheme" => "设置页明暗模式",
            "SettingsAppearanceId" => "设置页外观",
            "SettingsPreviewBg" => "预览底色",
            "X" => "横向位置",
            "Y" => "纵向位置",
            "Monitor" => "显示器",
            "Locked" => "位置锁定",
            _ => "设置修改",
        };
        if (path.StartsWith("Cards.@", StringComparison.Ordinal))
        {
            string id = path[7..].Split('.')[0];
            string name = _working.Cards.FirstOrDefault(c => c.Id == id)?.Name ?? "卡片";
            return $"内容 › {name} › {(label == "设置修改" ? "卡片专有设置" : label)}";
        }
        string page = path.StartsWith("Style.", StringComparison.Ordinal) || path.StartsWith("Cli.", StringComparison.Ordinal)
            || path is "Overlay.CornerRadius" or "Overlay.Shadow" ? "外观"
            : path.StartsWith("Hotkeys.", StringComparison.Ordinal) ? "热键"
            : path.StartsWith("Behavior.", StringComparison.Ordinal) || path.StartsWith("Overlay.", StringComparison.Ordinal) ? "行为" : "数据源";
        return $"{page} › {label}";
    }
}
