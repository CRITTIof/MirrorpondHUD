using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

// ==================== 关于（独立顶层页） ====================

/// <summary>
/// 「关于」页（J2 C12）：产品简介、版本、项目地址、设置项说明条目组与许可证。
///
/// 为什么是独立顶层页：C12 把「设置栏」定义为导航里的常驻入口，且本页需要自己的搜索框；
/// 页内条目数已经超过一个折叠分区的合理长度。页标识见 <c>SettingsSectionCatalog.AboutPageId</c>。
///
/// 为什么不用 <see cref="CardSettingsForm"/> 行（与 AGENTS §4.1 第 5 条的显式偏离）：
/// 全局设置搜索的索引只收两类节点——<c>CardFormRow</c>，以及「Grid 第 0 列标签 + 同行只读
/// 输入框」的旧式行（见 <c>SettingsWindow.Results.cs</c> 的 <c>SearchableRows</c> /
/// <c>PopulateSearchResults</c>）。C12 要求关于页内容「不被全局设置搜索命中」，
/// 所以这里刻意用 StackPanel 自摆信息行、地址行用 DockPanel（不产生 Grid 列）。
/// 一旦改回 <c>CardFormRow</c>，关于页内容就会漏进搜索结果——这条隔离契约由
/// <c>SettingsWindow.ExperienceProbe</c> 里的运行时断言守着，别只改注释。
/// 本页自带的搜索框只过滤本页条目，匹配口径复用 <see cref="SettingsSearch.Matches"/>。
/// </summary>
internal sealed class AboutSection : SettingsSectionBase
{
    /// <summary>项目主页；README 与发布说明用的是同一地址。</summary>
    const string RepoUrl = "https://github.com/CRITTIof/MirrorpondHUD";

    /// <summary>「设置项说明」入口：文档索引（默认分支 main，与 origin/HEAD 一致）。</summary>
    const string DocsUrl = "https://github.com/CRITTIof/MirrorpondHUD/blob/main/docs/README.md";

    SettingsSectionContext _context;
    TextBox _search;
    TextBlock _emptyHint;

    /// <summary>可被本页搜索过滤的条目：视图 + 关键词（标题 / 正文 / 同义词都能命中）。</summary>
    readonly List<Entry> _entries = new List<Entry>();

    sealed class Entry
    {
        public FrameworkElement View;
        public string Keywords;
    }

    /// <summary>独立页之后不再属于行为页；标识里的 about.info 只表达「关于页的信息分区」。</summary>
    public override string Id => "about.info";

    public override string Title => "关于";

    /// <summary>单分区页，序号无实际参照物，取 10 留出将来插分区的余量。</summary>
    public override int Order => 10;

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        _entries.Clear();

        // 把「按关键词定位」挂到共享上下文：配色分区的「到关于查看」由窗口切页，
        // 再由这里过滤并滚动——窗口不需要持有本页实例（页宿主不暴露分区列表）。
        context.AboutTopicHandler = ShowTopic;

        var root = new StackPanel { Orientation = Orientation.Vertical };

        var intro = SettingsSectionControls.HostHint(
            "关于本程序，以及关键设置项的含义与后果。本页内容不进右上角全局设置搜索。",
            new Thickness(0, 0, 0, 10));
        root.Children.Add(intro);

