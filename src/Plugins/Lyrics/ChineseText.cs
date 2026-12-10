using System;
using System.Text;
using System.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>
/// LRCLIB 的中文歌词经常是繁体（例如《虚拟》全篇「載著我飛」），而软件 UI 是简体。
/// 用 .NET 自带的 Microsoft.VisualBasic.Strings.StrConv 做繁转简，避免引入 OpenCC
/// 之类的第三方数据表；转换失败时保留原文，只记一次 Warn，不让歌词卡打不开。
///
/// 只用于远端结果（LRCLIB / B 站字幕）：本地 LRC 是用户自己选的文件，保持原样；
/// E4 起由歌词卡设置里的“远端歌词转为简体”开关控制是否调用（默认开启）。
/// </summary>
internal static class ChineseText
{
    private static int _warned;

    static ChineseText()
    {
        // StrConv 的繁转简实际走 936 代码页，而 .NET Core 默认只带少数编码；
        // 宿主里的命令行卡虽然也注册了 CodePages，但插件加载顺序不受歌词卡控制，
        // 所以这里自己保证注册（重复注册是幂等的），否则开关打开也只会静默保留繁体。
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }
        catch (Exception ex)
        {
            // 注册失败只影响繁转简，属于静默降级，但降级原因必须留痕。
            Log.Warn($"注册系统代码页编码失败，歌词繁转简将不可用: {ex.Message}");
        }
    }

    /// <summary>
    /// E4：歌词卡的“远端歌词转简体”开关入口。关掉时原样返回，本地 LRC 本来就不走这里；
    /// 单独抽成函数是为了让开关分支本身也能被自检覆盖，而不是只测转换表。
    /// </summary>
    public static string ToSimplifiedIf(bool enabled, string text) =>
        enabled ? ToSimplified(text) : text ?? "";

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
            // 极少数系统缺少 NLS 中文转换表：保留原文，至少歌词仍然可读；
            // 逐行失败时只 Warn 一次，避免一首歌刷几百条日志。
            if (Interlocked.Exchange(ref _warned, 1) == 0)
                Log.Warn($"歌词繁转简失败，保留原文: {ex.Message}");
            return text;
        }
    }
}
