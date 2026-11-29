using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui;

/// <summary>搜索与高亮共用同一组匹配位置，避免模糊命中却找不到可标记文字。</summary>
internal static class SettingsSearch
{
    internal static bool Matches(string text, string query) => TryMatch(text, query, out _);

    internal static IReadOnlyCollection<int> MatchPositions(string text, string query)
        => TryMatch(text, query, out var positions) ? positions : Array.Empty<int>();

    static bool TryMatch(string text, string query, out HashSet<int> positions)
    {
        positions = new();
        foreach (string word in query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
        {
            int start = 0;
            foreach (char character in word)
            {
                int position = text.IndexOf(character.ToString(), start, StringComparison.OrdinalIgnoreCase);
                if (position < 0) { positions.Clear(); return false; }
                positions.Add(position);
                start = position + 1;
            }
        }
        return true;
    }
}
