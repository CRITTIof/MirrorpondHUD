using System;
using System.Collections.Generic;
using System.IO;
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
using System.Windows.Threading;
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
/// M4b 外观页：<c>appearance.motion</c>（Order 60）与 <c>appearance.details</c>（70）接在
/// 「高级」（M4e 起 90）之前；两分区只走 <c>AppearanceChanged</c>。
/// M4c 外观页：背景（30）/ 装饰（40）/ 等高线（50）三个分区；背景图选择走宿主回调、配色镜像通过
/// <c>context.RegisterColorSource</c> 登记（M4e 起改为 <c>context.Colors</c> 注册表），
/// 等高线随装饰纹样整段显隐并用外边距补回迁移前的嵌套组间距。
/// M4c 修复 round 1：数字框交互提交必须 notify=true（失焦 / 回车逐行覆盖 10 个框），保存前提交
/// notify=false；聚焦全选；等高线同时随「装饰」分区折叠收起（页宿主把展开态登记进
/// <c>ExpansionHub</c>）；<c>UpdateAppearance</c> 转发已创建分区的 <c>RefreshAppearance</c>；
/// 颜色行双向同步与设置树写回由 M4e 的注册表测试直接锁定。
/// M4e 外观页：主题（10）/ 配色方案（11）迁成模块，11/11 分区、无 legacy；15 行颜色与
/// 原位置取色器经 <c>SettingsColorRegistry</c> 双向同步，主题预览缓存 / 导入导出回调 /
/// Reload 新旧树 / 未创建不提交各有独立断言。
/// M4e 修复 round 1：配色方案分区实现 <c>ISettingsColorRows</c>，判脏时经
/// <c>SettingsPageHost.ReadColorRows</c> 把行里未提交的原文读进探测副本（有原控件的行不回收）。
/// 修复 round 1（I-1）：卡片面板不再嵌在「全局」Expander 里——页宿主把扁平分区直接平铺成同级节点，
/// 折叠「全局」后卡片组仍可见；保存前校验改为遍历所有已迁页宿主。
/// M5 内容页：目录注册零分区 <c>content</c>（图标与 XAML Tag 同源）；内容页只换页壳，
/// 固定页壳不套页级滚动（卡片列表 Grid 的星号行要有界高度）；页首 legacy 是卡片列表 Grid；
/// 保存校验 / Reload 的页宿主遍历顺序为内容 → 外观 → 数据源 → 行为 → 热键。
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
    public void CatalogRegistersContentPageAsZeroSectionPage()
    {
        SettingsPageDefinition page = SettingsSectionCatalog.Find(SettingsSectionCatalog.ContentPageId);
        Assert.NotNull(page);
        Assert.Equal("content", page.Id);
        Assert.Equal("内容", page.Title);
        // 与 XAML 内容页 TabItem.Tag 同源：图标对不上会让导航与页定义脱节。
        Assert.Equal("\uE0FF", page.IconGlyph);
        // M5 只换页壳：卡片列表 / CardEditor 不拆成分区。
        Assert.Empty(page.Sections);

        // 目录顺序即标签页顺序：内容页在第 0 位。
        Assert.Same(page, SettingsSectionCatalog.Pages[0]);
        Assert.Equal(new[] { "content", "appearance", "motion", "data", "behavior", "hotkeys", "about" },
            SettingsSectionCatalog.Pages.Select(p => p.Id));
    }

    [Fact]
    public void FixedPageHostKeepsContentWithoutPageLevelScroller() => RunSta(() =>
    {
        var body = new Grid { Margin = new Thickness(18, 14, 18, 14) };
        body.Children.Add(new Border());
        SettingsPageDefinition definition = SettingsSectionCatalog.Find(SettingsSectionCatalog.ContentPageId);

        var page = new SettingsPageHost(definition, CreateContext(), body, scrollable: false);

        // 固定页壳不套页级 ScrollViewer：卡片列表 Grid 的星号行必须在有界高度下测量，
        // 否则整张列表一次性展开、工具栏跟着页一起滚走。
        Assert.IsType<Grid>(page.Content);
        Assert.Same(body, page.Panel.Children[0]);
        Assert.Empty(page.Sections);

        // 零分区页的页级转发应当全部无事可做，也不能抛异常。
        var settings = new Settings();
        page.Reload(settings);
        page.CommitPendingEdits();
        page.RefreshAppearance(settings.Style);
        Assert.Null(page.Validate(settings));
    });

    [Fact]
    public void FixedPageHostRejectsPagesWithSections() => RunSta(() =>
    {
        var definition = new SettingsPageDefinition("bad", "坏页", "",
            _ => new RecordingSection("bad.section", "分区", 10));

        // 固定页壳没有滚动 / 堆叠容器可放分区：误用要在构造时立刻暴露，不能静默丢分区。
        Assert.Throws<ArgumentException>(() =>
            new SettingsPageHost(definition, CreateContext(), new Grid(), scrollable: false));
    });

    [Fact]
    public void TryExtractLegacyTabContentDetachesStackPanelAndClearsMargin() => RunSta(() =>
    {
        var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 24) };
        panel.Children.Add(new TextBlock { Text = "legacy" });
        var scroller = new ScrollViewer { Content = panel };
        var tab = new TabItem { Content = scroller };

        Assert.True(SettingsWindow.TryExtractLegacyTabContent(tab, out StackPanel extracted));

        // 成功形状：返回同一棵子树、先从 ScrollViewer 摘下（一个元素只能有一个父级）、页边距清零；
        // TabItem 外壳留给调用方替换，方法本身不碰。
        Assert.Same(panel, extracted);
        Assert.Null(scroller.Content);
        Assert.Equal(new Thickness(0), extracted.Margin);
        Assert.Same(scroller, tab.Content);
        Assert.Single(extracted.Children);
    });

    [Fact]
    public void TryExtractLegacyTabContentLooksThroughContentControlShell() => RunSta(() =>
    {
        // M5 起内容页 TabItem.Content 先包一层 ContentControl：提取要穿透它继续找 legacy 形状。
        var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 24) };
        panel.Children.Add(new Grid());
        var scroller = new ScrollViewer { Content = panel };
        var shell = new ContentControl { Content = scroller };
        var tab = new TabItem { Content = shell };

        Assert.True(SettingsWindow.TryExtractLegacyTabContent(tab, out StackPanel extracted));
        Assert.Same(panel, extracted);
        Assert.Null(scroller.Content);
        Assert.Equal(new Thickness(0), extracted.Margin);
    });

    [Fact]
    public void TryExtractLegacyTabContentRejectsUnexpectedShape() => RunSta(() =>
    {
        // 失败形状 1：TabItem 内容不是 ScrollViewer —— 返回 false、out 为 null、原树不动。
        var tab = new TabItem { Content = new Border() };
        Assert.False(SettingsWindow.TryExtractLegacyTabContent(tab, out StackPanel panel));
        Assert.Null(panel);
        Assert.IsType<Border>(tab.Content);

        // 失败形状 2：ScrollViewer 内容不是 StackPanel —— 同样不动原树，调用方保留旧页。
        var scroller = new ScrollViewer { Content = new Border() };
        var wrapped = new TabItem { Content = scroller };
        Assert.False(SettingsWindow.TryExtractLegacyTabContent(wrapped, out StackPanel none));
        Assert.Null(none);
        Assert.Same(scroller, wrapped.Content);
        Assert.IsType<Border>(scroller.Content);

        // null 标签按失败处理，不抛异常。
        Assert.False(SettingsWindow.TryExtractLegacyTabContent(null, out StackPanel nothing));
        Assert.Null(nothing);

        // 失败形状 3：ContentControl 里也不是 legacy 形状。
        var shell = new ContentControl { Content = new Grid() };
        var controlTab = new TabItem { Content = shell };
        Assert.False(SettingsWindow.TryExtractLegacyTabContent(controlTab, out StackPanel mismatched));
        Assert.Null(mismatched);
        Assert.IsType<Grid>(shell.Content);
    });

    [Fact]
    public void ContentPageShellExtractsCardGridIntoFixedPageHost() => RunSta(() =>
    {
        // 与 SettingsWindow.xaml 内容页同形：ContentControl > ScrollViewer > StackPanel > Grid。
        var body = new Grid { Margin = new Thickness(18, 14, 18, 14) };
        var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 24) };
        panel.Children.Add(body);
        var container = new ContentControl { Content = new ScrollViewer { Content = panel } };
        var tab = new TabItem { Content = container };
        SettingsPageDefinition definition = SettingsSectionCatalog.Find(SettingsSectionCatalog.ContentPageId);

        SettingsPageHost page = SettingsWindow.TryCreateContentPageHost(tab, container, definition, CreateContext());

        Assert.NotNull(page);
        // 页壳接管容器，卡片列表 Grid 作为页首 legacy 内容（零分区）。
        Assert.Same(page, container.Content);
        Assert.Same(body, page.Panel.Children[0]);
        Assert.Single(page.Panel.Children);
        Assert.Empty(page.Sections);
        // 固定页壳没有页级滚动：TabItem 内容仍是外层 ContentControl。
        Assert.Same(container, tab.Content);
    });

    [Fact]
    public void ContentPageShellKeepsOldTreeWhenShapeMismatches() => RunSta(() =>
    {
        var original = new Grid();
        var container = new ContentControl { Content = original };
        var tab = new TabItem { Content = container };
        SettingsPageDefinition definition = SettingsSectionCatalog.Find(SettingsSectionCatalog.ContentPageId);

        Assert.Null(SettingsWindow.TryCreateContentPageHost(tab, container, definition, CreateContext()));
        Assert.Same(original, container.Content);
    });

    [Fact]
    public void MigratedPageHostsFollowNavigationOrder() => RunSta(() =>
    {
        var window = (SettingsWindow)RuntimeHelpers.GetUninitializedObject(typeof(SettingsWindow));
        var pages = new[]
        {
            new SettingsPageHost(new SettingsPageDefinition("content", "内容", ""), CreateContext()),
            new SettingsPageHost(new SettingsPageDefinition("appearance", "外观", ""), CreateContext()),
            new SettingsPageHost(new SettingsPageDefinition("motion", "动效", ""), CreateContext()),
            new SettingsPageHost(new SettingsPageDefinition("data", "数据源", ""), CreateContext()),
            new SettingsPageHost(new SettingsPageDefinition("behavior", "行为", ""), CreateContext()),
            new SettingsPageHost(new SettingsPageDefinition("hotkeys", "热键", ""), CreateContext()),
        };
        string[] fields = { "_contentPage", "_appearancePage", "_motionPage", "_dataPage", "_behaviorPage", "_hotkeysPage" };
        for (int i = 0; i < fields.Length; i++)
        {
            typeof(SettingsWindow).GetField(fields[i], BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(window, pages[i]);
        }

        var migrated = (IEnumerable<SettingsPageHost>)typeof(SettingsWindow)
            .GetMethod("MigratedPages", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(window, null);

        // 保存校验 / Reload 遍历顺序固定为标签页顺序（内容 → 外观 → 数据源 → 行为 → 热键）；
        // 内容页零分区，遍历到它没有副作用。
        Assert.Equal(pages, migrated.ToArray());
        Assert.True(SettingsWindow.TryValidateMigratedPages(migrated, new Settings(), out string error));
        Assert.Null(error);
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
        // 行为页现在有两个三档下拉（显示模式 / 后台节省），按首项文案区分。
        ComboBox display = combos.Single(combo => combo.Items.Count == 3
            && ((ComboBoxItem)combo.Items[0]).Content as string == "仅桌面");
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
    public void AnchorRoundTripPreservesFractionalCoordinates() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Overlay.X = 1985.333333333333;
        settings.Overlay.Y = 706.6666666666666;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId),
            CreateContext(settings));
        page.CommitPendingEdits();
        Assert.Equal(1985.333333333333, settings.Overlay.X);
        Assert.Equal(706.6666666666666, settings.Overlay.Y);
        page.SyncAnchor(-12.666666666666666, 43.333333333333336, 0);
        page.CommitPendingEdits();
        Assert.Equal(-12.666666666666666, settings.Overlay.X);
        Assert.Equal(43.333333333333336, settings.Overlay.Y);
        TextBox x = FindAll<TextBox>(page).First(box => Math.Abs(box.Width - 70) < 0.1);
        x.Text = "123.5";
        page.CommitPendingEdits();
        Assert.Equal(123.5, settings.Overlay.X);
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
        Assert.Equal(4, combos.Count);
        ComboBox display = combos.Single(combo => combo.Items.Count == 3
            && ((ComboBoxItem)combo.Items[0]).Content as string == "仅桌面");
        ComboBox backgroundSaving = combos.Single(combo => combo.Items.Count == 3
            && ((ComboBoxItem)combo.Items[0]).Content as string == "关闭");
        ComboBox logLevel = combos.Single(combo => combo.Items.Count == 4);
        ComboBox monitor = combos.Single(combo => !ReferenceEquals(combo, display) && !ReferenceEquals(combo, logLevel)
            && !ReferenceEquals(combo, backgroundSaving));

        // 显示模式 / 后台节省 / 日志等级 / 显示器：改下拉就直接写回工作副本。
        display.SelectedIndex = 1;
        Assert.Equal(Settings.DisplayModeNormal, settings.Overlay.DisplayMode);
        backgroundSaving.SelectedIndex = 1;
        Assert.Equal(Settings.BackgroundSavingAnimations, settings.Behavior.BackgroundSaving);
        backgroundSaving.SelectedIndex = 2;
        Assert.Equal(Settings.BackgroundSavingAll, settings.Behavior.BackgroundSaving);
        logLevel.SelectedIndex = 3;
        Assert.Equal("Error", settings.Behavior.LogLevel);
        monitor.SelectedIndex = monitor.Items.Count - 1;
        Assert.Equal(monitor.SelectedIndex, settings.Overlay.Monitor);

        // 启动：三个开关 + 托盘关闭时「启动后最小化」禁用。
        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        Assert.Equal(4, toggles.Count);
        CardToggle autoStart = toggles.Single(toggle => toggle.Text == "开机自动启动");
        CardToggle startMin = toggles.Single(toggle => toggle.Text == "启动后最小化到托盘");
        CardToggle tray = toggles.Single(toggle => toggle.Text == "显示托盘图标");
        CardToggle sequential = toggles.Single(toggle => toggle.Text == "逐卡动画");

        // D4：逐卡动画开关写回工作副本（默认开，关掉即退回并行补位）。
        Assert.True(sequential.IsChecked);
        sequential.IsChecked = false;
        Assert.False(settings.Behavior.SequentialCardMotion);
        sequential.IsChecked = true;
        Assert.True(settings.Behavior.SequentialCardMotion);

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
        next.Overlay.DisplayMode = Settings.DisplayModeDesktop;
        next.Overlay.X = 7;
        next.Overlay.Y = 8;
        next.Style.FixedWidth = 128;
        next.Behavior.LogLevel = "Warn";
        next.Behavior.AutoStart = true;
        next.Behavior.StartMinimized = false;
        next.Behavior.TrayEnabled = true;
        next.Behavior.BackgroundSaving = Settings.BackgroundSavingAnimations;
        next.Behavior.SequentialCardMotion = false;

        page.Reload(next);
        Assert.Equal(0, display.SelectedIndex);
        Assert.Equal(1, backgroundSaving.SelectedIndex);
        Assert.Equal(2, logLevel.SelectedIndex);
        Assert.Equal("7", anchorBoxes[0].Text);
        Assert.Equal("8", anchorBoxes[1].Text);
        Assert.Equal(128, slider.Value);
        Assert.Equal("128", widthBox.Text);
        Assert.True(autoStart.IsChecked);
        Assert.False(startMin.IsChecked);
        Assert.True(tray.IsChecked);
        Assert.True(startMin.IsEnabled);
        Assert.False(sequential.IsChecked);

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

    // ==================== M3：数据源页（7 个分区 / 条件可见 / 失败保存保护） ====================

    [Fact]
    public void CatalogRegistersDataPageWithSevenSections()
    {
        SettingsPageDefinition page = SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId);
        Assert.NotNull(page);
        Assert.Equal("data", page.Id);
        Assert.Equal("数据源", page.Title);
        Assert.Equal("\uE0AD", page.IconGlyph);

        List<ISettingsSection> sections = page.Sections.Select(factory => factory(CreateContext())).ToList();
        Assert.Equal(
            new[] { "data.refresh", "data.devices", "data.gpu", "data.drives", "data.network",
                    "data.keyboard", "data.nvidia" },
            sections.Select(section => section.Id).ToArray());
        Assert.Equal(
            new[] { "刷新", "设备数据", "GPU 选择", "磁盘分区", "网卡", "键盘输入", "NVIDIA 显卡" },
            sections.Select(section => section.Title).ToArray());
        Assert.Equal(new[] { 10, 20, 30, 40, 50, 60, 70 }, sections.Select(section => section.Order).ToArray());

        // 显式注册：目录里能按 Id 查回，且三页互不串号。
        Assert.Contains(page, SettingsSectionCatalog.Pages);
        Assert.NotSame(SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId), page);
        Assert.NotSame(SettingsSectionCatalog.Find(SettingsSectionCatalog.HotkeysPageId), page);

        // GPU / 磁盘 / 网卡实现可见性契约，键盘 / NVIDIA 只隐藏自己的子选项。
        Assert.IsAssignableFrom<ISettingsSectionVisibility>(sections[2]);
        Assert.IsAssignableFrom<ISettingsSectionVisibility>(sections[3]);
        Assert.IsAssignableFrom<ISettingsSectionVisibility>(sections[4]);
        Assert.False(sections[5] is ISettingsSectionVisibility);
        Assert.False(sections[6] is ISettingsSectionVisibility);
    }

    [Fact]
    public void DataSectionsWriteBackAndReloadAllSevenPanels() => RunSta(() =>
    {
        var settings = new Settings();
        var devices = new StubDeviceSource { GpuCount = 3 };
        devices.Adapters.Add("网卡 B");
        int changed = 0;
        int clearCalls = 0;
        var statuses = new List<string>();
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings, () => changed++, status: statuses.Add, devices: devices,
                clearKeys: () => clearCalls++));

        List<ComboBox> combos = FindAll<ComboBox>(page).ToList();
        Assert.Equal(4, combos.Count);
        ComboBox refresh = combos.Single(combo => Math.Abs(combo.Width - 140) < 0.1);
        ComboBox gpu = combos.Single(combo => Math.Abs(combo.Width - 260) < 0.1);
        ComboBox adapter = combos.Single(combo => Math.Abs(combo.Width - 380) < 0.1);
        ComboBox nvidia = combos.Single(combo => Math.Abs(combo.Width - 120) < 0.1);

        // 采样间隔：下拉下标 → RefreshOptions 规范值（默认 500 = 下标 2）。
        Assert.Equal(2, refresh.SelectedIndex);
        refresh.SelectedIndex = 3;
        Assert.Equal(800, settings.Behavior.RefreshMs);
        Assert.True(changed > 0);

        // GPU：第 0 项汇总 = GpuIndex -1；选 GPU 1 写回 1（与旧 ReadUi 的下标 - 1 同口径）。
        Assert.Equal(0, gpu.SelectedIndex);
        Assert.Equal(-1, settings.Data.GpuIndex);
        gpu.SelectedIndex = 2;
        Assert.Equal(1, settings.Data.GpuIndex);

        // 网卡：第 0 项自动（空串），指定网卡写真实实例名。
        Assert.Equal(0, adapter.SelectedIndex);
        adapter.SelectedIndex = 2;
        Assert.Equal("网卡 B", settings.Data.NetworkAdapter);
        adapter.SelectedIndex = 0;
        Assert.Equal("", settings.Data.NetworkAdapter);

        // 磁盘：默认全部勾选 = 空列表（全部固定磁盘）；取消一项写白名单。
        List<CardToggle> drives = FindAll<CardToggle>(page)
            .Where(toggle => toggle.Tag is string).ToList();
        Assert.Equal(new[] { "C:", "D:" }, drives.Select(toggle => (string)toggle.Tag).ToArray());
        Assert.All(drives, toggle => Assert.True(toggle.IsChecked));
        Assert.Empty(settings.Data.DiskDrives);

        drives[0].IsChecked = false;
        Assert.Equal(new[] { "D:" }, settings.Data.DiskDrives);
        drives[0].IsChecked = true;
        Assert.Empty(settings.Data.DiskDrives);

        // 键盘：开关写回；数字框是延迟提交，非法输入保留原值并回填。
        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        CardToggle keys = toggles.Single(toggle => toggle.Text == "记录按键");
        keys.IsChecked = false;
        Assert.False(settings.Data.ShowKeyboard);
        keys.IsChecked = true;
        Assert.True(settings.Data.ShowKeyboard);

        List<TextBox> boxes = FindAll<TextBox>(page).Where(box => Math.Abs(box.Width - 60) < 0.1).ToList();
        Assert.Equal(3, boxes.Count);
        boxes[0].Text = "20";
        boxes[1].Text = "5";
        boxes[2].Text = "30";
        page.CommitPendingEdits();
        Assert.Equal(20, settings.Data.KeyHistoryCount);
        Assert.Equal(5, settings.Data.RepeatThreshold);
        Assert.Equal(30, settings.Data.MaxKeyChars);

        boxes[2].Text = "abc";
        page.CommitPendingEdits();
        Assert.Equal(30, settings.Data.MaxKeyChars);          // 半截输入不写入
        Assert.Equal("30", boxes[2].Text);                    // 回填实际生效值

        Button clear = FindAll<Button>(page).Single(button => button.Content as string == "清空记录");
        clear.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, clear));
        Assert.Equal(1, clearCalls);
        Assert.Contains("按键记录已清空", statuses);

        // NVIDIA：开关 + 采样间隔（默认 2000 = 下标 1）。
        CardToggle nvidiaToggle = toggles.Single(toggle => toggle.Text == "启用 nvidia-smi 数据");
        nvidiaToggle.IsChecked = false;
        Assert.False(settings.Data.ShowNvidia);
        Assert.Equal(1, nvidia.SelectedIndex);
        nvidia.SelectedIndex = 0;
        Assert.Equal(1000, settings.Data.NvidiaIntervalMs);

        // Reload（保存换副本 / 恢复默认 / 导入主题）：控件跟随新树，写回也落到新树。
        var next = new Settings();
        next.Behavior.RefreshMs = 2000;
        next.Data.GpuIndex = 2;
        next.Data.NetworkAdapter = "网卡 A";
        next.Data.DiskDrives = new List<string> { "C:" };
        next.Data.ShowKeyboard = false;
        next.Data.KeyHistoryCount = 9;
        next.Data.RepeatThreshold = 4;
        next.Data.MaxKeyChars = 22;
        next.Data.ShowNvidia = false;
        next.Data.NvidiaIntervalMs = 3000;

        page.Reload(next);
        Assert.Equal(5, refresh.SelectedIndex);
        Assert.Equal(3, gpu.SelectedIndex);
        Assert.Equal(1, adapter.SelectedIndex);
        Assert.False(keys.IsChecked);
        Assert.Equal("9", boxes[0].Text);
        Assert.Equal("4", boxes[1].Text);
        Assert.Equal("22", boxes[2].Text);
        Assert.False(nvidiaToggle.IsChecked);
        Assert.Equal(2, nvidia.SelectedIndex);

        // 磁盘白名单只剩 C:：C 勾选、D 未勾选（新出现的磁盘才按「全选」规则）。
        drives = FindAll<CardToggle>(page).Where(toggle => toggle.Tag is string).ToList();
        Assert.True(drives[0].IsChecked);
        Assert.False(drives[1].IsChecked);
        drives[1].IsChecked = true;                       // 勾满 = 空列表（全部固定磁盘）
        Assert.Empty(next.Data.DiskDrives);
        drives[0].IsChecked = false;                      // 只剩 D: 的白名单
        Assert.Equal(new[] { "D:" }, next.Data.DiskDrives);

        // 上下文已重绑到新树：旧树保持 Reload 前的值。
        Assert.Equal(1, settings.Data.GpuIndex);
        Assert.Empty(settings.Data.DiskDrives);
        Assert.True(settings.Data.ShowKeyboard);
        Assert.False(next.Data.ShowKeyboard);

        // 换机器 / 拔显卡 / 拔网卡后的越界值：下拉只能显示汇总 / 自动，保存时与旧 ReadUi
        // 一样归一化，不让设置树长期停留在一个界面上不存在的选择。
        var stale = new Settings();
        stale.Data.GpuIndex = 5;
        stale.Data.NetworkAdapter = "已拔掉的网卡";
        stale.Behavior.RefreshMs = 750;
        page.Reload(stale);
        Assert.Equal(0, gpu.SelectedIndex);
        page.CommitPendingEdits();
        Assert.Equal(-1, stale.Data.GpuIndex);
        Assert.Equal("", stale.Data.NetworkAdapter);
        Assert.Equal(500, stale.Behavior.RefreshMs);   // 旧 GetRefreshOptions 的兜底档位
    });

    [Fact]
    public void DataConditionalVisibilityFollowsDeviceToggles() => RunSta(() =>
    {
        var settings = new Settings();
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings));

        var gpuHost = Assert.IsType<SettingsSectionHost>(DataSectionHost(page, "data.gpu"));
        var drivesHost = Assert.IsType<SettingsSectionHost>(DataSectionHost(page, "data.drives"));
        var networkHost = Assert.IsType<SettingsSectionHost>(DataSectionHost(page, "data.network"));
        Assert.Equal(Visibility.Visible, gpuHost.Visibility);
        Assert.Equal(Visibility.Visible, drivesHost.Visibility);
        Assert.Equal(Visibility.Visible, networkHost.Visibility);

        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        CardToggle gpu = toggles.Single(toggle => toggle.Text == "GPU");
        CardToggle disk = toggles.Single(toggle => toggle.Text == "磁盘");
        CardToggle network = toggles.Single(toggle => toggle.Text == "网络");

        // GPU / 磁盘 / 网卡分区只在对应开关打开时显示（整段收起，不是灰掉）。
        gpu.IsChecked = false;
        Assert.False(settings.Data.ShowGpu);
        Assert.Equal(Visibility.Collapsed, gpuHost.Visibility);
        Assert.Equal(Visibility.Visible, drivesHost.Visibility);

        disk.IsChecked = false;
        network.IsChecked = false;
        Assert.Equal(Visibility.Collapsed, drivesHost.Visibility);
        Assert.Equal(Visibility.Collapsed, networkHost.Visibility);

        gpu.IsChecked = true;
        disk.IsChecked = true;
        network.IsChecked = true;
        Assert.Equal(Visibility.Visible, gpuHost.Visibility);
        Assert.Equal(Visibility.Visible, drivesHost.Visibility);
        Assert.Equal(Visibility.Visible, networkHost.Visibility);

        // 键盘 / NVIDIA 的子选项在开关下显示（分区本身始终可见）。
        CardToggle keys = toggles.Single(toggle => toggle.Text == "记录按键");
        Button clearKeys = FindAll<Button>(page).Single(button => button.Content as string == "清空记录");
        StackPanel keyboardRow = FindAll<StackPanel>(page)
            .Single(panel => panel.Children.Contains(clearKeys));
        StackPanel keyboardOptions = Assert.IsType<StackPanel>(LogicalTreeHelper.GetParent(keyboardRow));
        Assert.Equal(Visibility.Visible, keyboardOptions.Visibility);
        keys.IsChecked = false;
        Assert.Equal(Visibility.Collapsed, keyboardOptions.Visibility);
        Assert.Equal(Visibility.Visible, ((FrameworkElement)DataSectionHost(page, "data.keyboard")).Visibility);

        CardToggle nvidia = toggles.Single(toggle => toggle.Text == "启用 nvidia-smi 数据");
        StackPanel nvidiaOptions = FindAll<StackPanel>(page)
            .Single(panel => panel.Children.OfType<ComboBox>().Any(combo => Math.Abs(combo.Width - 120) < 0.1));
        Assert.Equal(Visibility.Visible, nvidiaOptions.Visibility);
        nvidia.IsChecked = false;
        Assert.Equal(Visibility.Collapsed, nvidiaOptions.Visibility);
        Assert.Equal(Visibility.Visible, ((FrameworkElement)DataSectionHost(page, "data.nvidia")).Visibility);

        // Reload（恢复默认 / 导入主题）必须重算可见性，不能停在旧开关的状态。
        var next = new Settings();
        next.Data.ShowGpu = false;
        next.Data.ShowDisk = false;
        next.Data.ShowNetwork = false;
        next.Data.ShowKeyboard = false;
        next.Data.ShowNvidia = false;
        page.Reload(next);

        Assert.Equal(Visibility.Collapsed, gpuHost.Visibility);
        Assert.Equal(Visibility.Collapsed, drivesHost.Visibility);
        Assert.Equal(Visibility.Collapsed, networkHost.Visibility);
        Assert.Equal(Visibility.Collapsed, keyboardOptions.Visibility);
        Assert.Equal(Visibility.Collapsed, nvidiaOptions.Visibility);

        next.Data.ShowGpu = true;
        page.Reload(next);
        Assert.Equal(Visibility.Visible, gpuHost.Visibility);
    });

    [Fact]
    public void DataDeviceFailureKeepsGpuAndAdapterAndWritesAvailableDrives() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Data.GpuIndex = 2;
        settings.Data.NetworkAdapter = "网卡 A";
        settings.Data.DiskDrives = new List<string> { "C:" };

        var devices = new StubDeviceSource { GpuCount = 3, Failed = true };
        devices.Adapters.Add("网卡 B");
        int statuses = 0;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings, status: _ => statuses++, devices: devices));

        // 失败轮的占位项：GPU 下拉按设置值补齐（下标 3 = GpuIndex 2），网卡只保留原值与自动。
        ComboBox gpu = FindAll<ComboBox>(page).Single(combo => Math.Abs(combo.Width - 260) < 0.1);
        Assert.Equal(3, gpu.SelectedIndex);
        Assert.Contains("正在检测", gpu.SelectedItem as string);

        ComboBox adapter = FindAll<ComboBox>(page).Single(combo => Math.Abs(combo.Width - 380) < 0.1);
        Assert.Equal(1, adapter.SelectedIndex);
        Assert.Equal("网卡 A", adapter.SelectedItem as string);

        // 磁盘快照本身可用：其它设备失败不回滚磁盘，面板勾选仍按真实选择写回（I-1）。
        List<CardToggle> drives = FindAll<CardToggle>(page).Where(toggle => toggle.Tag is string).ToList();
        Assert.True(drives[0].IsChecked);
        Assert.False(drives[1].IsChecked);

        // 用户点击占位项 / 其它网卡 / 新磁盘：GPU 与网卡保持原值；磁盘快照可用所以照常写回，
        // 勾满两项 = 全部固定磁盘（空列表），这正是旧 ReadUi 的面板口径。
        gpu.SelectedIndex = 1;
        adapter.SelectedIndex = 0;
        drives[1].IsChecked = true;
        Assert.Equal(2, settings.Data.GpuIndex);
        Assert.Equal("网卡 A", settings.Data.NetworkAdapter);
        Assert.Empty(settings.Data.DiskDrives);

        // 保存前页级 Commit 再收口一次：GPU / 网卡恢复保护值，磁盘写面板勾选（I-1）。
        page.CommitPendingEdits();
        Assert.Equal(2, settings.Data.GpuIndex);
        Assert.Equal("网卡 A", settings.Data.NetworkAdapter);
        Assert.Empty(settings.Data.DiskDrives);
        Assert.Equal(0, statuses);   // 失败状态行由宿主负责，分区不重复刷

        // 保存链路克隆出来的树仍带原 GPU / 网卡值；磁盘是面板全选，不会被占位覆盖。
        Assert.True(SettingsWindow.TryClone(settings, out Settings saved, out string cloneError), cloneError);
        Assert.Equal(2, saved.Data.GpuIndex);
        Assert.Equal("网卡 A", saved.Data.NetworkAdapter);
        Assert.Empty(saved.Data.DiskDrives);
    });

    [Fact]
    public void DataDeviceFailureWithUnavailableDriveSnapshotKeepsWhitelist() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Data.GpuIndex = 2;
        settings.Data.NetworkAdapter = "网卡 A";
        settings.Data.DiskDrives = new List<string> { "C:", "D:" };

        var devices = new StubDeviceSource
        {
            GpuCount = 3,
            Failed = true,
            DriveSnapshotAvailable = false,
        };
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings, devices: devices));

        // 磁盘快照不可用：面板只有装载白名单 + 占位，保存必须原样保留白名单（I-1 的另一半）。
        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        Assert.Contains(toggles, toggle => toggle.Text == "固定磁盘正在检测…");
        Assert.DoesNotContain(toggles, toggle => toggle.Text == "未检测到固定磁盘");
        Assert.Contains(toggles, toggle => toggle.Tag as string == "C:" && toggle.IsChecked == true);

        page.CommitPendingEdits();
        Assert.Equal(new[] { "C:", "D:" }, settings.Data.DiskDrives);
        Assert.Equal(2, settings.Data.GpuIndex);
        Assert.Equal("网卡 A", settings.Data.NetworkAdapter);
    });

    [Fact]
    public void DataFailureSettledAfterEditsKeepsThoseEditsOnSave() => RunSta(() =>
    {
        var settings = new Settings();
        var devices = new StubDeviceSource { GpuCount = 3 };
        devices.Adapters.Add("网卡 B");
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings, devices: devices));

        ComboBox gpu = FindAll<ComboBox>(page).Single(combo => Math.Abs(combo.Width - 260) < 0.1);
        ComboBox adapter = FindAll<ComboBox>(page).Single(combo => Math.Abs(combo.Width - 380) < 0.1);
        gpu.SelectedIndex = 2;       // GPU 1
        adapter.SelectedIndex = 2;   // 网卡 B
        Assert.Equal(1, settings.Data.GpuIndex);
        Assert.Equal("网卡 B", settings.Data.NetworkAdapter);

        // 失败在装载之后才落定（后台回填时才发现）：保护值取失败落定前的面板值，
        // 不是装载值；失败前已经改过的有效选择不能被回滚掉（旧 ApplyDeviceSnapshots 语义）。
        devices.Failed = true;
        page.RefreshDeviceOptions();
        page.CommitPendingEdits();
        Assert.Equal(1, settings.Data.GpuIndex);
        Assert.Equal("网卡 B", settings.Data.NetworkAdapter);
    });

    [Fact]
    public void DataKeyboardClearButtonDisabledWithoutHandler() => RunSta(() =>
    {
        var settings = new Settings();
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings));   // 未注入 ClearKeys：宿主没有清空能力

        Button clear = FindAll<Button>(page).Single(button => button.Content as string == "清空记录");
        Assert.False(clear.IsEnabled);
        Assert.Equal("按键记录不可用", clear.ToolTip as string);
        Assert.True(ToolTipService.GetShowOnDisabled(clear));
    });

    [Fact]
    public void DeviceFailureStatusTextMentionsDrivesOnlyWhenPreserved()
    {
        Assert.Equal("设备列表暂不可用：本次保存会保留原来的 GPU / 网卡选择。",
            SettingsWindow.DeviceFailureStatusText(driveWhitelistPreserved: false));
        Assert.Contains("GPU / 网卡 / 磁盘",
            SettingsWindow.DeviceFailureStatusText(driveWhitelistPreserved: true));
    }

    [Fact]
    public void DataColdDriveSnapshotShowsPlaceholderAndKeepsWhitelist() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Data.DiskDrives = new List<string> { "D:" };
        var devices = new StubDeviceSource { DriveSnapshotAvailable = false };
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings, devices: devices));

        // 冷缓存：白名单原样摆出来（禁用、勾选），再加一条「正在检测」占位；绝不显示「未检测到」。
        List<CardToggle> toggles = FindAll<CardToggle>(page).ToList();
        CardToggle detecting = toggles.Single(toggle => toggle.Text == "固定磁盘正在检测…");
        Assert.False(detecting.IsEnabled);
        Assert.False(detecting.IsChecked);
        CardToggle whitelisted = toggles.Single(toggle => toggle.Tag as string == "D:");
        Assert.True(whitelisted.IsChecked);
        Assert.False(whitelisted.IsEnabled);
        Assert.DoesNotContain(toggles, toggle => toggle.Text == "未检测到固定磁盘");

        // 占位期间保存：白名单原样保留，不会被「全选 = 空列表」或占位项冲掉。
        page.CommitPendingEdits();
        Assert.Equal(new[] { "D:" }, settings.Data.DiskDrives);

        // 后台快照到位：只重填选项（面板现有勾选优先），不把占位写进设置树。
        devices.DriveSnapshotAvailable = true;
        page.RefreshDeviceOptions();
        List<CardToggle> drives = FindAll<CardToggle>(page).Where(toggle => toggle.Tag is string).ToList();
        Assert.Equal(new[] { "C:", "D:" }, drives.Select(toggle => (string)toggle.Tag).ToArray());
        Assert.False(drives[0].IsChecked);
        Assert.True(drives[1].IsChecked);
        Assert.Equal(new[] { "D:" }, settings.Data.DiskDrives);

        // 回填后用户勾满 = 空列表（全部固定磁盘），取消一项 = 白名单。
        drives[0].IsChecked = true;
        Assert.Empty(settings.Data.DiskDrives);
        drives[0].IsChecked = false;
        Assert.Equal(new[] { "D:" }, settings.Data.DiskDrives);
    });

    [Fact]
    public void DataNetworkRefreshButtonRequestsBackgroundRequery() => RunSta(() =>
    {
        var settings = new Settings();
        var devices = new StubDeviceSource();
        devices.Adapters.Add("网卡 B");
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId),
            CreateContext(settings, devices: devices));

        ComboBox adapter = FindAll<ComboBox>(page).Single(combo => Math.Abs(combo.Width - 380) < 0.1);
        Assert.Equal(0, adapter.SelectedIndex);
        adapter.SelectedIndex = 2;   // 用户先选网卡 B
        Assert.Equal("网卡 B", settings.Data.NetworkAdapter);

        Button refresh = FindAll<Button>(page).Single(button => button.Content as string == "刷新");
        refresh.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, refresh));

        // 刷新走后台重查：点击只触发请求 + 按旧快照回填，不在 UI 线程等 PDH。
        Assert.Equal(1, devices.AdapterRefreshes);
        Assert.Equal(2, adapter.SelectedIndex);
        Assert.Equal("网卡 B", settings.Data.NetworkAdapter);

        // 重查本身失败（失败位在 Fill 时落定）：保护值取点击前的选择，保存不能回滚到装载值。
        devices.Failed = true;
        refresh.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, refresh));
        page.CommitPendingEdits();
        Assert.Equal("网卡 B", settings.Data.NetworkAdapter);
    });

    // ==================== 外观页（M4a 高级 / M4b 动效 + 卡片细节） ====================

    [Fact]
    public void CatalogRegistersAppearancePageWithMarkdownInVisualOrder()
    {
        SettingsPageDefinition page = SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId);
        Assert.NotNull(page);
        Assert.Equal("appearance", page.Id);
        Assert.Equal("外观", page.Title);
        Assert.Equal("\uE1DD", page.IconGlyph);

        List<ISettingsSection> sections = page.Sections.Select(factory => factory(CreateContext())).ToList();
        Assert.Equal(12, sections.Count);
        Assert.Collection(sections,
            section =>
            {
                Assert.Equal("appearance.theme", section.Id);
                Assert.Equal("主题", section.Title);
                Assert.Equal(10, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.palette", section.Id);
                Assert.Equal("配色方案", section.Title);
                Assert.Equal(11, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.cards", section.Id);
                Assert.Equal("卡片", section.Title);
                Assert.Equal(12, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                // C3：布局是几何分区，必须排在「卡片」(12) 与「文字」(15) 之间，不能并进卡片分区。
                Assert.Equal("appearance.layout", section.Id);
                Assert.Equal("布局", section.Title);
                Assert.Equal(13, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.text", section.Id);
                Assert.Equal("文字", section.Title);
                Assert.Equal(15, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.markdown", section.Id);
                Assert.Equal("Markdown", section.Title);
                Assert.Equal(18, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.cli", section.Id);
                Assert.Equal("CLI 交互面板", section.Title);
                Assert.Equal(20, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.background", section.Id);
                Assert.Equal("背景", section.Title);
                Assert.Equal(30, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.decoration", section.Id);
                Assert.Equal("装饰", section.Title);
                Assert.Equal(40, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.contour", section.Id);
                Assert.Equal("等高线", section.Title);
                Assert.Equal(50, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.details", section.Id);
                Assert.Equal("卡片细节", section.Title);
                Assert.Equal(70, section.Order);
                Assert.False(section.IsFlat);
            },
            section =>
            {
                Assert.Equal("appearance.advanced", section.Id);
                Assert.Equal("高级", section.Title);
                Assert.Equal(90, section.Order);
                Assert.False(section.IsFlat);
            });

        // 显式注册：能按 Id 查回，且不与其它页串号。
        Assert.Contains(page, SettingsSectionCatalog.Pages);
        Assert.NotSame(SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId), page);
    }

    [Fact]
    public void AppearancePageHostCreatesElevenSectionsWithoutLegacy() => RunSta(() =>
    {
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), CreateContext());

        // 外观页没有 legacy 子树，Markdown 排在文字之后；动效使用独立页面。
        Assert.Equal(12, page.Panel.Children.Count);
        Assert.Equal(new[]
                     {
                         "appearance.theme", "appearance.palette", "appearance.cards", "appearance.layout",
                         "appearance.text", "appearance.markdown", "appearance.cli", "appearance.background",
                         "appearance.decoration", "appearance.contour",
                         "appearance.details", "appearance.advanced",
                     },
                     page.Sections.Select(host => host.Section.Id).ToArray());
        Assert.All(page.Sections, host => Assert.IsType<SettingsSectionHost>(host));
        for (int i = 0; i < page.Sections.Count; i++)
            Assert.Same(page.Sections[i], page.Panel.Children[i]);

        // 等高线迁移前嵌在「装饰」折叠组里：同级化后用外边距补回嵌套时多出的组间距，
        // 这条几何契约直接锁住（页顶 / 中段 / 页底截图逐字节一致的另一半证据）。
        var contour = (SettingsSectionHost)page.Sections
            .Single(host => host.Section.Id == "appearance.contour");
        Assert.Equal(new Thickness(0, -12, 0, 24), contour.Margin);
    });

    [Fact]
    public void AppearanceAdvancedWritesBackAndReloadsGlassFields() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Acrylic = false;
        settings.Style.GlassMode = "System";
        settings.Style.GlassSource = "Auto";
        settings.Style.BlurRadius = 18;
        settings.Style.BlurFps = 10;

        int changes = 0;
        int appearanceChanges = 0;
        int hubNotifies = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        // 跨分区联动（系统亚克力 → 圆角行灰掉）走页内可见性枢纽；描边选项已迁进
        // appearance.text（M4d），窗口不再需要按树重算 legacy 控件。
        context.VisibilityHub.Changed += (sender, args) => hubNotifies++;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject advanced = SectionBody(page, "appearance.advanced");

        CardToggle acrylic = Assert.Single(FindAll<CardToggle>(advanced));
        ComboBox mode = FindAll<ComboBox>(advanced)
            .Single(combo => (combo.Items[0] as ComboBoxItem)?.Tag as string == "System");
        ComboBox source = FindAll<ComboBox>(advanced)
            .Single(combo => (combo.Items[0] as ComboBoxItem)?.Tag as string == "Auto");
        ComboBox lens = FindAll<ComboBox>(advanced)
            .Single(combo => (combo.Items[0] as ComboBoxItem)?.Tag as string == "Off");
        List<Slider> sliders = FindAll<Slider>(advanced).ToList();
        Assert.Equal(2, sliders.Count);
        Slider blur = sliders.Single(slider => Math.Abs(slider.Maximum - 60) < 0.1);
        Slider fps = sliders.Single(slider => Math.Abs(slider.Maximum - 30) < 0.1);
        TextBox blurBox = NumberBoxOf(blur);
        TextBox fpsBox = NumberBoxOf(fps);

        // 初始装载：控件跟随设置树。
        Assert.False(acrylic.IsChecked);
        Assert.Equal(0, mode.SelectedIndex);
        Assert.Equal(0, source.SelectedIndex);
        Assert.Equal(0, lens.SelectedIndex);
        Assert.Equal(18, blur.Value);
        Assert.Equal(10, fps.Value);
        Assert.Equal("18", blurBox.Text);
        Assert.Equal("10", fpsBox.Text);

        // 毛玻璃开关 → 写回 Acrylic；玻璃是外观，只走 AppearanceChanged（C-1：不许走 Changed）。
        acrylic.IsChecked = true;
        Assert.True(settings.Style.Acrylic);
        Assert.True(appearanceChanges > 0);
        Assert.Equal(0, changes);
        Assert.True(EffectiveVisible(mode));   // 选项整段展开

        // 玻璃实现 / 取图方式 → 写回规范化值。
        mode.SelectedIndex = 1;
        Assert.Equal("DesktopFeed", settings.Style.GlassMode);
        Assert.True(EffectiveVisible(source));
        source.SelectedIndex = 1;
        Assert.Equal("Gpu", settings.Style.GlassSource);
        lens.SelectedIndex = 1;
        Assert.Equal("Cpu", settings.Style.GlassLens);
        TextBlock modeHint = FindAll<TextBlock>(advanced).Single(block => block.Text.Contains("卡片后方取样"));
        Assert.True(EffectiveVisible(modeHint));

        // 滑块 → 设置树 + 数字框同步。
        blur.Value = 26;
        Assert.Equal(26, settings.Style.BlurRadius);
        Assert.Equal("26", blurBox.Text);
        fps.Value = 12;
        Assert.Equal(12, settings.Style.BlurFps);
        Assert.Equal("12", fpsBox.Text);

        // 数字框是延迟提交：直接点保存时由 CommitPendingEdits 收下，且不触发标脏 / 清主题身份。
        int changesBeforeCommit = changes;
        int appearanceBeforeCommit = appearanceChanges;
        blurBox.Text = "42";
        fpsBox.Text = "8";
        page.CommitPendingEdits();
        Assert.Equal(42, settings.Style.BlurRadius);
        Assert.Equal(42, blur.Value);
        Assert.Equal(8, settings.Style.BlurFps);
        Assert.Equal(8, fps.Value);
        Assert.Equal(changesBeforeCommit, changes);
        Assert.Equal(appearanceBeforeCommit, appearanceChanges);

        // Reload（保存换副本 / 恢复默认 / 导入主题都走这条）：控件与新树一致，旧树不变。
        var next = new Settings();
        next.Style.Acrylic = true;
        next.Style.GlassMode = "Compat";
        next.Style.GlassSource = "Cpu";
        next.Style.GlassLens = "Gpu";
        next.Style.BlurRadius = 7;
        next.Style.BlurFps = 5;
        page.Reload(next);

        Assert.True(acrylic.IsChecked);
        Assert.Equal(2, mode.SelectedIndex);
        Assert.Equal(2, source.SelectedIndex);
        Assert.Equal(2, lens.SelectedIndex);
        Assert.Equal(7, blur.Value);
        Assert.Equal(5, fps.Value);
        Assert.Equal("7", blurBox.Text);
        Assert.Equal("5", fpsBox.Text);
        Assert.True(EffectiveVisible(blur));    // 兼容实现可调
        Assert.False(EffectiveVisible(source)); // 兼容实现不抓屏
        Assert.False(source.IsEnabled);
        Assert.Equal(42, settings.Style.BlurRadius);  // 旧树保持原值

        // Reload 后继续编辑必须写进新树，而不是保存前的旧树。
        acrylic.IsChecked = false;
        Assert.False(next.Style.Acrylic);
        Assert.True(settings.Style.Acrylic);

        // 每次玻璃联动都要广播给页内分区（背景分区据此灰掉「角处理」行）。
        Assert.True(hubNotifies > 0);

        // 外观·高级没有额外校验规则：保存前 Validate 不挡保存。
        Assert.Null(page.Validate(next));
    });

    [Fact]
    public void AppearanceAdvancedVisibilityFollowsAcrylicAndGlassMode() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Acrylic = true;
        settings.Style.GlassMode = "System";
        settings.Style.GlassSource = "Auto";

        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), CreateContext(settings));
        DependencyObject advanced = SectionBody(page, "appearance.advanced");

        CardToggle acrylic = Assert.Single(FindAll<CardToggle>(advanced));
        ComboBox mode = FindAll<ComboBox>(advanced)
            .Single(combo => (combo.Items[0] as ComboBoxItem)?.Tag as string == "System");
        ComboBox source = FindAll<ComboBox>(advanced)
            .Single(combo => (combo.Items[0] as ComboBoxItem)?.Tag as string == "Auto");
        ComboBox lens = FindAll<ComboBox>(advanced)
            .Single(combo => (combo.Items[0] as ComboBoxItem)?.Tag as string == "Off");
        List<Slider> sliders = FindAll<Slider>(advanced).ToList();
        Slider blur = sliders.Single(slider => Math.Abs(slider.Maximum - 60) < 0.1);
        Slider fps = sliders.Single(slider => Math.Abs(slider.Maximum - 30) < 0.1);
        TextBlock modeHint = FindAll<TextBlock>(advanced).Single(block => block.Text.Contains("由系统绘制"));

        // 系统亚克力：模糊强度 / 帧率 / 取图方式都不可调，提示解释「由系统决定」。
        Assert.True(EffectiveVisible(acrylic));
        Assert.False(EffectiveVisible(blur));
        Assert.False(EffectiveVisible(fps));
        Assert.False(EffectiveVisible(source));
        Assert.False(EffectiveVisible(lens));
        Assert.Contains("模糊与帧率不可调", modeHint.Text);

        // 桌面取样：模糊 / 帧率可调，取图方式与边缘折射出现，提示说明截图不可见。
        mode.SelectedIndex = 1;
        Assert.True(EffectiveVisible(blur));
        Assert.True(EffectiveVisible(fps));
        Assert.True(EffectiveVisible(source));
        Assert.True(EffectiveVisible(lens));
        Assert.True(source.IsEnabled);
        Assert.True(lens.IsEnabled);
        Assert.Contains("截图与录屏看不到卡片", modeHint.Text);

        // 兼容：可调模糊 / 帧率，但不抓屏，所以不显示取图方式。
        mode.SelectedIndex = 2;
        Assert.True(EffectiveVisible(blur));
        Assert.True(EffectiveVisible(fps));
        Assert.False(EffectiveVisible(source));
        Assert.False(EffectiveVisible(lens));
        Assert.False(source.IsEnabled);
        Assert.Contains("抓取卡片后方画面并模糊", modeHint.Text);

        // 关掉毛玻璃：整段选项隐藏；重新打开后仍按当前模式显示。
        acrylic.IsChecked = false;
        Assert.False(EffectiveVisible(mode));
        Assert.False(EffectiveVisible(blur));
        acrylic.IsChecked = true;
        Assert.True(EffectiveVisible(blur));
    });

    [Fact]
    public void AppearanceMotionWritesBackAndReloadsStyleAndBehavior() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.MotionProfile = "Industrial";
        settings.Style.TextEffect = "Particle";
        settings.Style.TextParticleSize = 1.5;
        settings.Style.TextParticleCount = 800;
        settings.Style.TextParticleSpeed = 1.2;
        settings.Style.TextParticleNearest = true;
        settings.Style.TextParticleGeometry = false;
        settings.Style.LoopEffect = "Pulse";
        settings.Style.LoopDurationMs = 4000;
        settings.Style.LoopAmplitude = 0.2;
        settings.Style.LoopPulseThickness = 3;
        settings.Style.LoopScanlineThickness = 2;
        settings.Style.ContourSpeed = 1.5;
        settings.Behavior.IntroEnabled = false;
        settings.Behavior.ReduceMotion = false;
        settings.Behavior.OverallMotion = true;
        settings.Behavior.CardSlide = "Follow";
        settings.Behavior.WelcomeText = "Hi";
        settings.Behavior.TypeSpeedMs = 40;
        settings.Behavior.CursorStyle = "Bar";
        settings.Behavior.CursorBlink = false;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.MotionPageId), context);
        DependencyObject motion = SectionBody(page, "appearance.motion");

        CardToggle intro = ToggleByText(motion, "启动时播放打字动画");
        CardToggle reduce = ToggleByText(motion, "减少动效");
        CardToggle overall = ToggleByText(motion, "显示和隐藏全部时播放整体动效");
        CardToggle nearest = ToggleByText(motion, "就近分配目标");
        CardToggle geometry = ToggleByText(motion, "几何采样");
        CardToggle blink = ToggleByText(motion, "光标闪烁");
        ComboBox cardSlide = ComboByTag(motion, "Follow");
        ComboBox textEffect = ComboByTag(motion, "Particle");
        ComboBox motionProfile = ComboByTag(motion, "Off");
        ComboBox loopEffect = ComboByTag(motion, "Contour");
        ComboBox cursorStyle = ComboByTag(motion, "Outline");
        TextBox welcome = FindAll<TextBox>(motion).Single(box => box.Text == "Hi");
        TextBox typeSpeed = FindAll<TextBox>(motion).Single(box => box.Text == "40");

        Slider particleSize = SliderByRange(motion, 0.8, 4.0);
        Slider particleCount = SliderByRange(motion, 200, 3000);
        Slider particleSpeed = SliderByRange(motion, 0.2, 4.0);
        Slider duration = SliderByRange(motion, 600, 20000);
        Slider pulse = SliderByRange(motion, 1, 8);
        Slider scanline = SliderByRange(motion, 1, 10);
        Slider amplitude = SliderByRange(motion, 0.02, 0.8);
        Slider contourSpeed = SliderByRange(motion, 0.1, 4.0);

        // 初始装载：控件跟随设置树（Style.* 与 Behavior.* 两类字段）。
        Assert.False(intro.IsChecked);
        Assert.False(reduce.IsChecked);
        Assert.True(overall.IsChecked);
        Assert.Equal(3, cardSlide.SelectedIndex);
        Assert.Equal(1, textEffect.SelectedIndex);
        Assert.Equal(1, motionProfile.SelectedIndex);
        Assert.Equal(3, loopEffect.SelectedIndex);
        Assert.Equal(2, cursorStyle.SelectedIndex);
        Assert.Equal("Hi", welcome.Text);
        Assert.Equal("40", typeSpeed.Text);
        Assert.True(nearest.IsChecked);
        Assert.False(geometry.IsChecked);
        Assert.False(blink.IsChecked);
        Assert.Equal(1.5, particleSize.Value);
        Assert.Equal(800, particleCount.Value);
        Assert.Equal(1.2, particleSpeed.Value);
        Assert.Equal(4000, duration.Value);
        Assert.Equal(3, pulse.Value);
        Assert.Equal(2, scanline.Value);
        Assert.Equal(0.2, amplitude.Value);
        Assert.Equal(1.5, contourSpeed.Value);

        // 开关 / 下拉 → 写回 Behavior / Style；这些控件在旧页都订阅了 UiChanged，
        // 所以只走 AppearanceChanged（标脏 + 清主题身份 + 重建预览，C-1），不叠加 Changed。
        intro.IsChecked = true;
        Assert.True(settings.Behavior.IntroEnabled);
        reduce.IsChecked = true;
        Assert.True(settings.Behavior.ReduceMotion);
        overall.IsChecked = false;
        Assert.False(settings.Behavior.OverallMotion);
        blink.IsChecked = true;
        Assert.True(settings.Behavior.CursorBlink);
        nearest.IsChecked = false;
        Assert.False(settings.Style.TextParticleNearest);
        geometry.IsChecked = true;
        Assert.True(settings.Style.TextParticleGeometry);
        cardSlide.SelectedIndex = 1;
        Assert.Equal("Left", settings.Behavior.CardSlide);
        textEffect.SelectedIndex = 0;
        Assert.Equal("None", settings.Style.TextEffect);
        motionProfile.SelectedIndex = 2;
        Assert.Equal("Cut", settings.Style.MotionProfile);
        loopEffect.SelectedIndex = 1;
        Assert.Equal("Breath", settings.Style.LoopEffect);
        cursorStyle.SelectedIndex = 0;
        Assert.Equal("None", settings.Behavior.CursorStyle);
        Assert.Equal(0, changes);
        Assert.True(appearanceChanges > 0);

        // 欢迎语 / 速度是唯一例外：旧页这两个框没有任何事件订阅（保存 ReadUi 时才读），
        // 分区化后立即写回但只标脏——输入文案不能清掉用户的主题 / 外观包身份（阶段 2 修复 round 1）。
        int appearanceBeforeText = appearanceChanges;
        int changesBeforeText = changes;
        welcome.Text = "  Hey  ";
        Assert.Equal("Hey", settings.Behavior.WelcomeText);
        Assert.Equal(changesBeforeText + 1, changes);
        Assert.Equal(appearanceBeforeText, appearanceChanges);
        typeSpeed.Text = "2";
        Assert.Equal(8, settings.Behavior.TypeSpeedMs);
        Assert.Equal(changesBeforeText + 2, changes);
        Assert.Equal(appearanceBeforeText, appearanceChanges);
        typeSpeed.Text = "50";
        Assert.Equal(50, settings.Behavior.TypeSpeedMs);
        Assert.Equal(changesBeforeText + 3, changes);
        Assert.Equal(appearanceBeforeText, appearanceChanges);

        // 滑块 → 设置树（按旧 ReadUi 的取整口径：两位小数 / 整数）。
        particleSize.Value = 2.5;
        Assert.Equal(2.5, settings.Style.TextParticleSize);
        particleCount.Value = 950;
        Assert.Equal(950, settings.Style.TextParticleCount);
        particleSpeed.Value = 2.0;
        Assert.Equal(2.0, settings.Style.TextParticleSpeed);
        duration.Value = 5000;
        Assert.Equal(5000, settings.Style.LoopDurationMs);
        pulse.Value = 4;
        Assert.Equal(4, settings.Style.LoopPulseThickness);
        scanline.Value = 5;
        Assert.Equal(5, settings.Style.LoopScanlineThickness);
        amplitude.Value = 0.3;
        Assert.Equal(0.3, settings.Style.LoopAmplitude);
        contourSpeed.Value = 2.5;
        Assert.Equal(2.5, settings.Style.ContourSpeed);

        // 数字框是延迟提交：直接点保存时由 CommitPendingEdits 收下，且不触发标脏 / 清主题身份。
        int appearanceBeforeCommit = appearanceChanges;
        TextBox particleSizeBox = NumberBoxOf(particleSize);
        particleSizeBox.Text = "2.2";
        page.CommitPendingEdits();
        Assert.Equal(2.2, settings.Style.TextParticleSize);
        Assert.Equal(2.2, particleSize.Value);
        Assert.Equal("2.2", particleSizeBox.Text);
        Assert.Equal(appearanceBeforeCommit, appearanceChanges);

        // Reload（保存换副本 / 恢复默认 / 导入主题都走这条）：控件与新树一致，旧树不变。
        var next = new Settings();
        next.Style.MotionProfile = "Cut";
        next.Style.TextEffect = "None";
        next.Style.TextParticleSize = 1.1;
        next.Style.TextParticleCount = 700;
        next.Style.TextParticleSpeed = 0.5;
        next.Style.TextParticleNearest = false;
        next.Style.TextParticleGeometry = true;
        next.Style.LoopEffect = "Contour";
        next.Style.LoopDurationMs = 1000;
        next.Style.LoopAmplitude = 0.05;
        next.Style.LoopPulseThickness = 6;
        next.Style.LoopScanlineThickness = 7;
        next.Style.ContourSpeed = 0.5;
        next.Behavior.IntroEnabled = true;
        next.Behavior.ReduceMotion = true;
        next.Behavior.OverallMotion = false;
        next.Behavior.CardSlide = "Right";
        next.Behavior.WelcomeText = "Welcome Back";
        next.Behavior.TypeSpeedMs = 20;
        next.Behavior.CursorStyle = "Underline";
        next.Behavior.CursorBlink = true;
        page.Reload(next);

        Assert.True(intro.IsChecked);
        Assert.True(reduce.IsChecked);
        Assert.False(overall.IsChecked);
        Assert.Equal(2, cardSlide.SelectedIndex);
        Assert.Equal(0, textEffect.SelectedIndex);
        Assert.Equal(2, motionProfile.SelectedIndex);
        Assert.Equal(4, loopEffect.SelectedIndex);
        Assert.Equal(3, cursorStyle.SelectedIndex);
        Assert.Equal("Welcome Back", welcome.Text);
        Assert.Equal("20", typeSpeed.Text);
        Assert.False(nearest.IsChecked);
        Assert.True(geometry.IsChecked);
        Assert.True(blink.IsChecked);
        Assert.Equal(1.1, particleSize.Value);
        Assert.Equal(700, particleCount.Value);
        Assert.Equal(0.5, particleSpeed.Value);
        Assert.Equal(1000, duration.Value);
        Assert.Equal(6, pulse.Value);
        Assert.Equal(7, scanline.Value);
        Assert.Equal(0.05, amplitude.Value);
        Assert.Equal(0.5, contourSpeed.Value);
        Assert.Equal(2.2, settings.Style.TextParticleSize);  // 旧树保持原值

        // Reload 后继续编辑必须写进新树，而不是保存前的旧树。
        loopEffect.SelectedIndex = 3;
        Assert.Equal("Pulse", next.Style.LoopEffect);
        Assert.Equal("Breath", settings.Style.LoopEffect);

        // 外观·动效没有额外校验规则：保存前 Validate 不挡保存。
        Assert.Null(page.Validate(next));
    });

    /// <summary>
    /// 阶段 2 M4b 修复 round 1：欢迎语 / 速度在旧页没有事件订阅，分区化后立即写回也只能走
    /// <see cref="SettingsSectionContext.Changed"/>——若接到 AppearanceChanged，输入文案会清掉
    /// <c>Style.ThemeName</c> / <c>Style.AppearanceId</c> 并随保存落盘。
    /// </summary>
    [Fact]
    public void AppearanceMotionIntroTextOnlyMarksDirtyAndKeepsThemeIdentity() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.ThemeName = "终末地";
        settings.Style.AppearanceId = "endfield";
        settings.Behavior.WelcomeText = "Hello";
        settings.Behavior.TypeSpeedMs = 30;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.MotionPageId), context);
        DependencyObject motion = SectionBody(page, "appearance.motion");

        TextBox welcome = FindAll<TextBox>(motion).Single(box => box.Text == "Hello");
        TextBox typeSpeed = FindAll<TextBox>(motion).Single(box => box.Text == "30");

        welcome.Text = "  Hi  ";
        typeSpeed.Text = "45";

        Assert.Equal("Hi", settings.Behavior.WelcomeText);
        Assert.Equal(45, settings.Behavior.TypeSpeedMs);
        Assert.Equal(2, changes);
        Assert.Equal(0, appearanceChanges);
        // 主题 / 外观包身份必须原样保留（回归点：M4b 首版走 AppearanceChanged 会清空）。
        Assert.Equal("终末地", settings.Style.ThemeName);
        Assert.Equal("endfield", settings.Style.AppearanceId);
    });

    [Fact]
    public void AppearanceMotionVisibilityFollowsMotionAndLoopState() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.MotionProfile = "Current";
        settings.Style.TextEffect = "None";
        settings.Style.LoopEffect = "None";
        settings.Behavior.IntroEnabled = true;
        settings.Behavior.ReduceMotion = false;

        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.MotionPageId), CreateContext(settings));
        DependencyObject motion = SectionBody(page, "appearance.motion");

        CardToggle intro = ToggleByText(motion, "启动时播放打字动画");
        CardToggle reduce = ToggleByText(motion, "减少动效");
        CardToggle overall = ToggleByText(motion, "显示和隐藏全部时播放整体动效");
        ComboBox cardSlide = ComboByTag(motion, "Follow");
        ComboBox textEffect = ComboByTag(motion, "Particle");
        ComboBox motionProfile = ComboByTag(motion, "Off");
        ComboBox loopEffect = ComboByTag(motion, "Contour");
        TextBox welcome = FindAll<TextBox>(motion).Single(box => box.Text == "Welcome Back");
        Slider particleSize = SliderByRange(motion, 0.8, 4.0);
        CardFormRow durationRow = RowByLabel(motion, "循环时长");
        CardFormRow amplitudeRow = RowByLabel(motion, "呼吸幅度");
        CardFormRow pulseRow = RowByLabel(motion, "脉冲粗细");
        CardFormRow scanlineRow = RowByLabel(motion, "扫描线粗细");
        CardFormRow contourSpeedRow = RowByLabel(motion, "变化速度");

        // 默认（无粒子、动效开）：启动动画入口与选项组可见，粒子面板 / 说明隐藏。
        Assert.True(EffectiveVisible(intro));
        Assert.True(EffectiveVisible(welcome));
        Assert.False(EffectiveVisible(particleSize));

        // 粒子聚字：启动打字动画入口收起，粒子参数面板出现。
        textEffect.SelectedIndex = 1;
        Assert.False(EffectiveVisible(intro));
        Assert.False(EffectiveVisible(welcome));
        Assert.True(EffectiveVisible(particleSize));
        Assert.True(particleSize.IsEnabled);

        // 减少动效：整体动效 / 滑入 / 文字动效 / 循环效果全部灰掉，但已选值仍可见；
        // 粒子面板保留显示但一起禁用；启动动画入口回来（粒子在减少动效下不生效）。
        reduce.IsChecked = true;
        Assert.False(overall.IsEnabled);
        Assert.False(cardSlide.IsEnabled);
        Assert.False(textEffect.IsEnabled);
        Assert.False(loopEffect.IsEnabled);
        Assert.False(motionProfile.IsEnabled);  // 旧页：档位本身也只剩「减少动效」一个禁用条件
        // 五个循环参数行都跟 loopUsable 走：脉冲 / 扫描线行虽然此时隐藏，IsEnabled 也不能漏。
        Assert.False(durationRow.IsEnabled);
        Assert.False(amplitudeRow.IsEnabled);
        Assert.False(pulseRow.IsEnabled);
        Assert.False(scanlineRow.IsEnabled);
        Assert.False(contourSpeedRow.IsEnabled);
        Assert.True(EffectiveVisible(intro));
        Assert.True(EffectiveVisible(welcome));
        Assert.False(particleSize.IsEnabled);

        // 关掉减少动效后按当前档位 / 文字动效恢复（五个参数行一起恢复可用）。
        reduce.IsChecked = false;
        textEffect.SelectedIndex = 0;
        Assert.True(overall.IsEnabled);
        Assert.True(particleSize.IsEnabled);
        Assert.True(durationRow.IsEnabled);
        Assert.True(amplitudeRow.IsEnabled);
        Assert.True(pulseRow.IsEnabled);
        Assert.True(scanlineRow.IsEnabled);
        Assert.True(contourSpeedRow.IsEnabled);

        // 循环效果决定五个参数行里哪几个可见（旧 UpdateLoopUiState）。
        loopEffect.SelectedIndex = 1;   // Breath
        Assert.True(EffectiveVisible(durationRow));
        Assert.True(EffectiveVisible(amplitudeRow));
        Assert.False(EffectiveVisible(pulseRow));
        Assert.False(EffectiveVisible(scanlineRow));
        Assert.False(EffectiveVisible(contourSpeedRow));
        loopEffect.SelectedIndex = 2;   // Scanline
        Assert.True(EffectiveVisible(durationRow));
        Assert.False(EffectiveVisible(amplitudeRow));
        Assert.True(EffectiveVisible(scanlineRow));
        loopEffect.SelectedIndex = 3;   // Pulse
        Assert.True(EffectiveVisible(durationRow));
        Assert.True(EffectiveVisible(pulseRow));
        Assert.False(EffectiveVisible(scanlineRow));
        loopEffect.SelectedIndex = 4;   // Contour
        Assert.False(EffectiveVisible(durationRow));
        Assert.False(EffectiveVisible(amplitudeRow));
        Assert.True(EffectiveVisible(contourSpeedRow));
        loopEffect.SelectedIndex = 0;   // None
        Assert.False(EffectiveVisible(durationRow));
        Assert.False(EffectiveVisible(amplitudeRow));
        Assert.False(EffectiveVisible(pulseRow));
        Assert.False(EffectiveVisible(scanlineRow));
        Assert.False(EffectiveVisible(contourSpeedRow));

        // 动效档位「无」：循环 / 整体 / 滑入 / 文字动效不可用；粒子在档位关闭时不生效，
        // 启动动画入口重新出现（与旧 UpdateContextUiState 的 motionOff 判断一致）。
        motionProfile.SelectedIndex = 3;
        Assert.False(loopEffect.IsEnabled);
        Assert.False(overall.IsEnabled);
        Assert.False(cardSlide.IsEnabled);
        Assert.False(textEffect.IsEnabled);
        Assert.False(pulseRow.IsEnabled);
        Assert.False(scanlineRow.IsEnabled);
        textEffect.SelectedIndex = 1;
        Assert.True(EffectiveVisible(intro));
        Assert.True(EffectiveVisible(welcome));
        Assert.True(EffectiveVisible(particleSize));
        Assert.False(particleSize.IsEnabled);
    });

    [Fact]
    public void AppearanceCardDetailWritesBackAndReloadsFlagsAndStyles() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Endfield = new EndfieldStyleSettings
        {
            SelectionBar = false,
            Buttons = true,
            Meta = true,
            CornerBrackets = false,
            CutCorners = true,
            FooterText = "v{version}",
        };
        settings.Style.ScrollbarStyle = "Chat";
        settings.Style.BracketStyle = "Default";

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject details = SectionBody(page, "appearance.details");

        List<CardToggle> toggles = FindAll<CardToggle>(details).ToList();
        Assert.Equal(5, toggles.Count);
        CardToggle selection = ToggleByText(details, "选中左条");
        CardToggle buttons = ToggleByText(details, "实心按钮");
        CardToggle meta = ToggleByText(details, "编号与页脚");
        CardToggle brackets = ToggleByText(details, "角括号");
        CardToggle cut = ToggleByText(details, "按钮切角");
        ComboBox scrollbar = FindAll<ComboBox>(details).Single(combo => Math.Abs(combo.Width - 120) < 0.1);
        ComboBox bracket = FindAll<ComboBox>(details).Single(combo => Math.Abs(combo.Width - 150) < 0.1);
        TextBox footer = FindAll<TextBox>(details).Single(box => Math.Abs(box.Width - 360) < 0.1);
        CardFormRow footerRow = RowByLabel(details, "页脚内容");

        // 初始装载：五个开关 / 两套皮肤 / 页脚文案都跟随设置树。
        Assert.False(selection.IsChecked);
        Assert.True(buttons.IsChecked);
        Assert.True(meta.IsChecked);
        Assert.False(brackets.IsChecked);
        Assert.True(cut.IsChecked);
        Assert.Equal(1, scrollbar.SelectedIndex);
        Assert.Equal(0, bracket.SelectedIndex);
        Assert.Equal("v{version}", footer.Text);
        Assert.True(EffectiveVisible(footerRow));

        // 开关 / 下拉 / 页脚文案 → 写回 Style.Endfield / ScrollbarStyle / BracketStyle；
        // 卡片细节属于外观，只走 AppearanceChanged（C-1）。
        selection.IsChecked = true;
        Assert.True(settings.Style.Endfield.SelectionBar);
        buttons.IsChecked = false;
        Assert.False(settings.Style.Endfield.Buttons);
        brackets.IsChecked = true;
        Assert.True(settings.Style.Endfield.CornerBrackets);
        cut.IsChecked = false;
        Assert.False(settings.Style.Endfield.CutCorners);
        scrollbar.SelectedIndex = 0;
        Assert.Equal("Default", settings.Style.ScrollbarStyle);
        bracket.SelectedIndex = 1;
        Assert.Equal("Chat", settings.Style.BracketStyle);
        footer.Text = "  x{code}  ";
        Assert.Equal("x{code}", settings.Style.Endfield.FooterText);
        Assert.Equal(0, changes);
        Assert.True(appearanceChanges > 0);

        // 「编号与页脚」关闭：页脚行整行收起（旧 UpdateEndfieldUiState），文案仍保留在树里。
        meta.IsChecked = false;
        Assert.False(settings.Style.Endfield.Meta);
        Assert.False(EffectiveVisible(footerRow));
        meta.IsChecked = true;
        Assert.True(EffectiveVisible(footerRow));
        Assert.Equal("x{code}", settings.Style.Endfield.FooterText);

        // Reload（保存换副本 / 恢复默认 / 导入主题都走这条）：控件与新树一致，旧树不变。
        var next = new Settings();
        next.Style.Endfield = new EndfieldStyleSettings
        {
            SelectionBar = false,
            Buttons = false,
            Meta = false,
            CornerBrackets = false,
            CutCorners = false,
            FooterText = "footer",
        };
        next.Style.ScrollbarStyle = "Default";
        next.Style.BracketStyle = "Chat";
        page.Reload(next);

        Assert.False(selection.IsChecked);
        Assert.False(buttons.IsChecked);
        Assert.False(meta.IsChecked);
        Assert.False(brackets.IsChecked);
        Assert.False(cut.IsChecked);
        Assert.Equal(0, scrollbar.SelectedIndex);
        Assert.Equal(1, bracket.SelectedIndex);
        Assert.Equal("footer", footer.Text);
        Assert.False(EffectiveVisible(footerRow));
        Assert.Equal("x{code}", settings.Style.Endfield.FooterText);  // 旧树保持原值

        // Reload 后继续编辑必须写进新树，而不是保存前的旧树。
        cut.IsChecked = true;
        Assert.True(next.Style.Endfield.CutCorners);
        Assert.False(settings.Style.Endfield.CutCorners);

        // 外观·卡片细节没有额外校验规则：保存前 Validate 不挡保存。
        Assert.Null(page.Validate(next));
    });

    [Fact]
    public void AppearanceCardDetailReloadToleratesMissingFlags() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Endfield = null;

        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), CreateContext(settings));
        DependencyObject details = SectionBody(page, "appearance.details");

        // 旧 LoadEndfieldUi 在 Endfield 为空时按「全部开启」兜底，不把异常甩给打开设置窗的调用方。
        Assert.All(FindAll<CardToggle>(details), toggle => Assert.True(toggle.IsChecked));
        CardFormRow footerRow = RowByLabel(details, "页脚内容");
        Assert.True(EffectiveVisible(footerRow));
    });

    [Fact]
    public void LegacyWrapIsIdempotentForAlreadyWrappedAppearanceSubtree() => RunSta(() =>
    {
        var titleStyle = new Style(typeof(TextBlock));
        var sectionStyle = new Style(typeof(Expander));
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "主题", Style = titleStyle });
        panel.Children.Add(new TextBlock { Text = "主题内容" });

        // BuildCollapsibleSections 先包一次（外观页提取 legacy 子树之前就会跑）。
        Assert.Equal(1, SettingsLegacySections.Wrap(panel, titleStyle, sectionStyle));
        Assert.IsType<Expander>(panel.Children[0]);
        int childrenAfterFirst = panel.Children.Count;

        // 页宿主 EnsureLegacyWrapped 会再对同一棵子树跑一次：已包裹子树必须 0 命中。
        Assert.Equal(0, SettingsLegacySections.Wrap(panel, titleStyle, sectionStyle));
        Assert.Equal(childrenAfterFirst, panel.Children.Count);
        Assert.IsType<Expander>(panel.Children[0]);
    });

    [Fact]
    public void AppearanceBackgroundWritesBackReloadsAndPicksImage() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Background = "#101110";
        settings.Style.BackgroundOpacity = 0.5;
        settings.Style.BackgroundImage = "";
        settings.Style.ImageOpacity = 0.8;
        settings.Style.ImageStretch = "Uniform";
        settings.Style.CornerStyle = "Round";
        settings.Overlay.CornerRadius = 7;
        settings.Style.ProgressShape = "Auto";
        settings.Style.RingShape = "Auto";
        settings.Style.EdgeBar = false;
        settings.Style.EdgeBarWidth = 3;
        settings.Style.EdgeBarColor = "";
        settings.Style.EdgeBarWipe = false;
        settings.Overlay.Shadow = true;

        int changes = 0;
        int appearanceChanges = 0;
        string status = null;
        string seenCurrent = null;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++,
            status: text => status = text,
            pickImage: current =>
            {
                seenCurrent = current;
                return @"C:\pics\bg.png";
            });
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject background = SectionBody(page, "appearance.background");

        CardColorPicker bgColor = FindAll<CardColorPicker>(background).Single(picker => !picker.AllowEmpty);
        CardColorPicker edgeColor = FindAll<CardColorPicker>(background).Single(picker => picker.AllowEmpty);
        Slider bgOpacity = FindAll<Slider>(background)
            .Single(slider => Math.Abs(slider.Width - 260) < 0.1 && Math.Abs(slider.Maximum - 1) < 0.0001);
        Slider imageOpacity = FindAll<Slider>(background)
            .Single(slider => Math.Abs(slider.Width - 130) < 0.1);
        Slider edgeWidth = SliderByRange(background, 1, 10);
        Slider cornerRadius = SliderByRange(background, 0, 60);
        TextBox imagePath = FindAll<TextBox>(background)
            .Single(box => Math.Abs(box.Width - 320) < 0.1);
        ComboBox stretch = FindAll<ComboBox>(background).Single(combo => combo.Items.OfType<ComboBoxItem>()
            .Any(item => string.Equals(item.Tag as string, "Uniform", StringComparison.Ordinal)));
        ComboBox cornerStyle = FindAll<ComboBox>(background).Single(combo => combo.Items.OfType<ComboBoxItem>()
            .Any(item => string.Equals(item.Tag as string, "Cut", StringComparison.Ordinal)));
        List<ComboBox> shapes = FindAll<ComboBox>(background).Where(combo =>
            combo.Items.OfType<ComboBoxItem>().Any(item => string.Equals(item.Tag as string, "Segmented",
                                                                         StringComparison.Ordinal))).ToList();
        Assert.Equal(2, shapes.Count);
        CardToggle edgeBar = ToggleByText(background, "边缘条");
        CardToggle edgeWipe = ToggleByText(background, "擦入出场");
        ComboBox projection = FindAll<ComboBox>(background).Single(combo => combo.Items.OfType<ComboBoxItem>()
            .Any(item => string.Equals(item.Tag as string, "Soft", StringComparison.Ordinal)));

        // 初始装载：控件跟随设置树。
        Assert.Equal("#101110", bgColor.Value);
        Assert.Equal(0.5, bgOpacity.Value);
        Assert.Equal(0.8, imageOpacity.Value);
        Assert.Equal(1, stretch.SelectedIndex);   // Uniform
        Assert.Equal(7, cornerRadius.Value);
        Assert.False(edgeBar.IsChecked);
        Assert.False(edgeWipe.IsEnabled);
        Assert.Equal(2, projection.SelectedIndex);   // 默认「柔和」：总开关开 + 环境阴影样式
        Assert.False(EffectiveVisible(stretch));   // 没填背景图时选项组收起

        // 背景色 / 不透明度 / 图片路径 / 拉伸 / 图片不透明度 → 写回 Style。
        bgColor.InnerTextBox.Text = "#223344";
        Assert.Equal("#223344", settings.Style.Background);
        bgOpacity.Value = 0.75;
        Assert.Equal(0.75, settings.Style.BackgroundOpacity);
        imagePath.Text = "assets/bg.png";
        Assert.Equal("assets/bg.png", settings.Style.BackgroundImage);
        Assert.True(EffectiveVisible(stretch));    // 填了路径后展开
        stretch.SelectedIndex = 2;
        Assert.Equal("Fill", settings.Style.ImageStretch);
        imageOpacity.Value = 0.4;
        Assert.Equal(0.4, settings.Style.ImageOpacity);

        // 选择 / 清除：对话框归宿主，模块只拿结果；当前路径作为初始目录参数传回去。
        Button choose = FindAll<Button>(background)
            .Single(button => button.Content as string == "选择…" && button.Parent is not CardColorPicker);
        choose.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, choose));
        Assert.Equal("assets/bg.png", seenCurrent);
        Assert.Equal(@"C:\pics\bg.png", imagePath.Text);
        Assert.Equal(@"C:\pics\bg.png", settings.Style.BackgroundImage);
        Assert.Contains("已选择背景图片", status);

        Button clear = FindAll<Button>(background).Single(button => button.Content as string == "清除");
        clear.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, clear));
        Assert.Equal("", imagePath.Text);
        Assert.Equal("", settings.Style.BackgroundImage);
        Assert.Contains("已清除背景图片", status);
        Assert.False(EffectiveVisible(stretch));

        // 角处理 / 进度条 / 圆环 / 边缘条 / 投影 → 写回 Style / Overlay。
        cornerStyle.SelectedIndex = 2;
        Assert.Equal("Cut", settings.Style.CornerStyle);
        cornerStyle.SelectedIndex = 1;
        Assert.Equal("Apple", settings.Style.CornerStyle);
        cornerRadius.Value = 18;
        Assert.Equal(18, settings.Overlay.CornerRadius);
        shapes[0].SelectedIndex = 3;
        shapes[1].SelectedIndex = 2;
        Assert.Equal("Segmented", settings.Style.ProgressShape);
        Assert.Equal("Round", settings.Style.RingShape);
        edgeBar.IsChecked = true;
        Assert.True(settings.Style.EdgeBar);
        Assert.True(edgeWipe.IsEnabled);
        edgeWipe.IsChecked = true;
        Assert.True(settings.Style.EdgeBarWipe);
        edgeWidth.Value = 5;
        Assert.Equal(5, settings.Style.EdgeBarWidth);
        edgeColor.InnerTextBox.Text = "#445566";
        Assert.Equal("#445566", settings.Style.EdgeBarColor);
        // 投影三态：关闭 = 总开关关；标准 / 柔和 = 总开关开，后者追加环境阴影样式。
        projection.SelectedIndex = 0;
        Assert.False(settings.Overlay.Shadow);
        Assert.False(settings.Style.Endfield.Shadow);
        projection.SelectedIndex = 1;
        Assert.True(settings.Overlay.Shadow);
        Assert.False(settings.Style.Endfield.Shadow);
        projection.SelectedIndex = 2;
        Assert.True(settings.Overlay.Shadow);
        Assert.True(settings.Style.Endfield.Shadow);

        // 外观字段只走 AppearanceChanged，不叠加 Changed（阶段 2 修复 C-1）。
        Assert.Equal(0, changes);
        Assert.True(appearanceChanges > 0);

        // 系统亚克力 → 角处理整行灰掉并显示提示；毛玻璃在「高级」分区，跨分区走 VisibilityHub。
        settings.Style.Acrylic = true;
        settings.Style.GlassMode = "System";
        context.VisibilityHub.Notify();
        CardFormRow cornerRow = RowByLabel(background, "角处理");
        TextBlock cornerHint = FindAll<TextBlock>(background)
            .Single(block => block.Text.Contains("圆角由系统绘制"));
        Assert.False(cornerRow.IsEnabled);
        Assert.Equal(0.55, cornerRow.Opacity);
        Assert.True(EffectiveVisible(cornerHint));

        settings.Style.Acrylic = false;
        context.VisibilityHub.Notify();
        Assert.True(cornerRow.IsEnabled);
        Assert.Equal(1.0, cornerRow.Opacity);
        Assert.False(EffectiveVisible(cornerHint));

        // 配色镜像登记：背景色 / 边缘条颜色的原控件已接进上下文注册表。
        Assert.NotNull(context.Colors.Find("背景色")?.Source);
        Assert.NotNull(context.Colors.Find("边缘色")?.Source);

        // Reload（保存换副本 / 恢复默认 / 导入主题）：控件跟随新树，旧树不变。
        var next = new Settings();
        next.Style.Background = "#010203";
        next.Style.BackgroundOpacity = 0.2;
        next.Style.BackgroundImage = "next.png";
        next.Style.ImageOpacity = 0.3;
        next.Style.ImageStretch = "None";
        next.Style.CornerStyle = "Cut";
        next.Overlay.CornerRadius = 30;
        next.Style.ProgressShape = "Round";
        next.Style.RingShape = "Square";
        next.Style.EdgeBar = true;
        next.Style.EdgeBarWidth = 8;
        next.Style.EdgeBarColor = "#AABBCC";
        next.Style.EdgeBarWipe = true;
        next.Overlay.Shadow = true;
        page.Reload(next);

        Assert.Equal("#010203", bgColor.Value);
        Assert.Equal(0.2, bgOpacity.Value);
        Assert.Equal("next.png", imagePath.Text);
        Assert.Equal(0.3, imageOpacity.Value);
        Assert.Equal(3, stretch.SelectedIndex);
        Assert.Equal(2, cornerStyle.SelectedIndex);
        Assert.Equal(30, cornerRadius.Value);
        Assert.Equal(2, shapes[0].SelectedIndex);
        Assert.Equal(1, shapes[1].SelectedIndex);
        Assert.True(edgeBar.IsChecked);
        Assert.Equal(8, edgeWidth.Value);
        Assert.Equal("#AABBCC", edgeColor.Value);
        Assert.True(edgeWipe.IsChecked);
        Assert.Equal(2, projection.SelectedIndex);
        Assert.Equal("#223344", settings.Style.Background);   // 旧树保持原值

        // Reload 后继续编辑必须写进新树，而不是保存前的旧树。
        bgColor.InnerTextBox.Text = "#0A0B0C";
        Assert.Equal("#0A0B0C", next.Style.Background);
        Assert.Equal("#223344", settings.Style.Background);

        Assert.Null(page.Validate(next));
    });

    [Fact]
    public void AppearanceBackgroundWithoutPickerShowsStatusInsteadOfCrashing() => RunSta(() =>
    {
        var settings = new Settings();
        string status = null;
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId),
            CreateContext(settings, status: text => status = text));
        DependencyObject background = SectionBody(page, "appearance.background");

        Button choose = FindAll<Button>(background)
            .Single(button => button.Content as string == "选择…" && button.Parent is not CardColorPicker);
        choose.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, choose));

        Assert.Contains("不支持选择背景图片", status);
        // 没有回调时绝不写树：用户不会以为选成功了。
        Assert.Equal("", settings.Style.BackgroundImage);
    });

    [Fact]
    public void AppearanceDecorationWritesBackReloadsAndTogglesContour() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Success = "#112233";
        settings.Style.Warning = "";
        settings.Style.Progress = "#445566";
        settings.Style.Decoration = "Contour";
        settings.Style.DecorationDensity = 0.8;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject decoration = SectionBody(page, "appearance.decoration");

        CardColorPicker success = FindAll<CardColorPicker>(decoration)
            .Single(picker => picker.Hint.StartsWith("空 = 沿用", StringComparison.Ordinal));
        CardColorPicker warning = FindAll<CardColorPicker>(decoration)
            .Single(picker => picker.Hint.StartsWith("空 = 前景色", StringComparison.Ordinal));
        CardColorPicker progress = FindAll<CardColorPicker>(decoration)
            .Single(picker => picker.Hint.StartsWith("空 = 跟随", StringComparison.Ordinal));
        ComboBox combo = FindAll<ComboBox>(decoration).Single();
        Slider density = SliderByRange(decoration, 0, 2);
        CardFormRow densityRow = RowByLabel(decoration, "纹样密度");
        var contourHost = (SettingsSectionHost)page.Sections
            .Single(host => host.Section.Id == "appearance.contour");

        // 初始：等高线纹样 → 密度行收起、等高线分区显示。
        Assert.Equal("Contour", settings.Style.Decoration);
        Assert.Equal(0.8, density.Value);
        Assert.False(EffectiveVisible(densityRow));
        Assert.Equal(Visibility.Visible, contourHost.Visibility);
        Assert.Equal("#112233", success.Value);
        Assert.Equal("", warning.Value);
        Assert.Equal("#445566", progress.Value);
        Assert.NotNull(warning.EmptyPreviewBrush);   // 空 = 前景色 90% 的派生预览

        // 颜色写回。
        success.InnerTextBox.Text = "#AABBCC";
        Assert.Equal("#AABBCC", settings.Style.Success);
        warning.InnerTextBox.Text = "#DDEEFF";
        Assert.Equal("#DDEEFF", settings.Style.Warning);
        progress.InnerTextBox.Text = "#123123";
        Assert.Equal("#123123", settings.Style.Progress);

        // 纹样 / 密度写回；切到普通纹样时密度行展开、等高线分区收起。
        combo.SelectedIndex = 1;
        Assert.Equal("Grid", settings.Style.Decoration);
        Assert.True(EffectiveVisible(densityRow));
        Assert.Equal(Visibility.Collapsed, contourHost.Visibility);
        density.Value = 1.5;
        Assert.Equal(1.5, settings.Style.DecorationDensity);

        // 切回等高线：密度行收起、等高线分区重新出现。
        combo.SelectedIndex = 5;
        Assert.Equal("Contour", settings.Style.Decoration);
        Assert.False(EffectiveVisible(densityRow));
        Assert.Equal(Visibility.Visible, contourHost.Visibility);

        Assert.Equal(0, changes);
        Assert.True(appearanceChanges > 0);
        Assert.NotNull(context.Colors.Find("成功色")?.Source);
        Assert.NotNull(context.Colors.Find("警告色")?.Source);
        Assert.NotNull(context.Colors.Find("进度色")?.Source);

        // Reload：新树回填，旧树不变；显隐按新树的纹样重算。
        var next = new Settings();
        next.Style.Success = "";
        next.Style.Warning = "#010203";
        next.Style.Progress = "";
        next.Style.Decoration = "None";
        next.Style.DecorationDensity = 1.25;
        page.Reload(next);

        Assert.Equal("", success.Value);
        Assert.Equal("#010203", warning.Value);
        Assert.Equal("", progress.Value);
        Assert.Equal(0, combo.SelectedIndex);   // None
        Assert.Equal(1.25, density.Value);
        Assert.True(EffectiveVisible(densityRow));
        Assert.Equal(Visibility.Collapsed, contourHost.Visibility);
        Assert.Equal("#AABBCC", settings.Style.Success);   // 旧树保持原值

        // Reload 后继续编辑写新树。
        warning.InnerTextBox.Text = "#0F0F0F";
        Assert.Equal("#0F0F0F", next.Style.Warning);
        Assert.Equal("#DDEEFF", settings.Style.Warning);

        Assert.Null(page.Validate(next));
    });

    [Fact]
    public void AppearanceContourWritesBackReloadsAndFollowsDecoration() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Decoration = "Contour";
        settings.Style.ContourLevels = 12;
        settings.Style.ContourEvening = 0.72;
        settings.Style.ContourRelief = 1.0;
        settings.Style.ContourSmooth = 2;
        settings.Style.ContourMinLoopArea = 26;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject contour = SectionBody(page, "appearance.contour");
        var contourHost = (SettingsSectionHost)page.Sections
            .Single(host => host.Section.Id == "appearance.contour");
        DependencyObject decoration = SectionBody(page, "appearance.decoration");
        ComboBox decorationCombo = FindAll<ComboBox>(decoration).Single();
        CardFormRow densityRow = RowByLabel(decoration, "纹样密度");

        Slider levels = SliderByRange(contour, 3, 48);
        Slider evening = SliderByRange(contour, 0, 1);
        Slider relief = SliderByRange(contour, 0.2, 4.0);
        Slider smooth = SliderByRange(contour, 0, 6);
        Slider minLoop = SliderByRange(contour, 0, 5000);

        // 初始装载 + 几何契约（嵌套改同级后的间距补偿）。
        Assert.Equal(12, levels.Value);
        Assert.Equal(0.72, evening.Value);
        Assert.Equal(1.0, relief.Value);
        Assert.Equal(2, smooth.Value);
        Assert.Equal(26, minLoop.Value);
        Assert.Equal(new Thickness(0, -12, 0, 24), contourHost.Margin);
        Assert.Equal(Visibility.Visible, contourHost.Visibility);

        // 五个参数 → 写回 Style（按旧 ReadUi 取整：整数 / 两位小数）。
        levels.Value = 40;
        Assert.Equal(40, settings.Style.ContourLevels);
        evening.Value = 0.33;
        Assert.Equal(0.33, settings.Style.ContourEvening);
        relief.Value = 2.75;
        Assert.Equal(2.75, settings.Style.ContourRelief);
        smooth.Value = 4;
        Assert.Equal(4, settings.Style.ContourSmooth);
        minLoop.Value = 4321;
        Assert.Equal(4321, settings.Style.ContourMinLoopArea);
        Assert.Equal(0, changes);
        Assert.True(appearanceChanges > 0);

        // 数字框延迟提交：保存前收下，不额外触发标脏。
        int appearanceBeforeCommit = appearanceChanges;
        NumberBoxOf(levels).Text = "20.6";
        page.CommitPendingEdits();
        Assert.Equal(21, settings.Style.ContourLevels);   // 写回按旧 ReadUi 取整
        Assert.Equal(20.6, levels.Value);                 // 滑块本身不吸附
        Assert.Equal("21", NumberBoxOf(levels).Text);
        Assert.Equal(appearanceBeforeCommit, appearanceChanges);

        // 装饰纹样切走 → 等高线分区整段收起、密度行出现；切回后恢复。
        decorationCombo.SelectedIndex = 0;
        Assert.Equal("None", settings.Style.Decoration);
        Assert.Equal(Visibility.Collapsed, contourHost.Visibility);
        Assert.True(EffectiveVisible(densityRow));
        decorationCombo.SelectedIndex = 5;
        Assert.Equal("Contour", settings.Style.Decoration);
        Assert.Equal(Visibility.Visible, contourHost.Visibility);
        Assert.False(EffectiveVisible(densityRow));

        // Reload：新树回填，旧树不变。
        var next = new Settings();
        next.Style.Decoration = "Contour";
        next.Style.ContourLevels = 36;
        next.Style.ContourEvening = 0.2;
        next.Style.ContourRelief = 3.5;
        next.Style.ContourSmooth = 5;
        next.Style.ContourMinLoopArea = 1234;
        page.Reload(next);

        Assert.Equal(36, levels.Value);
        Assert.Equal(0.2, evening.Value);
        Assert.Equal(3.5, relief.Value);
        Assert.Equal(5, smooth.Value);
        Assert.Equal(1234, minLoop.Value);
        Assert.Equal(21, settings.Style.ContourLevels);   // 旧树保持原值

        // Reload 后继续编辑写新树。
        levels.Value = 8;
        Assert.Equal(8, next.Style.ContourLevels);
        Assert.Equal(21, settings.Style.ContourLevels);

        Assert.Null(page.Validate(next));
    });

    [Fact]
    public void AppearanceNumberRowsCommitOnInteractionButNotOnSave() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Background = "#101010";
        settings.Style.BackgroundOpacity = 0.5;
        settings.Style.ImageOpacity = 0.8;
        settings.Overlay.CornerRadius = 7;
        settings.Style.EdgeBarWidth = 3;
        settings.Style.Decoration = "Contour";
        settings.Style.DecorationDensity = 0.8;
        settings.Style.ContourLevels = 12;
        settings.Style.ContourEvening = 0.72;
        settings.Style.ContourRelief = 1.0;
        settings.Style.ContourSmooth = 2;
        settings.Style.ContourMinLoopArea = 26;
        settings.Style.FontSize = 15;
        settings.Style.IconScale = 1.1;
        settings.Style.Padding = 12;
        settings.Style.LineHeight = 0;
        settings.Style.OutlineThickness = 1.2;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject background = SectionBody(page, "appearance.background");
        DependencyObject decoration = SectionBody(page, "appearance.decoration");
        DependencyObject contour = SectionBody(page, "appearance.contour");
        DependencyObject text = SectionBody(page, "appearance.text");

        // 15 个已迁数字框（背景 4 / 装饰 1 / 等高线 5 / 文字 5）逐一验证两条提交路径。
        (Slider Slider, TextBox Box) imageOpacityRow = NumberRow(background, "背景图片");
        Slider edgeSlider = SliderByRange(background, 1, 10);
        var rows = new (string Name, TextBox Box, string Interactive, string Saved, string Enter,
                        Action VerifyInteractive, Action VerifySaved)[]
        {
            ("背景不透明度", NumberRow(background, "背景不透明度").Box, "0.35", "0.45", "0.55",
             () => Assert.Equal(0.35, settings.Style.BackgroundOpacity),
             () => Assert.Equal(0.45, settings.Style.BackgroundOpacity)),
            ("图片不透明度", imageOpacityRow.Box, "0.60", "0.55", "0.40",
             () => Assert.Equal(0.6, settings.Style.ImageOpacity),
             () => Assert.Equal(0.55, settings.Style.ImageOpacity)),
            ("角处理半径", NumberRow(background, "角处理").Box, "20", "24", "28",
             () => Assert.Equal(20, settings.Overlay.CornerRadius),
             () => Assert.Equal(24, settings.Overlay.CornerRadius)),
            ("边缘条粗细", NumberBoxOf(edgeSlider), "6", "7", "8",
             () => Assert.Equal(6, settings.Style.EdgeBarWidth),
             () => Assert.Equal(7, settings.Style.EdgeBarWidth)),
            ("纹样密度", NumberRow(decoration, "纹样密度").Box, "1.20", "1.50", "0.90",
             () => Assert.Equal(1.2, settings.Style.DecorationDensity),
             () => Assert.Equal(1.5, settings.Style.DecorationDensity)),
            ("级数", NumberRow(contour, "级数").Box, "30", "24", "31",
             () => Assert.Equal(30, settings.Style.ContourLevels),
             () => Assert.Equal(24, settings.Style.ContourLevels)),
            ("疏密均衡", NumberRow(contour, "疏密均衡").Box, "0.40", "0.30", "0.50",
             () => Assert.Equal(0.4, settings.Style.ContourEvening),
             () => Assert.Equal(0.3, settings.Style.ContourEvening)),
            ("地形起伏", NumberRow(contour, "地形起伏").Box, "2.50", "2.25", "2.75",
             () => Assert.Equal(2.5, settings.Style.ContourRelief),
             () => Assert.Equal(2.25, settings.Style.ContourRelief)),
            ("平滑轮数", NumberRow(contour, "平滑轮数").Box, "3", "4", "5",
             () => Assert.Equal(3, settings.Style.ContourSmooth),
             () => Assert.Equal(4, settings.Style.ContourSmooth)),
            ("最小闭合环", NumberRow(contour, "最小闭合环").Box, "2500", "3000", "3500",
             () => Assert.Equal(2500, settings.Style.ContourMinLoopArea),
             () => Assert.Equal(3000, settings.Style.ContourMinLoopArea)),
            ("字号", NumberRow(text, "字号").Box, "32", "40", "36",
             () => Assert.Equal(32, settings.Style.FontSize),
             () => Assert.Equal(40, settings.Style.FontSize)),
            ("图标字号", NumberRow(text, "图标字号").Box, "1.80", "2.10", "1.50",
             () => Assert.Equal(1.8, settings.Style.IconScale),
             () => Assert.Equal(2.1, settings.Style.IconScale)),
            ("内边距", NumberRow(text, "内边距").Box, "20", "24", "28",
             () => Assert.Equal(20, settings.Style.Padding),
             () => Assert.Equal(24, settings.Style.Padding)),
            ("行高", NumberRow(text, "行高").Box, "18", "22", "26",
             () => Assert.Equal(18, settings.Style.LineHeight),
             () => Assert.Equal(22, settings.Style.LineHeight)),
            ("描边粗细", NumberRow(text, "描边颜色").Box, "3.5", "4.2", "2.8",
             () => Assert.Equal(3.5, settings.Style.OutlineThickness),
             () => Assert.Equal(4.2, settings.Style.OutlineThickness)),
        };

        PresentationSource keySource = new StubPresentationSource();
        foreach (var row in rows)
        {
            // 聚焦全选：旧 BindNumberBox 的 box.GotFocus → SelectAll。
            row.Box.Text = row.Interactive;
            row.Box.RaiseEvent(new RoutedEventArgs(UIElement.GotFocusEvent, row.Box));
            Assert.Equal(0, row.Box.SelectionStart);
            Assert.Equal(row.Box.Text.Length, row.Box.SelectionLength);

            // 失焦 = 用户提交：写树并触发外观标脏（旧 BindNumberBox 走 UiChanged）。
            int before = appearanceChanges;
            row.Box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, row.Box));
            Assert.True(appearanceChanges > before, $"{row.Name} 失焦提交应触发 AppearanceChanged");
            row.VerifyInteractive();

            // 保存前提交：写树但不标脏（保存链路不允许清主题身份）。
            before = appearanceChanges;
            row.Box.Text = row.Saved;
            page.CommitPendingEdits();
            Assert.Equal(before, appearanceChanges);
            row.VerifySaved();

            // 回车 = 用户提交，语义与失焦一致。
            before = appearanceChanges;
            row.Box.Text = row.Enter;
            row.Box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, keySource, 0, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            });
            Assert.True(appearanceChanges > before, $"{row.Name} 回车提交应触发 AppearanceChanged");
        }

        Assert.Equal(0, changes);
    });

    [Fact]
    public void AppearanceNumberRowClampsProgrammaticValueAndNamesArguments() => RunSta(() =>
    {
        var slider = new Slider { Minimum = 0, Maximum = 100 };
        var box = new TextBox();
        var writes = new List<(double Value, bool Notify)>();
        AppearanceNumberRow row = AppearanceNumberRow.Attach(
            slider, box, "0", (value, notify) => writes.Add((value, notify)));

        // SetValue 显示滑块钳制后的实际值，而不是调用方传进来的越界值。
        row.SetValue(999);
        Assert.Equal(100, slider.Value);
        Assert.Equal("100", box.Text);
        row.SetValue(-5);
        Assert.Equal(0, slider.Value);
        Assert.Equal("0", box.Text);
        Assert.Empty(writes);

        // 两个参数各自报自己的名字，排查调用方错误时不用猜。
        Assert.Equal("slider", Assert.Throws<ArgumentNullException>(
            () => AppearanceNumberRow.Attach(null, box, "0", (_, _) => { })).ParamName);
        Assert.Equal("box", Assert.Throws<ArgumentNullException>(
            () => AppearanceNumberRow.Attach(slider, null, "0", (_, _) => { })).ParamName);
    });

    [Fact]
    public void AppearanceContourFollowsDecorationExpansion() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Decoration = "Contour";

        var context = CreateContext(settings);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        var decorationHost = (SettingsSectionHost)page.Sections
            .Single(host => host.Section.Id == "appearance.decoration");
        var contourHost = (SettingsSectionHost)page.Sections
            .Single(host => host.Section.Id == "appearance.contour");
        var motionPage = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.MotionPageId), context);
        var motionHost = (SettingsSectionHost)motionPage.Sections
            .Single(host => host.Section.Id == "appearance.motion");

        // 装饰展开 + 纹样 = Contour：等高线可见，嵌套间距补偿生效。
        Assert.True(decorationHost.IsExpanded);
        Assert.Equal(Visibility.Visible, contourHost.Visibility);
        Assert.Equal(new Thickness(0, -12, 0, 24), contourHost.Margin);

        // 折叠装饰 = 迁移前折叠父组：等高线整段收起（不是只随纹样显隐）。
        decorationHost.IsExpanded = false;
        Assert.Equal(Visibility.Collapsed, contourHost.Visibility);

        // 展开恢复。
        decorationHost.IsExpanded = true;
        Assert.Equal(Visibility.Visible, contourHost.Visibility);

        // 其它分区折叠不连带影响等高线（联动只认「装饰」）。
        motionHost.IsExpanded = false;
        Assert.Equal(Visibility.Visible, contourHost.Visibility);

        // 纹样切走后即使装饰展开也不显示；切回等高线后恢复。
        settings.Style.Decoration = "None";
        context.VisibilityHub.Notify();
        Assert.Equal(Visibility.Collapsed, contourHost.Visibility);
        settings.Style.Decoration = "Contour";
        context.VisibilityHub.Notify();
        Assert.Equal(Visibility.Visible, contourHost.Visibility);
    });

    [Fact]
    public void UpdateAppearanceRefreshesCreatedSectionsAndPickerSkin() => RunSta(() =>
    {
        var recorded = new RecordingSection("fake.appearance", "假外观", 10);
        var context = CreateContext();
        var page = new SettingsPageHost(
            new SettingsPageDefinition("fake", "假页", "", _ => recorded), context);

        Assert.Equal(0, recorded.RefreshAppearanceCalls);
        var style = new StyleSettings { FixedWidth = 512 };
        page.UpdateAppearance(false, style);

        Assert.False(context.Dark);
        Assert.Same(style, context.Style);
        Assert.Equal(1, recorded.RefreshAppearanceCalls);
        Assert.Same(style, recorded.LastRefreshStyle);

        // 真实外观页：明暗切换后取色器立即换皮肤，不用整页 Reload。
        var settings = new Settings();
        var appearanceContext = CreateContext(settings);
        appearanceContext.Dark = true;
        var appearancePage = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), appearanceContext);
        CardColorPicker background = FindAll<CardColorPicker>(SectionBody(appearancePage, "appearance.background"))
            .Single(picker => !picker.AllowEmpty);
        Assert.True(background.Dark);

        appearancePage.UpdateAppearance(false, settings.Style);
        Assert.False(background.Dark);
    });

    [Fact]
    public void ColorRegistryKeepsPaletteRowsAndPartitionSourcesInSync() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Background = "#101010";
        int previewBgChanges = 0;
        var context = CreateContext(settings, previewBgChanged: _ => previewBgChanges++);

        var palette = new AppearancePaletteSection();
        palette.CreateView(context);
        Assert.Equal(15, context.Colors.Fields.Count);
        Assert.Equal(
            new[]
            {
                "文字颜色", "背景色", "强调色", "危险色", "成功色", "警告色", "进度色",
                "弱化色", "边框色", "面板色", "滚动条", "悬停色", "描边颜色",
                "边缘色", "预览底色",
            },
            context.Colors.Fields.Select(field => field.Label).ToArray());

        CardColorPicker mirror = context.Colors.Find("背景色").Row;
        Assert.Equal("#101010", mirror.Value);

        // 分区登记原控件：按设置树补初值，两边是同一份设置的两个视图。
        var picker = new CardColorPicker(null, "");
        context.Colors.RegisterSource("背景色", picker, settings, true);
        Assert.Equal("#101010", picker.Value);
        Assert.Equal("#101010", mirror.Value);

        // 分区 → 镜像（用户改原位置的取色器）。
        picker.InnerTextBox.Text = "#223344";
        Assert.Equal("#223344", mirror.Value);

        // 镜像 → 分区，并写进工作副本（保存链路读的就是这棵树）。
        mirror.InnerTextBox.Text = "#445566";
        Assert.Equal("#445566", picker.Value);
        Assert.Equal("#445566", settings.Style.Background);

        // 重复登记只记 Warn，不接第二份事件、也不改第二个取色器。
        var duplicate = new CardColorPicker(null, "");
        context.Colors.RegisterSource("背景色", duplicate, settings, true);
        Assert.Equal("", duplicate.Value);
        duplicate.InnerTextBox.Text = "#778899";
        Assert.Equal("#445566", mirror.Value);

        // 没有原控件的令牌：镜像行直接写 Style（保存链路与判脏探测副本都用同一套委托）。
        CardColorPicker accent = context.Colors.Find("强调色").Row;
        accent.InnerTextBox.Text = "#AABBCC";
        Assert.Equal("#AABBCC", settings.Style.Accent);
        var probe = new Settings();
        context.Colors.ReadInto(probe);
        Assert.Equal("#AABBCC", probe.Style.Accent);
        // 有原控件的行不从镜像回收：探测副本保持默认背景，不会被工作副本的 #101010 污染。
        Assert.Equal(new StyleSettings().Background, probe.Style.Background);

        // 预览底色存在 Behavior 上，走专用宿主回调（只标脏 + 防抖刷新资源）。
        CardColorPicker previewBg = context.Colors.Find("预览底色").Row;
        previewBg.InnerTextBox.Text = "#123456";
        Assert.Equal("#123456", settings.Behavior.SettingsPreviewBg);
        Assert.Equal(1, previewBgChanges);
    });

    [Fact]
    public void PaletteReadColorRowsPullsUncommittedTextIntoProbe() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.Accent = "#112233";
        settings.Style.Danger = "#445566";
        settings.Style.Border = "#778899";
        var context = CreateContext(settings);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);

        // 强调 / 危险 / 边框三行没有原位置取色器，行是唯一入口；有原控件的行仍以原控件为准。
        CardColorPicker accent = context.Colors.Find("强调色").Row;
        CardColorPicker danger = context.Colors.Find("危险色").Row;
        CardColorPicker border = context.Colors.Find("边框色").Row;

        // 合法但还没失焦的写法：行回调已把归一化值写进工作副本，输入框里仍是原文。
        accent.InnerTextBox.Text = "AABBCC";
        Assert.Equal("#AABBCC", settings.Style.Accent);
        Assert.Equal("AABBCC", accent.InnerTextBox.Text);

        // 非法文本不回调、不写工作副本；空串是「边框色」的合法输入。
        danger.InnerTextBox.Text = "不是颜色";
        Assert.Equal("#445566", settings.Style.Danger);
        border.InnerTextBox.Text = "";
        Assert.Equal("", settings.Style.Border);

        // 判脏经页宿主转发：把行原文读进探测副本，交给 Normalize 兜底（不是写工作副本）。
        var probe = new Settings();
        probe.Style.Accent = "#000001";
        probe.Style.Danger = "#000002";
        probe.Style.Border = "#000003";
        probe.Style.Background = "#010203";
        page.ReadColorRows(probe);

        Assert.Equal("AABBCC", probe.Style.Accent);
        Assert.Equal("不是颜色", probe.Style.Danger);
        Assert.Equal("", probe.Style.Border);
        // 有原控件的行不从镜像回收，探测副本保持自己的值。
        Assert.Equal("#010203", probe.Style.Background);
        // 工作副本没有被探测读取改写。
        Assert.Equal("#AABBCC", settings.Style.Accent);
        Assert.Equal("#445566", settings.Style.Danger);
    });

    [Fact]
    public void AppearanceContextWiresGlassStateAndPreviewRefresh() => RunSta(() =>
    {
        var window = (SettingsWindow)RuntimeHelpers.GetUninitializedObject(typeof(SettingsWindow));
        typeof(SettingsWindow).GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(window, new Settings());
        Func<GlassRuntimeState> glassState = () => null;
        typeof(SettingsWindow).GetField("_glassState", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(window, glassState);

        var context = (SettingsSectionContext)typeof(SettingsWindow)
            .GetMethod("CreateSectionContext", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(window, null);

        // 旧 UpdateGlassUiState 的「当前实际」仍走宿主的运行时状态；描边选项已随文字分区迁走
        // （M4d），窗口不再暴露按树重算 legacy 控件的回调；字体表后台回填后补预览帧走
        // RefreshPreview（防抖重绘，不标脏、不清主题身份）。
        Assert.Same(glassState, context.GlassState);
        Assert.NotNull(context.RefreshPreview);
        Assert.Equal("RequestThemePreview", context.RefreshPreview.Method.Name);
        Assert.Same(window, context.RefreshPreview.Target);

        // M4e：主题 / 配色方案的宿主回调也接到窗口（对话框、预览底色、设置页外观、外观收口、
        // 导出前读取、颜色注册表）。无宿主时这些回调为 null，分区据此禁用 / 提示。
        Assert.NotNull(context.Colors);
        Assert.Equal("ApplyPreviewBackground", context.PreviewBackgroundChanged.Method.Name);
        Assert.Same(window, context.PreviewBackgroundChanged.Target);
        Assert.Equal("ReapplySettingsAppearance", context.ReapplySettingsAppearance.Method.Name);
        Assert.Equal("ApplyAppearanceDelta", context.ApplyAppearance.Method.Name);
        Assert.Equal("ReadUi", context.ReadSettings.Method.Name);
        Assert.Equal("PickThemeImportFile", context.PickThemeImportFile.Method.Name);
        Assert.Equal("PickThemeExportFile", context.PickThemeExportFile.Method.Name);
    });

    // ==================== 外观页 M4d：卡片 / 文字 / CLI ====================

    [Fact]
    public void AppearanceCardsKeepsValidityAndLeavesAlignmentToLayout() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.ShowValidityMark = true;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject cards = SectionBody(page, "appearance.cards");

        // C3：对齐方式整行迁到「布局」分区。这里留下同款下拉就会双写（改了不生效）。
        Assert.DoesNotContain(FindAll<ComboBox>(cards), combo =>
            combo.Items.OfType<ComboBoxItem>().Any(item => (item.Tag as string) == "Right"));

        CardFormRow validityRow = RowByLabel(cards, "有效性标记");
        CardToggle validity = FindAll<CardToggle>(validityRow).Single();
        Assert.True(validity.IsChecked);

        // 有效性标记是外观字段：只走 AppearanceChanged，标脏路径不能接管。
        validity.IsChecked = false;
        // CheckBox 的 Click 只在用户交互时触发，程序化改 IsChecked 不会走写回。
        validity.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, validity));
        Assert.False(settings.Style.ShowValidityMark);
        Assert.True(appearanceChanges > 0);
        Assert.Equal(0, changes);

        // Reload（保存换副本 / 恢复默认 / 导入主题）：控件跟新树，旧树保持原值。
        var next = new Settings();
        next.Style.ShowValidityMark = true;
        page.Reload(next);
        Assert.True(validity.IsChecked);
        Assert.False(settings.Style.ShowValidityMark);
    });

    [Fact]
    public void AppearanceLayoutWritesOverlayAnchorsAndSendsDirtyOnly() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Overlay.LayoutMode = Settings.LayoutModeVertical;
        settings.Overlay.HorizontalAnchor = Settings.HAnchorLeft;
        settings.Overlay.VerticalAnchor = Settings.VAnchorMiddle;

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject layout = SectionBody(page, "appearance.layout");

        ComboBox mode = FindAll<ComboBox>(layout).Single(combo =>
            combo.Items.OfType<ComboBoxItem>().Any(item => (item.Tag as string) == "Horizontal"));
        ComboBox hAnchor = FindAll<ComboBox>(layout).Single(combo =>
            combo.Items.OfType<ComboBoxItem>().Any(item => (item.Tag as string) == "Right"));
        // 纵向只列顶 / 居中两档：宽松的「底 / 自动」不给用户选，避免选了被静默收窄。
        ComboBox vAnchor = FindAll<ComboBox>(layout).Single(combo =>
            combo.Items.OfType<ComboBoxItem>().Any(item => (item.Tag as string) == "Middle"));
        Assert.Equal(2, vAnchor.Items.Count);
        Assert.Equal(0, mode.SelectedIndex);
        Assert.Equal(0, hAnchor.SelectedIndex);
        Assert.Equal(1, vAnchor.SelectedIndex);

        // 布局是几何：写 Overlay 字段，只标脏，绝不能触发外观快照（C-1 同源）。
        mode.SelectedIndex = 1;
        Assert.Equal(Settings.LayoutModeHorizontal, settings.Overlay.LayoutMode);
        Assert.True(changes > 0);
        Assert.Equal(0, appearanceChanges);
        Assert.Equal(4, vAnchor.Items.Count);
        Assert.Equal(Settings.VAnchorMiddle, settings.Overlay.VerticalAnchor);

        hAnchor.SelectedIndex = 1;   // 左 / 居中 / 右 / 自动
        Assert.Equal(Settings.HAnchorCenter, settings.Overlay.HorizontalAnchor);

        vAnchor.SelectedIndex = 2;
        Assert.Equal(Settings.VAnchorBottom, settings.Overlay.VerticalAnchor);

        // Reload：控件跟新树；旧树保留原值。
        var next = new Settings();
        next.Overlay.LayoutMode = Settings.LayoutModeHorizontal;
        next.Overlay.HorizontalAnchor = Settings.HAnchorRight;
        next.Overlay.VerticalAnchor = Settings.VAnchorBottom;
        page.Reload(next);
        Assert.Equal(1, mode.SelectedIndex);
        Assert.Equal(2, hAnchor.SelectedIndex);
        Assert.Equal(2, vAnchor.SelectedIndex);
        Assert.Equal(Settings.HAnchorCenter, settings.Overlay.HorizontalAnchor);

        // 切回纵向：垂直下拉收成两档，字段值保留（不收窄），只改显示。
        mode.SelectedIndex = 0;
        Assert.Equal(2, vAnchor.Items.Count);
        Assert.Equal(Settings.VAnchorBottom, next.Overlay.VerticalAnchor);
    });

    [Fact]
    public void AppearanceTextWritesBackReloadsFiltersFontsAndRegistersColors() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.FontFamily = "KaiTi";
        settings.Style.FontSize = 15;
        settings.Style.IconScale = 1.1;
        settings.Style.Bold = false;
        settings.Style.MonoReadouts = true;
        settings.Style.Foreground = "#F5F5F0";
        settings.Style.TextAlignment = "Card";
        settings.Style.Padding = 12;
        settings.Style.LineHeight = 0;
        settings.Style.TextOutline = false;
        settings.Style.OutlineColor = "#000000";
        settings.Style.OutlineThickness = 1.2;

        int changes = 0;
        int appearanceChanges = 0;
        int previewRefreshes = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++,
            refreshPreview: () => previewRefreshes++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        var textHost = page.Sections.Single(host => host.Section.Id == "appearance.text");
        var textSection = (AppearanceTextSection)textHost.Section;
        DependencyObject text = SectionBody(page, "appearance.text");

        List<AppearanceTextSection.FontItem> fonts = TestFonts();
        textSection.ApplyFontList(fonts, "KaiTi");

        ComboBox fontCombo = FindAll<ComboBox>(text)
            .Single(combo => Math.Abs(combo.Width - 300) < 0.1);
        TextBox fontFilter = FindAll<TextBox>(text)
            .Single(box => Math.Abs(box.Width - 120) < 0.1);
        Assert.Equal(3, fontCombo.Items.Count);
        Assert.Equal("KaiTi", ((AppearanceTextSection.FontItem)fontCombo.SelectedItem).Family);

        // 字体表装好后请求补一帧预览（旧实现由下拉选中同步副作用触发），不标脏、不换主题身份。
        // 进程级缓存可能已在别的测试里预热：构造期的 Reload 也会装一次表，所以只要求至少一次。
        Assert.True(previewRefreshes > 0);

        // 筛选只刷新同一个视图：关键字命中的才留下，选中项被筛掉时 WPF 会清空选择（旧行为）。
        int previewBeforeFilter = previewRefreshes;
        fontFilter.Text = "Sim";
        Assert.Single(fontCombo.Items);
        Assert.Equal("SimSun", ((AppearanceTextSection.FontItem)fontCombo.Items[0]).Family);
        Assert.Equal("KaiTi", settings.Style.FontFamily);   // 筛选不是用户选字体，不写树
        fontFilter.Text = "";
        Assert.Equal(3, fontCombo.Items.Count);
        Assert.Equal("KaiTi", ((AppearanceTextSection.FontItem)fontCombo.SelectedItem).Family);
        Assert.Equal(previewBeforeFilter, previewRefreshes);   // 筛选不是字体表重装

        // 选字体 → 写 FontFamily。
        int beforeAppearance = appearanceChanges;
        fontCombo.SelectedItem = fonts[1];
        Assert.Equal("SimSun", settings.Style.FontFamily);
        Assert.True(appearanceChanges > beforeAppearance);

        // 字号 / 图标字号 / 内边距 / 行高 → 滑块即时写回，数字框跟手。
        Slider fontSize = SliderByRange(text, 6, 96);
        Slider iconScale = SliderByRange(text, 0.5, 3);
        Slider padding = SliderByRange(text, 0, 80);
        Slider lineHeight = SliderByRange(text, 0, 120);
        fontSize.Value = 32;
        Assert.Equal(32, settings.Style.FontSize);
        Assert.Equal("32", NumberBoxOf(fontSize).Text);
        iconScale.Value = 2.25;
        Assert.Equal(2.25, settings.Style.IconScale);
        padding.Value = 24;
        Assert.Equal(24, settings.Style.Padding);
        lineHeight.Value = 18;
        Assert.Equal(18, settings.Style.LineHeight);

        // 数字框是延迟提交：保存前收口，写树但不标脏。
        beforeAppearance = appearanceChanges;
        NumberBoxOf(fontSize).Text = "40";
        page.CommitPendingEdits();
        Assert.Equal(40, settings.Style.FontSize);
        Assert.Equal(beforeAppearance, appearanceChanges);

        // 加粗 / 等宽读数 → 写 Style。
        CardToggle bold = ToggleByText(text, "加粗");
        CardToggle mono = ToggleByText(text, "读数使用等宽数字");
        bold.IsChecked = true;
        Assert.True(settings.Style.Bold);
        mono.IsChecked = false;
        Assert.False(settings.Style.MonoReadouts);

        // 文字颜色 / 对齐 → 写 Style；颜色框登记到「配色方案」镜像。
        CardColorPicker foreground = FindAll<CardColorPicker>(text).Single(picker => !picker.AllowEmpty);
        foreground.InnerTextBox.Text = "#112233";
        Assert.Equal("#112233", settings.Style.Foreground);
        ComboBox align = FindAll<ComboBox>(text).Single(combo =>
            combo.Items.OfType<ComboBoxItem>().Any(item => (item.Tag as string) == "Justify"));
        Assert.Equal(4, align.SelectedIndex);   // 初始「跟随卡片对齐方式」
        align.SelectedIndex = 3;
        Assert.Equal("Justify", settings.Style.TextAlignment);

        // 文字描边：开关只控制选项行显隐；关闭不清颜色值，用户下次打开还能用。
        CardToggle outline = ToggleByText(text, "文字描边");
        CardFormRow outlineRow = RowByLabel(text, "描边颜色");
        Assert.False(EffectiveVisible(outlineRow));
        outline.IsChecked = true;
        Assert.True(settings.Style.TextOutline);
        Assert.True(EffectiveVisible(outlineRow));

        CardColorPicker outlineColor = FindAll<CardColorPicker>(text).Single(picker => picker.AllowEmpty);
        outlineColor.InnerTextBox.Text = "#FF3366";
        Assert.Equal("#FF3366", settings.Style.OutlineColor);
        Slider outlineThickness = SliderByRange(text, 0.2, 10);
        outlineThickness.Value = 3.5;
        Assert.Equal(3.5, settings.Style.OutlineThickness);

        outline.IsChecked = false;
        Assert.False(settings.Style.TextOutline);
        Assert.False(EffectiveVisible(outlineRow));
        Assert.Equal("#FF3366", settings.Style.OutlineColor);

        Assert.NotNull(context.Colors.Find("文字颜色")?.Source);
        Assert.NotNull(context.Colors.Find("描边颜色")?.Source);
        Assert.Equal(0, changes);   // 外观字段只走 AppearanceChanged（C-1）

        // Reload：控件跟随新树，旧树保持原值；字体族再由 ApplyFontList（同一入口）选中。
        var next = new Settings();
        next.Style.FontSize = 40;
        next.Style.IconScale = 2.0;
        next.Style.Bold = true;
        next.Style.MonoReadouts = false;
        next.Style.Foreground = "#ABCDEF";
        next.Style.TextAlignment = "Justify";
        next.Style.Padding = 30;
        next.Style.LineHeight = 22;
        next.Style.TextOutline = true;
        next.Style.OutlineColor = "#FF0000";
        next.Style.OutlineThickness = 2.5;
        next.Style.FontFamily = "SimSun";
        page.Reload(next);

        Assert.Equal(40, fontSize.Value);
        Assert.Equal(2.0, iconScale.Value);
        Assert.True(bold.IsChecked);
        Assert.False(mono.IsChecked);
        Assert.Equal("#ABCDEF", foreground.Value);
        Assert.Equal(3, align.SelectedIndex);
        Assert.Equal(30, padding.Value);
        Assert.Equal(22, lineHeight.Value);
        Assert.True(outline.IsChecked);
        Assert.True(EffectiveVisible(outlineRow));
        Assert.Equal("#FF0000", outlineColor.Value);
        Assert.Equal(2.5, outlineThickness.Value);

        // 进程级字体缓存可能为空：直接注入同一份合成表，验证选中项跟随传入 family。
        textSection.ApplyFontList(fonts, next.Style.FontFamily);
        Assert.Equal("SimSun", ((AppearanceTextSection.FontItem)fontCombo.SelectedItem).Family);

        Assert.Equal(40, settings.Style.FontSize);   // 旧树保持编辑后的值

        // Reload 后继续编辑写新树。
        fontSize.Value = 44;
        Assert.Equal(44, next.Style.FontSize);
        Assert.Equal(40, settings.Style.FontSize);
    });

    [Fact]
    public void AppearanceTextReleaseTransientStateRebuildsFontViewOnReload() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.FontFamily = "KaiTi";

        var context = CreateContext(settings);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        var textSection = (AppearanceTextSection)page.Sections
            .Single(host => host.Section.Id == "appearance.text").Section;
        DependencyObject text = SectionBody(page, "appearance.text");
        ComboBox fontCombo = FindAll<ComboBox>(text)
            .Single(combo => Math.Abs(combo.Width - 300) < 0.1);

        List<AppearanceTextSection.FontItem> fonts = TestFonts();
        textSection.ApplyFontList(fonts, "KaiTi");
        Assert.NotNull(fontCombo.ItemsSource);
        Assert.Equal("KaiTi", ((AppearanceTextSection.FontItem)fontCombo.SelectedItem).Family);

        // 窗口隐藏（S-14）：字体视图释放，过期的后台结果不再往摘掉的控件里回填。
        page.ReleaseTransientState();
        Assert.Null(fontCombo.ItemsSource);
        textSection.ApplyFontList(fonts, "KaiTi");
        Assert.Null(fontCombo.ItemsSource);

        // 再次显示走 Reload：视图从缓存重建，选中项跟随设置树。
        page.Reload(settings);
        textSection.ApplyFontList(fonts, settings.Style.FontFamily);
        Assert.NotNull(fontCombo.ItemsSource);
        Assert.Equal("KaiTi", ((AppearanceTextSection.FontItem)fontCombo.SelectedItem).Family);
    });

    [Fact]
    public void AppearanceCliWritesBackValidatesAndReportsPendingEdits() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Cli = new CliSettings
        {
            MaxWidth = 500,
            MaxHeight = 600,
            EntryMaxHeight = 200,
            MaxEntries = 8,
        };

        int changes = 0;
        int appearanceChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            appearanceChanged: () => appearanceChanges++);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        DependencyObject cli = SectionBody(page, "appearance.cli");

        List<TextBox> boxes = FindAll<TextBox>(cli).ToList();
        Assert.Equal(4, boxes.Count);
        TextBox width = boxes.Single(box => box.Text == "500");
        TextBox height = boxes.Single(box => box.Text == "600");
        TextBox entry = boxes.Single(box => box.Text == "200");
        TextBox entries = boxes.Single(box => box.Text == "8");

        // 回车提交：写树 + 外观标脏（CLI 尺寸属于外观页字段）。
        width.Text = "700";
        PressPreviewEnter(width);
        Assert.Equal(700, settings.Cli.MaxWidth);
        Assert.True(appearanceChanges > 0);
        Assert.Equal(0, changes);

        // 失焦提交。
        height.Text = "900";
        height.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, height));
        Assert.Equal(900, settings.Cli.MaxHeight);

        // 非法输入：不写树，就地标红 + ToolTip（保留原文让用户改）。
        int before = appearanceChanges;
        width.Text = "abc";
        width.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, width));
        Assert.Equal(700, settings.Cli.MaxWidth);
        Assert.Contains("面板宽度需要数字", width.ToolTip as string);
        Assert.Equal(before, appearanceChanges);

        // 超范围：按区间钳制，并把实际生效值写回框。
        width.Text = "9999";
        width.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, width));
        Assert.Equal(1600, settings.Cli.MaxWidth);
        Assert.Equal("1600", width.Text);
        Assert.Contains("超出范围", width.ToolTip as string);

        // 两条区间互相约束：单条记录最大高度不能大于面板最大高度。
        height.Text = "300";
        height.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, height));
        entry.Text = "800";
        entry.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, entry));
        Assert.Equal(300, settings.Cli.EntryMaxHeight);
        Assert.Equal("300", entry.Text);
        Assert.Contains("不能大于面板最大高度", entry.ToolTip as string);

        // 条数按整数区间钳制。
        entries.Text = "150";
        entries.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, entries));
        Assert.Equal(100, settings.Cli.MaxEntries);

        // 未提交的合法输入算「有未保存修改」（旧 ReadUi 判脏会读这些框）；非法文本不算。
        Assert.False(page.HasPendingEdits);
        width.Text = "640";
        Assert.True(page.HasPendingEdits);
        width.Text = "abc";
        Assert.False(page.HasPendingEdits);

        // 保存前提交：写树但不标脏。
        width.Text = "640";
        before = appearanceChanges;
        page.CommitPendingEdits();
        Assert.Equal(640, settings.Cli.MaxWidth);
        Assert.Equal(before, appearanceChanges);
        Assert.False(page.HasPendingEdits);

        // Reload：新树回填，旧树保持原值。
        var next = new Settings();
        next.Cli = new CliSettings
        {
            MaxWidth = 880,
            MaxHeight = 1440,
            EntryMaxHeight = 620,
            MaxEntries = 42,
        };
        page.Reload(next);
        Assert.Equal("880", width.Text);
        Assert.Equal("1440", height.Text);
        Assert.Equal("620", entry.Text);
        Assert.Equal("42", entries.Text);
        Assert.Equal(640, settings.Cli.MaxWidth);

        // Reload 后继续编辑写新树。
        width.Text = "900";
        width.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, width));
        Assert.Equal(900, next.Cli.MaxWidth);
        Assert.Equal(640, settings.Cli.MaxWidth);
    });

    // ==================== 外观页 M4e：主题 / 配色方案 ====================

    [Fact]
    public void AppearanceThemeBuildsListsAppliesThemesAndPreviewBackground() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.ThemeName = "";
        settings.Style.AppearanceId = "";
        settings.Behavior.SettingsTheme = "Dark";
        settings.Behavior.SettingsPreviewBg = "#0B1020";

        int changes = 0;
        int appearanceApplies = 0;
        int reapplies = 0;
        int previewBgChanges = 0;
        var context = CreateContext(settings,
            changed: () => changes++,
            previewBgChanged: _ => previewBgChanges++,
            applyAppearance: () => appearanceApplies++,
            reapplySettingsAppearance: () => reapplies++);

        var section = new AppearanceThemeSection();
        FrameworkElement view = section.CreateView(context);

        // 列表：第 0 项「自定义（当前外观）」，其余是内置主题 / 卡片外观包 / 设置页外观包。
        Assert.Equal(1 + ThemeCatalog.Load().Count, section.ThemeCombo.Items.Count);
        Assert.Equal("自定义（当前外观）", section.ThemeCombo.Items[0] as string);
        Assert.Equal("自定义", section.ThemeName);
        Assert.Equal(0, section.AppearanceCombo.SelectedIndex);
        Assert.Equal(0, section.SettingsAppearanceCombo.SelectedIndex);   // endfield 是默认包

        // 内置主题：套用主题文档 → 写 ThemeName / 清 AppearanceId / 走宿主收口 + 标脏。
        List<ThemePreset> themes = ThemeCatalog.Load();
        section.ThemeCombo.SelectedIndex = 1;
        Assert.Equal(themes[0].Name, settings.Style.ThemeName);
        Assert.Equal("", settings.Style.AppearanceId);
        Assert.Equal(1, appearanceApplies);
        Assert.True(changes > 0);
        Assert.Contains("已套用", section.StatusText);

        // 手动改外观 → 主题身份回落成「自定义」（迁移前窗口 ClearThemeName）。
        section.ClearThemeIdentity();
        Assert.Equal("", settings.Style.ThemeName);
        Assert.Equal(0, section.ThemeCombo.SelectedIndex);
        Assert.Equal("自定义", section.ThemeName);

        // 卡片外观包：写 AppearanceId + 主题名，走同一套外观增量应用。
        List<AppearancePack> packs = AppearanceCatalog.Load();
        section.AppearanceCombo.SelectedIndex = 1;
        Assert.Equal(packs[0].Id, settings.Style.AppearanceId);
        Assert.Equal(packs[0].Name, settings.Style.ThemeName);
        Assert.Equal(2, appearanceApplies);
        Assert.Contains("已套用外观包", section.StatusText);

        // 设置页外观包：只换设置页资源，不重读明暗 / 预览底色。
        List<SettingsAppearancePack> settingsPacks = SettingsAppearanceCatalog.Load();
        int beforeReapplies = reapplies;
        int beforeChanges = changes;
        section.SettingsAppearanceCombo.SelectedIndex = 1;
        Assert.Equal(settingsPacks[1].Id, settings.Behavior.SettingsAppearanceId);
        Assert.Equal(beforeReapplies + 1, reapplies);
        Assert.True(changes > beforeChanges);
        Assert.Contains("设置页外观已切换", section.StatusText);

        // 预览底色：写 Behavior，走专用宿主回调（只标脏 + 防抖刷新资源）。
        section.PreviewBgBox.InnerTextBox.Text = "#123456";
        Assert.Equal("#123456", settings.Behavior.SettingsPreviewBg);
        Assert.Equal(1, previewBgChanges);

        // 「重置」：程序化写值 + 显式走同一处理，再同步配色镜像行。
        Button reset = FindAll<Button>(view)
            .Single(button => button.Content as string == "重置");
        reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, reset));
        Assert.Equal("#0B1020", settings.Behavior.SettingsPreviewBg);
        Assert.Equal(2, previewBgChanges);

        // Reload：主题名 / 预览底色 / 下拉都跟新树，旧树保持原值。
        var next = new Settings();
        next.Style.ThemeName = themes[1].Name;
        next.Behavior.SettingsPreviewBg = "#654321";
        section.Reload(next);
        Assert.Equal(2, section.ThemeCombo.SelectedIndex);
        Assert.Equal(themes[1].Name, section.ThemeName);
        Assert.Equal("#654321", section.PreviewBgBox.Value);
        // 旧树停在「重置」后的默认值（#123456 已被重置覆盖）。
        Assert.Equal("#0B1020", settings.Behavior.SettingsPreviewBg);
    });

    [Fact]
    public void AppearanceThemePreviewCacheReusesSurfaceAndReleasesOnHide() => RunSta(() =>
    {
        var settings = new Settings();
        var context = CreateContext(settings);
        var section = new AppearanceThemeSection();
        section.CreateView(context);

        // 首帧同步渲染：一个 surface + 一对位图。
        Assert.Equal(1, section.PreviewSurfaceBuilds);
        Assert.Equal(2, section.PreviewBitmapBuilds);

        // 第一帧的签名里位图尺寸还是 0（旧实现同源），再渲染一次让签名稳定到实际尺寸。
        section.RenderPreviewNow();
        Assert.Equal(1, section.PreviewSurfaceBuilds);
        Assert.Equal(2, section.PreviewBitmapBuilds);
        string signature = section.PreviewSignature;
        Assert.False(string.IsNullOrEmpty(signature));

        // 主题没变：整次渲染跳过，surface / 位图都不重建。
        section.RenderPreviewNow();
        Assert.Equal(signature, section.PreviewSignature);
        Assert.Equal(1, section.PreviewSurfaceBuilds);
        Assert.Equal(2, section.PreviewBitmapBuilds);

        // 主题变了但尺寸 / DPI 不变：复用同一对位图，只换签名。
        settings.Style.Foreground = "#123456";
        section.RenderPreviewNow();
        Assert.NotEqual(signature, section.PreviewSignature);
        Assert.Equal(1, section.PreviewSurfaceBuilds);
        Assert.Equal(2, section.PreviewBitmapBuilds);

        // 隐藏释放：签名清空；再渲染重建 surface 与一对位图。
        section.ReleasePreviewCache();
        Assert.Null(section.PreviewSignature);
        section.RenderPreviewNow();
        Assert.False(string.IsNullOrEmpty(section.PreviewSignature));
        Assert.Equal(2, section.PreviewSurfaceBuilds);
        Assert.Equal(4, section.PreviewBitmapBuilds);
    });

    [Fact]
    public void AppearanceThemeDisablesFileButtonsWithoutHostCallbacks() => RunSta(() =>
    {
        var section = new AppearanceThemeSection();
        section.CreateView(CreateContext(new Settings()));

        Assert.False(section.ImportButton.IsEnabled);
        Assert.False(section.ExportButton.IsEnabled);
        Assert.False(string.IsNullOrEmpty(section.ImportButton.ToolTip as string));
        Assert.False(string.IsNullOrEmpty(section.ExportButton.ToolTip as string));
    });

    [Fact]
    public void AppearanceThemeImportsAndExportsThroughHostCallbacks() => RunSta(() =>
    {
        // 用测试输出目录而不是 %TEMP%：宿主的沙箱只保证工作区可写（临时目录可能被拒绝）。
        string dir = Path.Combine(AppContext.BaseDirectory, "mirrorpond-m4e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string exportPath = Path.Combine(dir, "exported.mptheme");
            var settings = new Settings();
            settings.Style.Foreground = "#112233";
            settings.Style.ThemeName = "测试主题";

            string suggested = null;
            var context = CreateContext(settings,
                pickThemeExport: name =>
                {
                    suggested = name;
                    return exportPath;
                },
                pickThemeImport: () => exportPath,
                readSettings: () => settings);

            var section = new AppearanceThemeSection();
            FrameworkElement view = section.CreateView(context);

            Button export = FindAll<Button>(view)
                .Single(button => button.Content as string == "导出当前外观…");
            Assert.True(export.IsEnabled);
            export.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, export));

            Assert.True(File.Exists(exportPath));
            Assert.Equal("测试主题", suggested);
            Assert.Contains("已导出到", section.StatusText);

            // 导入走后台解析 + UI 线程套用：给 STA 线程装上 Dispatcher 同步上下文再泵到状态落定。
            var settingsBeforeImport = new Settings();
            settingsBeforeImport.Style.Foreground = "#FFFFFF";
            var importContext = CreateContext(settingsBeforeImport,
                pickThemeImport: () => exportPath,
                applyAppearance: () => { });
            var importSection = new AppearanceThemeSection();
            FrameworkElement importView = importSection.CreateView(importContext);

            SynchronizationContext previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try
            {
                Button import = FindAll<Button>(importView)
                    .Single(button => button.Content as string == "导入主题…");
                import.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, import));
                PumpUntil(() => importSection.StatusText?.StartsWith("已导入") == true, 10000);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }

            Assert.StartsWith("已导入", importSection.StatusText);
            Assert.Equal("exported", settingsBeforeImport.Style.ThemeName);
            Assert.Equal("#112233", settingsBeforeImport.Style.Foreground);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex)
            {
                // 临时目录清理失败不影响断言结果（导出 / 导入内容已经验证），留日志便于排查文件占用。
                Log.Warn($"清理临时主题目录失败: {ex.Message}");
            }
        }
    });

    [Fact]
    public void AppearanceThemeAndPaletteReloadOntoNewTree() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.ThemeName = "";
        settings.Style.Accent = "#111111";
        settings.Behavior.SettingsPreviewBg = "#000000";

        var context = CreateContext(settings);
        var page = new SettingsPageHost(
            SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId), context);
        var theme = (AppearanceThemeSection)page.Sections
            .Single(host => host.Section.Id == "appearance.theme").Section;

        var next = new Settings();
        next.Style.ThemeName = ThemeCatalog.Load()[0].Name;
        next.Style.Accent = "#222222";
        next.Style.Background = "#555555";
        next.Behavior.SettingsPreviewBg = "#333333";
        page.Reload(next);

        Assert.Equal(1, theme.ThemeCombo.SelectedIndex);
        Assert.Equal(ThemeCatalog.Load()[0].Name, theme.ThemeName);
        Assert.Equal("#333333", theme.PreviewBgBox.Value);
        Assert.Equal("#222222", context.Colors.Find("强调色").Row.Value);
        // 有原控件的行（背景 30 晚于配色方案 11 创建）也必须拿到新树，而不是旧控件值。
        Assert.Equal("#555555", context.Colors.Find("背景色").Row.Value);
        Assert.Equal("#111111", settings.Style.Accent);   // 旧树保持不变

        // Reload 后继续编辑必须写新树。
        context.Colors.Find("强调色").Row.InnerTextBox.Text = "#444444";
        Assert.Equal("#444444", next.Style.Accent);
        Assert.Equal("#111111", settings.Style.Accent);
    });

    [Fact]
    public void UncreatedThemeAndPaletteSectionsDoNotTouchSettings() => RunSta(() =>
    {
        var settings = new Settings();
        settings.Style.ThemeName = "保留";
        settings.Style.Accent = "#AABBCC";
        settings.Behavior.SettingsPreviewBg = "#010203";
        int changes = 0;
        var context = CreateContext(settings, changed: () => changes++);

        var themeHost = new SettingsSectionHost(new AppearanceThemeSection(), context, expanded: false);
        var paletteHost = new SettingsSectionHost(new AppearancePaletteSection(), context, expanded: false);

        themeHost.Reload(settings);
        themeHost.CommitPendingEdits();
        themeHost.RefreshAppearance(settings.Style);
        paletteHost.Reload(settings);
        paletteHost.CommitPendingEdits();
        paletteHost.RefreshAppearance(settings.Style);

        Assert.False(themeHost.IsBodyCreated);
        Assert.False(paletteHost.IsBodyCreated);
        Assert.Equal("保留", settings.Style.ThemeName);
        Assert.Equal("#AABBCC", settings.Style.Accent);
        Assert.Equal("#010203", settings.Behavior.SettingsPreviewBg);
        Assert.Equal(0, changes);
        Assert.Empty(context.Colors.Fields);
    });

    /// <summary>
    /// 在当前 STA 线程上泵 Dispatcher，直到条件满足或超时（导入主题的 await 续体会回到
    /// 这里装的 <see cref="DispatcherSynchronizationContext"/>）。
    /// </summary>
    static void PumpUntil(Func<bool> condition, int timeoutMs)
    {
        if (condition()) return;

        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        var frame = new DispatcherFrame();
        var poll = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(10),
        };
        var timeout = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(timeoutMs),
        };
        poll.Tick += (sender, e) =>
        {
            if (!condition()) return;
            poll.Stop();
            timeout.Stop();
            frame.Continue = false;
        };
        timeout.Tick += (sender, e) =>
        {
            poll.Stop();
            timeout.Stop();
            frame.Continue = false;
        };
        poll.Start();
        timeout.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>M4d 合成字体表：不依赖机器字体（CI / 干净环境也能稳定验证筛选与选中）。</summary>
    static List<AppearanceTextSection.FontItem> TestFonts() => new()
    {
        new() { Family = "KaiTi", Display = "楷体 (KaiTi)", Chinese = true },
        new() { Family = "SimSun", Display = "宋体 (SimSun)", Chinese = true },
        new() { Family = "Consolas", Display = "Consolas", Chinese = false },
    };

    /// <summary>CLI 尺寸框走 PreviewKeyDown 提交；合成回车只需要一个非空输入源。</summary>
    static void PressPreviewEnter(TextBox box) =>
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new StubPresentationSource(), 0, Key.Enter)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });

    static ISettingsSectionHost DataSectionHost(SettingsPageHost page, string id) =>
        page.Sections.Single(host => host.Section.Id == id);

    /// <summary>取某个外观分区的已创建主体（Expander.Content）：测试只在自己的分区里找控件，
    /// 不会被同页其它分区的同名 / 同类控件串号。</summary>
    static DependencyObject SectionBody(SettingsPageHost page, string id)
    {
        ISettingsSectionHost host = page.Sections.Single(entry => entry.Section.Id == id);
        return ((ContentControl)host).Content as DependencyObject;
    }

    static CardToggle ToggleByText(DependencyObject root, string text) =>
        FindAll<CardToggle>(root).Single(toggle => toggle.Text == text);

    static ComboBox ComboByTag(DependencyObject root, string tag) =>
        FindAll<ComboBox>(root).Single(combo => combo.Items.OfType<ComboBoxItem>()
            .Any(item => string.Equals(item.Tag as string, tag, StringComparison.Ordinal)));

    static Slider SliderByRange(DependencyObject root, double minimum, double maximum) =>
        FindAll<Slider>(root).Single(slider =>
            Math.Abs(slider.Minimum - minimum) < 0.0001 && Math.Abs(slider.Maximum - maximum) < 0.0001);

    static CardFormRow RowByLabel(DependencyObject root, string label) =>
        FindAll<CardFormRow>(root).Single(row => row.Label == label);

    static bool PanelHasChild<T>(Panel panel, Func<T, bool> predicate) where T : DependencyObject
    {
        foreach (object child in panel.Children)
        {
            if (child is T match && predicate(match)) return true;
        }
        return false;
    }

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

    /// <summary>滑块所在横向 StackPanel 里的数字框（外观「高级」分区的 Slider↔TextBox 行）。</summary>
    static TextBox NumberBoxOf(Slider slider) =>
        ((StackPanel)slider.Parent).Children.OfType<TextBox>().Single();

    /// <summary>按表单行标题取「滑块 + 数字框」；图片不透明度等多控件行也只取唯一滑块。</summary>
    static (Slider Slider, TextBox Box) NumberRow(DependencyObject root, string label)
    {
        Slider slider = FindAll<Slider>(RowByLabel(root, label)).Single();
        return (slider, NumberBoxOf(slider));
    }

    /// <summary>
    /// 沿逻辑父链求「等效可见」：测试里没有窗口，<c>UIElement.IsVisible</c> 恒为 false，
    /// 只能逐级检查 Visibility（选项整段由 StackPanel 的 Collapsed 承担）。
    /// </summary>
    static bool EffectiveVisible(DependencyObject node)
    {
        for (DependencyObject current = node; current is not null;
             current = LogicalTreeHelper.GetParent(current))
        {
            if (current is UIElement element && element.Visibility != Visibility.Visible) return false;
        }
        return true;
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
                                                ISettingsDeviceSource devices = null, Action clearKeys = null,
                                                Action refreshPreview = null, Func<GlassRuntimeState> glassState = null,
                                                Func<string, string> pickImage = null,
                                                Action<string> previewBgChanged = null,
                                                Action applyAppearance = null,
                                                Action reapplySettingsAppearance = null,
                                                Func<string> pickThemeImport = null,
                                                Func<string, string> pickThemeExport = null,
                                                Func<Settings> readSettings = null) => new()
    {
        Settings = settings ?? new Settings(),
        Dark = true,
        Style = settings?.Style ?? new StyleSettings(),
        Changed = changed ?? (() => { }),
        AppearanceChanged = appearanceChanged ?? (() => { }),
        RefreshPreview = refreshPreview,
        GlassState = glassState,
        SetStatus = status ?? (_ => { }),
        OnPosition = (_, _, _) => { },
        ClearKeys = clearKeys,
        Devices = devices ?? new StubDeviceSource(),
        PickImageFile = pickImage,
        PreviewBackgroundChanged = previewBgChanged,
        ApplyAppearance = applyAppearance,
        ReapplySettingsAppearance = reapplySettingsAppearance,
        PickThemeImportFile = pickThemeImport,
        PickThemeExportFile = pickThemeExport,
        ReadSettings = readSettings,
    };

    sealed class StubDeviceSource : ISettingsDeviceSource
    {
        readonly int _monitorCount;

        public StubDeviceSource(int count = 1)
        {
            _monitorCount = Math.Max(1, count);
        }

        /// <summary>枚举次数：外观刷新 / 未创建刷新都不许增加它。</summary>
        public int GetCalls { get; private set; }

        /// <summary>GPU 张数（<c>Failed</c> 时按占位项补齐，与真实 catalog 同语义）。</summary>
        public int GpuCount { get; set; } = 1;

        /// <summary>真实网卡名；第 0 项永远是「自动选择」。</summary>
        public List<string> Adapters { get; } = new() { "网卡 A" };

        /// <summary>固定磁盘名；<see cref="DriveSnapshotAvailable"/> 为 false 时不可见（冷缓存）。</summary>
        public List<string> Drives { get; } = new() { "C:", "D:" };

        /// <summary>固定磁盘快照是否已到位；false = 后台还在枚举（界面摆「正在检测」占位）。</summary>
        public bool DriveSnapshotAvailable { get; set; } = true;

        /// <summary>
        /// 本轮设备枚举是否失败。GPU / 网卡在失败轮保留保护值；磁盘是否回滚还取决于
        /// <see cref="DriveSnapshotAvailable"/>（阶段 2 M3 修复 I-1）。
        /// </summary>
        public bool Failed { get; set; }

        /// <summary>网卡「刷新」按钮调用次数。</summary>
        public int AdapterRefreshes { get; private set; }

        public void BeginEnumeration()
        {
        }

        public bool IsSnapshotPending => false;

        public (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current)
        {
            GetCalls++;
            var items = new List<string>();
            for (int i = 0; i < _monitorCount; i++) items.Add($"显示器 {i + 1}");
            return (items, Math.Max(0, Math.Min(current, items.Count - 1)));
        }

        public (IReadOnlyList<string> Items, int SelectedIndex) GetGpuOptions(int current)
        {
            GetCalls++;
            var items = new List<string> { "汇总（所有 GPU）" };
            if (Failed || GpuCount <= 0)
            {
                // 失败 / 0 张：按设置值补齐占位项，下标与真实列表同语义（GpuIndex = 下标 - 1）。
                int last = Math.Max(0, current);
                for (int i = 0; i <= last; i++) items.Add($"GPU {i}（独立统计，正在检测）");
                return (items, current < 0 ? 0 : current + 1);
            }

            for (int i = 0; i < GpuCount; i++) items.Add($"GPU {i}（独立统计）");
            int index = current + 1;
            if (index < 0 || index >= items.Count) index = 0;
            return (items, index);
        }

        public (IReadOnlyList<string> Items, int SelectedIndex) GetAdapterOptions(string current)
        {
            GetCalls++;
            var items = new List<string> { "自动选择（流量最大的网卡）" };
            if (Failed)
            {
                int index = 0;
                if (!string.IsNullOrEmpty(current))
                {
                    items.Add(current);
                    index = 1;
                }
                return (items, index);
            }

            items.AddRange(Adapters);
            int found = string.IsNullOrEmpty(current) ? 0 : items.IndexOf(current);
            return (items, found >= 0 ? found : 0);
        }

        public (IReadOnlyList<string> Items, bool SnapshotAvailable) GetFixedDriveOptions()
        {
            GetCalls++;
            if (!DriveSnapshotAvailable) return (Array.Empty<string>(), false);
            return (Drives, true);
        }

        public (IReadOnlyList<string> Items, int SelectedIndex) GetRefreshOptions(int current)
        {
            List<string> items = SettingsDeviceCatalog.GetRefreshOptions(current, out int index);
            return (items, index);
        }

        public (IReadOnlyList<string> Items, int SelectedIndex) GetNvidiaOptions(int current)
        {
            List<string> items = SettingsDeviceCatalog.GetNvidiaOptions(current, out int index);
            return (items, index);
        }

        public IReadOnlyList<int> RefreshOptions => SettingsDeviceCatalog.RefreshOptions;

        public IReadOnlyList<int> NvidiaOptions => SettingsDeviceCatalog.NvidiaOptions;

        public void RequestAdapterRefresh() => AdapterRefreshes++;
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
