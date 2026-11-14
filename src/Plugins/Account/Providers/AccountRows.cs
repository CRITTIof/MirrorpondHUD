using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 账号卡的一行数据。Meter = true 时画进度（进度条 / 圆环 / 紧凑圆环），false 时只显示一段文本。
/// 各游戏的快照都产出这个结构，AccountView 只负责滤镜与渲染，不再认识具体游戏。
/// </summary>
public sealed class AccountRow
{
    /// <summary>稳定键名，写进 AccountExtras.Items；换游戏后不同游戏的键互不影响。</summary>
    public string Key = "";
    public string Label = "";
    public double Current;
    public double Total;
    /// <summary>非空时固定显示该文本（例如「2/4 进行中 · 最近 14:30」）；Meter 行留空走自动读数。</summary>
    public string Text = "";
    public bool Meter = true;
}

/// <summary>行筛选：Items 是逗号分隔的键名；空 / 全不匹配时返回全部，避免配置残留把卡片变空。</summary>
internal static class AccountRows
{
    public static string Normalize(string items)
    {
        if (string.IsNullOrWhiteSpace(items)) return "";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = new List<string>();
        foreach (string raw in items.Split(','))
        {
            string key = (raw ?? "").Trim().ToLowerInvariant();
            if (key.Length == 0 || !seen.Add(key)) continue;
            parts.Add(key);
        }
        return string.Join(",", parts);
    }

    public static List<AccountRow> Filter(IList<AccountRow> rows, string items)
    {
        var all = new List<AccountRow>();
        if (rows is not null)
            foreach (AccountRow row in rows)
                if (row is not null) all.Add(row);

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(items))
            foreach (string raw in items.Split(','))
            {
                string key = (raw ?? "").Trim();
                if (key.Length > 0) selected.Add(key);
            }

        if (selected.Count == 0) return all;
        // "-" 是「一项都不显示」的哨兵：全选（空串）与全不选必须能区分开。
        if (selected.Count == 1 && selected.Contains("-")) return new List<AccountRow>();

        var result = new List<AccountRow>();
        foreach (AccountRow row in all)
            if (selected.Contains(row.Key)) result.Add(row);
        return result.Count > 0 ? result : all;
    }
}
