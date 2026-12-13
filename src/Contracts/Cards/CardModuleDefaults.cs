using System;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 卡片模块默认判定的唯一来源（A2-03）。
/// 以前 UiKit 与宿主各写一份 <c>Kind == "infotext"</c> 字面量，再加一个消费方就会漏改；
/// 现在这个字符串只出现在这里，<see cref="ICardModule.ShowsMeta"/> 的默认实现与宿主兜底都调它。
/// </summary>
public static class CardModuleDefaults
{
    /// <summary>纯文字卡的 Kind（信息与文本卡）。</summary>
    public const string PlainTextKind = "infotext";

    /// <summary>纯文字卡默认不显示 M6 铭牌 / 页脚，也不参与粒子聚字；其它卡片显示。</summary>
    public static bool ShowsMeta(string kind) =>
        !string.Equals(kind, PlainTextKind, StringComparison.OrdinalIgnoreCase);
}
