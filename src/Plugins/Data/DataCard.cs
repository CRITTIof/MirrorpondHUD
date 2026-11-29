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
    /// <summary>显示类型：Bar / Ring / Compact；空 = 尚未升级到两级设置。</summary>
    public string DisplayKind = "";

    /// <summary>几何形态：Square / Round / Segmented；空 = 尚未升级。</summary>
    public string DisplayShape = "";

    /// <summary>
    /// 旧版扁平模式（RingSquare…CompactRing）。只作为迁移源存在；
    /// <see cref="DataCard.Normalize"/> 会把它改写成当前两级设置的等价旧值，
    /// 让不认识新字段的旧版本仍能读出相近的显示方式。
    /// </summary>
    public string Mode = "";

    /// <summary>展示哪些指标：逗号分隔的 cpu,mem,gpu,disk；空 / 非法值回落全部。</summary>
    public string Items = DataCard.DefaultItems;
}

/// <summary>
/// 数据仪表卡（2.49.x）：只读宿主采样快照，用进度条 / 圆环 / 紧凑圆环三种布局
/// 展示 CPU / 内存 / GPU / 磁盘中用户勾选的指标。
///
/// 显示方式是两级设置：
///  · <see cref="DataExtras.DisplayKind"/>：Bar = 实心进度条、Ring = 大圆环、Compact = 紧凑圆环；
///  · <see cref="DataExtras.DisplayShape"/>：Square / Round / Segmented，三种类型都支持，
///    紧凑圆环也一样（走 <see cref="CardInlineRing.Shape"/>）。
/// 显式选择优先于全局主题的 ProgressShape / RingShape，卡片不会因为主题变化偷偷换形态。
///
/// 旧版 7 个扁平 Mode（RingSquare…CompactRing）在归一化时迁移到两级设置，并回写等价旧值；
/// 新字段为空（旧配置）才迁移，已升级的配置不会被旧 Mode 反向覆盖。
///
/// 为什么不改「信息与文本」卡：信息卡是纯文字模板，粒子聚字、启动打字、模板占位符
/// 都建立在 TextCanvas 上；把当前行换成富内容会同时废掉这三条能力。这里用独立富内容卡
/// 承载同一份指标数据，用户按需添加。
///
/// 不实现 <see cref="ICardDefaultProvider"/>：不进入默认卡列表，只能从「添加卡片」添加。
/// </summary>
public sealed class DataCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection,
                                ICardSummary, ICardSelfTest
{
    /// <summary>卡片设置存在 <see cref="CardSettings.Extras"/> 里的键名。</summary>
    public const string SettingsKey = "data";

    public const string KindBar = "Bar";
    public const string KindRing = "Ring";
    public const string KindCompact = "Compact";

    public const string ShapeSquare = "Square";
    public const string ShapeRound = "Round";
    public const string ShapeSegmented = "Segmented";

    /// <summary>紧凑圆环直径（DIP）：固定 34，不随项数撑成大环。readonly 而非 const：自检要能运行时校验范围。</summary>
    public static readonly double CompactRingSize = 34;

    public const string Cpu = "cpu";
    public const string Mem = "mem";
    public const string Gpu = "gpu";
    public const string Disk = "disk";

    /// <summary>默认展示全部指标。</summary>
    public const string DefaultItems = Cpu + "," + Mem + "," + Gpu + "," + Disk;

    static readonly string[] KindOrder = { KindBar, KindRing, KindCompact };
    static readonly string[] KindLabels = { "进度条", "圆环", "紧凑圆环" };

    static readonly string[] ShapeOrder = { ShapeSquare, ShapeRound, ShapeSegmented };
    static readonly string[] ShapeLabels = { "直角", "圆角", "分段" };

    static readonly string[] ItemOrder = { Cpu, Mem, Gpu, Disk };
    static readonly string[] ItemLabels = { "CPU", "内存", "GPU", "磁盘" };

    /// <summary>
    /// 旧扁平模式 → 两级设置。保留完整 7 项：配置迁移与旧版本回写都依赖它。
    /// 紧凑圆环旧版只有一个模式，统一映射到圆角。
    /// </summary>
    static readonly (string Mode, string Kind, string Shape)[] LegacyModes =
    {
        ("RingSquare", KindRing, ShapeSquare),
        ("RingRound", KindRing, ShapeRound),
        ("RingSegmented", KindRing, ShapeSegmented),
        ("BarSquare", KindBar, ShapeSquare),
        ("BarRound", KindBar, ShapeRound),
        ("BarSegmented", KindBar, ShapeSegmented),
        ("CompactRing", KindCompact, ShapeRound)
    };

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
        return new DataGaugeView(settings, context?.Host, context?.Snapshot,
                                 extras.DisplayKind, extras.DisplayShape, extras.Items, config?.Id);
    }

    /// <summary>宿主隐藏 / 显示卡片时转给视图：隐藏后停表，不再每 250ms 读快照。</summary>
    public override void UpdateContent(FrameworkElement content, CardRenderContext context)
    {
        // 行为变化不会改变宿主的样式签名；复用视图时也必须接收当前树，避免沿用旧的动效开关。
        if (content is DataGaugeView view) view.UpdateMotionSettings(context?.Settings);
    }

    /// <summary>隐藏后同时停止采样轮询和数值过渡。</summary>
    public override void OnVisibilityChanged(FrameworkElement content, bool visible)
    {
        if (content is DataGaugeView view) view.SetVisible(visible);
    }

    public void InitializeCard(CardSettings config)
    {
        if (config is null) return;

        DataExtras extras = ExtrasOf(config);
        Normalize(extras);
        extras.Items = NormalizeItems(extras.Items);
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        DataExtras extras = ExtrasOf(config);
        var form = new CardSettingsForm();
        var retry = new CardButton("重新读取采样");
        retry.ApplyStyle(settings?.Style, settings?.Overlay?.CornerRadius ?? 10);
        form.AddRow("手动重试", retry, "仪表自动跟随系统采样；设备不可用时请检查数据源设置。");
        var retryState = form.AddDescription("");
        retry.Click += (sender, e) => retryState.Text = CardSourceState.RequestRetry(config?.Id)
            ? "已重新读取当前采样，请查看卡片状态。" : "展示卡当前未运行或正在刷新，请显示卡片后稍候再试。";

        CardSelect kindSelect = form.AddSelect("显示类型", KindLabels);
        CardSelect shapeSelect = form.AddSelect("几何形态", ShapeLabels);
        kindSelect.SelectedItem = KindLabel(extras.DisplayKind);
        shapeSelect.SelectedItem = ShapeLabel(extras.DisplayShape);

        // 两级联动：切类型时把形态下拉同步到当前配置（三种类型都支持三种形态）。
        kindSelect.SelectionChanged += item =>
        {
            string kind = KindFromLabel(item);
            shapeSelect.SelectedItem = ShapeLabel(extras.DisplayShape);
            if (string.Equals(extras.DisplayKind, kind, StringComparison.Ordinal)) return;

            extras.DisplayKind = kind;
            extras.DisplayShape = NormalizeShape(extras.DisplayShape);
            extras.Mode = LegacyModeOf(kind, extras.DisplayShape);
            if (config is not null) config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        };

        shapeSelect.SelectionChanged += item =>
        {
            string shape = ShapeFromLabel(item);
            if (string.Equals(extras.DisplayShape, shape, StringComparison.Ordinal)) return;

            extras.DisplayShape = shape;
            extras.DisplayKind = NormalizeKind(extras.DisplayKind);
            extras.Mode = LegacyModeOf(extras.DisplayKind, shape);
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
        return KindLabel(extras.DisplayKind) + " · " + ShapeLabel(extras.DisplayShape) +
               " · " + string.Join("/", labels);
    }

    /// <summary>纯逻辑自检：旧 7 值迁移、两级归一化、非法回落、紧凑圆环形态。宿主自检统一调用。</summary>
    public string RunSelfTest()
    {
        // 1）旧 7 值迁移 + 等价旧值回写。
        if (LegacyModes.Length != 7) return "旧模式映射表不是 7 项";
        foreach ((string mode, string expectedKind, string expectedShape) in LegacyModes)
        {
            var extras = new DataExtras { Mode = mode };
            Normalize(extras);
            if (!string.Equals(extras.DisplayKind, expectedKind, StringComparison.Ordinal)
                || !string.Equals(extras.DisplayShape, expectedShape, StringComparison.Ordinal))
                return $"旧模式 {mode} 迁移错误：{extras.DisplayKind}/{extras.DisplayShape}";
            if (!string.Equals(extras.Mode, LegacyModeOf(expectedKind, expectedShape), StringComparison.Ordinal))
                return $"旧模式 {mode} 回写别名错误：{extras.Mode}";
        }
        if (TryMigrateLegacyMode("nope", out _, out _)) return "未知旧模式不应迁移";
        if (TryMigrateLegacyMode("", out _, out _)) return "空旧模式不应迁移";

        // 2）两级归一化：新字段优先于旧 Mode；大小写不敏感；缺项 / 非法回落。
        var upgraded = new DataExtras { DisplayKind = "bar", DisplayShape = "SEGMENTED", Mode = "RingRound" };
        Normalize(upgraded);
        if (!string.Equals(upgraded.DisplayKind, KindBar, StringComparison.Ordinal)
            || !string.Equals(upgraded.DisplayShape, ShapeSegmented, StringComparison.Ordinal))
            return "新字段没有优先于旧 Mode";
        if (!string.Equals(upgraded.Mode, "BarSegmented", StringComparison.Ordinal))
            return $"新字段回写旧 Mode 错误：{upgraded.Mode}";

        var partial = new DataExtras { DisplayKind = "compact" };
        Normalize(partial);
        if (!string.Equals(partial.DisplayKind, KindCompact, StringComparison.Ordinal)
            || !string.Equals(partial.DisplayShape, ShapeRound, StringComparison.Ordinal))
            return "缺形态没有回落圆角";

        var invalid = new DataExtras { DisplayKind = "nope", DisplayShape = "diagonal", Mode = "" };
        Normalize(invalid);
        if (!string.Equals(invalid.DisplayKind, KindRing, StringComparison.Ordinal)
            || !string.Equals(invalid.DisplayShape, ShapeRound, StringComparison.Ordinal))
            return "非法两级值没有回落 Ring/Round";
        if (!string.Equals(invalid.Mode, "RingRound", StringComparison.Ordinal))
            return "非法回落没有回写 RingRound";

        // 3）紧凑圆环形态与尺寸。
        foreach (string shape in ShapeOrder)
        {
            if (ShapeOfDisplay(shape) == CardMeterShape.Auto)
                return $"形态 {shape} 不应映射到 Auto";
        }
        if (ShapeOfDisplay(ShapeSegmented) != CardMeterShape.Segmented)
            return "分段形态没有映射到 Segmented";
        if (!IsCompactKind(KindCompact) || IsCompactKind(KindRing))
            return "显示类型分类错误";
        if (CompactRingSize < 24 || CompactRingSize > 40)
            return "紧凑圆环尺寸不在小环范围";

        // 4）数据项：默认、去重、固定顺序、缺项 / 空回退。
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

    /// <summary>
    /// 两级归一化 + 旧 Mode 迁移 + 回写等价旧值（供旧版本读取）。
    ///
    /// 判定规则：新字段（DisplayKind / DisplayShape）任意一个有内容 = 已升级，直接采用；
    /// 两者都空才把旧 <see cref="DataExtras.Mode"/> 当迁移源。这样新版回写的旧 Mode
    /// 不会反过来覆盖用户在新的两级设置里做出的选择。
    /// </summary>
    public static void Normalize(DataExtras extras)
    {
        if (extras is null) return;

        bool upgraded = !string.IsNullOrWhiteSpace(extras.DisplayKind)
                        || !string.IsNullOrWhiteSpace(extras.DisplayShape);

        string kind = NormalizeKind(extras.DisplayKind);
        string shape = NormalizeShape(extras.DisplayShape);

        if (!upgraded && TryMigrateLegacyMode(extras.Mode, out string legacyKind, out string legacyShape))
        {
            kind = legacyKind;
            shape = legacyShape;
        }

        extras.DisplayKind = kind;
        extras.DisplayShape = shape;
        extras.Mode = LegacyModeOf(kind, shape);
    }

    public static bool TryMigrateLegacyMode(string mode, out string kind, out string shape)
    {
        string text = (mode ?? "").Trim();
        if (text.Length != 0)
        {
            foreach ((string legacy, string legacyKind, string legacyShape) in LegacyModes)
            {
                if (!string.Equals(legacy, text, StringComparison.OrdinalIgnoreCase)) continue;
                kind = legacyKind;
                shape = legacyShape;
                return true;
            }
        }

        kind = null;
        shape = null;
        return false;
    }

    /// <summary>两级设置 → 旧版扁平 Mode（旧版本不认识新字段时读这个）。</summary>
    public static string LegacyModeOf(string kind, string shape)
    {
        string k = NormalizeKind(kind);
        string s = NormalizeShape(shape);

        if (string.Equals(k, KindCompact, StringComparison.Ordinal)) return "CompactRing";
        if (string.Equals(k, KindBar, StringComparison.Ordinal))
            return string.Equals(s, ShapeSquare, StringComparison.Ordinal) ? "BarSquare"
                 : string.Equals(s, ShapeSegmented, StringComparison.Ordinal) ? "BarSegmented"
                 : "BarRound";
        return string.Equals(s, ShapeSquare, StringComparison.Ordinal) ? "RingSquare"
             : string.Equals(s, ShapeSegmented, StringComparison.Ordinal) ? "RingSegmented"
             : "RingRound";
    }

    public static string NormalizeKind(string kind) => Match(KindOrder, kind) ?? KindRing;

    public static string NormalizeShape(string shape) => Match(ShapeOrder, shape) ?? ShapeRound;

    public static string KindLabel(string kind) => KindLabels[Array.IndexOf(KindOrder, NormalizeKind(kind))];

    public static string ShapeLabel(string shape) => ShapeLabels[Array.IndexOf(ShapeOrder, NormalizeShape(shape))];

    public static bool IsBarKind(string kind) =>
        string.Equals(NormalizeKind(kind), KindBar, StringComparison.Ordinal);

    public static bool IsRingKind(string kind) =>
        string.Equals(NormalizeKind(kind), KindRing, StringComparison.Ordinal);

    public static bool IsCompactKind(string kind) =>
        string.Equals(NormalizeKind(kind), KindCompact, StringComparison.Ordinal);

    /// <summary>两级形态 → 控件几何形态；显式选择总是优先于全局主题令牌。</summary>
    public static CardMeterShape ShapeOfDisplay(string shape)
    {
        string value = NormalizeShape(shape);
        if (string.Equals(value, ShapeSquare, StringComparison.Ordinal)) return CardMeterShape.Square;
        if (string.Equals(value, ShapeSegmented, StringComparison.Ordinal)) return CardMeterShape.Segmented;
        return CardMeterShape.Round;
    }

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

    static string KindFromLabel(string label)
    {
        int index = Array.IndexOf(KindLabels, (label ?? "").Trim());
        return index < 0 ? KindRing : KindOrder[index];
    }

    static string ShapeFromLabel(string label)
    {
        int index = Array.IndexOf(ShapeLabels, (label ?? "").Trim());
        return index < 0 ? ShapeRound : ShapeOrder[index];
    }

    static string Match(string[] order, string value)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0) return null;

        foreach (string candidate in order)
            if (string.Equals(candidate, text, StringComparison.OrdinalIgnoreCase)) return candidate;
        return null;
    }

    static string NormalizeKey(string key)
    {
        string text = (key ?? "").Trim();
        if (text.Length == 0) return null;

        foreach (string candidate in ItemOrder)
            if (string.Equals(candidate, text, StringComparison.OrdinalIgnoreCase)) return candidate;
        return null;
    }
}
