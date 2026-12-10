using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>只描述来源新鲜度，不持有结果；刷新失败不能清掉调用方已有的可用内容。</summary>
public sealed class CardSourceState
{
    static readonly Dictionary<string, List<WeakReference<CardSourceState>>> Sources = new(StringComparer.Ordinal);
    static readonly object SourceGate = new();
    /// <summary>
    /// 全局开关（C20）：关闭后不再显示「有效 / 更新于」这类新鲜度文字，但加载中、
    /// 失败原因和「旧数据」保留——失败必须可见，不能因为关了标记就把错误也藏掉。
    /// 由宿主在应用设置时写入；关闭时 Describe 返回不换行空格，状态行高度不塌。
    /// </summary>
    public static bool ShowValidityMark = true;

    Func<bool> _retry;
    bool _loading;
    string _error = "";
    public DateTime UpdatedUtc { get; private set; }
    public bool HasResult => UpdatedUtc != default;

    public void Begin() { _loading = true; _error = ""; }
    /// <summary>隐藏使在途刷新作废时恢复上次结果的新鲜度；返回是否取消了加载态。</summary>
    public bool CancelLoading()
    {
        bool loading = _loading;
        _loading = false;
        return loading;
    }
    public void Clear() { UpdatedUtc = default; _loading = false; _error = ""; }
    public void Succeed(DateTime updatedUtc) { UpdatedUtc = updatedUtc; _loading = false; _error = ""; }
    public void Fail(string error) { _loading = false; _error = string.IsNullOrWhiteSpace(error) ? "来源不可用" : error; }

    public string Describe(DateTime nowUtc, TimeSpan maximumAge)
    {
        bool show = ShowValidityMark;
        string stamp = show && HasResult ? " · 更新于 " + UpdatedUtc.ToLocalTime().ToString("HH:mm:ss") : "";
        if (_loading)
            return "加载中" + (show && HasResult ? " · 保留上次结果" : "") + stamp;
        if (_error.Length > 0) return (HasResult ? "旧数据 · " : "失败 · ") + _error + stamp;
        if (!HasResult) return show ? "等待数据" : BlankLine;
        return show ? (nowUtc - UpdatedUtc > maximumAge ? "旧数据" : "有效") + stamp : BlankLine;
    }

    /// <summary>
    /// 不换行空格：关闭有效性标记后状态行仍然要占一行，否则卡片高度会随开关塌陷（C20 验收）。
    /// 用字符串常量而不是 " "，避免上游 Trim 把整行又吞掉。
    /// </summary>
    const string BlankLine = "\u00A0";

    static bool IsBlank(string text) => string.IsNullOrWhiteSpace(text) || text == BlankLine;

    /// <summary>
    /// 把新鲜度文字和调用方的附加说明拼起来，自动处理空串与占位，避免出现「 · 详情」这种悬空分隔符。
    /// 两侧都为空时返回占位行，保持卡片底栏高度。
    /// </summary>
    public static string Combine(string state, string detail)
    {
        string left = IsBlank(state) ? "" : state;
        string right = IsBlank(detail) ? "" : detail;
        if (left.Length == 0 && right.Length == 0) return BlankLine;
        if (left.Length == 0) return right;
        if (right.Length == 0) return left;
        return left + " · " + right;
    }

    /// <summary>设置页和展示卡配置是不同树，以稳定卡片 ID 关联；弱引用不延长视图寿命。</summary>
    public void RegisterRetry(string id, Func<bool> retry)
    {
        if (string.IsNullOrEmpty(id)) return;
        _retry = retry;
        lock (SourceGate)
        {
            if (!Sources.TryGetValue(id, out List<WeakReference<CardSourceState>> states))
                Sources[id] = states = new();
            states.RemoveAll(item => !item.TryGetTarget(out _));
            states.Add(new(this));
        }
    }

    public static bool RequestRetry(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        WeakReference<CardSourceState>[] current;
        lock (SourceGate)
        {
            if (!Sources.TryGetValue(id, out List<WeakReference<CardSourceState>> states)) return false;
            states.RemoveAll(item => !item.TryGetTarget(out _));
            current = states.ToArray();
            if (current.Length == 0) Sources.Remove(id);
        }
        bool requested = false;
        foreach (WeakReference<CardSourceState> item in current)
            if (item.TryGetTarget(out CardSourceState state) && state._retry is not null)
                requested |= state._retry();
        return requested;
    }
}
