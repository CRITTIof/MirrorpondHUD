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
/// · legacy 页（内容）继续由 <see cref="SettingsLegacySections"/> 把 <c>SectionTitle</c> + 后续控件
///   自动包成 Expander；
/// · 已迁页的分区自己就是分区容器——普通分区 <see cref="SettingsSectionHost"/>（Expander），
///   扁平分区 <see cref="SettingsFlatSectionHost"/>（无外壳，body 直接平铺），页宿主不会再包它。
/// 每迁完一页，就把该页的 XAML 内容换成 <c>ContentControl</c> 并在 <see cref="CreateSettingsPageHosts"/>
/// 里挂上 <see cref="SettingsPageHost"/>；外观页 M4e 起 11 个分区全部迁完，不再有 legacy 子树。
/// 本文件只处理「哪些子树的折叠由谁负责」。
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
    /// 外观页宿主（阶段 2 M4a–M4e）。M4e 起 11 个分区全部迁完：页 XAML 只留
    /// <see cref="AppearancePageContent"/> 容器，不再有 legacy 子树；主题 / 配色方案
    /// 与卡片 / 文字 / CLI / 背景 / 装饰 / 等高线 / 动效 / 终末地视觉 / 高级一起按 Order 创建。
    /// </summary>
    SettingsPageHost _appearancePage;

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
            AppearancePageContent.Content = new TextBlock
            {
                Text = "设置副本不可用，外观页分区内容无法加载（详情见日志）",
                Margin = new Thickness(18, 16, 18, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            return;
        }

        // 四个页宿主共用同一份上下文：工作副本 / 明暗 / 外观令牌只有一个来源，
        // 保存后页宿主 Reload 重绑的也是同一个对象。
        SettingsSectionContext context = CreateSectionContext();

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
