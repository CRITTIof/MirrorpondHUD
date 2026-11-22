using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 设置页分区框架（2.51.1 阶段 2 M0）的纯逻辑 / STA 约束。
///
/// 三条断言对应设计 §5.1–§5.2 的硬要求：
/// · 目录顺序：行为页四个分区的 Id / 标题 / Order 与迁移前页面顺序一致，且注册表显式可见；
/// · 未创建不提交：没有展开过的分区不 Create / Reload / Commit / Validate（用户没打开过它）；
/// · 混排顺序：legacy 内容在前、模块分区按 Order 稳定排序接在其后，页级提交 / 校验只转发已创建分区。
/// WPF 元素有线程亲和性，与 <see cref="SettingsFormProfileTests"/> 一样在 STA 线程里跑。
/// </summary>
public sealed class SettingsSectionsTests
{
    static void RunSta(Action action)
    {
        ExceptionDispatchInfo error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    [Fact]
    public void CatalogRegistersBehaviorSectionsInVisualOrder()
    {
        SettingsPageDefinition page = SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId);
        Assert.NotNull(page);
        Assert.Equal("behavior", page.Id);
        Assert.Equal("行为", page.Title);
        Assert.Equal("\uE29A", page.IconGlyph);

        List<ISettingsSection> sections = page.Sections.Select(factory => factory(CreateContext())).ToList();
        Assert.Equal(
            new[] { "behavior.window", "behavior.startup", "behavior.diagnostics", "behavior.files" },
            sections.Select(section => section.Id).ToArray());
        Assert.Equal(new[] { "窗口", "启动", "诊断", "文件" }, sections.Select(section => section.Title).ToArray());
        Assert.Equal(new[] { 10, 20, 30, 40 }, sections.Select(section => section.Order).ToArray());

        // 显式注册：目录里每个页都必须能按 Id 查回自己，且没有重名页。
        Assert.Contains(page, SettingsSectionCatalog.Pages);
        Assert.Null(SettingsSectionCatalog.Find("not-a-page"));

        // 分区 Id 是转发锚点 / 设备刷新时的定位键，不允许随手改名。
        string[] ids = sections.Select(section => section.Id).ToArray();
        Assert.DoesNotContain(ids, id => string.IsNullOrWhiteSpace(id));
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void UncreatedSectionIsNotLoadedCommittedOrValidated() => RunSta(() =>
    {
        var section = new RecordingSection("behavior.fake", "假分区", 10) { ValidateResult = "不应被调用" };
        var host = new SettingsSectionHost(section, CreateContext(), expanded: false);
        var settings = new Settings();

        Assert.False(host.IsBodyCreated);
        host.Reload(settings);
        host.CommitPendingEdits();
        Assert.Null(host.Validate(settings));

        Assert.Equal(0, section.CreateCalls);
        Assert.Equal(0, section.ReloadCalls);
        Assert.Equal(0, section.CommitCalls);
        Assert.Equal(0, section.ValidateCalls);

        // 首次展开才实化；之后 Reload / Commit / Validate 正常转发。
        host.IsExpanded = true;
        Assert.True(host.IsBodyCreated);
        Assert.Equal(1, section.CreateCalls);

        host.Reload(settings);
        host.CommitPendingEdits();
        Assert.Equal("不应被调用", host.Validate(settings));
        Assert.Equal(1, section.ReloadCalls);
        Assert.Equal(1, section.CommitCalls);
        Assert.Equal(1, section.ValidateCalls);
        Assert.Same(settings, section.LastReloadSettings);
    });

    [Fact]
    public void PageHostKeepsLegacyFirstThenOrdersSections() => RunSta(() =>
    {
        var legacy = new StackPanel();
        legacy.Children.Add(new TextBlock { Text = "legacy" });

        var definition = new SettingsPageDefinition(
            "mixed", "混排", "",
            _ => new RecordingSection("late", "后", 20),
            _ => new RecordingSection("early", "前", 10));

        var page = new SettingsPageHost(definition, CreateContext(), legacy);

        Assert.Same(legacy, page.Panel.Children[0]);
        Assert.Equal(new[] { "early", "late" }, page.Sections.Select(host => host.Section.Id).ToArray());
        Assert.Equal(3, page.Panel.Children.Count);
        Assert.Equal("early", ((FrameworkElement)page.Panel.Children[1]).Tag);
        Assert.Equal("late", ((FrameworkElement)page.Panel.Children[2]).Tag);
    });

    [Fact]
    public void PageHostForwardsReloadCommitAndValidate() => RunSta(() =>
    {
        var first = new RecordingSection("first", "一", 10);
        var second = new RecordingSection("second", "二", 20) { ValidateResult = "第二分区有坏值" };
        var definition = new SettingsPageDefinition(
            "page", "页", "",
            _ => first,
            _ => second);

        var page = new SettingsPageHost(definition, CreateContext(), legacyContent: null);
        var settings = new Settings();

        page.Reload(settings);
        page.CommitPendingEdits();
        Assert.Equal("第二分区有坏值", page.Validate(settings));

        Assert.Equal(1, first.ReloadCalls);
        Assert.Equal(1, second.ReloadCalls);
        Assert.Equal(1, first.CommitCalls);
        Assert.Equal(1, second.CommitCalls);
        Assert.Equal(1, first.ValidateCalls);
        Assert.Equal(1, second.ValidateCalls);
        Assert.Same(settings, first.LastReloadSettings);
        Assert.Same(settings, second.LastReloadSettings);
    });

    [Fact]
    public void BehaviorSectionsWriteBackAndReloadFourPanels() => RunSta(() =>
    {
        var settings = new Settings();
        int changed = 0;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId),
            CreateContext(settings, () => changed++));

        List<ComboBox> combos = FindAll<ComboBox>(page).ToList();
        Assert.Equal(3, combos.Count);
        ComboBox display = combos.Single(combo => combo.Items.Count == 2);
        ComboBox logLevel = combos.Single(combo => combo.Items.Count == 4);
        ComboBox monitor = combos.Single(combo => !ReferenceEquals(combo, display) && !ReferenceEquals(combo, logLevel));

        // 显示模式 / 日志等级 / 显示器：改下拉就直接写回工作副本。
        display.SelectedIndex = 1;
        Assert.True(settings.Overlay.Topmost);
        logLevel.SelectedIndex = 3;
        Assert.Equal("Error", settings.Behavior.LogLevel);
        monitor.SelectedIndex = monitor.Items.Count - 1;
        Assert.Equal(monitor.SelectedIndex, settings.Overlay.Monitor);

        // 启动：三个开关 + 托盘关闭时「启动后最小化」禁用。
        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        Assert.Equal(3, toggles.Count);
        CardToggle autoStart = toggles.Single(toggle => toggle.Text == "开机自动启动");
        CardToggle startMin = toggles.Single(toggle => toggle.Text == "启动后最小化到托盘");
        CardToggle tray = toggles.Single(toggle => toggle.Text == "显示托盘图标");

        tray.IsChecked = true;
        Assert.True(settings.Behavior.TrayEnabled);
        Assert.True(startMin.IsEnabled);
        autoStart.IsChecked = true;
        Assert.True(settings.Behavior.AutoStart);
        startMin.IsChecked = true;
        Assert.True(settings.Behavior.StartMinimized);
        tray.IsChecked = false;
        Assert.False(settings.Behavior.TrayEnabled);
        Assert.False(startMin.IsEnabled);

        // X / Y 是延迟提交；固定宽度滑块直接写回并同步数字框。
        List<TextBox> boxes = FindAll<TextBox>(page).ToList();
        List<TextBox> anchorBoxes = boxes.Where(box => Math.Abs(box.Width - 70) < 0.1).ToList();
        Assert.Equal(2, anchorBoxes.Count);
        anchorBoxes[0].Text = "123.5";
        anchorBoxes[1].Text = "45";
        Slider slider = Assert.Single(FindAll<Slider>(page));
        slider.Value = 512;
        TextBox widthBox = boxes.Single(box => Math.Abs(box.Width - 58) < 0.1);
        Assert.Equal("512", widthBox.Text);
        Assert.Equal(512, slider.Value);

        page.CommitPendingEdits();
        Assert.Equal(123.5, settings.Overlay.X);
        Assert.Equal(45, settings.Overlay.Y);
        Assert.Equal(512, settings.Style.FixedWidth);
        Assert.True(changed > 0);

        // Reload（保存后换副本 / 恢复默认 / 导入主题都走这一条）：控件跟随新的设置树。
        var next = new Settings();
        next.Overlay.Topmost = false;
        next.Overlay.X = 7;
        next.Overlay.Y = 8;
        next.Style.FixedWidth = 128;
        next.Behavior.LogLevel = "Warn";
        next.Behavior.AutoStart = true;
        next.Behavior.StartMinimized = false;
        next.Behavior.TrayEnabled = true;

        page.Reload(next);
        Assert.Equal(0, display.SelectedIndex);
        Assert.Equal(2, logLevel.SelectedIndex);
        Assert.Equal("7", anchorBoxes[0].Text);
        Assert.Equal("8", anchorBoxes[1].Text);
        Assert.Equal(128, slider.Value);
        Assert.Equal("128", widthBox.Text);
        Assert.True(autoStart.IsChecked);
        Assert.False(startMin.IsChecked);
        Assert.True(tray.IsChecked);
        Assert.True(startMin.IsEnabled);

        // Reload 必须把上下文重绑到新工作副本：否则保存后的模块编辑会写进已被丢弃的旧树。
        logLevel.SelectedIndex = 0;
        Assert.Equal("Debug", next.Behavior.LogLevel);
        Assert.Equal("Error", settings.Behavior.LogLevel);
    });

    static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            foreach (T nested in FindAll<T>(node)) yield return nested;
        }
    }

    static SettingsSectionContext CreateContext(Settings settings = null, Action changed = null) => new()
    {
        Settings = settings ?? new Settings(),
        Dark = true,
        Style = new StyleSettings(),
        Changed = changed ?? (() => { }),
        SetStatus = _ => { },
        OnPosition = (_, _, _) => { },
        Devices = new StubDeviceSource(),
    };

    sealed class StubDeviceSource : ISettingsDeviceSource
    {
        public void BeginEnumeration()
        {
        }

        public bool Failed => false;

        public (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current) =>
            (new[] { "显示器 1" }, 0);
    }

    sealed class RecordingSection : SettingsSectionBase
    {
        public RecordingSection(string id, string title, int order)
        {
            Id = id;
            Title = title;
            Order = order;
        }

        public override string Id { get; }

        public override string Title { get; }

        public override int Order { get; }

        public string ValidateResult { get; set; }

        public int CreateCalls { get; private set; }

        public int ReloadCalls { get; private set; }

        public int CommitCalls { get; private set; }

        public int ValidateCalls { get; private set; }

        public Settings LastReloadSettings { get; private set; }

        public override System.Windows.FrameworkElement CreateView(SettingsSectionContext context)
        {
            CreateCalls++;
            return new StackPanel();
        }

        public override void Reload(Settings settings)
        {
            ReloadCalls++;
            LastReloadSettings = settings;
        }

        public override void CommitPendingEdits() => CommitCalls++;

        public override string Validate(Settings settings)
        {
            ValidateCalls++;
            return ValidateResult;
        }
    }
}
