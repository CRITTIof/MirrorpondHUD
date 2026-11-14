using System;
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
    /// <summary>显示方式：RingSquare / RingRound / BarSquare / BarRound。</summary>
    public string Mode = DataCard.RingRound;
}

/// <summary>
/// 数据仪表卡（2.49.0）：只读宿主采样快照，用环形 / 进度条两种几何语言展示
/// CPU / 内存 / GPU / 磁盘。
///
/// 为什么不改「信息与文本」卡：信息卡是纯文字模板，粒子聚字、启动打字、模板占位符
/// 都建立在 TextCanvas 上；把当前行换成富内容会同时废掉这三条能力。这里用独立富内容卡
/// 承载同一份指标数据，用户按需添加。
///
/// 不实现 <see cref="ICardDefaultProvider"/>：不进入默认卡列表，只能从「添加卡片」添加。
/// </summary>
public sealed class DataCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection, ICardSummary
{
    /// <summary>卡片设置存在 <see cref="CardSettings.Extras"/> 里的键名。</summary>
    public const string SettingsKey = "data";

    public const string RingSquare = "RingSquare";
    public const string RingRound = "RingRound";
    public const string BarSquare = "BarSquare";
    public const string BarRound = "BarRound";

    static readonly string[] ModeOrder = { RingSquare, RingRound, BarSquare, BarRound };
    static readonly string[] ModeLabels = { "直角环形", "圆角环形", "直角进度条", "圆角进度条" };

    public override string Kind => "data";
    public override string DisplayName => "数据仪表";
    public override string Icon => LucideIcons.BarChart3;
    public override int Order => 45;
    public override bool NeedsMouseInput => false;

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        Settings settings = context?.Settings;
        CardSettings config = context?.Config;
        return new DataGaugeView(settings, context?.Host, context?.Snapshot, ExtrasOf(config).Mode);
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
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        DataExtras extras = ExtrasOf(config);
        var form = new CardSettingsForm();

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

        // 卡片设置区块由模块自己画，主题 / 圆角必须自己套；宿主只提供 ContentControl。
        form.ApplyStyle(settings?.Style, settings?.Overlay?.CornerRadius ?? 10);
        return form;
    }

    public string Summary(CardSettings config) => LabelOf(ExtrasOf(config).Mode);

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

    static string FromLabel(string label)
    {
        int index = Array.IndexOf(ModeLabels, (label ?? "").Trim());
        return index < 0 ? RingRound : ModeOrder[index];
    }
}
