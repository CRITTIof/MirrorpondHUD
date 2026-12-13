using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置页「内容」里的一张卡片设置卡。
/// 直接包住 <see cref="CardSettings"/>，控件双向绑定；展开 / 折叠只影响显示。
/// 通用字段（名称 / 常驻 / 热键 / 间距 / 内容）由宿主画；卡片自己的设置
/// （命令行工具、以后的画板 / 中转站参数）由模块通过 <see cref="ICardEditorSection"/> 提供，
/// 宿主只用一个 ContentControl 摆放，所以加一种带设置的卡片不用再改这个类和 SettingsWindow.xaml。
/// </summary>
public sealed class CardEditor : INotifyPropertyChanged
{
    readonly CardSettings _config;
    ICardModule _module;
    readonly Settings _settings;
    bool _expanded;
    bool _spacingEnabled;
    FrameworkElement _section;
    bool _sectionCreated;

    public CardEditor(CardSettings config, ICardModule module, Settings settings, bool expanded)
    {
        _config = config;
        _module = module;
        _settings = settings ?? new Settings();
        _expanded = expanded;
    }

    /// <summary>
    /// 设置窗口关闭 / 退出时断开模块引用。WPF 的绑定引擎可能在窗口关闭后短暂保留
    /// CardEditor / ListCollectionView；这些残留对象不能继续持有插件实例。
    /// </summary>
    public void ReleaseModule()
    {
        _module = null;
        _section = null;
        _sectionCreated = false;
    }

    public CardSettings Config => _config;
    public ICardModule Module => _module;

    /// <summary>
    /// 模块自己的设置区块（命令行卡的工具 / 目录 / 超时）。由模块自己创建，
    /// 宿主只负责摆放；null = 卡片折叠中，或这种卡片没有额外设置。
    ///
    /// 只在展开时创建：首次布局会对列表里每张卡求值本属性，若在这里直接创建，
    /// 9 张卡会在同一次布局里实化全部插件设置区块（评审 P1-01 / P1-04）。
    /// 展开时由 <see cref="IsExpanded"/> 主动通知本属性，绑定重读后才真正创建。
    /// </summary>
    public FrameworkElement SettingsSection
    {
        get
        {
            if (!_expanded) return null;
            return EnsureSettingsSection();
        }
    }

    FrameworkElement EnsureSettingsSection()
    {
        if (_module is null) return null;
        if (_sectionCreated) return _section;
        _sectionCreated = true;

        var source = _module as ICardEditorSection;
        if (source is null) return null;

        long started = Stopwatch.GetTimestamp();
        try
        {
            _section = source.CreateEditor(_config, _settings, RefreshSummary);
        }
        catch (Exception ex)
        {
            Log.Warn($"卡片设置区块创建失败({_config.Name}): {ex.Message}");
            _section = BuildSettingsError(ex);
        }

        // Info 而非 Debug：验收要看「首次进入内容页只实化展开卡片」的计数证据（P1-01 / P1-04）。
        Log.Info($"卡片「{DisplayName}」设置区块已创建（{Stopwatch.GetElapsedTime(started).TotalMilliseconds:0.0} ms）");
        return _section;
    }