        // 本页自带搜索：输入即过滤条目，不需要回车；空串恢复全部条目。
        var searchRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 12),
        };
        searchRow.Children.Add(new TextBlock
        {
            Text = "在本页搜索：",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        _search = SettingsSectionControls.HostText(220, new Thickness(0));
        // 用 ToolTip 而不是行内小字：这条只解释搜索范围，用户从控件本身推不出来。
        _search.ToolTip = "只过滤本页条目，不影响右上角的全局设置搜索";
        _search.TextChanged += (sender, e) => ApplyFilter(_search.Text);
        searchRow.Children.Add(_search);
        root.Children.Add(searchRow);

        // ---------- 基本信息 ----------
        AddInfo(root, "镜潭一览（MirrorpondHUD）",
            "Windows 桌面顶层卡片叠层：指标、时钟、按键、命令行、AI、媒体与文件中转站统一由设置窗管理，默认鼠标穿透。",
            "产品 简介 介绍 镜潭 一览 卡片 叠层 桌面 穿透");
        AddInfo(root, "版本", ProgramVersion(), "版本 version 号 构建 build");
        AddLinkRow(root, "项目地址", RepoUrl, "项目 地址 仓库 主页 源码 反馈 issue github");
        AddLinkRow(root, "设置项说明（文档索引）", DocsUrl, "设置项 说明 文档 手册 帮助 索引 完整");
        AddInfo(root, "许可证", "Apache License 2.0", "许可证 许可 apache license 开源 协议");

        // ---------- 设置项说明 ----------
        AddInfo(root, "设置项说明",
            "下面只讲用户需要知道的含义与后果，不写实现细节；按名称在本页搜索即可定位。",
            "设置项 说明 含义 后果 手册 帮助 导航");

        AddGroupTitle(root, "外观");
        AddInfo(root, "配色方案（常用）",
            "文字颜色决定卡片正文；背景色与「背景不透明度」叠加成卡片底色；强调色用在边缘条、选中态与进度条（对应颜色留空时）；成功、警告、危险色只作用于状态文字与提示，不改变卡片底色。",
            "配色 颜色 文字颜色 背景色 强调色 危险色 成功色 警告色 进度条 常用");
        AddInfo(root, "高级配色（8 项）",
            "弱化色：备注、时间戳、次要说明等低优先级文字。\n"
            + "边框色：卡片外框、卡片内分隔线与设置卡片描边。\n"
            + "面板色：卡片内嵌区域与底栏的底色。\n"
            + "滚动条：列表与长内容的滑块。\n"
            + "滚动条悬停：滑块被指到或拖动时。\n"
            + "描边颜色：开启「文字描边」后正文的外描边。\n"
            + "边缘条颜色：卡片左侧信号竖条（留空跟随强调色）。\n"
            + "预览底色：设置窗里主题缩略图的衬底，只影响设置窗预览。",
            "高级配色 弱化色 边框色 面板色 滚动条 滚动条悬停 描边 边缘条 预览底色");
        AddInfo(root, "圆角与切角",
            "圆角只作用于卡片外框，0 即直角；「切角」与「苹果圆角」共用同一个圆角数值，切角会把四个角斜切。",
            "圆角 切角 苹果 直角 cornerradius 外观");
        AddInfo(root, "背景不透明度",
            "0–1 的透明度只作用于卡片背景，文字与图标始终不透明；想让卡片更透，降这个值而不是给颜色加透明通道。",
            "透明度 不透明 背景 opacity 外观");
        AddInfo(root, "纹理与装饰",
            "网格、扫描线、网点、等高线等纹理叠在背景之上、内容之下；它们会持续重绘，低配机器或省电场景建议关闭。",
            "纹理 装饰 网格 扫描线 网点 等高线 外观 decoration");

        AddGroupTitle(root, "布局");
        AddInfo(root, "堆叠与锚点",
            "卡片始终纵向堆叠，没有横向排列；锚点决定整叠落在哪块显示器、从哪个位置向下排，X / Y 是相对锚点的偏移。",
            "布局 堆叠 纵向 横向 锚点 显示器 坐标 位置");
        AddInfo(root, "固定宽度",
            "0 = 按最宽卡片自适应，只增不减——内容变窄时宽度不回缩，避免文字来回抖动；填正数则整叠锁成该宽度。",
            "布局 固定宽度 自适应 宽度 尺寸 全局");
        AddInfo(root, "卡片对齐",
            "自动按整叠在屏幕左 / 右半边选择贴边方向；左 / 右是强制贴边。它只决定卡片盒子的水平位置，和文字对齐无关。",
            "布局 对齐 卡片 左右 自动 贴边");
        AddInfo(root, "文字对齐",
            "只影响卡片内文字的排版（左 / 居中 / 右 / 两端 / 跟随卡片），不会移动卡片本身。",
            "布局 文字 对齐 排版");

        AddGroupTitle(root, "性能");
        AddInfo(root, "动效",
            "总开关关掉、或把动效档位设为「关闭」后，卡片直接出现、数值直接跳变，不再补间；这是低配机器最有效的省电项。",
            "性能 动效 动画 省电 关闭 卡顿");
        AddInfo(root, "刷新频率",
            "数据类卡片按该间隔取数（100–5000 ms）。调大更省 CPU 与磁盘 / 网络，但百分比、下载速度这类读数会更迟钝。",
            "性能 刷新 频率 间隔 采样 cpu 占用");
        AddInfo(root, "后台节省",
            "设置窗关闭后停止主题预览与设备枚举；数据卡里的「设备数据」关掉后不再轮询 GPU / 磁盘 / 网卡，只保留系统内存等轻量项。",
            "性能 后台 节省 设备 轮询 gpu 磁盘 网卡");

        AddGroupTitle(root, "卡片");
        AddInfo(root, "尺寸的全局开关",
            "「固定宽度」是唯一的全局尺寸开关，对整叠生效；命令行卡的最大宽高、各卡内部排版只影响那一张卡，不会带动其他卡片。",
            "卡片 尺寸 全局 固定宽度 命令行 最大 宽高");
        AddInfo(root, "显示模式",
            "置顶 = 压在普通窗口之上；桌面 = 贴桌面层、不挡其他窗口操作；普通 = 与普通窗口同层。模式只改层级，不改位置。",
            "卡片 显示模式 置顶 桌面 普通 层级");

        AddGroupTitle(root, "安全");
        AddInfo(root, "API Key",
            "AI 对话卡的 Key 用 Windows DPAPI（当前用户）加密后写进 settings.json，设置页只显示「已填写」、不回显；换 Windows 用户或换机器后旧 Key 解不开，需要重填。",
            "安全 api key 密钥 加密 dpapi 隐私 凭据");
        AddInfo(root, "网页登录与登录凭据",
            "账号卡在内置窗口打开登录页，登录后 120 秒内从剪贴板识别 Cookie / 登录信息；识别到的凭据同样 DPAPI 加密落盘，内置窗口不保存账号密码。",
            "安全 网页 登录 cookie 凭据 剪贴板 导入 账号");
        AddInfo(root, "分享布局不会带出凭据",
            "导出的布局只含位置、大小与外观，不含卡片内容、扩展设置与任何 Key / Cookie；把布局发给别人是安全的。",
            "安全 布局 导出 分享 凭据 key cookie 隐私");

        _emptyHint = SettingsSectionControls.HostHint("没有匹配的条目", new Thickness(0, 0, 0, 8));
        _emptyHint.Visibility = Visibility.Collapsed;
        root.Children.Add(_emptyHint);

        ApplyFilter(_search.Text);
        return root;
    }

    // ==================== 条目 ====================

    /// <summary>一段「小标题 + 正文」的信息条目。</summary>
    void AddInfo(Panel root, string title, string body, string keywords)
    {
        var view = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 12) };
        view.Children.Add(Heading(title));

        var text = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 19 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        view.Children.Add(text);

        root.Children.Add(view);
        _entries.Add(new Entry { View = view, Keywords = $"{title} {body} {keywords}" });
    }

    /// <summary>
    /// 分组标题：只是视觉分组，也登记成条目，保证过滤时「有一条命中才留下标题」。
    /// 关键词只放分组名本身，避免组标题被无关查询带出来。
    /// </summary>
    void AddGroupTitle(Panel root, string title)
    {
        var text = new TextBlock
        {
            Text = title,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 10, 0, 6),
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        root.Children.Add(text);
        _entries.Add(new Entry { View = text, Keywords = title });
    }

    /// <summary>
    /// 地址条目：只读地址框（可直接选中复制）+「打开」「复制」。
    ///
    /// 布局刻意用 <see cref="DockPanel"/>（按钮 Dock 到右侧、地址框吃剩余宽度）而不是 Grid：
    /// 全局搜索的旧式行扫描要求「Grid 第 0 列标签 + 同行只读输入框」（见
    /// <c>SettingsWindow.Results.cs</c> 的 PopulateSearchResults 第二类命中），没有 Grid 列
    /// 就不会被当成可搜索结果搬进搜索页——这是关于页的搜索隔离契约，别改成 Grid。
    /// 地址框也不写死宽度：长地址在窄窗口下会被截断，按钮占固定宽度，剩余宽度正好给它。
    /// </summary>
    void AddLinkRow(Panel root, string title, string url, string keywords)
    {
        var view = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 12) };
        view.Children.Add(Heading(title));

        var row = new DockPanel { LastChildFill = true };
        var box = new TextBox
        {
            Text = url,
            IsReadOnly = true,
            MinWidth = 240,
            VerticalAlignment = VerticalAlignment.Center,
        };
        CardFormRow.TryInstallStyleKey(box, SettingsControlStyles.TextInput);

        // 先摆右侧按钮（Dock 顺序决定谁在最右），地址框最后加、吃满剩余宽度。
        var copy = new Button
        {
            Content = "复制",
            VerticalAlignment = VerticalAlignment.Center,
        };
        copy.Click += (sender, e) => CopyUrl(url, title);
        DockPanel.SetDock(copy, Dock.Right);
        row.Children.Add(copy);

        var open = new Button
        {
            Content = "打开",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0),
        };
        open.Click += (sender, e) => OpenUrl(url, title);
        DockPanel.SetDock(open, Dock.Right);
        row.Children.Add(open);

        row.Children.Add(box);

        view.Children.Add(row);
        root.Children.Add(view);
        _entries.Add(new Entry { View = view, Keywords = $"{title} {url} {keywords}" });
    }

    /// <summary>条目小标题：宿主基础字号 + 半粗，比页标题低一级。</summary>
    static TextBlock Heading(string title) => new()
    {
        Text = title,
        FontSize = 13,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 0, 0, 3),
    };

    // ==================== 本页搜索 / 跨页定位 ====================

    /// <summary>
    /// 跨页定位入口（J2 C13）：配色分区的「到关于查看」把关键词交给页宿主导航，
    /// 窗口切到本页后调用这里——预填搜索框、展开分区、滚到首条命中的说明。
    /// 只做可见性切换与滚动，不修改任何设置值。
    /// </summary>
    internal void ShowTopic(string query)
    {
        if (_search is null) return;

        _search.Text = query ?? string.Empty;
        ExpandSelf();
        ApplyFilter(_search.Text);

        FrameworkElement target = null;
        foreach (Entry entry in _entries)
        {
            if (entry.View.Visibility == Visibility.Visible)
            {
                target = entry.View;
                break;
            }
        }

        // 一条都不命中时滚到搜索框本身，让用户看清筛选词与空结果提示。
        target ??= _search;
        target.Dispatcher.BeginInvoke(new Action(() => target.BringIntoView()), DispatcherPriority.Loaded);
    }

    /// <summary>沿逻辑树向上展开承载本分区的 Expander；不展开的话 BringIntoView 只会滚到折叠标题。</summary>
    void ExpandSelf()
    {
        DependencyObject node = _search;
        while (node is not null)
        {
            node = LogicalTreeHelper.GetParent(node);
            if (node is Expander expander)
            {
                expander.IsExpanded = true;
                return;
            }
        }
    }

    /// <summary>按关键词过滤本页条目；没有命中的条目直接折叠（不参与布局，也不进全局搜索）。</summary>
    void ApplyFilter(string query)
    {
        string text = (query ?? "").Trim();
        bool any = false;
        foreach (Entry entry in _entries)
        {
            bool hit = text.Length == 0 || SettingsSearch.Matches(entry.Keywords, text);
            entry.View.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
            any |= hit;
        }

        if (_emptyHint is not null)
            _emptyHint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
    }

    // ==================== 打开 / 复制 ====================

    /// <summary>用系统默认浏览器打开地址；失败要同时进日志与状态行，否则按钮看起来像「点了没反应」。</summary>
    void OpenUrl(string url, string label)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"打开{label}失败: {ex.Message}");
            _context?.SetStatus?.Invoke($"打开{label}失败：{ex.Message}（可复制地址到浏览器打开）");
        }
    }

    /// <summary>复制地址；剪贴板被占用时 <see cref="ClipboardService"/> 已记日志，这里只补用户可见状态。</summary>
    void CopyUrl(string url, string label)
    {
        if (ClipboardService.TrySetText(url)) _context?.SetStatus?.Invoke($"已复制{label}地址");
        else _context?.SetStatus?.Invoke($"复制{label}地址失败：剪贴板被其他程序占用");
    }

    // ==================== 版本 ====================

    /// <summary>
    /// 版本号唯一来源是 <c>Directory.Build.props</c> 的 <c>&lt;Version&gt;</c>，构建时写进程序集。
    /// 运行时不读源码目录里的 props：发布目录没有它，而且源码可能比二进制新，会显示一个假的版本。
    /// </summary>
    static string ProgramVersion()
    {
        Version version = Assembly.GetEntryAssembly()?.GetName().Version
                          ?? typeof(AboutSection).Assembly.GetName().Version;
        if (version is null) return "未知";

        // 版本号只给了两段时 ToString(3) 会抛；按实际段数格式化。
        return version.Build >= 0 ? version.ToString(3) : version.ToString(2);
    }
}
