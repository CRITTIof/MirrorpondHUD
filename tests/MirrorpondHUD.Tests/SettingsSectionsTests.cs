using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MirrorpondHUD.Cards;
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
///
/// 阶段 2 修复回归（fix round 1）：
/// · C-1：行为字段只走 <c>Changed</c>（只标脏），不许清主题名 / 外观包身份，保存后也不变；
/// · I-2：外观刷新走 <c>RefreshAppearance</c>，不整页 Reload、不覆盖未提交的 X / Y / 固定宽度；
/// · I-3：分区 Validate 能阻止保存，校验异常转成用户可见错误串。
///
/// M2 热键页：目录注册 <c>hotkeys.global</c>（Title=全局 / Order=10）与扁平
/// <c>hotkeys.cards</c>（Order=20 / IsFlat=true）；录制 / 清空立即写回 <c>Settings.Hotkeys</c>，
/// Reload 换树后仍写进当前副本；卡片动作面板按当前卡片 Kind 重建，写回走 <c>Hotkeys.SetCardAction</c>。
/// 修复 round 1（I-1）：卡片面板不再嵌在「全局」Expander 里——页宿主把扁平分区直接平铺成同级节点，
/// 折叠「全局」后卡片组仍可见；保存前校验改为遍历所有已迁页宿主。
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
        host.RefreshAppearance(settings.Style);
        Assert.Null(host.Validate(settings));

        Assert.Equal(0, section.CreateCalls);
        Assert.Equal(0, section.ReloadCalls);
        Assert.Equal(0, section.CommitCalls);
        Assert.Equal(0, section.RefreshAppearanceCalls);
        Assert.Equal(0, section.ValidateCalls);

        // 首次展开才实化；之后 Reload / Commit / Validate / 外观刷新正常转发。
        host.IsExpanded = true;
        Assert.True(host.IsBodyCreated);
        Assert.Equal(1, section.CreateCalls);

        host.Reload(settings);
        host.CommitPendingEdits();
        var style = new StyleSettings { FixedWidth = 512 };
        host.RefreshAppearance(style);
        Assert.Equal("不应被调用", host.Validate(settings));
        Assert.Equal(1, section.ReloadCalls);
        Assert.Equal(1, section.CommitCalls);
        Assert.Equal(1, section.ValidateCalls);
        Assert.Equal(1, section.RefreshAppearanceCalls);
        Assert.Same(style, section.LastRefreshStyle);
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
    public void PageHostInsertsFlatSectionAsSiblingWithoutExpander() => RunSta(() =>
    {
        var legacy = new TextBlock { Text = "legacy" };
        var definition = new SettingsPageDefinition(
            "flat-mixed", "扁平混排", "",
            _ => new RecordingSection("normal", "普通", 10),
            _ => new RecordingSection("flat", "扁平", 20) { Flat = true });

        var page = new SettingsPageHost(definition, CreateContext(), legacy);

        // 扁平分区不套 Expander：页 StackPanel 里就是普通容器 → 扁平容器两个同级节点。
        Assert.Same(legacy, page.Panel.Children[0]);
        Assert.IsType<SettingsSectionHost>(page.Panel.Children[1]);
        Assert.IsType<SettingsFlatSectionHost>(page.Panel.Children[2]);
        Assert.Equal(new[] { "normal", "flat" }, page.Sections.Select(host => host.Section.Id).ToArray());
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
    public void PageHostForwardsRefreshAppearanceWithoutReload() => RunSta(() =>
    {
        var first = new RecordingSection("first", "一", 10);
        var second = new RecordingSection("second", "二", 20);
        var definition = new SettingsPageDefinition(
            "page", "页", "",
            _ => first,
            _ => second);

        var page = new SettingsPageHost(definition, CreateContext(), legacyContent: null);
        var style = new StyleSettings { FixedWidth = 640 };

        page.RefreshAppearance(style);

        Assert.Equal(1, first.RefreshAppearanceCalls);
        Assert.Equal(1, second.RefreshAppearanceCalls);
        Assert.Same(style, first.LastRefreshStyle);
        // I-2：外观刷新只走 RefreshAppearance，不许退化成整页 Reload（会覆盖未提交输入）。
        Assert.Equal(0, first.ReloadCalls);
        Assert.Equal(0, second.ReloadCalls);
    });

    [Fact]
    public void PageHostSkipsFailedSectionFactoryWithoutThrowing() => RunSta(() =>
    {
        var good = new RecordingSection("good", "好", 10);
        var statuses = new List<string>();
        var definition = new SettingsPageDefinition(
            "broken", "坏页", "",
            _ => throw new InvalidOperationException("工厂炸了"),
            _ => good);

        var page = new SettingsPageHost(definition, CreateContext(status: statuses.Add), legacyContent: null);

        // 单个工厂失败不拖垮整页：好分区照常创建，失败位置有可见占位，状态行能查到原因。
        Assert.Single(page.Sections);
        Assert.Equal("good", page.Sections[0].Section.Id);
        Assert.Contains(page.Panel.Children.OfType<TextBlock>(), text => text.Text.Contains("加载失败"));
        Assert.Contains(statuses, text => text.Contains("加载失败"));
    });

    [Fact]
    public void SaveGateBlocksOnSectionErrorAndSurfacesException() => RunSta(() =>
    {
        var settings = new Settings();
        var section = new RecordingSection("bad", "坏分区", 10) { ValidateResult = "固定宽度超出范围" };
        var page = new SettingsPageHost(
            new SettingsPageDefinition("page", "页", "", _ => section), CreateContext(settings));

        // I-3：分区 Validate 返回错误时保存被阻止（错误串就是要写进状态行的文案）。
        Assert.False(SettingsWindow.TryValidateSections(page, settings, out string error));
        Assert.Equal("固定宽度超出范围", error);

        // 校验内部异常不能逸出：SettingsSectionHost 已把它转成用户可见错误串。
        section.ThrowOnValidate = true;
        Assert.False(SettingsWindow.TryValidateSections(page, settings, out string thrown));
        Assert.Contains("校验失败", thrown);
        Assert.Contains("坏分区", thrown);

        // 未迁移页面（没有页宿主）不参与分区校验。
        Assert.True(SettingsWindow.TryValidateSections(null, settings, out string none));
        Assert.Null(none);
    });

    [Fact]
    public void SaveGateValidatesEveryMigratedPage() => RunSta(() =>
    {
        var settings = new Settings();
        var behavior = new SettingsPageHost(
            new SettingsPageDefinition("behavior", "行为", "",
                _ => new RecordingSection("behavior.window", "窗口", 10)),
            CreateContext(settings));
        var hotkeys = new SettingsPageHost(
            new SettingsPageDefinition("hotkeys", "热键", "",
                _ => new RecordingSection("hotkeys.cards", "卡片动作", 20)
                {
                    Flat = true,
                    ValidateResult = "卡片动作热键冲突",
                }),
            CreateContext(settings));

        // 保存前遍历所有已迁页：第一个页通过、第二个页报错时必须阻止保存并带出第二页文案。
        Assert.False(SettingsWindow.TryValidateMigratedPages(
            new[] { behavior, hotkeys }, settings, out string error));
        Assert.Equal("卡片动作热键冲突", error);

        // 没有已迁页（或未构造）时视为通过。
        Assert.True(SettingsWindow.TryValidateMigratedPages(null, settings, out string none));
        Assert.Null(none);
    });

    [Fact]
    public void FixedWidthSliderWritesTreeOncePerChange() => RunSta(() =>
    {
        var settings = new Settings();
        int changed = 0;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId),
            CreateContext(settings, () => changed++));

        Slider slider = Assert.Single(FindAll<Slider>(page));
        TextBox widthBox = FindAll<TextBox>(page).Single(box => Math.Abs(box.Width - 58) < 0.1);

        slider.Value = 1024;

        // M-3：滑块过去同时挂两个 ValueChanged，一次拖动会写两遍设置树 / 标脏两次。
        Assert.Equal(1, changed);
        Assert.Equal("1024", widthBox.Text);
        Assert.Equal(1024, settings.Style.FixedWidth);
    });

    [Fact]
    public void BehaviorSectionsDoNotClearThemeOrAppearanceIdentity() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.ThemeName = "终末地·墨";
        settings.Style.AppearanceId = "arknights";

        int appearanceCalls = 0;
        int dirtyCalls = 0;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId),
            CreateContext(settings,
                changed: () => dirtyCalls++,
                // 模拟宿主 UiChanged 的真实副作用：行为字段一旦走这里就会清掉主题 / 外观包身份。
                appearanceChanged: () =>
                {
                    appearanceCalls++;
                    settings.Style.ThemeName = "";
                    settings.Style.AppearanceId = "";
                },
                devices: new StubDeviceSource(2)));

        ComboBox[] combos = FindAll<ComboBox>(page).ToArray();
        ComboBox display = combos.Single(combo => combo.Items.Count == 2 && combo.Items[0] is ComboBoxItem);
        ComboBox logLevel = combos.Single(combo => combo.Items.Count == 4);
        ComboBox monitor = combos.Single(combo => combo.Items.Count == 2 && combo.Items[0] is string);

        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        CardToggle autoStart = toggles.Single(toggle => toggle.Text == "开机自动启动");
        CardToggle tray = toggles.Single(toggle => toggle.Text == "显示托盘图标");
        List<TextBox> anchorBoxes = FindAll<TextBox>(page)
            .Where(box => Math.Abs(box.Width - 70) < 0.1).ToList();
        Slider slider = Assert.Single(FindAll<Slider>(page));

        // 逐类切换行为字段：开关 / 显示器 / 日志等级 / X-Y / 固定宽度。
        autoStart.IsChecked = true;
        tray.IsChecked = false;
        monitor.SelectedIndex = 1;
        logLevel.SelectedIndex = 2;
        anchorBoxes[0].Text = "640";
        anchorBoxes[1].Text = "480";
        slider.Value = 640;

        Assert.True(dirtyCalls > 0);          // 仍然标脏：关闭前提示保存不会漏
        Assert.Equal(0, appearanceCalls);     // 但绝不走 UiChanged
        Assert.Equal("终末地·墨", settings.Style.ThemeName);
        Assert.Equal("arknights", settings.Style.AppearanceId);

        // 保存链路（ReadUi 的 CommitPendingEdits → 克隆 → 页宿主 Reload）也不许清身份。
        page.CommitPendingEdits();
        Assert.True(SettingsWindow.TryClone(settings, out Settings saved, out string cloneError), cloneError);
        Assert.Equal("终末地·墨", saved.Style.ThemeName);
        Assert.Equal("arknights", saved.Style.AppearanceId);

        page.Reload(saved);
        Assert.Equal(0, appearanceCalls);
        Assert.Equal("终末地·墨", saved.Style.ThemeName);
        Assert.Equal("arknights", saved.Style.AppearanceId);
    });

    /// <summary>
    /// C-1 的宿主接线回归：行为字段用的 <c>Changed</c> 必须指向 <c>MarkDirty</c>（只标脏），
    /// <c>AppearanceChanged</c> 才指向 <c>UiChanged</c>（清主题身份 + 重建预览）。
    ///
    /// 为什么用未初始化窗口 + 反射：真实 <c>SettingsWindow</c> 的 InitializeComponent 依赖
    /// Application 资源（StaticResource LucideFont），而测试进程刻意没有 <c>Application.Current</c>
    /// （<see cref="CardToggleTests"/> 锁定这一约定）。这里只调用 <c>CreateSectionContext</c>，
    /// 它只读 <c>_working</c> / <c>_settingsDark</c> 并构造回调，不触任何 WPF 状态。
    /// </summary>
    [Fact]
    public void SettingsWindowWiresDirtyAndAppearanceCallbacksSeparately() => RunSta(() =>
    {
        var window = (SettingsWindow)RuntimeHelpers.GetUninitializedObject(typeof(SettingsWindow));
        FieldInfo workingField = typeof(SettingsWindow).GetField(
            "_working", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(workingField);
        workingField.SetValue(window, new Settings());

        MethodInfo create = typeof(SettingsWindow).GetMethod(
            "CreateSectionContext", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(create);
        var context = (SettingsSectionContext)create.Invoke(window, null);

        Assert.NotNull(context.Changed);
        Assert.NotNull(context.AppearanceChanged);
        Assert.NotSame(context.Changed, context.AppearanceChanged);

        // 旧实现把 Changed 直接接到 UiChanged：行为页一改开关就清主题名 / 外观包身份。
        Assert.Equal("MarkDirty", context.Changed.Method.Name);
        Assert.Equal("UiChanged", context.AppearanceChanged.Method.Name);
        Assert.Same(window, context.Changed.Target);
        Assert.Same(window, context.AppearanceChanged.Target);
    });

    [Fact]
    public void RefreshAppearanceKeepsUncommittedAnchorInput() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Overlay.X = 100;
        settings.Overlay.Y = 200;
        settings.Style.FixedWidth = 320;
        var devices = new StubDeviceSource(2);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId),
            CreateContext(settings, devices: devices));

        List<TextBox> boxes = FindAll<TextBox>(page).ToList();
        List<TextBox> anchorBoxes = boxes.Where(box => Math.Abs(box.Width - 70) < 0.1).ToList();
        TextBox widthBox = boxes.Single(box => Math.Abs(box.Width - 58) < 0.1);
        Slider slider = Assert.Single(FindAll<Slider>(page));
        int enumerateCalls = devices.GetCalls;

        // 用户正在输入、尚未失焦：外观刷新（导入主题 / 换外观包）不许拿旧值覆盖。
        anchorBoxes[0].Text = "777.5";
        anchorBoxes[1].Text = "-42";
        widthBox.Text = "999";

        page.RefreshAppearance(new StyleSettings { FixedWidth = 432 });

        Assert.Equal("777.5", anchorBoxes[0].Text);
        Assert.Equal("-42", anchorBoxes[1].Text);
        Assert.Equal("999", widthBox.Text);
        Assert.Equal(320, slider.Value);
        Assert.Equal(100, settings.Overlay.X);
        Assert.Equal(200, settings.Overlay.Y);
        Assert.Equal(320, settings.Style.FixedWidth);
        Assert.Equal(enumerateCalls, devices.GetCalls);  // I-2：不许重跑显示器枚举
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

    // ==================== M2：热键页（hotkeys.global + 扁平 hotkeys.cards） ====================

    [Fact]
    public void CatalogRegistersHotkeysPageWithGlobalAndFlatCardSections()
    {
        SettingsPageDefinition page = SettingsSectionCatalog.Find(SettingsSectionCatalog.HotkeysPageId);
        Assert.NotNull(page);
        Assert.Equal("hotkeys", page.Id);
        Assert.Equal("热键", page.Title);
        Assert.Equal("\uE284", page.IconGlyph);

        List<ISettingsSection> sections = page.Sections.Select(factory => factory(CreateContext())).ToList();
        Assert.Equal(new[] { "hotkeys.global", "hotkeys.cards" }, sections.Select(s => s.Id).ToArray());
        Assert.Equal(new[] { "全局", "卡片动作" }, sections.Select(s => s.Title).ToArray());
        Assert.Equal(new[] { 10, 20 }, sections.Select(s => s.Order).ToArray());

        // I-1：卡片动作面板必须是「全局」之后的扁平分区（无 Expander 外壳），不能塞回全局 body。
        Assert.False(sections[0].IsFlat);
        Assert.True(sections[1].IsFlat);

        // 显式注册：页必须能从目录按 Id 查回，且两页互不串号。
        Assert.Contains(page, SettingsSectionCatalog.Pages);
        Assert.NotNull(SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId));
        Assert.NotSame(SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId), page);
    }

    [Fact]
    public void HotkeysSectionWritesGlobalHotkeysAndReloads() => RunSta(() =>
    {
        var settings = new Settings();
        int changed = 0;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.HotkeysPageId),
            CreateContext(settings, () => changed++));

        List<TextBox> boxes = FindAll<TextBox>(page).ToList();
        Assert.Equal(3, boxes.Count);
        Assert.All(boxes, box => Assert.True(box.IsReadOnly));
        // 回填：默认 Toggle 为空、打开设置 F10、锁定 F8。
        Assert.Equal("", boxes[0].Text);
        Assert.Equal("F10", boxes[1].Text);
        Assert.Equal("F8", boxes[2].Text);

        var section = Assert.IsType<HotkeysGlobalSection>(
            page.Sections.Single(host => host.Section.Id == "hotkeys.global").Section);

        // 录制写回：组合键文本统一由 HotkeyManager.Format 生成，模块只负责写树 + 标脏。
        section.ApplyHotkey(boxes[0], "Ctrl+Alt+F9");
        Assert.Equal("Ctrl+Alt+F9", settings.Hotkeys.ToggleOverlay);
        Assert.True(changed > 0);

        // 就地校验：非法组合键标红 + ToolTip，但用户输入保留（保存时由 ValidateSettings 拦下）。
        section.ApplyHotkey(boxes[1], "Ctrl+NotAKey");
        Assert.Equal("Ctrl+NotAKey", settings.Hotkeys.OpenSettings);
        Assert.Contains("无法识别", Assert.IsType<string>(boxes[1].ToolTip));
        // 改成合法值后红框 / 错误提示撤掉（与迁移前一致：合法值不挂 ToolTip）。
        section.ApplyHotkey(boxes[1], "Ctrl+Shift+F10");
        Assert.Equal("Ctrl+Shift+F10", settings.Hotkeys.OpenSettings);
        Assert.Null(boxes[1].ToolTip);

        // 「清空」按钮：Tag 指向输入框，点了就写回空值（= 不启用）。
        Button clear = FindAll<Button>(page).First(button => ReferenceEquals(button.Tag, boxes[0]));
        Assert.Equal("清空", clear.Content as string);
        clear.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, clear));
        Assert.Equal("", boxes[0].Text);
        Assert.Equal("", settings.Hotkeys.ToggleOverlay);

        // 清空后重新录一个，验证保存链路：模块写的是工作副本，TryClone 出来的设置树带着新热键。
        section.ApplyHotkey(boxes[0], "Ctrl+Alt+F9");
        Assert.True(SettingsWindow.TryClone(settings, out Settings saved, out string cloneError), cloneError);
        Assert.Equal("Ctrl+Alt+F9", saved.Hotkeys.ToggleOverlay);
        Assert.Equal("Ctrl+Shift+F10", saved.Hotkeys.OpenSettings);

        // Reload（保存后换副本 / 恢复默认 / 导入主题）：控件跟随新设置树，并重绑上下文。
        var next = new Settings();
        next.Hotkeys.ToggleOverlay = "";
        next.Hotkeys.OpenSettings = "F10";
        next.Hotkeys.ToggleLock = "Ctrl+Alt+L";
        page.Reload(next);
        Assert.Equal("", boxes[0].Text);
        Assert.Equal("F10", boxes[1].Text);
        Assert.Equal("Ctrl+Alt+L", boxes[2].Text);

        // 重绑验证：Reload 后录制写进新树，旧树保持原值。
        section.ApplyHotkey(boxes[2], "Ctrl+Alt+K");
        Assert.Equal("Ctrl+Alt+K", next.Hotkeys.ToggleLock);
        Assert.Equal("F8", settings.Hotkeys.ToggleLock);
    });

    [Fact]
    public void HotkeysCardsSectionRebuildsPanelAndPreservesExpandedState() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Hotkeys.SetCardAction("fake.play", "Ctrl+Alt+P");
        settings.Cards.Add(new CardSettings { Id = "fake-1", Kind = "fake", Name = "假卡" });

        var section = new HotkeysCardsSection();
        var view = section.CreateView(CreateContext(settings));
        var modules = new List<ICardModule> { new FakeHotkeyModule() };

        // 有同 Kind 的卡片：出现分组 + 动作框，并回填 Settings.Hotkeys 里已保存的组合键。
        section.RebuildCardPanel(settings, modules);
        Expander group = Assert.Single(FindAll<Expander>(view));
        Assert.Equal("假卡卡片", group.Header as string);
        Assert.True(group.IsExpanded);
        TextBox actionBox = FindAll<TextBox>(view).Single(box => box.Tag as string == "fake.play");
        Assert.Equal("Ctrl+Alt+P", actionBox.Text);

        // 清空卡片动作框：直接写回 Settings.Hotkeys.SetCardAction。
        Button clear = Assert.Single(FindAll<Button>(group));
        clear.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, clear));
        Assert.Equal("", settings.Hotkeys.GetCardAction("fake.play"));

        // 录制卡片动作：同样立即写回动作表。
        section.ApplyHotkey(actionBox, "Ctrl+Alt+M");
        Assert.Equal("Ctrl+Alt+M", settings.Hotkeys.GetCardAction("fake.play"));

        // 保存后 Reload 会重建面板；用户折叠过的组不能又被重置成全展开（阶段 2 fix round 1）。
        group.IsExpanded = false;
        section.RebuildCardPanel(settings, modules);
        Expander rebuilt = Assert.Single(FindAll<Expander>(view));
        Assert.False(rebuilt.IsExpanded);

        // 没有匹配 Kind 的卡片：整块面板隐藏（空面板不占位，热键页截图才不会位移）。
        settings.Cards.Clear();
        section.RebuildCardPanel(settings, modules);
        Assert.Empty(FindAll<Expander>(view));
        Assert.DoesNotContain(FindAll<TextBox>(view), box => box.Tag as string == "fake.play");
    });

    [Fact]
    public void HotkeysPageKeepsFlatCardsVisibleWhenGlobalCollapsed() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Cards.Add(new CardSettings { Id = "fake-1", Kind = "fake", Name = "假卡" });
        settings.Hotkeys.SetCardAction("fake.play", "Ctrl+Alt+P");

        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.HotkeysPageId),
            CreateContext(settings));

        // I-1：容器类型与页面顺序——全局是 Expander，卡片是紧随其后的扁平 body（无外壳）。
        Assert.Equal(2, page.Sections.Count);
        var global = Assert.IsType<SettingsSectionHost>(page.Sections[0]);
        var cards = Assert.IsType<SettingsFlatSectionHost>(page.Sections[1]);
        Assert.Equal("hotkeys.global", global.Section.Id);
        Assert.Equal("hotkeys.cards", cards.Section.Id);
        Assert.Same(global, page.Panel.Children[0]);
        Assert.Same(cards, page.Panel.Children[1]);
        Assert.False((object)cards is Expander);

        // 测试进程没有插件加载器：把假模块塞进真正的 cards 分区，模拟「当前配置有媒体/AI 卡」。
        var cardsSection = Assert.IsType<HotkeysCardsSection>(cards.Section);
        cardsSection.RebuildCardPanel(settings, new List<ICardModule> { new FakeHotkeyModule() });
        Expander group = Assert.Single(FindAll<Expander>(cards));
        Assert.Equal("假卡卡片", group.Header as string);

        // 折叠「全局」：它自己的 body 收起，但卡片组在页级同级节点里，仍可见、可编辑。
        global.IsExpanded = false;
        Assert.False(global.IsExpanded);
        Assert.False(IsLogicalDescendant(group, global));
        Assert.True(IsLogicalDescendant(group, cards));
        Assert.Equal(Visibility.Visible, group.Visibility);
        Assert.True(group.IsEnabled);

        // 页面尾部顺序：cards body 只放卡片分组；底部提示在 global body 里（旧页位置）。
        var body = Assert.IsType<StackPanel>(cards.Content);
        Assert.Single(body.Children);
        var cardPanel = Assert.IsType<StackPanel>(body.Children[0]);
        var globalBody = Assert.IsType<StackPanel>(global.Content);
        Assert.Contains(globalBody.Children.OfType<TextBlock>(),
            text => text.Text.Contains("留空 = 不启用该热键", StringComparison.Ordinal));
        Assert.Contains(cardPanel.Children.OfType<TextBlock>(), text => text.Text == "卡片定义的热键");
        Assert.Contains(cardPanel.Children.OfType<Expander>(), expander => expander.Header as string == "假卡卡片");
    });

    [Fact]
    public void FlatSectionHostCreatesEagerlyAndForwardsLifecycle() => RunSta(() =>
    {
        var section = new RecordingSection("flat", "扁平", 20) { Flat = true, ValidateResult = "扁平分区错误" };
        var host = new SettingsFlatSectionHost(section, CreateContext());
        var settings = new Settings();

        // 扁平分区没有折叠状态可等：宿主构造即实化 body。
        Assert.True(host.IsBodyCreated);
        Assert.Equal(1, section.CreateCalls);
        Assert.NotNull(host.Content);

        host.Reload(settings);
        host.CommitPendingEdits();
        var style = new StyleSettings { FixedWidth = 512 };
        host.RefreshAppearance(style);
        Assert.Equal("扁平分区错误", host.Validate(settings));

        Assert.Equal(1, section.ReloadCalls);
        Assert.Equal(1, section.CommitCalls);
        Assert.Equal(1, section.RefreshAppearanceCalls);
        Assert.Equal(1, section.ValidateCalls);
        Assert.Same(settings, section.LastReloadSettings);
        Assert.Same(style, section.LastRefreshStyle);
    });

    [Fact]
    public void HotkeysSectionsKeepValuesAcrossSaveCloneAndReload() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Cards.Add(new CardSettings { Id = "fake-1", Kind = "fake", Name = "假卡" });
        var context = CreateContext(settings);
        var global = new HotkeysGlobalSection();
        var cards = new HotkeysCardsSection();
        var globalView = global.CreateView(context);
        var cardsView = cards.CreateView(context);
        var modules = new List<ICardModule> { new FakeHotkeyModule() };
        cards.RebuildCardPanel(settings, modules);

        TextBox globalBox = FindAll<TextBox>(globalView).First();
        TextBox actionBox = FindAll<TextBox>(cardsView).Single(box => box.Tag as string == "fake.play");
        global.ApplyHotkey(globalBox, "Ctrl+Alt+F9");
        cards.ApplyHotkey(actionBox, "Ctrl+Alt+M");
        Assert.Equal("Ctrl+Alt+F9", settings.Hotkeys.ToggleOverlay);
        Assert.Equal("Ctrl+Alt+M", settings.Hotkeys.GetCardAction("fake.play"));

        // 保存链路：TryClone 出的新树带着两处热键；宿主保存后会拿这份树 Reload。
        Assert.True(SettingsWindow.TryClone(settings, out Settings saved, out string cloneError), cloneError);
        global.Reload(saved);
        cards.RebuildCardPanel(saved, modules);   // 测试进程无插件加载器，等价于 Reload 里的真实模块重建
        Assert.Equal("Ctrl+Alt+F9", FindAll<TextBox>(globalView).First().Text);
        Assert.Equal("Ctrl+Alt+M",
            FindAll<TextBox>(cardsView).Single(box => box.Tag as string == "fake.play").Text);

        // 恢复默认：新树没有卡片动作 / 全局热键，两个分区都回填为空。
        var defaults = new Settings();
        defaults.Cards.Add(new CardSettings { Id = "fake-2", Kind = "fake", Name = "假卡" });
        global.Reload(defaults);
        cards.RebuildCardPanel(defaults, modules);
        Assert.Equal("", FindAll<TextBox>(globalView).First().Text);
        Assert.Equal("", FindAll<TextBox>(cardsView).Single(box => box.Tag as string == "fake.play").Text);
    });

    [Fact]
    public void HotkeysSectionPreviewKeyDownRecordsAndClears() => RunSta(() =>
    {
        var settings = new Settings();
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.HotkeysPageId),
            CreateContext(settings));
        TextBox box = FindAll<TextBox>(page).First();
        PresentationSource source = new StubPresentationSource();

        // 真实 PreviewKeyDown 路径：普通键 → HotkeyManager.Format → 立即写回。
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.F9)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
        string expected = HotkeyManager.Format(Key.F9, Keyboard.Modifiers);
        Assert.Equal(expected, box.Text);
        Assert.Equal(expected, settings.Hotkeys.ToggleOverlay);

        // 纯修饰键不是完整组合键：忽略，不改输入也不写树（等真正的主键）。
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.LeftCtrl)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
        Assert.Equal(expected, box.Text);
        Assert.Equal(expected, settings.Hotkeys.ToggleOverlay);

        // Esc 清空：写回空值 = 不启用。
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
        Assert.Equal("", box.Text);
        Assert.Equal("", settings.Hotkeys.ToggleOverlay);
    });

    /// <summary>
    /// 合成按键事件只需要一个非空输入源，不需要真实窗口。
    /// <see cref="PresentationSource"/> 是抽象类，这里给最小实现，避免测试进程创建 HwndSource。
    /// </summary>
    sealed class StubPresentationSource : PresentationSource
    {
        public override Visual RootVisual { get; set; }

        public override bool IsDisposed => false;

        protected override CompositionTarget GetCompositionTargetCore() => null;
    }

    /// <summary>测试用假卡片模块：只声明一个动作，证明「按 Kind 过滤 + SetCardAction 写回」两条规则。</summary>
    sealed class FakeHotkeyModule : CardModuleBase, ICardHotkeySource
    {
        public override string Kind => "fake";

        public override string DisplayName => "假卡";

        public override string Icon => "";

        public override string Render(CardRenderContext context) => "";

        public IList<CardHotkeyAction> HotkeyActions { get; } = new List<CardHotkeyAction>
        {
            new("fake.play", "播放 / 暂停", ""),
        };
    }

    static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            foreach (T nested in FindAll<T>(node)) yield return nested;
        }
    }

    /// <summary>逻辑树祖先判定；用来证明卡片组不在「全局」Expander 里面（I-1 的核心）。</summary>
    static bool IsLogicalDescendant(DependencyObject node, DependencyObject ancestor)
    {
        for (DependencyObject current = node; current is not null;
             current = LogicalTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor)) return true;
        }
        return false;
    }

    static SettingsSectionContext CreateContext(Settings settings = null, Action changed = null,
                                                Action appearanceChanged = null, Action<string> status = null,
                                                ISettingsDeviceSource devices = null) => new()
    {
        Settings = settings ?? new Settings(),
        Dark = true,
        Style = settings?.Style ?? new StyleSettings(),
        Changed = changed ?? (() => { }),
        AppearanceChanged = appearanceChanged ?? (() => { }),
        SetStatus = status ?? (_ => { }),
        OnPosition = (_, _, _) => { },
        Devices = devices ?? new StubDeviceSource(),
    };

    sealed class StubDeviceSource : ISettingsDeviceSource
    {
        readonly int _count;

        public StubDeviceSource(int count = 1)
        {
            _count = Math.Max(1, count);
        }

        /// <summary>枚举次数：外观刷新 / 未创建刷新都不许增加它。</summary>
        public int GetCalls { get; private set; }

        public void BeginEnumeration()
        {
        }

        public bool Failed => false;

        public (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current)
        {
            GetCalls++;
            var items = new List<string>();
            for (int i = 0; i < _count; i++) items.Add($"显示器 {i + 1}");
            return (items, Math.Max(0, Math.Min(current, items.Count - 1)));
        }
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

        /// <summary>模拟扁平分区（无 Expander 外壳）时置 true。</summary>
        public bool Flat { get; set; }

        public override bool IsFlat => Flat;

        public string ValidateResult { get; set; }

        /// <summary>模拟分区校验内部异常：页宿主必须把它变成用户可见的错误串。</summary>
        public bool ThrowOnValidate { get; set; }

        public int CreateCalls { get; private set; }

        public int ReloadCalls { get; private set; }

        public int CommitCalls { get; private set; }

        public int ValidateCalls { get; private set; }

        public int RefreshAppearanceCalls { get; private set; }

        public Settings LastReloadSettings { get; private set; }

        public StyleSettings LastRefreshStyle { get; private set; }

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

        public override void RefreshAppearance(StyleSettings style)
        {
            RefreshAppearanceCalls++;
            LastRefreshStyle = style;
        }

        public override string Validate(Settings settings)
        {
            ValidateCalls++;
            if (ThrowOnValidate) throw new InvalidOperationException("分区内部炸了");
            return ValidateResult;
        }
    }
}
