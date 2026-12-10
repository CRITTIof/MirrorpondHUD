using System;
using System.Collections.Generic;
using System.Text;

namespace MirrorpondHUD.Cards;

/// <summary>
/// C19：部分播放器会把网页标题甚至带查询串的地址直接塞进 SMTC 的 Title/Artist，
/// 卡面标题与状态行就会显示 index.html#?lang=zh-cn&amp;app_code=... 这类长串。
/// 这里做入口清洗：媒体标题只保留人类可读部分，状态文案里的 URL / 查询串直接丢弃。
///
/// 纯函数、不写日志：调用方负责记“已清洗”的降级原因，且日志里不能回显原始串
/// （查询串可能带会话标识）。
/// </summary>
internal static class MediaCaption
{
    const int HeaderMaxLength = 120;
    const int StatusMaxLength = 80;

    /// <summary>
    /// 清洗歌名 / 歌手。整段是地址或网页标题时返回空串，由调用方显示“未知曲目”，
    /// 而不是把 URL 当歌名展示或拿去搜索歌词。
    /// </summary>
    public static string CleanHeader(string raw)
    {
        string text = Collapse(raw);
        if (text.Length == 0 || LooksLikeUrl(text)) return "";
        return Truncate(text, HeaderMaxLength);
    }

    /// <summary>
    /// 清洗状态文案：按空白拆词，丢掉疑似 URL 的片段，再夹掉首尾的 “· / ：” 等分隔符。
    /// 整条都是 URL 时返回空串，调用方给一句兜底中文，保证错误仍然可见。
    /// </summary>
    public static string SanitizeStatus(string raw)
    {
        string text = Collapse(raw);
        if (text.Length == 0) return "";

        string[] parts = text.Split(' ');
        var kept = new List<string>(parts.Length);
        foreach (string part in parts)
        {
            if (part.Length == 0 || LooksLikeUrl(part)) continue;
            kept.Add(part);
        }

        return Truncate(TrimSeparators(string.Join(" ", kept)), StatusMaxLength);
    }

    /// <summary>
    /// 判定“这不是文案，而是地址 / 网页标题”。只覆盖常见形态，宁可漏判也不误杀：
    /// “AC/DC”“你过得好吗?”都不算 URL。
    /// </summary>
    public static bool LooksLikeUrl(string token)
    {
        if (string.IsNullOrEmpty(token)) return false;

        string t = token.Trim().Trim('"', '\'', '(', ')', '（', '）', '[', ']', '【', '】',
                                     '<', '>', '《', '》', '。', '，', ',', ';', '；');
        if (t.Length < 4) return false;

        if (t.IndexOf("://", StringComparison.Ordinal) >= 0) return true;
        if (t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return true;
        if (t.IndexOf("index.html", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (t.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            || t.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)
            || t.EndsWith(".php", StringComparison.OrdinalIgnoreCase)
            || t.EndsWith(".aspx", StringComparison.OrdinalIgnoreCase)) return true;

        // 查询串 / 锚点路由：?lang=zh-cn&amp;app_code=...、#?foo=bar
        int mark = t.IndexOfAny(new[] { '?', '#' });
        if (mark >= 0 && (t.IndexOf('=') > mark || t.IndexOf('/') >= 0)) return true;

        // 纯查询串：lang=zh-cn&amp;app_code=GzD1
        if (t.IndexOf('&') > 0 && t.IndexOf('=') > 0) return true;

        // 裸链接：bilibili.com/video/BV...；带空格的正常标题（如 “Mr.Children / くるみ”）不命中。
        int slash = t.IndexOf('/');
        if (slash > 0 && t.IndexOf(' ') < 0 && t.IndexOf('.') > 0 && t.IndexOf('.') < slash) return true;

        return false;
    }

    static string Collapse(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";

        var sb = new StringBuilder(raw.Length);
        bool pendingSpace = false;
        foreach (char ch in raw.Trim())
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                sb.Append(' ');
                pendingSpace = false;
            }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    static string TrimSeparators(string value)
    {
        char[] separators = { ' ', '·', ':', '：', '-', '—', '，', ',', ';', '；', '/', '|' };
        return value.Trim().Trim(separators).Trim();
    }

    static string Truncate(string text, int max) =>
        text.Length <= max ? text : text.Substring(0, max).TrimEnd() + "…";
}
