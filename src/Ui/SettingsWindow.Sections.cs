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
/// · legacy 页（M5 起只剩内容页的卡片列表）继续由 <see cref="SettingsLegacySections"/> 把
///   <c>SectionTitle</c> + 后续控件自动包成 Expander；
/// · 已迁页的分区自己就是分区容器——普通分区 <see cref="SettingsSectionHost"/>（Expander），
///   扁平分区 <see cref="SettingsFlatSectionHost"/>（无外壳，body 直接平铺），页宿主不会再包它。
/// 每迁完一页，就把该页的 XAML 内容换成 <c>ContentControl</c> 并在 <see cref="CreateSettingsPageHosts"/>
/// 里挂上 <see cref="SettingsPageHost"/>；外观页 M4e 起 11 个分区全部迁完，不再有 legacy 子树。
/// 内容页（M5）只换页壳：卡片列表仍是 XAML，页宿主用固定页壳接住它（不套分区契约）。
/// 本文件只处理「哪些子树的折叠由谁负责」。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>
    /// 内容页宿主（阶段 2 M5）：零分区 + 固定页壳。卡片列表 / <see cref="CardEditor"/> 仍是 XAML，
    /// 窗口构造时把内层 Grid 从 legacy 壳里摘出来交给它；页级 Reload / Validate 因此天然无副作用。
    /// </summary>
    SettingsPageHost _contentPage;

    /// <summary>行为页宿主；构造完成后才有值（模块的 CreateView 要读 LoadUi 克隆出的 _working）。</summary>
    SettingsPageHost _behaviorPage;

    /// <summary>数据源页宿主；设备快照回填 / 失败保护都由它下面的分区模块承担。</summary>
    SettingsPageHost _dataPage;

    /// <summary>热键页宿主；同上，构造时模块直接读 _working。</summary>
    SettingsPageHost _hotkeysPage;

    /// <summary>
    /// 外观页宿主（阶段 2 M4a–M4e）。M4e 起 11 个分区全部迁完：页 XAML 只留
    /// <see cref="AppearancePageContent"/> 容器，不再有 legacy 子树；主题 / 配色方案
    /// 与卡片 / 文字 / CLI / 背景 / 装饰 / 等高线 / 动效 / 终末地视觉 / 高级一起按 Order 创建。
    /// </summary>
    SettingsPageHost _appearancePage;
    SettingsPageHost _motionPage;

    /// <summary>关于页宿主（J2 C12）：独立顶层页，单分区 about.info。</summary>
    SettingsPageHost _aboutPage;

    /// <summary>
    /// 分区上下文（J2 C13）：只留一份引用，供跨页导航在切页后把关键词交给关于页。
    /// 上下文是构造页宿主时建的，页宿主重建时随之失效——所以重建入口只有一个
    /// （<see cref="CreateSettingsPageHosts"/>），这里不额外缓存分区实例。
    /// </summary>
    SettingsSectionContext _sectionContext;

    /// <summary>
    /// 已迁移页宿主（保存前校验遍历用）。顺序固定为内容 → 外观 → 动效 → 数据源 → 行为 → 热键 → 关于，
    /// 与标签页顺序一致；内容页是零分区页，遍历到它没有副作用。
    /// </summary>
    IEnumerable<SettingsPageHost> MigratedPages()
    {
        if (_contentPage is not null) yield return _contentPage;
        if (_appearancePage is not null) yield return _appearancePage;
        if (_motionPage is not null) yield return _motionPage;
        if (_dataPage is not null) yield return _dataPage;
        if (_behaviorPage is not null) yield return _behaviorPage;
        if (_hotkeysPage is not null) yield return _hotkeysPage;
        if (_aboutPage is not null) yield return _aboutPage;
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
            ContentPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，卡片列表页壳无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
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
            AppearancePageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，外观页分区内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            MotionPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，动效页无法加载，详情见日志",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            AboutPageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，关于页内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            return;
        }

        // 七个页宿主共用同一份上下文：工作副本 / 明暗 / 外观令牌只有一个来源，
        // 保存后页宿主 Reload 重绑的也是同一个对象；跨页导航也靠这份上下文找关于页。
        SettingsSectionContext context = CreateSectionContext();
        _sectionContext = context;

        SettingsPageDefinition content = SettingsSectionCatalog.Find(SettingsSectionCatalog.ContentPageId);
        if (content is null)
        {
            Log.Warn("内容页分区目录缺失，内容页保持原卡片列表（页壳不迁移）");
        }
        else
        {
            CreateContentPageHost(content, context);
        }

        SettingsPageDefinition appearance = SettingsSectionCatalog.Find(SettingsSectionCatalog.AppearancePageId);
        if (appearance is null)
        {
            Log.Warn("外观页分区目录缺失，外观页保持空白容器（未回退到旧 XAML）");
        }
        else
        {
            // 外观页 11 个分区就是整页内容（M4e：不再传 legacy 子树）。
            _appearancePage = new SettingsPageHost(appearance, context);
            AppearancePageContent.Content = _appearancePage;
        }

        SettingsPageDefinition motion = SettingsSectionCatalog.Find(SettingsSectionCatalog.MotionPageId);
        if (motion is not null)
        {
            _motionPage = new SettingsPageHost(motion, context);
            MotionPageContent.Content = _motionPage;
        }
        else Log.Error("动效页分区目录缺失，动效页无法加载");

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

        // 关于页（J2 C12）：单分区页，独立于行为页；放在热键之前挂载，
        // 避免热键目录缺失时的提前 return 把关于页一起跳过。
        SettingsPageDefinition about = SettingsSectionCatalog.Find(SettingsSectionCatalog.AboutPageId);
        if (about is null)
        {
            Log.Warn("关于页分区目录缺失，关于页保持空白容器");
        }
        else
        {
            _aboutPage = new SettingsPageHost(about, context);
            AboutPageContent.Content = _aboutPage;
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
    /// 内容页固定页壳（阶段 2 M5）。卡片列表 / CardEditor 逻辑完全不动，只把 XAML 外的
    /// legacy 壳换成 <see cref="SettingsPageHost"/>：
    /// · 用 <see cref="TryExtractLegacyTabContent"/> 从内容 TabItem 里取出内层 StackPanel；
    /// · 卡片列表 Grid 自带固定工具栏与内层 <c>CardScroll</c>，不能留在页级 StackPanel 里
    ///   （竖直 StackPanel 以无限高度测量，星号行会退化成 Auto），所以把唯一子元素 Grid 交给固定页壳；
    /// · 失败时保留原页壳并记 Error，不把卡片列表弄丢。
    /// </summary>
    void CreateContentPageHost(SettingsPageDefinition definition, SettingsSectionContext context)
    {
        if (Tabs.Items.Count == 0 || Tabs.Items[0] is not TabItem contentTab)
        {
            Log.Error("内容页标签缺失，无法提取卡片列表页壳；内容页保持原状");
            return;
        }

        _contentPage = TryCreateContentPageHost(contentTab, ContentPageContent, definition, context);
    }

    /// <summary>
    /// 内容页页壳接线的可测形态（构造时由 <see cref="CreateContentPageHost"/> 调用）：
    /// 提取 legacy StackPanel → 取唯一内容根 Grid → 建固定页壳 → 换掉容器内容。
    /// 返回 null 表示结构不符（已记 Error），容器保持原卡片列表不动。
    /// </summary>
    internal static SettingsPageHost TryCreateContentPageHost(TabItem contentTab, ContentControl container,
                                                              SettingsPageDefinition definition,
                                                              SettingsSectionContext context)
    {
        if (!TryExtractLegacyTabContent(contentTab, out StackPanel legacy))
        {
            Log.Error("内容页不是预期的 ScrollViewer + StackPanel 结构，无法提取卡片列表页壳；内容页保持原状");
            return null;
        }

        // 固定页壳只接一个内容根：临时壳里的 Grid 才是页面本体，其余层在迁移完成后不再需要。
        FrameworkElement pageContent = legacy;
        if (legacy.Children.Count == 1 && legacy.Children[0] is FrameworkElement body)
        {
            legacy.Children.Clear();
            pageContent = body;
        }

        var page = new SettingsPageHost(definition, context, pageContent, scrollable: false);
        container.Content = page;
        return page;
    }

    /// <summary>
    /// 从 legacy 页 TabItem 里取出 <c>ScrollViewer</c> 的内层 <c>StackPanel</c>（阶段 2 M4a 的提取逻辑，
    /// M4b 抽成静态方法以便 STA 测试直接验证成功 / 失败两种形状；M5 起页壳先包一层
    /// <c>ContentControl</c>，这里一并穿透）。
    ///
    /// 一个元素只能有一个父级：先从 ScrollViewer 上摘下；页边距清零（可滚动页宿主自带 18,16,18,24，
    /// 不清零会翻倍；内容页固定页壳由 legacy Grid 自己保留原边距，见 <see cref="CreateContentPageHost"/>）。
    /// 结构不是预期时返回 false 且**不动原树**，调用方保留旧页。
    /// </summary>
    internal static bool TryExtractLegacyTabContent(TabItem tab, out StackPanel panel)
    {
        panel = null;
        object content = tab?.Content;
        // 页壳迁完后 TabItem.Content 是 ContentControl：穿透容器继续找 legacy 形状。
        // ScrollViewer 本身也继承 ContentControl，这里必须排除，否则会把内层 StackPanel 当成外壳。
        if (content is ContentControl shell and not ScrollViewer) content = shell.Content;
        if (content is not ScrollViewer scroller || scroller.Content is not StackPanel inner)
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
        AppearancePackApplied = RecordAppearancePackChanges,
        // 字体表后台回填后补一帧预览：旧实现由下拉选中同步副作用触发，迁移后显式声明
        // （只重绘缩略图，不标脏、不清主题身份）。
        RefreshPreview = RequestThemePreview,
        // 颜色源注册表：配色方案分区的 15 行与背景 / 文字 / 装饰分区的原控件在这里双向同步。
        Colors = new SettingsColorRegistry(),
        // 主题文件导入 / 导出对话框归窗口：模块只拿路径（取消 / 失败 = null）。
        PickThemeImportFile = PickThemeImportFile,
        PickThemeExportFile = PickThemeExportFile,
        // 预览底色防抖改写设置页资源（P1-03）：模块只写树，资源与计时器归窗口。
        PreviewBackgroundChanged = ApplyPreviewBackground,
        // 设置页外观包只换设置窗资源，不重读明暗 / 预览底色。
        ReapplySettingsAppearance = ReapplySettingsAppearance,
        // 主题 / 外观包 / 导入 / 还原之后的宿主侧收口（资源 / 分区 / 边框 / 编辑器配色）。
        ApplyAppearance = ApplyAppearanceDelta,
        // 导出前提交未失焦输入（迁移前的 ReadUi()）。
        ReadSettings = ReadUi,
        // 2.51.1：完整恢复默认设置从底栏移到外观 · 主题分区（比“仅还原外观”粒度更大）。
        ResetDefaults = ResetAllDefaults,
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
        // 跨页导航（J2 C13）：配色分区的「到关于查看」把关键词交回来，
        // 窗口只负责切页，定位由关于分区登记的 AboutTopicHandler 完成。
        OpenAboutTopic = NavigateToAboutTopic,
    };

    /// <summary>
    /// 跳到关于页并定位说明（J2 C13）。先按容器引用找 TabItem 的真实下标（不写死数字，
    /// 页顺序变化时不会跳错页），再走左栏导航把 Tabs 一起同步——两边都改会出现两个选中项。
    /// 定位本身由关于分区登记的回调执行；回调缺失说明关于页没加载，宁可留在原页并提示，
    /// 也不假装跳过去。
    /// </summary>
    void NavigateToAboutTopic(string query)
    {
        int index = PageIndexOf(AboutPageContent);
        if (index < 0)
        {
            Log.Warn("关于页标签缺失，无法执行「到关于查看」");
            StatusText.Text = "关于页未加载，暂时无法跳到说明（详情见日志）";
            return;
        }

        NavList.SelectedIndex = index;

        Action<string> locate = _sectionContext?.AboutTopicHandler;
        if (locate is null)
        {
            Log.Warn("关于页尚未登记定位回调，「到关于查看」只完成了切页");
            return;
        }

        locate(query);
    }

    /// <summary>按页容器的引用取标签页下标；找不到返回 -1（XAML 与接线不一致时宁可报错也不猜）。</summary>
    internal int PageIndexOf(ContentControl container)
    {
        if (container is null) return -1;

        for (int i = 0; i < Tabs.Items.Count; i++)
        {
            if (Tabs.Items[i] is TabItem tab && ReferenceEquals(tab.Content, container)) return i;
        }

        return -1;
    }

    /// <summary>明暗 / 外观令牌变化时同步给页宿主（模块内部控件走 DynamicResource，不重建）。</summary>
    void SyncSectionAppearance()
    {
        _contentPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _appearancePage?.UpdateAppearance(_settingsDark, _working?.Style);
        _motionPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _dataPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _behaviorPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _hotkeysPage?.UpdateAppearance(_settingsDark, _working?.Style);
        _aboutPage?.UpdateAppearance(_settingsDark, _working?.Style);
    }

    /// <summary>叠层实时锚点：页宿主只转发给已创建的行为·窗口分区；未创建时忽略。</summary>
    public void SyncAnchor(double x, double y, int monitor) =>
        _behaviorPage?.SyncAnchor(x, y, monitor);
}
