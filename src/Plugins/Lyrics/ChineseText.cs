using System;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>
/// LRCLIB 的中文歌词经常是繁体（例如《虚拟》全篇「載著我飛」），而软件 UI 是简体。
/// 用 .NET 自带的 Microsoft.VisualBasic.Strings.StrConv 做繁转简，避免引入 OpenCC
/// 之类的第三方数据表；转换失败时保留原文，只记 Debug，不让歌词卡打不开。
///
/// 只用于远端 LRCLIB 结果：本地 LRC 是用户自己选的文件，保持原样。
/// </summary>
internal static class ChineseText
{
    public static string ToSimplified(string text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        try
        {
            return Microsoft.VisualBasic.Strings.StrConv(
                text, Microsoft.VisualBasic.VbStrConv.SimplifiedChinese, 0);
        }
        catch (Exception ex)
        {
            // 极少数系统缺少 NLS 中文转换表：保留原文，至少歌词仍然可读。
            Log.Debug($"歌词繁转简失败，保留原文: {ex.Message}");
            return text;
        }
    }
}
