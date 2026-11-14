using System;
using System.Collections.Generic;
using System.Windows;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 数据仪表卡自己的设置，存在 <c>CardSettings.Extras["data"]</c>。
///
/// 必须是 public 实例字段：Json.cs 只反射 public 字段（AGENTS §4.1）。
/// </summary>
public sealed class DataExtras
{
    /// <summary>显示方式：RingSquare / RingRound / RingSegmented / BarSquare / BarRound / BarSegmented / CompactRing。</summary>
    public string Mode = DataCard.RingRound;

    /// <summary>展示哪些指标：逗号分隔的 cpu,mem,gpu,disk；空 / 非法值回落全部。</summary>
    public string Items = DataCard.DefaultItems;
}

/// <summary>
/// 数据仪表卡（2.49.x）：只读宿主采样快照，用环形 / 进度条 / 紧凑圆环三种几何语言
/// 展示 CPU / 内存 / GPU / 磁盘中用户勾选的指标。
///
/// 为什么不改「信息与文本」卡：信息卡是纯文字模板，粒子聚字、启动打字、模板占位符
/// 都建立在 TextCanvas 上；把当前行换成富内容会同时废掉这三条能力。这里用独立富内容卡
/// 承载同一份指标数据，用户按需添加。
///
/// 7 种显示方式共用同一份数据源：
///  · RingSquare / RingRound / RingSegmented：每项一个大 <see cref="CardProgressRing"/>；
///  · BarSquare / BarRound / BarSegmented：每项一行 <see cref="CardProgressBar"/>；
///  · CompactRing：每项一行 <see cref="CardInlineRing"/>（左标签 / 中间百分数或分数 / 右侧小环），
///    供账号数据等需要“低调圆环”的视觉复用。
///
/// 不实现 <see cref="ICardDefaultProvider"/>：不进入默认卡列表，只能从「添加卡片」添加。
/// </summary>
public sealed class DataCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection,
                                ICardSummary, ICardSelfTest
{
    /// <summary>卡片设置存在 <see cref="CardSettings.Extras"/> 里的键名。</summary>
    public const string SettingsKey = "data";

    public const string RingSquare = "RingSquare";
    public const string RingRound = "RingRound";
    public const string RingSegmented = "RingSegmented";
    public const string BarSquare = "BarSquare";
    public const string BarRound = "BarRound";
    public const string BarSegmented = "BarSegmented";
    public const string CompactRing = "CompactRing";

    public const string Cpu = "cpu";
    public const string Mem = "mem";
    public const string Gpu = "gpu";
    public const string Disk = "disk";

    /// <summary>默认展示全部指标；与旧版三环 / 四条的观感保持接近。</summary>
    public const string DefaultItems = Cpu + "," + Mem + "," + Gpu + "," + Disk;

    /// <summary>模式顺序 = 下拉顺序；<see cref="ModeLabels"/> 与它一一对应。</summary>
    static readonly string[] ModeOrder =
    {
        RingSquare, RingRound, RingSegmented, BarSquare, BarRound, BarSegmented, CompactRing
    };

    static readonly string[] ModeLabels =
    {
        "直角环形", "圆角环形", "分段环形", "直角进度条", "圆角进度条", "分段进度条", "紧凑圆环"
    };

    static readonly string[] ItemOrder = { Cpu, Mem, Gpu, Disk };
    static readonly string[] ItemLabels = { "CPU", "内存", "GPU", "磁盘" };

    public override string Kind => "data";
    public override string DisplayName => "数据仪表";
    public override string Icon => LucideIcons.BarChart3;
    public override int Order => 45;
    public override bool NeedsMouseInput => false;

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        Settings settings = context?.Settings;
        CardSettings config = context?.Config;
        DataExtras extras = ExtrasOf(config);
        return new DataGaugeView(settings, context?.Host, context?.Snapshot, extras.Mode, extras.Items);
    }

    /// <summary>宿主隐藏 / 显示卡片时转给视图：隐藏后停表，不再每 250ms 读快照。</summary>
    public override void OnVisibilityChanged(FrameworkElement content, bool visible)
    {
        if (content is DataGaugeView view) view.SetVisible(visible);
    }

    public void InitializeCard(CardSettings config)
    {
        if (config is null) return;

        DataExtras extras = ExtrasOf(config);
        extras.Mode = NormalizeMode(extras.Mode);
        extras.Items = NormalizeItems(extras.Items);
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        DataExtras extras = ExtrasOf(config);
        var form = new CardSettingsForm();

        // 显示方式：继续用 CardSelect（uikit 会统一弹层风格）。
        CardSelect select = form.AddSelect("显示方式", ModeLabels);
        select.SelectedItem = LabelOf(extras.Mode);
        select.SelectionChanged += item =>
        {
            string mode = FromLabel(item);
            if (string.Equals(extras.Mode, mode, StringComparison.Ordinal)) return;

            extras.Mode = mode;
            if (config is not null) config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        };

        // 数据项：四个勾选框；未勾选的项在视图里不建控件、不取值。
        string current = NormalizeItems(extras.Items);
        var toggles = new List<CardToggle>();
        foreach (string key in ItemOrder)
            toggles.Add(form.AddToggle(ItemLabel(key), IsSelected(current, key)));

        bool updating = false;
        void CommitItems()
        {
            if (updating) return;

            var selected = new List<string>();
            for (int i = 0; i < ItemOrder.Length; i++)
                if (toggles[i].IsChecked == true) selected.Add(ItemOrder[i]);

            // 全不选 = 回退“全部指标”：卡片不该出现“一项都不显示”的空状态。
            bool empty = selected.Count == 0;
            extras.Items = empty ? DefaultItems : string.Join(",", selected);
            if (config is not null) config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();

            if (!empty) return;
            updating = true;
            try { foreach (CardToggle toggle in toggles) toggle.IsChecked = true; }
            finally { updating = false; }
        }

        foreach (CardToggle toggle in toggles)
        {
            toggle.Checked += (s, e) => CommitItems();
            toggle.Unchecked += (s, e) => CommitItems();
        }

        // 卡片设置区块由模块自己画，主题 / 圆角必须自己套；宿主只提供 ContentControl。
        form.ApplyStyle(settings?.Style, settings?.Overlay?.CornerRadius ?? 10);
        return form;
    }

    public string Summary(CardSettings config)
    {
        DataExtras extras = ExtrasOf(config);
        var labels = new List<string>();
        foreach (string key in SplitItems(extras.Items)) labels.Add(ItemLabel(key));
        return LabelOf(extras.Mode) + " · " + string.Join("/", labels);
    }

    /// <summary>纯逻辑自检：模式归一化、数据项归一化、缺项 / 全空回退。宿主自检统一调用。</summary>
    public string RunSelfTest()
    {
        foreach (string mode in ModeOrder)
            if (!string.Equals(NormalizeMode(mode), mode, StringComparison.Ordinal))
                return $"模式 {mode} 归一化失败";

        if (NormalizeMode("nope") != RingRound) return "未知模式没有回落到圆角环形";
        if (NormalizeMode("") != RingRound) return "空模式没有回落到圆角环形";

        if (ShapeOf(RingSquare) != CardMeterShape.Square) return "直角环形没有映射到 Square";
        if (ShapeOf(RingRound) != CardMeterShape.Round) return "圆角环形没有映射到 Round";
        if (ShapeOf(RingSegmented) != CardMeterShape.Segmented) return "分段环形没有映射到 Segmented";
        if (ShapeOf(BarSquare) != CardMeterShape.Square) return "直角进度条没有映射到 Square";
        if (ShapeOf(BarSegmented) != CardMeterShape.Segmented) return "分段进度条没有映射到 Segmented";
        if (ShapeOf(CompactRing) != CardMeterShape.Auto) return "紧凑圆环不应固定形态";
        if (!IsRingMode(RingSegmented) || IsRingMode(BarRound) || IsBarMode(CompactRing))
            return "模式分类错误";

        if (NormalizeItems(DefaultItems) != DefaultItems) return "默认数据项被改动";
        if (NormalizeItems("gpu,cpu,gpu") != Cpu + "," + Gpu) return "数据项去重 / 排序错误";
        if (NormalizeItems(" mem , disk ") != Mem + "," + Disk) return "数据项空白 / 子集处理错误";
        if (NormalizeItems("nope") != DefaultItems) return "未知数据项没有回退全部";
        if (NormalizeItems("") != DefaultItems) return "空数据项没有回退全部";
        if (SplitItems("disk").Count != 1 || SplitItems("disk")[0] != Disk) return "数据项拆分错误";
        if (ItemLabel(Cpu) != "CPU" || ItemLabel(Disk) != "磁盘") return "数据项标签错误";

        return null;
    }

    public static DataExtras ExtrasOf(CardSettings config) =>
        config is null ? new DataExtras() : config.ExtrasAs<DataExtras>(SettingsKey);

    /// <summary>未知 / 空值一律回落默认的圆角环形，不因为配置写错而画不出来。</summary>
    public static string NormalizeMode(string mode)
    {
        string text = (mode ?? "").Trim();
        foreach (string candidate in ModeOrder)
            if (string.Equals(candidate, text, StringComparison.OrdinalIgnoreCase)) return candidate;
        return RingRound;
    }

    public static string LabelOf(string mode) => ModeLabels[Array.IndexOf(ModeOrder, NormalizeMode(mode))];

    /// <summary>逗号分隔的数据项 → 去重、固定顺序（CPU/内存/GPU/磁盘）；空 / 全非法回退全部。</summary>
    public static string NormalizeItems(string items)
    {
        var selected = new HashSet<string>(StringComparer.Ordinal);
        string text = items ?? "";
        foreach (string part in text.Split(','))
        {
            string key = NormalizeKey(part);
            if (key is not null) selected.Add(key);
        }

        if (selected.Count == 0) return DefaultItems;

        var ordered = new List<string>(selected.Count);
        foreach (string key in ItemOrder)
            if (selected.Contains(key)) ordered.Add(key);
        return ordered.Count == 0 ? DefaultItems : string.Join(",", ordered);
    }

    public static List<string> SplitItems(string items)
    {
        var result = new List<string>(ItemOrder.Length);
        foreach (string part in NormalizeItems(items).Split(','))
            if (part.Length != 0) result.Add(part);
        return result;
    }

    public static bool IsSelected(string items, string key) =>
        SplitItems(items).Contains(NormalizeKey(key) ?? "");

    public static string ItemLabel(string key)
    {
        int index = Array.IndexOf(ItemOrder, NormalizeKey(key) ?? "");
        return index < 0 ? "" : ItemLabels[index];
    }

    public static bool IsRingMode(string mode)
    {
        string value = NormalizeMode(mode);
        return string.Equals(value, RingSquare, StringComparison.Ordinal)
            || string.Equals(value, RingRound, StringComparison.Ordinal)
            || string.Equals(value, RingSegmented, StringComparison.Ordinal);
    }

    public static bool IsBarMode(string mode)
    {
        string value = NormalizeMode(mode);
        return string.Equals(value, BarSquare, StringComparison.Ordinal)
            || string.Equals(value, BarRound, StringComparison.Ordinal)
            || string.Equals(value, BarSegmented, StringComparison.Ordinal);
    }

    public static bool IsCompactMode(string mode) =>
        string.Equals(NormalizeMode(mode), CompactRing, StringComparison.Ordinal);

    /// <summary>模式 → 控件几何形态；紧凑圆环保持 Auto（跟随主题全局 RingShape）。</summary>
    public static CardMeterShape ShapeOf(string mode)
    {
        string value = NormalizeMode(mode);
        if (string.Equals(value, RingSquare, StringComparison.Ordinal)
            || string.Equals(value, BarSquare, StringComparison.Ordinal))
            return CardMeterShape.Square;
        if (string.Equals(value, RingRound, StringComparison.Ordinal)
            || string.Equals(value, BarRound, StringComparison.Ordinal))
            return CardMeterShape.Round;
        if (string.Equals(value, RingSegmented, StringComparison.Ordinal)
            || string.Equals(value, BarSegmented, StringComparison.Ordinal))
            return CardMeterShape.Segmented;
        return CardMeterShape.Auto;
    }

    static string NormalizeKey(string key)
    {
        string text = (key ?? "").Trim();
        if (text.Length == 0) return null;
        foreach (string candidate in ItemOrder)
            if (string.Equals(candidate, text, StringComparison.OrdinalIgnoreCase)) return candidate;
        return null;
    }

    static string FromLabel(string label)
    {
        int index = Array.IndexOf(ModeLabels, (label ?? "").Trim());
        return index < 0 ? RingRound : ModeOrder[index];
    }
}
