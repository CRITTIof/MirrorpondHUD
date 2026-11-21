namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 表单档位：<see cref="CardFormRow"/> / <see cref="CardSettingsForm"/> 的几何与外观口径。
///
/// 为什么需要档位：卡片设置沿用「118px 标签列 / 8px 行距 / 12px 标签」的旧口径，
/// 而宿主设置页迁移前是「110 / 10 / 13 / 提示主模式间距 10（例外逐行覆盖）+ 行内说明」。两套值都已被截图基线锁定，
/// 用一个共享常量去改任何一边都会让另一边漂移，所以把口径收成一个显式对象，
/// 由调用方（卡片的隐式默认 = <see cref="CardDefault"/>，宿主设置页 = <see cref="SettingsPage"/>）选择。
///
/// 属性是 <c>init</c> 的：两个静态档位被多处共享，若可在运行时改字段，某处一次覆写就会
/// 悄悄改掉全进程的表单布局。需要定制几何（例如外观包令牌）时新建实例即可。
/// </summary>
public sealed class SettingsFormProfile
{
    /// <summary>标签列宽（px）。卡片 118、设置页 110，与迁移前 Grid 的 ColumnDefinition 一致。</summary>
    public double LabelWidth { get; init; } = 118;

    /// <summary>行间距（px），落在行底 Margin。卡片 8、设置页 10。</summary>
    public double RowSpacing { get; init; } = 8;

    /// <summary>标签字号。卡片 12、设置页 13；字号属于几何令牌，由档位决定，不再从卡片主题推导。</summary>
    public double LabelFontSize { get; init; } = 12;

    /// <summary>
    /// 内容与行内提示之间的间距（px），落在提示行顶部 Margin。卡片档位不显示提示，保留 3 的兜底；
    /// 宿主设置页的主模式是 10（与迁移前多数「内容 → 提示」的行容器底距一致）。
    ///
    /// 为什么还有逐行覆盖：旧设置页的说明并不全是 10 —— 还有 8（紧跟输入行）与少数自定义间距，
    /// 把 10 说成「23 处统一」会让迁移后的例外行各差几像素。需要例外时用
    /// <see cref="CardFormRow.HintSpacing"/> / <c>CardSettingsForm.AddRow(..., hintSpacing)</c>
    /// 单独覆盖，而不是为个别行再调档位。间距属于几何，外观包 recipe 不得覆盖。
    /// </summary>
    public double HintSpacing { get; init; } = 3;

    /// <summary>
    /// 行内提示相对行左缘的缩进（px）。默认 0 = 提示从行左缘开始（迁移前的整段说明）；
    /// 宿主设置页取 110 = 提示对齐内容列（标签列宽），与迁移前
    /// <c>Margin="110,0,0,10"</c> 的说明一致。缩进属于几何，外观包 recipe 不得覆盖。
    /// </summary>
    public double HintIndent { get; init; }

    /// <summary>是否在内容下方显示行内提示（<c>SettingsFormHint</c>）。卡片设置无此位，宿主设置页有。</summary>
    public bool ShowInlineHint { get; init; }

    /// <summary>
    /// 是否使用宿主设置页的具名部件样式。卡片设置必须为 false：它的配色来自卡片
    /// <c>StyleSettings</c>（暗色暖黑底），套宿主浅色令牌会在浅色设置页里变成浅字压浅底；
    /// 宿主设置页为 true，标签/提示/分隔线交给 <c>SettingsFormLabel</c> / <c>SettingsFormHint</c>
    /// / <c>SettingsDivider</c>，颜色与字体由 Theme.xaml 和外观包决定。
    /// </summary>
    public bool UseHostStyles { get; init; }

    /// <summary>卡片设置默认口径：118 / 8 / 12、无行内提示、卡片调色板。9 张内置卡的设置页只看这一档。</summary>
    public static SettingsFormProfile CardDefault { get; } = new();

    /// <summary>宿主设置页口径：110 / 10 / 13 / 提示主模式 10、提示缩进 110、显示行内提示、宿主具名样式。</summary>
    public static SettingsFormProfile SettingsPage { get; } = new()
    {
        LabelWidth = 110,
        RowSpacing = 10,
        LabelFontSize = 13,
        HintSpacing = 10,
        HintIndent = 110,
        ShowInlineHint = true,
        UseHostStyles = true,
    };
}
