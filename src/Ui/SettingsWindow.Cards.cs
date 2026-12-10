using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「内容」页：卡片列表的重建 / 搜索过滤 / 增删 / 移动 / 展开，
/// 以及每张卡片自己的「呼出热键」录制与占位符插入。
///
/// 卡片内部的具体设置项由 <see cref="CardEditor"/> 提供，这里只负责列表编排；
/// 模块自己声明的通用热键面板在 <c>SettingsWindow.Hotkeys.cs</c>。
/// </summary>
public partial class SettingsWindow
{
    readonly List<CardEditor> _editors = new();
    readonly Dictionary<string, bool> _expanded = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>上次推给卡片编辑器的设置页配色签名；没变就不重建区块（P9）。</summary>
    string _editorThemeSignature = "";

    /// <summary>已读取的布局快照（layouts.json）；窗口生命周期内缓存，保存 / 删除后写回文件。</summary>
    readonly List<CardLayoutPreset> _layouts = new();
    /// <summary>布局下拉填充期间屏蔽 SelectionChanged，避免刷新时反复算按钮状态。</summary>
    bool _layoutComboUpdating;
    CardEditor _dragEditor;
    Point _dragStart;
    CardDragAdorner _dragAdorner;
    AdornerLayer _dragAdornerLayer;

    /// <summary>
    /// J1-4：设置页「显示一次」的宿主回调：参数是卡片 Id，返回 null 表示已呼出，
    /// 否则是给状态行看的原因。由 OverlayController 创建窗口时接上，不经过设置副本。
    /// </summary>
    internal Func<string, string> SummonCardHandler { get; set; }

    // ==================== 卡片列表 ====================

    /// <summary>
    /// 卡片列表的唯一刷新入口：按 Id 复用已有编辑器，只有新卡 / 配置树被整体替换的卡才新建。
    /// 排序、搜索过滤、增删都走这里，不再把全部编辑器连同插件设置区块整表重建（P1-01 / P1-04）。
    /// </summary>
    void RebuildCardList()
    {
        RestoreResultControls();
        QueueResultRefresh();
        long perfEditors = SettingsPerf.Begin(SettingsPerf.Stages.Editors);
        int previousCount = _editors.Count;
        var previousEditors = new HashSet<CardEditor>(_editors);

        // P9：卡片编辑器看到的是「设置页外观」的副本，不是卡片本体的 Style（见 BuildEditorSettings）。
        // 只在确实要新建编辑器时才做这份深拷贝：拖拽排序 / 过滤不再顺带克隆一遍设置树。
        Settings editorSettings = null;

        List<CardEditor> merged = MergeCardEditors(new List<CardEditor>(_editors), _working.Cards, config =>
        {
            editorSettings ??= BuildEditorSettings();
            var editor = new CardEditor(config, CardRegistry.Get(config.Kind), editorSettings, IsCardExpanded(config));
            HookCardEditor(editor);
            return editor;
        }, out int reused);

        _editors.Clear();
        _editors.AddRange(merged);

        // 复用的编辑器在外部改过配置时（应用布局 / 上移下移补间距）要让绑定重新读取：
        // 旧实现靠整表重建顺带刷新，现在只在复用的编辑器上补一次通知。
        foreach (CardEditor editor in _editors)
        {
            if (previousEditors.Contains(editor)) editor.RefreshFromConfig();
        }

        for (int i = 0; i < _editors.Count; i++)
            _editors[i].SpacingEnabled = i > 0;

        int created = _editors.Count - reused;
        int removed = previousCount - reused;
        Log.Info($"卡片列表已刷新：复用 {reused} 个编辑器、新建 {created} 个、移除 {removed} 个；"
                 + $"当前已实化设置区块 {_editors.Count(e => e.SectionCreated)} 个（折叠卡片不创建，展开时才创建）");

        ApplyCardFilter();
        SettingsPerf.End(SettingsPerf.Stages.Editors, perfEditors);
    }

    bool IsCardExpanded(CardSettings config) =>
        _expanded.TryGetValue(config.Id, out bool expanded) ? expanded : true;

