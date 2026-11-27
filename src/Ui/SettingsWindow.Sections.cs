using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页分区容器接线（2.51.1 阶段 2）。
///
/// 两套折叠逻辑共存：
/// · legacy 页（内容，以及外观页尚未迁移的主题 / 配色方案）继续由 <see cref="SettingsLegacySections"/> 把
///   <c>SectionTitle</c> + 后续控件自动包成 Expander；
/// · 已迁页的分区自己就是分区容器——普通分区 <see cref="SettingsSectionHost"/>（Expander），
///   扁平分区 <see cref="SettingsFlatSectionHost"/>（无外壳，body 直接平铺），页宿主不会再包它。
/// 每迁完一页，就把该页的 XAML 内容换成 <c>ContentControl</c> 并在 <see cref="CreateSettingsPageHosts"/>
/// 里挂上 <see cref="SettingsPageHost"/>；外观页 M4 自下而上迁移，暂由 <see cref="ExtractAppearanceLegacyContent"/>
/// 在运行时把旧 StackPanel 交给页宿主。本文件只处理「哪些子树的折叠由谁负责」。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>行为页宿主；构造完成后才有值（模块的 CreateView 要读 LoadUi 克隆出的 _working）。</summary>
    SettingsPageHost _behaviorPage;

    /// <summary>数据源页宿主；设备快照回填 / 失败保护都由它下面的分区模块承担。</summary>
    SettingsPageHost _dataPage;

    /// <summary>热键页宿主；同上，构造时模块直接读 _working。</summary>
    SettingsPageHost _hotkeysPage;

    /// <summary>
    /// 外观页宿主（阶段 2 M4a–M4d）。外观页仍是大段 legacy XAML：宿主创建时把外观 TabItem 里
    /// <c>ScrollViewer</c> 的内层 <c>StackPanel</c> 抽出来当 <c>legacyContent</c>，再把 TabItem
    /// 内容换成页宿主；已注册「卡片」（12）/「文字」（15）/「CLI 交互面板」（20）/「背景」（30）/
    /// 「装饰」（40）/「等高线」（50）/「动效」（60）/「终末地视觉」（70）/「高级」（100）九个分区，
    /// 按 Order 接在 legacy（主题 / 配色方案）之后，仍保持迁移前的页面顺序。
    /// </summary>
    SettingsPageHost _appearancePage;

    /// <summary>外观页在 <see cref="Tabs"/> 里的固定位置（内容 0 / 外观 1 / 数据源 2 / 行为 3 / 热键 4）。</summary>
    const int AppearanceTabIndex = 1;

    /// <summary>
    /// 已迁移页宿主（保存前校验遍历用）。顺序固定为外观 → 数据源 → 行为 → 热键，与标签页顺序一致；
    /// 未迁页（内容）还是 legacy XAML，不在这里，自然不参与分区校验。
    /// </summary>
    IEnumerable<SettingsPageHost> MigratedPages()
    {
        if (_appearancePage is not null) yield return _appearancePage;
        if (_dataPage is not null) yield return _dataPage;
        if (_behaviorPage is not null) yield return _behaviorPage;
        if (_hotkeysPage is not null) yield return _hotkeysPage;
    }

    void BuildCollapsibleSections()
    {
        long perfGroups = SettingsPerf.Begin(SettingsPerf.Stages.Groups);
        Style titleStyle = TryFindResource("SectionTitle") as Style;
        Style sectionStyle = TryFindResource("SettingsSection") as Style;
        if (titleStyle is null || sectionStyle is null)
        {
            Log.Warn("设置分组样式缺失，本轮不生成可折叠分组");
            SettingsPerf.End(SettingsPerf.Stages.Groups, perfGroups);
            return;
        }

        int count = 0;
        foreach (object item in Tabs.Items)
        {
            if (item is not TabItem tab) continue;
            // 页宿主里的模块分区自己就是 Expander；只有 legacy 子树才走自动包裹。
            if (IsSectionPage(tab.Content)) continue;
            if (tab.Content is DependencyObject content)
                count += SettingsLegacySections.Wrap(content, titleStyle, sectionStyle);
        }

        Log.Info($"设置页 legacy 子树已生成 {count} 个可折叠分组");
        SettingsPerf.End(SettingsPerf.Stages.Groups, perfGroups);
    }

    /// <summary>该页是否已经由 <see cref="SettingsPageHost"/> 承载（含 ContentControl 包一层的写法）。</summary>
    static bool IsSectionPage(object content) =>
        content is SettingsPageHost ||
        (content is ContentControl control && control.Content is SettingsPageHost);

    /// <summary>
    /// 创建已迁页的宿主。必须在 <see cref="LoadUi"/> 之后调用：模块首次展开直接读当前工作副本，
    /// 而工作副本是 LoadUi 克隆 / Normalize 出来的，早于它创建会读到 null 或未归一化的值。
    /// </summary>
    void CreateSettingsPageHosts()
    {
        if (_working is null)
        {
            // LoadUi 克隆失败时没有工作副本可读：给一个可见占位，不能让迁过去的页看起来是空白页。
            BehaviorPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，行为页分区内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            DataPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，数据源页分区内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            HotkeysPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，热键页分区内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            // 外观页还没换成 ContentControl：失败时同样给可见占位，不把半装载的旧页留在界面上。
            if (Tabs.Items.Count > AppearanceTabIndex && Tabs.Items[AppearanceTabIndex] is TabItem appearanceTab)
            {
                appearanceTab.Content = new TextBlock
                {
                    Text = "设置副本不可用，外观页分区内容无法加载（详情见日志）",
                    Margin = new Thickness(18, 16, 18, 0),
                    TextWrapping = TextWrapping.Wrap,
                };
            }
            return;
        }

        // 四个页宿主共用同一份上下文：工作副本 / 明暗 / 外观令牌只有一个来源，
        // 保存后页宿主 Reload 重绑的也是同一个对象。
        SettingsSectionContext context = CreateSectionContext();

        SettingsPageDefinition appearance = SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId);
        if (appearance is null)
        {
            Log.Warn("外观页分区目录缺失，外观页保持原 legacy 内容（动效 / 终末地 / 高级分区不会出现）");
        }
        else if (ExtractAppearanceLegacyContent(out TabItem appearanceTab) is FrameworkElement legacy)
        {
            // 外观页没有 ContentControl 容器：运行时把旧 StackPanel 搬进页宿主，TabItem 内容换成宿主。
            _appearancePage = new SettingsPageHost(appearance, context, legacy);
            appearanceTab.Content = _appearancePage;
        }

        SettingsPageDefinition behavior = SettingsSectionCatalog.Find(SettingsSectionCatalog.BehaviorPageId);
        if (behavior is null)
        {
            Log.Warn("行为页分区目录缺失，行为页保持空白容器（未回退到旧 XAML）");
        }
        else
        {
            _behaviorPage = new SettingsPageHost(behavior, context);
            BehaviorPageContent.Content = _behaviorPage;
        }

        SettingsPageDefinition data = SettingsSectionCatalog.Find(SettingsSectionCatalog.DataPageId);
        if (data is null)
        {
            Log.Warn("数据源页分区目录缺失，数据源页保持空白容器（未回退到旧 XAML）");
        }
        else
        {
            // 数据源页没有 legacy 片段：7 个分区就是整页内容。
            _dataPage = new SettingsPageHost(data, context);
            DataPageContent.Content = _dataPage;
            // 分区已读当前快照：此时再启动「稍后回填」泵，冷缓存占位不会被永远留在界面上。
            HookDataPageSnapshots();
        }

        SettingsPageDefinition hotkeys = SettingsSectionCatalog.Find(SettingsSectionCatalog.HotkeysPageId);
        if (hotkeys is null)
        {
            Log.Warn("热键页分区目录缺失，热键页保持空白容器（未回退到旧 XAML）");
            return;
        }

        // 顶部提示不属于「全局」分区：作为 legacy 内容交给页宿主，保持它在折叠组之外。
        // 卡片动作面板已拆成同级扁平分区 hotkeys.cards，由页宿主按 Order 平铺在「全局」之后。
        _hotkeysPage = new SettingsPageHost(hotkeys, context, CreateHotkeysPageHint());
        HotkeysPageContent.Content = _hotkeysPage;
    }

    /// <summary>
    /// 把外观页 legacy 子树从 TabItem 的 <c>ScrollViewer</c> 里取出来交给页宿主。
    ///
    /// 外观页目前只迁了「动效 / 终末地视觉 / 高级」三个分区，其余 8 个分组仍是大段 XAML，
    /// 所以没有像其它页那样在 XAML 里放 <c>ContentControl</c>：运行时把内层 <c>StackPanel</c>
    /// 作为 <c>legacyContent</c> 交给页宿主，再把 TabItem 内容换成页宿主。
    ///
    /// 此时 <see cref="BuildCollapsibleSections"/> 已经跑过：legacy 子树里的 <c>SectionTitle</c>
    /// 都被包成了 Expander，页宿主 <c>EnsureLegacyWrapped</c> 对这份子树是 0 命中，不会二次包裹。
    /// 结构不是预期时返回 null 并记 Error，调用方保留旧页，不把 legacy 内容弄丢。
    /// </summary>
    FrameworkElement ExtractAppearanceLegacyContent(out TabItem tab)
    {
        tab = null;
        if (Tabs.Items.Count <= AppearanceTabIndex || Tabs.Items[AppearanceTabIndex] is not TabItem found)
        {
            Log.Error("外观页标签缺失，无法提取 legacy 子树；外观页保持原状");
            return null;
        }

        if (!TryExtractLegacyTabContent(found, out StackPanel panel))
        {
            Log.Error("外观页不是预期的 ScrollViewer + StackPanel 结构，无法提取 legacy 子树；外观页保持原状");
            return null;
        }

        tab = found;
        return panel;
    }

    /// <summary>
    /// 从 legacy 页 TabItem 里取出 <c>ScrollViewer</c> 的内层 <c>StackPanel</c>（阶段 2 M4a 的提取逻辑，
    /// M4b 抽成静态方法以便 STA 测试直接验证成功 / 失败两种形状）。
    ///
    /// 一个元素只能有一个父级：先从 ScrollViewer 上摘下；页边距清零（页宿主自带 18,16,18,24，
    /// 不清零会翻倍）。结构不是预期时返回 false 且**不动原树**，调用方保留旧页。
    /// </summary>
    internal static bool TryExtractLegacyTabContent(TabItem tab, out StackPanel panel)
    {
        panel = null;
        if (tab?.Content is not ScrollViewer scroller || scroller.Content is not StackPanel inner)
            return false;

        scroller.Content = null;
        inner.Margin = new Thickness(0);
        panel = inner;
        return true;
    }

    /// <summary>
    /// 热键页顶部提示。迁移前它是 XAML 里「全局」分组之外的一行说明，
    /// 迁成分区后仍放在页宿主 legacy 位置（第一个子元素），不塞进模块 body。
    /// </summary>
    static TextBlock CreateHotkeysPageHint()
    {
        var hint = new TextBlock
        {
            Text = "点击输入框后按组合键；Esc 或清空可取消。卡片呼出热键在内容页设置。",
            TextWrapping = TextWrapping.Wrap,
        };
        if (hint.TryFindResource("Hint") is Style style) hint.Style = style;
        return hint;
    }

    /// <summary>
    /// 分区上下文：宿主只交出数据与回调，模块拿不到 SettingsWindow 本身。
    ///
    /// 两个改动回调刻意分开（阶段 2 修复 C-1）：
    /// · <c>Changed</c> 只标脏，不清主题名 / 外观包身份、不重建预览；
    /// · <c>AppearanceChanged</c> 才走 <see cref="UiChanged"/>（清主题身份 + 重建预览）。
    /// 行为页的开关 / 显示器 / X / Y / 固定宽度在旧页从不触发 UiChanged，把它们接到 UiChanged
    /// 会在保存时静默清掉 <c>Style.ThemeName</c> / <c>Style.AppearanceId</c>。
    /// </summary>
    SettingsSectionContext CreateSectionContext() => new()
    {
        Settings = _working,
        Dark = _settingsDark,
        Style = _working.Style,
        Changed = MarkDirty,
        AppearanceChanged = UiChanged,
        // 字体表后台回填后补一帧预览：旧实现由下拉选中同步副作用触发，迁移后显式声明
        // （只重绘缩略图，不标脏、不清主题身份）。
        RefreshPreview = RequestThemePreview,
        // 背景 / 装饰分区里的原位置颜色框要跟「配色方案」镜像行双向同步（阶段 2 M4c）。
        RegisterColorSource = RegisterColorSource,
        // 背景图片对话框归窗口：模块只拿结果（取消 / 失败 = null）。
        PickImageFile = PickImageFile,
        // 旧「高级」分区末尾的「当前实际：…」；无头截图没有宿主，传 null。
        GlassState = _glassState,
        SetStatus = text => StatusText.Text = text,
        OnPosition = (x, y, monitor) =>
        {
            if (_onPosition is not null) _onPosition(x, y, monitor);
        },
        ClearKeys = () =>
        {
            if (_onClearKeys is not null) _onClearKeys();
        },
        // 网卡「刷新」按钮已经让 provider 后台重查；这里只把「稍后回填」的轮询挂上。
        ScheduleDeviceSnapshot = () => _devicePump?.Begin(),
        Devices = SettingsDeviceSource.Shared,
    };

    /// <summary>明暗 / 外观令牌变化时同步给页宿主（模块内部控件走 DynamicResource，不重建）。</summary>
    void SyncSectionAppearance()
    {
        _appearancePage?.UpdateAppearance(_settingsDark, _working?.Style);
        _behaviorPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _dataPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _hotkeysPage?.UpdateAppearance(_settingsDark, _working?.Style);
    }

    /// <summary>叠层实时锚点：页宿主只转发给已创建的行为·窗口分区；未创建时忽略。</summary>
    public void SyncAnchor(double x, double y, int monitor) =>
        _behaviorPage?.SyncAnchor(x, y, monitor);
}