    /// <summary>模块设置区块抛异常时也要可见：用户至少知道“加载失败”，而不是像没设置项。</summary>
    static FrameworkElement BuildSettingsError(Exception ex)
    {
        Brush danger = Brushes.IndianRed;
        try
        {
            var found = Application.Current is null ? null : Application.Current.TryFindResource("Danger");
            if (found is Brush) danger = (Brush)found;
        }
        catch (Exception themeEx)
        {
            // 取主题色失败只影响这条错误提示的颜色，文本仍然可见；留 Debug 线索即可。
            Log.Debug($"读取错误提示主题色失败，用内置红色: {themeEx.Message}");
        }

        return new TextBlock
        {
            Text = "卡片设置加载失败：" + ex.Message + "\n（可先重开设置窗口；详情见日志）",
            Foreground = danger,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 4)
        };
    }

    /// <summary>折叠时上面返回 null 且不创建区块，所以这里只反映「展开且模块有设置」。</summary>
    public Visibility SettingsSectionVisibility => SettingsSection is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>诊断用：本编辑器是否已经实化出插件设置区块（懒创建是否生效可计数核对）。</summary>
    internal bool SectionCreated => _section is not null;

    /// <summary>
    /// 把模块区块里还没提交的草稿落盘（目前只有 API Key 输入框：用户打完字直接点「确定」时，
    /// 文本框还没失焦，草稿只在控件里）。保存前由设置窗口统一调用。
    /// </summary>
    public void CommitPendingEdits()
    {
        if (!_sectionCreated || _section is null) return;

        var commit = _section as ICardEditorCommit;
        if (commit is not null) commit.CommitPendingEdits();
    }

    /// <summary>
    /// 外部直接改了 <see cref="Config"/>（应用布局会写常驻 / 热键 / 间距，上移 / 下移会补间距）时，
    /// 让绑定重新读取这些字段。编辑器现在按 Id 复用，不再靠整表重建顺带刷新（P1-04）。
    /// </summary>
    internal void RefreshFromConfig()
    {
        Raise("Resident");
        Raise("HotkeyEnabled");
        Raise("Hotkey");
        Raise("RecoverVisibility");
        Raise("Spacing");
        Raise("SpacingText");
        Raise("Animation");
        Raise("Summary");
    }

    /// <summary>
    /// 外观包切换后，插件自绘区块（不实现 <see cref="ICardFormControl"/>）只能换新。
    /// 这里只丢掉这一个区块并按需重建，不再让调用方整表重建全部卡片编辑器（P9 / P1-04）。
    /// </summary>
    internal void RecreateSettingsSection()
    {
        if (!_sectionCreated) return;

        _section = null;
        _sectionCreated = false;
        Raise("SettingsSection");
        Raise("SettingsSectionVisibility");
    }

    /// <summary>
    /// 设置页明暗 / 外观包切换后刷新编辑器配色（P9）：把新的设置页样式推给样式感知控件。
    ///
    /// 返回 false = 这个区块不是 <see cref="ICardFormControl"/>（插件自绘、不走 UiKit 控件），
    /// 仅靠 ApplyStyle 换不了色，调用方必须重建区块；返回 true = 已经刷新完或本来就还没创建。
    /// 区块根是 <c>CardSettingsForm</c> 时按它的契约递归换肤，不再逐个遍历子控件重复 Apply。
    /// </summary>
    public bool UpdateEditorStyle(StyleSettings style, double cornerRadius)
    {
        if (style is not null) _settings.Style = style;

        // 懒创建时插件自己会从设置快照读圆角（Account / Audio / Data / Lyrics），
        // 所以折叠期间换外观也必须把新半径写进快照，否则展开后是旧圆角。
        if (_settings.Overlay is null) _settings.Overlay = new OverlaySettings();
        _settings.Overlay.CornerRadius = cornerRadius;

        if (!_sectionCreated || _section is null) return true;   // 还没建：下次创建自然用新样式

        int applied = 0;
        ApplyEditorStyle(_section, style, cornerRadius, ref applied);
        return applied > 0;
    }

    static void ApplyEditorStyle(DependencyObject root, StyleSettings style, double cornerRadius, ref int applied)
    {
        if (root is null) return;

        if (root is ICardFormControl control)
        {
            try
            {
                control.ApplyStyle(style, cornerRadius);
                applied++;
            }
            catch (Exception ex)
            {
                Log.Warn($"刷新卡片编辑器样式失败({root.GetType().Name}): {ex.Message}");
            }

            // CardSettingsForm.ApplyStyle 自带递归；再往下遍历只会把同一套样式重复应用一遍。
            return;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            ApplyEditorStyle(VisualTreeHelper.GetChild(root, i), style, cornerRadius, ref applied);
    }

    /// <summary>
    /// S-11：判脏专用，无副作用。只问区块有没有草稿，不触发提交 / 加密 / 归一化。
    /// </summary>
    public bool HasPendingEdits =>
        _sectionCreated && _section is ICardEditorPendingEdits pending && pending.HasPendingEdits;

    public string Icon
    {
        get
        {
            if (_module is null) return Icons.Txt;
            CardPreset preset = CurrentPreset;
            return preset is not null && !string.IsNullOrEmpty(preset.Icon) ? preset.Icon : _module.Icon;
        }
    }

    public string KindLabel
    {
        get
        {
            if (_module is null) return "插件不可用";
            CardPreset preset = CurrentPreset;
            return preset is null ? _module.DisplayName : $"{_module.DisplayName} · {preset.Label}";
        }
    }

    ICardPresetSource PresetSource => _module as ICardPresetSource;

    CardPreset CurrentPreset
    {
        get
        {
            ICardPresetSource source = PresetSource;
            if (source is null) return null;

            string current = source.CurrentPreset(_config);
            foreach (CardPreset preset in source.Presets)
            {
                if (string.Equals(preset.Id, current, StringComparison.OrdinalIgnoreCase)) return preset;
            }
            return source.Presets.Count == 0 ? null : source.Presets[0];
        }
    }

    public Visibility PresetVisibility => PresetSource is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>S-08：预设项由模块声明，界面不再写死 4 项，也不会再按索引错位。</summary>
    public IList<string> PresetItems
    {
        get
        {
            ICardPresetSource source = PresetSource;
            if (source is null || source.Presets.Count == 0) return Array.Empty<string>();

            var items = new List<string>(source.Presets.Count);
            foreach (CardPreset preset in source.Presets)
                items.Add(string.IsNullOrWhiteSpace(preset.Label) ? preset.Id : preset.Label);
            return items;
        }
    }

    public int PresetIndex
    {
        get
        {
            ICardPresetSource source = PresetSource;
            if (source is null) return 0;

            string current = source.CurrentPreset(_config);
            for (int i = 0; i < source.Presets.Count; i++)
            {
                if (string.Equals(source.Presets[i].Id, current, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return 0;
        }
        set
        {
            ICardPresetSource source = PresetSource;
            if (source is null || value < 0 || value >= source.Presets.Count) return;

            string next = source.Presets[value].Id;
            if (string.Equals(source.CurrentPreset(_config), next, StringComparison.OrdinalIgnoreCase)) return;

            source.ApplyPreset(_config, next);

            Raise("PresetIndex");
            Raise("KindLabel");
            Raise("Icon");
            Raise("Content");
            Raise("ContentVisibility");
            Raise("Summary");
        }
    }
    public IList<TokenInfo> Tokens => Catalog.Tokens;

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_config.Name)) return _config.Name;
            return _module is null ? "插件不可用" : _module.DisplayName;
        }
    }

    public string Summary
    {
        get
        {
            // 摘要由模块自己说（命令行卡显示工具 + 目录、媒体卡显示文件名、对话卡显示模型名）；
            // 没实现的模块用宿主的通用文案。
            var summary = _module as ICardSummary;
            if (summary is not null)
            {
                try { return summary.Summary(_config); }
                catch (Exception ex) { Log.Warn($"卡片摘要失败({_config.Name}): {ex.Message}"); }
            }

            if (_config.Resident) return "常驻";
            return string.IsNullOrWhiteSpace(_config.Hotkey) ? "未设置呼出热键" : $"呼出 {_config.Hotkey}";
        }
    }

    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value) return;
            _expanded = value;
            Raise("IsExpanded");
            Raise("BodyVisibility");
            Raise("ChevronAngle");
            Raise("HeaderCorner");

            // 展开这一刻才通知设置区块绑定重读：绑定求值后才会创建插件区块（P1-01）。
            // 折叠时不做通知，已建区块继续挂在 ContentControl 上、由 BodyVisibility 隐藏，
            // 避免收起 / 展开反复把控件从视觉树里摘下来再挂回去。
            if (value)
            {
                Raise("SettingsSection");
                Raise("SettingsSectionVisibility");
            }
        }
    }

    public Visibility ContentVisibility
    {
        get
        {
            if (_module is null || !_module.SupportsContent) return Visibility.Collapsed;
            CardPreset preset = CurrentPreset;
            return preset is not null && !preset.EditableContent ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public Visibility BodyVisibility => _expanded ? Visibility.Visible : Visibility.Collapsed;

    public double ChevronAngle => _expanded ? 180 : 0;

    /// <summary>
    /// 卡片标题栏的圆角：展开时只有上面两个角是圆的（下面接内容），
    /// 折叠时四个角都圆，否则底部会露出直角。
    /// W4-22：半径走外观包的 SettingsCardRadius 令牌（Theme.xaml 默认 8，endfield = 4）。
    /// </summary>
    public CornerRadius HeaderCorner
    {
        get
        {
            CornerRadius radius = Application.Current?.TryFindResource("SettingsCardRadius") is CornerRadius token
                ? token
                : new CornerRadius(8);
            return _expanded
                ? new CornerRadius(radius.TopLeft, radius.TopRight, 0, 0)
                : radius;
        }
    }

    /// <summary>设置页外观包切换后重取圆角令牌（W4-22）；窗口负责在应用外观后调用。</summary>
    internal void RefreshHeaderCorner() => Raise("HeaderCorner");

    public string Name
    {
        get => _config.Name;
        set
        {
            if (_config.Name == value) return;
            _config.Name = value;
            Raise("Name");
            Raise("DisplayName");
        }
    }

    public bool Resident
    {
        get => _config.Resident;
        set
        {
            if (_config.Resident == value) return;
            _config.Resident = value;
            Raise("Resident");
            Raise("HotkeyEnabled");
            Raise("RecoverVisibility");
            Raise("Summary");
        }
    }

    /// <summary>
    /// 这张卡自己的动效开关（J4-A2 E3/D4）：关掉后补位 / 呼出 / 松手复位一律直接到位，
    /// 但别的卡片仍然照常播动画 —— 单卡静音不改变整叠的动效节奏。
    /// </summary>
    public bool Animation
    {
        get => _config.Animation;
        set
        {
            if (_config.Animation == value) return;
            _config.Animation = value;
            Raise("Animation");
        }
    }

    public bool ResidentEnabled => _module is null || !_module.IsInteractive;

    public bool HotkeyEnabled => !_config.Resident;

    /// <summary>
    /// 非常驻、非交互、又没有呼出热键的卡片保存后既不在叠层上、也没有任何键能叫回来；
    /// 只有这种卡片显示「显示一次」按钮，其他情况不占热键行的位置。
    /// </summary>
    public Visibility RecoverVisibility =>
        !_config.Resident && (_module is null || !_module.IsInteractive) && string.IsNullOrWhiteSpace(_config.Hotkey)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public string Hotkey
    {
        get => _config.Hotkey;
        set
        {
            string text = value ?? "";
            if (_config.Hotkey == text) return;
            _config.Hotkey = text.Trim();
            Raise("Hotkey");
            Raise("RecoverVisibility");
            Raise("Summary");
        }
    }

    public double Spacing
    {
        get => _config.Spacing;
        set
        {
            double rounded = Math.Round(value);
            if (Math.Abs(_config.Spacing - rounded) < 0.001) return;
            _config.Spacing = rounded;
            Raise("Spacing");
            Raise("SpacingText");
        }
    }

    public string SpacingText => _config.Spacing.ToString("0");

    public bool SpacingEnabled
    {
        get => _spacingEnabled;
        set
        {
            if (_spacingEnabled == value) return;
            _spacingEnabled = value;
            Raise("SpacingEnabled");
        }
    }

    public string Content
    {
        get => _config.Content;
        set
        {
            string text = value ?? "";
            if (_config.Content == text) return;
            _config.Content = text;
            Raise("Content");
        }
    }

    public bool SupportsContent => _module is not null && _module.SupportsContent;

    // 命令行卡片的设置（工具 / 自定义命令 / 工作目录 / 返回内容 / 提示符预览）
    // 已搬到模块自己身上：见 src/Plugins/Command/CommandCardEditor.cs 与 ICardEditorSection。

    // 媒体卡与 AI 对话卡的设置区块已搬到模块自己身上：
    // 见 src/Plugins/Media/MediaCardSettingsView.xaml(.cs) 与 src/Plugins/Chat/ChatCardSettingsView.xaml(.cs)。

    /// <summary>卡片标题栏的摘要可能需要刷新（改完设置后调用）。</summary>
    public void RefreshSummary() => Raise("Summary");

    public event PropertyChangedEventHandler PropertyChanged;

    void Raise(string name)
    {
        PropertyChangedEventHandler handler = PropertyChanged;
        if (handler is not null) handler(this, new PropertyChangedEventArgs(name));
    }
}