    /// <summary>新建编辑器时挂上展开状态与判脏监听；复用旧编辑器不重复订阅。</summary>
    void HookCardEditor(CardEditor editor)
    {
        string id = editor.Config.Id;
        editor.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == "IsExpanded")
            {
                _expanded[id] = editor.IsExpanded;
                AnimateCardBody(editor);
            }
            else MarkDirty();
        };
    }

    /// <summary>
    /// 按 Id 合并编辑器：只有同一个 <see cref="CardSettings"/> 实例 + 同一个模块种类才复用。
    /// 保存 / Reload 后 <c>_working</c> 是全新克隆树，此时必须新建编辑器——插件区块持有原配置实例，
    /// 复用会让它继续往旧树写（AGENTS §6.2）。
    /// </summary>
    static List<CardEditor> MergeCardEditors(List<CardEditor> previous, IReadOnlyList<CardSettings> cards,
        Func<CardSettings, CardEditor> create, out int reused)
    {
        var byId = new Dictionary<string, CardEditor>(previous.Count, StringComparer.OrdinalIgnoreCase);
        foreach (CardEditor editor in previous) byId[editor.Config.Id] = editor;

        var merged = new List<CardEditor>(cards.Count);
        reused = 0;
        foreach (CardSettings config in cards)
        {
            if (byId.TryGetValue(config.Id, out CardEditor existing)
                && ReferenceEquals(existing.Config, config)
                && string.Equals(existing.Module?.Kind, config.Kind, StringComparison.OrdinalIgnoreCase))
            {
                merged.Add(existing);
                reused++;
                continue;
            }

            merged.Add(create(config));
        }

        return merged;
    }

    void ApplyCardFilter()
    {
        string keyword = (SearchBox.Text ?? "").Trim();

        // 每次都换一个新 List：ItemsControl 不对 List<T> 的增删做通知，
        // 复用同一个实例会导致增删 / 移动后界面不刷新。
        List<CardEditor> filtered;
        if (keyword.Length == 0)
        {
            filtered = new List<CardEditor>(_editors);
        }
        else
        {
            filtered = _editors.Where(e =>
                e.DisplayName.IndexOf(keyword, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                e.KindLabel.IndexOf(keyword, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
        }

        CardList.ItemsSource = filtered;
        EmptyHint.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyHint.Text = keyword.Length == 0
            ? "还没有卡片，点左上角「添加卡片」新建一张"
            : $"没有匹配「{keyword}」的卡片";
    }

    void SearchBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_working is not null) ApplyCardFilter();
    }

    void AddCardClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        HudMenuStyle.Apply(menu, _settingsDark);

        foreach (ICardModule module in CardRegistry.Modules)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new TextBlock
            {
                Text = module.Icon,
                FontFamily = (FontFamily)FindResource("LucideFont"),
                FontSize = 15,
                Foreground = (Brush)FindResource("Accent"),
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(new TextBlock
            {
                Text = module.DisplayName,
                Margin = new Thickness(9, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var item = new MenuItem { Header = header, Tag = module };
            if (module.IsInteractive && CardModel.CountInteractive(_working.Cards) > 0)
            {
                item.IsEnabled = false;
                item.ToolTip = "只能有一张交互卡片（键盘独占）";
            }
            item.Click += (s, a) => AddCard((ICardModule)((MenuItem)s).Tag);
            menu.Items.Add(item);
        }

        menu.PlacementTarget = AddCardButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    void AddCard(ICardModule module)
    {
        if (module is null) return;

        if (module.IsInteractive && CardModel.CountInteractive(_working.Cards) > 0)
        {
            StatusText.Text = "只能有一张交互卡片（键盘独占）：先删掉现有的命令行卡。";
            return;
        }

        CardSettings card = CardModel.Create(module, _working.Cards);
        if (card is null) return;

        _working.Cards.Add(card);
        Tabs.SelectedIndex = 0;
        _expanded[card.Id] = true;
        MarkDirty();

        SearchBox.Text = "";
        RebuildCardList();
        StatusText.Text = $"已添加卡片「{card.Name}」，保存并应用后生效";

        Dispatcher.BeginInvoke(new Action(() =>
        {
            // 滚动只是让新卡片进入视野：列表可能已重排 / 卸载，失败不影响添加结果，
            // 用 SafeRelease 留 Debug 记录即可（X-9）。
            SafeRelease.Run(() => CardScroll.ScrollToEnd(), "卡片列表滚动到底");
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    void DeleteCardClick(object sender, RoutedEventArgs e)
    {
        CardEditor editor = (sender as FrameworkElement)?.Tag as CardEditor;
        if (editor is null) return;

        if (_working.Cards.Count <= 1)
        {
            StatusText.Text = "至少保留一张卡片";
            return;
        }

        // 原系统弹窗是 OKCancel：保持“确定 / 取消”的按钮语义与结果判断，不改成 Yes/No。
        // 设置窗内的弹窗跟随设置窗当前明暗，和外观包。
        HudDialogResult answer = HudDialog.Show(this,
            "镜潭一览", "删除卡片「" + editor.DisplayName + "」？\n保存并应用后生效。",
            HudDialogButtons.OkCancel, HudDialogIcon.Question, SettingsEditorTheme.Create(),
            dark: _settingsDark, showIcon: true);
        if (answer != HudDialogResult.Ok) return;

        _working.Cards.Remove(editor.Config);
        _expanded.Remove(editor.Config.Id);
        MarkDirty();
        RebuildCardList();
        StatusText.Text = $"已删除卡片「{editor.DisplayName}」，保存并应用后生效";
    }

    void MoveCardClick(object sender, RoutedEventArgs e)
    {
        CardEditor editor = (sender as FrameworkElement)?.Tag as CardEditor;
        if (editor is null) return;

        int index = _working.Cards.IndexOf(editor.Config);

        var menu = new ContextMenu();
        HudMenuStyle.Apply(menu, _settingsDark);
        var up = new MenuItem { Header = "上移", IsEnabled = index > 0 };
        up.Click += (s, a) => MoveCard(editor, -1);
        var down = new MenuItem { Header = "下移", IsEnabled = index >= 0 && index < _working.Cards.Count - 1 };
        down.Click += (s, a) => MoveCard(editor, 1);
        menu.Items.Add(up);
        menu.Items.Add(down);

        menu.PlacementTarget = sender as UIElement;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    void MoveCard(CardEditor editor, int delta)
    {
        int index = _working.Cards.IndexOf(editor.Config);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= _working.Cards.Count) return;

        _working.Cards.RemoveAt(index);
        _working.Cards.Insert(target, editor.Config);

        // 移到非首位时给一个可见的最小间距，避免和上一张卡片贴在一起。
        if (target > 0 && editor.Config.Spacing < 1)
            editor.Config.Spacing = 12;

        RebuildCardList();
        MarkDirty();
        StatusText.Text = $"卡片「{editor.DisplayName}」已移动到第 {(target + 1)} 位";
    }

    /// <summary>复制一张卡片：Extras 也一起复制，新 Id / 名称追加“副本”。</summary>
    void DuplicateCardClick(object sender, RoutedEventArgs e)
    {
        CardEditor editor = (sender as FrameworkElement)?.Tag as CardEditor;
        if (editor is null) return;

        if (editor.Module is not null && editor.Module.IsInteractive)
        {
            StatusText.Text = "交互卡（命令行 / AI 面板）只能有一张，不能复制。";
            return;
        }

        CardSettings copy;
        try
        {
            copy = Json.Deserialize<CardSettings>(Json.Serialize(editor.Config));
        }
        catch (Exception ex)
        {
            Log.Warn($"复制卡片失败: {ex.Message}");
            StatusText.Text = $"复制卡片失败：{ex.Message}";
            return;
        }

        if (copy is null)
        {
            StatusText.Text = "复制卡片失败：配置为空";
            return;
        }

        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = string.IsNullOrWhiteSpace(copy.Name)
            ? ($"{editor.DisplayName} 副本")
            : $"{copy.Name} 副本";

        int index = _working.Cards.IndexOf(editor.Config);
        _working.Cards.Insert(index < 0 ? _working.Cards.Count : index + 1, copy);
        CardModel.Normalize(_working);
        _expanded[copy.Id] = true;
        RebuildCardList();
        MarkDirty();
        StatusText.Text = $"已复制卡片「{editor.DisplayName}」，保存后生效";
    }

    // ==================== 拖动排序 ====================

    readonly Dictionary<string, TranslateTransform> _dragShifts = new();
    FrameworkElement _dragSourceContainer;
    double _dragStride;
    int _dragInsertIndex = -1;

    /// <summary>只有左侧六点抓手能启动拖拽；标题栏其它区域仍然点击展开 / 折叠。</summary>
    void CardDragHandleDown(object sender, MouseButtonEventArgs e)
    {
        var element = sender as FrameworkElement;
        _dragEditor = element is null ? null : element.Tag as CardEditor;
        _dragStart = e.GetPosition(this);
        _dragInsertIndex = -1;

        // 捕获鼠标，否则指针离开小抓手后 PreviewMouseMove 不再进来，拖不起来。
        if (element is not null) element.CaptureMouse();
        e.Handled = true;
    }

    void CardDragHandleMove(object sender, MouseEventArgs e)
    {
        if (_dragEditor is null || e.LeftButton != MouseButtonState.Pressed) return;

        Point now = e.GetPosition(this);
        if (Math.Abs(now.X - _dragStart.X) < 4 && Math.Abs(now.Y - _dragStart.Y) < 4) return;

        var element = sender as FrameworkElement;
        if (element is not null && element.IsMouseCaptured) element.ReleaseMouseCapture();

        var card = CardList.ItemContainerGenerator.ContainerFromItem(_dragEditor) as FrameworkElement;
        FrameworkElement header = FindCardHeader(card);
        if (card is not null && header is not null)
        {
            // 跟随层只取标题栏快照：视觉上就是一张折叠卡，不再把展开的设置项拖来拖去。
            ImageSource ghost = CardDragAdorner.Capture(header);
            double headerHeight = Math.Max(30, header.ActualHeight);
            _dragSourceContainer = card;
            _dragStride = headerHeight + 10;

            _dragAdornerLayer = AdornerLayer.GetAdornerLayer(CardList);
            Point listPoint = e.GetPosition(CardList);
            if (_dragAdornerLayer is not null && ghost is not null)
            {
                // T-17：拖动层的颜色/圆角走当前工作设置里的主题令牌，不再用浮层内的硬编码颜色。
                // _working 在列表重建时就已就位；万一为空则交给 ThemeResolver 的默认派生。
                double cornerRadius = _working?.Overlay is null ? 8 : _working.Overlay.CornerRadius;
                _dragAdorner = new CardDragAdorner(CardList, ghost, Math.Max(96, card.ActualWidth), headerHeight,
                                                   _working?.Style, cornerRadius);
                _dragAdorner.SetPosition(new Point(listPoint.X + 14, listPoint.Y + 14));
                _dragAdornerLayer.Add(_dragAdorner);
                CardList.GiveFeedback += OnCardDragGiveFeedback;
            }

            // 源卡片收成标题栏高度：列表腾出紧凑的空位，下面的卡片平滑上移。
            card.ClipToBounds = true;
            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(110))
            {
                FillBehavior = FillBehavior.HoldEnd
            };
            card.BeginAnimation(UIElement.OpacityProperty, fade);
            var shrink = new DoubleAnimation(card.ActualHeight, headerHeight, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            };
            card.BeginAnimation(FrameworkElement.HeightProperty, shrink);

            _dragInsertIndex = _working.Cards.IndexOf(_dragEditor.Config);
        }

        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, _dragEditor, DragDropEffects.Move);
        }
        finally
        {
            EndDragVisual();
        }
    }

    void OnCardDragGiveFeedback(object sender, GiveFeedbackEventArgs e)
    {
        if (_dragAdorner is null) return;
        Point point = Mouse.GetPosition(CardList);
        _dragAdorner.SetPosition(new Point(point.X + 14, point.Y + 14));
        _dragAdorner.InvalidateVisual();
        e.UseDefaultCursors = true;
    }

    void CardDragHandleUp(object sender, MouseButtonEventArgs e)
    {
        var element = sender as FrameworkElement;
        if (element is not null && element.IsMouseCaptured) element.ReleaseMouseCapture();
        if (_dragAdorner is null) _dragEditor = null;
    }

    void CardListDragOver(object sender, DragEventArgs e)
    {
        if (_dragEditor is null) return;
        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        int insert = ComputeInsertIndex(e.GetPosition(CardList));
        if (insert == _dragInsertIndex) return;

        _dragInsertIndex = insert;
        UpdateCardShifts(insert);
    }

    void CardListDragLeave(object sender, DragEventArgs e)
    {
        if (_dragEditor is null) return;

        // 子控件之间移动也会冒泡 DragLeave；只有真正离开列表范围才收回让位动画。
        Point point = e.GetPosition(CardList);
        if (point.X < 0 || point.Y < 0 || point.X > CardList.ActualWidth || point.Y > CardList.ActualHeight)
        {
            ResetCardShifts(true);
            // 复位后必须让下一次 DragOver 重新计算；否则同一下标会跳过 UpdateCardShifts。
            _dragInsertIndex = -1;
        }
    }

    void CardListDrop(object sender, DragEventArgs e)
    {
        CardEditor drag = _dragEditor;
        if (drag is null) return;

        e.Handled = true;
        int insert = _dragInsertIndex;

        int from = _working.Cards.IndexOf(drag.Config);
        if (from < 0)
        {
            EndDragVisual();
            return;
        }

        int to = insert;
        if (to < 0)
        {
            CardEditor target = FindCardEditor(e.OriginalSource as DependencyObject);
            to = target is null ? _working.Cards.Count : _working.Cards.IndexOf(target.Config);
        }

        // 放到自己身上 / 原位置后一位都不需要移动。
        if (to == from || to == from + 1)
        {
            EndDragVisual();
            return;
        }

        _working.Cards.RemoveAt(from);
        if (to > from) to--;
        if (to < 0) to = 0;
        if (to > _working.Cards.Count) to = _working.Cards.Count;
        _working.Cards.Insert(to, drag.Config);

        // 先按新顺序重建，再撤跟随层 / 还原源卡片：避免旧容器先展开再跳位。
        RebuildCardList();
        EndDragVisual();
        MarkDirty();
        StatusText.Text = $"卡片「{drag.DisplayName}」已移动到第 {(to + 1)} 位";
    }

    /// <summary>按指针在未平移布局中的位置算插入下标；被拖卡自己跳过。</summary>
    int ComputeInsertIndex(Point point)
    {
        int from = _dragEditor is null ? -1 : _working.Cards.IndexOf(_dragEditor.Config);
        if (from < 0) return -1;

        int last = -1;
        foreach (CardEditor editor in DisplayedEditors())
        {
            int dataIndex = _working.Cards.IndexOf(editor.Config);
            if (dataIndex < 0) continue;
            last = Math.Max(last, dataIndex);

            if (ReferenceEquals(editor, _dragEditor)) continue;

            var container = CardList.ItemContainerGenerator.ContainerFromItem(editor) as FrameworkElement;
            if (container is null) continue;

            double shift = _dragShifts.TryGetValue(editor.Config.Id, out var transform) ? transform.Y : 0;
            Point middle = container.TranslatePoint(new Point(0, container.ActualHeight / 2), CardList);
            if (point.Y < middle.Y - shift) return dataIndex;
        }

        // 过滤状态下列表最后一张不一定是数据末尾；插到它后面即可，不能直接落到整表末尾。
        return last >= 0 ? Math.Min(_working.Cards.Count, last + 1) : from;
    }

    /// <summary>目标下标变化时，把夹在源 / 目标之间的可见卡片平移一个"折叠卡 + 间距"的槽位。</summary>
    void UpdateCardShifts(int insert)
    {
        int from = _dragEditor is null ? -1 : _working.Cards.IndexOf(_dragEditor.Config);
        if (from < 0) return;

        foreach (CardEditor editor in DisplayedEditors())
        {
            if (ReferenceEquals(editor, _dragEditor)) continue;

            int dataIndex = _working.Cards.IndexOf(editor.Config);
            if (dataIndex < 0) continue;

            double target = 0;
            if (insert > from && dataIndex > from && dataIndex < insert) target = -_dragStride;
            else if (insert < from && dataIndex >= insert && dataIndex < from) target = _dragStride;
            AnimateCardShift(editor, target);
        }
    }

    void AnimateCardShift(CardEditor editor, double target)
    {
        var container = CardList.ItemContainerGenerator.ContainerFromItem(editor) as FrameworkElement;
        if (container is null) return;

        string key = editor.Config.Id;
        if (!_dragShifts.TryGetValue(key, out var transform))
        {
            transform = new TranslateTransform();
            container.RenderTransform = transform;
            _dragShifts[key] = transform;
        }

        double current = transform.Y;
        if (CardMotion.Enabled && CardMotion.LayoutDurationMs > 0)
        {
            var animation = new DoubleAnimation(current, target,
                TimeSpan.FromMilliseconds(CardMotion.LayoutDurationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            transform.BeginAnimation(TranslateTransform.YProperty, animation);
        }
        else
        {
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = target;
        }
    }

    List<CardEditor> DisplayedEditors() =>
        CardList.ItemsSource is IEnumerable<CardEditor> source ? source.ToList() : new List<CardEditor>(_editors);

    void ResetCardShifts(bool animate)
    {
        foreach (KeyValuePair<string, TranslateTransform> pair in _dragShifts)
        {
            TranslateTransform transform = pair.Value;
            if (animate && CardMotion.Enabled && CardMotion.LayoutDurationMs > 0)
            {
                var animation = new DoubleAnimation(transform.Y, 0,
                    TimeSpan.FromMilliseconds(CardMotion.LayoutDurationMs))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                transform.BeginAnimation(TranslateTransform.YProperty, animation);
            }
            else
            {
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = 0;
            }
        }

        if (!animate) _dragShifts.Clear();
    }

    /// <summary>结束 / 取消拖动时统一收尾：撤跟随层、还原源卡片、复位让位平移。</summary>
    void EndDragVisual()
    {
        CardList.GiveFeedback -= OnCardDragGiveFeedback;

        if (_dragAdornerLayer is not null && _dragAdorner is not null)
            _dragAdornerLayer.Remove(_dragAdorner);
        _dragAdorner = null;
        _dragAdornerLayer = null;

        ResetCardShifts(false);

        if (_dragSourceContainer is not null)
        {
            _dragSourceContainer.BeginAnimation(UIElement.OpacityProperty, null);
            _dragSourceContainer.Opacity = 1;
            _dragSourceContainer.BeginAnimation(FrameworkElement.HeightProperty, null);
            _dragSourceContainer.ClearValue(FrameworkElement.HeightProperty);
            _dragSourceContainer.ClipToBounds = false;
            _dragSourceContainer = null;
        }

        _dragShifts.Clear();
        _dragStride = 0;
        _dragInsertIndex = -1;
        _dragEditor = null;
    }

    /// <summary>P1-02：卡片设置体折叠与设置分组同一套节奏——布局一次 + 120ms 登场淡入，不再做高度动画。</summary>
    void AnimateCardBody(CardEditor editor)
    {
        var container = CardList.ItemContainerGenerator.ContainerFromItem(editor) as FrameworkElement;
        if (container is null) return;
        FrameworkElement body = FindCardBody(container);
        if (body is not null) SettingsMotion.AnimateBody(body, editor.IsExpanded);
    }

    static FrameworkElement FindCardBody(FrameworkElement container)
    {
        if (container is null) return null;
        int count = VisualTreeHelper.GetChildrenCount(container);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(container, i) as FrameworkElement;
            if (child is null) continue;
            if (string.Equals(child.Name, "CardBodyPanel", StringComparison.Ordinal)) return child;
            FrameworkElement nested = FindCardBody(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    static FrameworkElement FindCardHeader(FrameworkElement container)
    {
        if (container is null) return null;

        int count = VisualTreeHelper.GetChildrenCount(container);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(container, i) as FrameworkElement;
            if (child is null) continue;
            if (string.Equals(child.Name, "CardHeader", StringComparison.Ordinal)) return child;
            if (string.Equals(child.Tag as string, "CardHeader", StringComparison.Ordinal)) return child;
            FrameworkElement nested = FindCardHeader(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    static CardEditor FindCardEditor(DependencyObject source)
    {
        while (source is not null)
        {
            var element = source as FrameworkElement;
            if (element is not null && element.DataContext is CardEditor)
                return (CardEditor)element.DataContext;

            source = VisualTreeHelper.GetParent(source);
        }
        return null;
    }

    void ToggleCardClick(object sender, RoutedEventArgs e)
    {
        CardEditor editor = (sender as FrameworkElement)?.Tag as CardEditor;
        if (editor is not null) editor.IsExpanded = !editor.IsExpanded;
    }

    void CardHeaderClick(object sender, MouseButtonEventArgs e)
    {
        CardEditor editor = (sender as FrameworkElement)?.DataContext as CardEditor;
        if (editor is not null) editor.IsExpanded = !editor.IsExpanded;
    }

    void CardHotkeyPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var box = sender as TextBox;
        CardEditor editor = box is null ? null : box.DataContext as CardEditor;
        if (editor is null) return;

        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            editor.Hotkey = "";
            return;
        }

        if (HotkeyManager.IsModifierKey(key)) return;

        editor.Hotkey = HotkeyManager.Format(key, Keyboard.Modifiers);
    }

    void InsertTokenClick(object sender, SelectionChangedEventArgs e)
    {
        var combo = sender as ComboBox;
        if (combo is null) return;

        var token = combo.SelectedItem as TokenInfo;
        if (token is null) return;

        var box = combo.Tag as TextBox;
        if (box is not null)
        {
            string insert = "{" + token.Name + "}";
            string text = box.Text ?? "";
            int caret = Math.Min(Math.Max(0, box.CaretIndex), text.Length);
            box.Text = text.Insert(caret, insert);
            box.CaretIndex = caret + insert.Length;
            box.Focus();
        }

        combo.SelectedIndex = -1;
    }

    // ==================== 布局快照（P10） ====================

    /// <summary>
    /// 窗口加载后读取 layouts.json。失败 / 从 .bak 恢复都只写状态行（可见）+ 日志，
    /// 不打断设置窗打开、也不影响 settings.json。
    /// </summary>
    void LoadCardLayouts()
    {
        _layouts.Clear();
        _layouts.AddRange(CardLayoutStore.Load(out string warning));
        RefreshLayoutCombo();
        if (!string.IsNullOrEmpty(warning)) StatusText.Text = warning;
    }

    CardLayoutPreset SelectedLayout
    {
        get
        {
            int index = LayoutCombo is null ? -1 : LayoutCombo.SelectedIndex;
            return index >= 0 && index < _layouts.Count ? _layouts[index] : null;
        }
    }

    /// <summary>把 _layouts 灌进下拉；selectName 指定要选中的布局（保存后定位到新的那份）。</summary>
    void RefreshLayoutCombo(string selectName = null)
    {
        if (LayoutCombo is null) return;

        _layoutComboUpdating = true;
        try
        {
            LayoutCombo.Items.Clear();
            foreach (CardLayoutPreset preset in _layouts) LayoutCombo.Items.Add(preset.Name);

            int index = 0;
            if (!string.IsNullOrEmpty(selectName))
            {
                for (int i = 0; i < _layouts.Count; i++)
                {
                    if (string.Equals(_layouts[i].Name, selectName, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
            }

            LayoutCombo.SelectedIndex = _layouts.Count == 0
                ? -1
                : Math.Max(0, Math.Min(index, _layouts.Count - 1));
        }
        finally
        {
            _layoutComboUpdating = false;
        }

        RefreshLayoutButtons();
    }

    void RefreshLayoutButtons()
    {
        bool has = _layouts.Count > 0;
        if (ApplyLayoutButton is not null) ApplyLayoutButton.IsEnabled = has;
        if (DeleteLayoutButton is not null) DeleteLayoutButton.IsEnabled = has;
    }

    void LayoutSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_layoutComboUpdating) return;
        RefreshLayoutButtons();
    }

    /// <summary>
    /// 保存当前布局：自动命名「布局 N」，同名不覆盖（避免确认弹窗），最多 12 份。
    /// 快照取自 <c>_working</c>，即用户当前看到的（含尚未保存到 settings.json 的编辑）。
    /// </summary>
    void SaveLayoutClick(object sender, RoutedEventArgs e)
    {
        if (_working is null)
        {
            StatusText.Text = "设置副本不可用，无法保存布局";
            return;
        }

        if (_layouts.Count >= CardLayoutStore.MaxLayouts)
        {
            StatusText.Text = $"最多保留 {CardLayoutStore.MaxLayouts} 个布局，请先删除一个";
            return;
        }

        CardLayoutPreset preset = CardLayoutStore.Capture(CardLayoutStore.NextName(_layouts), _working);
        if (preset.Cards.Count == 0)
        {
            StatusText.Text = "当前没有卡片，未保存布局";
            return;
        }

        _layouts.Add(preset);
        if (!CardLayoutStore.TrySave(_layouts, out string error))
        {
            _layouts.Remove(preset);
            StatusText.Text = $"保存布局失败：{error}";
            return;
        }

        RefreshLayoutCombo(preset.Name);
        StatusText.Text = $"已保存布局「{preset.Name}」（{preset.Cards.Count} 张卡片，只含顺序 / 常驻 / 热键 / 间距）";
    }

    /// <summary>
    /// 恢复选中布局：只重排现有卡片并写回常驻 / 热键 / 间距，不增删卡片、不碰内容与凭据。
    /// 结果仍需「保存并应用」才写进 settings.json。
    /// </summary>
    void ApplyLayoutClick(object sender, RoutedEventArgs e)
    {
        CardLayoutPreset preset = SelectedLayout;
        if (preset is null)
        {
            StatusText.Text = "请先选择一个布局";
            return;
        }

        if (_working is null)
        {
            StatusText.Text = "设置副本不可用，无法恢复布局";
            return;
        }

        bool applied = CardLayoutStore.Apply(preset, _working, out string message);
        if (applied)
        {
            // 布局改了顺序 / 常驻 / 热键 / 间距：重建列表并标脏，等用户点「保存并应用」。
            RebuildCardList();
            MarkDirty();
        }

        StatusText.Text = applied ? $"{message}，点“保存并应用”写入设置" : message;
    }

    void DeleteLayoutClick(object sender, RoutedEventArgs e)
    {
        CardLayoutPreset preset = SelectedLayout;
        if (preset is null)
        {
            StatusText.Text = "请先选择一个布局";
            return;
        }

        int index = _layouts.IndexOf(preset);
        if (index < 0) return;

        _layouts.RemoveAt(index);
        if (!CardLayoutStore.TrySave(_layouts, out string error))
        {
            // 写盘失败就把内存列表恢复原状，避免界面显示已删、文件里还在。
            _layouts.Insert(index, preset);
            StatusText.Text = $"删除布局失败：{error}";
            return;
        }

        RefreshLayoutCombo();
        StatusText.Text = $"已删除布局「{preset.Name}」";
    }

    // ==================== 设置页配色 → 卡片编辑器（P9） ====================

    /// <summary>
    /// 卡片编辑器用的设置副本：深拷贝 <c>_working</c> 后只替换 Style 与 Overlay.CornerRadius，
    /// 插件设置区块因此跟随设置页配色，不再把卡片本体的暖黑 / 白字带进浅色设置页。
    ///
    /// Cards 列表必须指回宿主当前树：插件通过 <c>settings.Cards</c> 落盘时不能写进副本（AGENTS §6.2），
    /// 其余分区（Cli / Data / Behavior / Hotkeys）保留副本，插件读到的都是当前值。
    /// </summary>
    Settings BuildEditorSettings()
    {
        StyleSettings style = SettingsEditorTheme.Create();
        double radius = SettingsEditorTheme.CornerRadius();

        if (_working is null) return new Settings { Style = style, Overlay = new OverlaySettings { CornerRadius = radius } };

        Settings editorSettings;
        if (TryClone(_working, out var clone, out var error) && clone is not null)
        {
            editorSettings = clone;
        }
        else
        {
            // 克隆失败时退回浅拷贝：至少颜色正确，且绝不能改 _working.Style（那是用户的卡片主题）。
            Log.Warn($"卡片编辑器设置副本克隆失败，改用浅拷贝: {error}");
            editorSettings = new Settings
            {
                SchemaVersion = _working.SchemaVersion,
                Overlay = new OverlaySettings { CornerRadius = radius },
                Cli = _working.Cli,
                Data = _working.Data,
                Behavior = _working.Behavior,
                Hotkeys = _working.Hotkeys,
                Cards = _working.Cards
            };
        }

        editorSettings.Style = style;
        editorSettings.Overlay ??= new OverlaySettings();
        editorSettings.Overlay.CornerRadius = radius;
        editorSettings.Cards = _working.Cards;
        return editorSettings;
    }

    /// <summary>
    /// 设置页明暗 / 外观包切换后刷新卡片编辑器配色：优先对实现 ICardFormControl 的区块重新
    /// ApplyStyle；区块不是样式感知控件（插件自绘）时只换新那一个区块，不再整表重建编辑器（P1-04）。
    /// LoadUi 期间的调用直接跳过——它自己会在末尾 RebuildCardList，避免重复重建。
    /// </summary>
    void RefreshEditorThemes()
    {
        if (_editors.Count == 0 || _suppress || _working is null) return;

        Settings editorSettings = BuildEditorSettings();
        double radius = editorSettings.Overlay.CornerRadius;

        // 只有编辑器配色真的变了才动控件：ThemePreviewBgChanged 等路径会频繁调
        // ApplySettingsAppearance，但 palette 没变，没必要重建区块（P9）。
        string signature = Json.Serialize(editorSettings.Style) + "|" + radius.ToString("0.##");
        if (string.Equals(signature, _editorThemeSignature, StringComparison.Ordinal)) return;
        _editorThemeSignature = signature;

        bool recreated = false;
        foreach (CardEditor editor in _editors)
        {
            if (editor.UpdateEditorStyle(editorSettings.Style, radius)) continue;

            editor.RecreateSettingsSection();
            recreated = true;
        }

        if (recreated) Log.Debug("卡片编辑器：插件自绘区块已按新配色重建（未整表重建）");
    }

    /// <summary>
    /// 「显示一次」：非常驻、又没有呼出热键的卡在叠层上没有任何入口，这里给一个立即呼出、
    /// 既不保存也不改配置的按钮。失败原因直接进状态行，控制器同时会记 Warn。
    /// </summary>
    void ShowCardOnceClick(object sender, RoutedEventArgs e)
    {
        var element = sender as FrameworkElement;
        CardEditor editor = element is null ? null : element.DataContext as CardEditor;
        if (editor is null) return;

        if (SummonCardHandler is null)
        {
            StatusText.Text = "当前无法直接呼出卡片：叠层控制器还没有就绪（详情见日志）";
            Log.Warn("设置页「显示一次」失败：SummonCardHandler 尚未接入");
            return;
        }

        string error = SummonCardHandler(editor.Config.Id);
        StatusText.Text = string.IsNullOrEmpty(error)
            ? $"已在叠层上显示卡片「{editor.DisplayName}」"
            : error;
    }
}
