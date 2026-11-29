using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>只操作设置草稿。卡片按稳定 ID 定位字段，删除和重排才作为集合恢复。</summary>
internal static class SettingsDraft
{
    internal static List<string> Diff(Settings saved, Settings draft)
    {
        var result = new List<string>();
        Compare(saved, draft, "", result);
        return result;
    }

    static void Compare(object saved, object draft, string path, List<string> result)
    {
        if (ReferenceEquals(saved, draft)) return;
        if (saved is null || draft is null || saved.GetType() != draft.GetType())
        {
            result.Add(path);
            return;
        }
        Type type = saved.GetType();
        if (saved is IDictionary left && draft is IDictionary right)
        {
            var keys = new HashSet<string>();
            foreach (string key in left.Keys) keys.Add(key);
            foreach (string key in right.Keys) keys.Add(key);
            foreach (string key in keys)
                Compare(left[key], right[key], path + ".~" + Uri.EscapeDataString(key).Replace(".", "%2E"), result);
            return;
        }
        if (saved is List<CardSettings> leftCards && draft is List<CardSettings> rightCards)
        {
            bool sameOrder = leftCards.Count == rightCards.Count;
            for (int i = 0; sameOrder && i < leftCards.Count; i++)
                sameOrder = leftCards[i]?.Id == rightCards[i]?.Id;
            if (sameOrder)
            {
                for (int i = 0; i < leftCards.Count; i++)
                    Compare(leftCards[i], rightCards[i], path + ".@" + leftCards[i].Id, result);
            }
            else result.Add(path);
            return;
        }
        if (type.IsPrimitive || type.IsEnum || saved is string || saved is decimal)
        {
            if (!saved.Equals(draft)) result.Add(path);
            return;
        }
        if (saved is IEnumerable)
        {
            if (!string.Equals(Json.Serialize(saved), Json.Serialize(draft), StringComparison.Ordinal)) result.Add(path);
            return;
        }
        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
            Compare(field.GetValue(saved), field.GetValue(draft), path.Length == 0 ? field.Name : $"{path}.{field.Name}", result);
    }

    internal static bool Restore(Settings draft, Settings saved, string path)
    {
        // 每次从独立快照取值，恢复对象不会与保存基线共享可变引用。
        object source = Json.Deserialize<Settings>(Json.Serialize(saved));
        object target = draft;
        string[] names = path.Split('.');
        for (int i = 0; i < names.Length; i++)
        {
            if (source is null || target is null) return false;
            if (names[i].StartsWith('@') && source is List<CardSettings> cards && target is List<CardSettings> targets)
            {
                string id = names[i].Substring(1);
                source = cards.Find(c => c.Id == id);
                target = targets.Find(c => c.Id == id);
                continue;
            }
            if (names[i].StartsWith('~') && source is IDictionary sourceMap && target is IDictionary targetMap)
            {
                string key = Uri.UnescapeDataString(names[i].Substring(1));
                if (i == names.Length - 1)
                {
                    if (sourceMap.Contains(key)) targetMap[key] = sourceMap[key];
                    else targetMap.Remove(key);
                    return true;
                }
                source = sourceMap[key];
                target = targetMap[key];
                continue;
            }
            FieldInfo field = source.GetType().GetField(names[i], BindingFlags.Public | BindingFlags.Instance);
            if (field is null) return false;
            if (i == names.Length - 1) { field.SetValue(target, field.GetValue(source)); return true; }
            source = field.GetValue(source);
            target = field.GetValue(target);
        }
        return false;
    }
}

/// <summary>有界草稿历史；存快照而非持久树引用，撤销不会回滚磁盘或其它窗口的数据。</summary>
internal sealed class SettingsDraftHistory
{
    readonly int _capacity;
    readonly List<string> _states = new();
    int _position;
    internal SettingsDraftHistory(int capacity = 30) => _capacity = Math.Max(2, capacity);
    internal bool CanUndo => _position > 0;
    internal bool CanRedo => _position + 1 < _states.Count;
    internal void Reset(string state) { _states.Clear(); _states.Add(state); _position = 0; }
    internal void Record(string state)
    {
        if (_states.Count == 0) { Reset(state); return; }
        if (_states[_position] == state) return;
        _states.RemoveRange(_position + 1, _states.Count - _position - 1);
        _states.Add(state);
        if (_states.Count > _capacity) _states.RemoveAt(0);
        _position = _states.Count - 1;
    }
    internal string Undo() => CanUndo ? _states[--_position] : null;
    internal string Redo() => CanRedo ? _states[++_position] : null;
}
