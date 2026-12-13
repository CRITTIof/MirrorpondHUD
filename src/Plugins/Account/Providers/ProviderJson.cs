using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 账号插件各提供方共用的宽容 JSON 读取与 HTTP 工厂（A3-04）。
///
/// 以前鸣潮与米游社各自复制同一批 Info / Text / FirstNonEmpty / Append / Shorten /
/// CreateClient，连 160 字截断与 12s 超时都靠人肉同步，Int 的签名还分叉成
/// 「带 fallback」与「固定 0」两种。现在只有这一份，UA 由调用方传入。
/// </summary>
internal static class ProviderJson
{
    /// <summary>错误文案里响应体的统一截断长度：够看出「哪个接口报什么」，又不把整页 HTML 拉进日志。</summary>
    internal const int ErrorDetailLimit = 160;

    /// <summary>一行文本数据（无进度）：账号卡片按 Key 排序展示，Meter=false。</summary>
    internal static AccountRow Info(string key, string label, string text) =>
        new() { Key = key, Label = label, Text = text, Meter = false };

    /// <summary>取字符串字段；数字也转文本。字段缺失或类型不符给空串，不抛。</summary>
    internal static string Text(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object) return "";
        foreach (string name in names)
        {
            if (obj.TryGetProperty(name, out JsonElement value)
                && value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                return value.ToString();
        }
        return "";
    }

    internal static string FirstNonEmpty(params string[] values)
    {
        if (values is null) return "";
        foreach (string value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value;
        return "";
    }

    /// <summary>把两段失败原因拼成一行（Detail 展示用）；空段自动省略。</summary>
    internal static string Append(string detail, string extra) =>
        string.IsNullOrEmpty(detail) ? extra : detail + " · " + extra;

    /// <summary>
    /// 宽容 int：数字、数字字符串都接受；缺失 / 非法给 <paramref name="fallback"/>。
    /// 米游社的旧副本固定为 0，鸣潮的旧副本带 fallback，统一成带 fallback 后两者调用点行为不变。
    /// </summary>
    internal static int Int(JsonElement obj, string name, int fallback = 0)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return fallback;
        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out int number) => number,
            JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
            _ => fallback
        };
    }

    /// <summary>元素本身转 int（数字 / 数字字符串）；非法给 0。</summary>
    internal static int IntOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt32(out int number) => number,
        JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
        _ => 0
    };

    /// <summary>宽容 long：数字、数字字符串都接受；缺失 / 非法给 0。</summary>
    internal static long Long(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return 0;
        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out long number) => number,
            JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) => parsed,
            _ => 0
        };
    }

    /// <summary>失败原因限长，避免网关整页 HTML 进日志 / 卡片（截断语义与旧副本一致）。</summary>
    internal static string Shorten(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= ErrorDetailLimit ? text : text.Substring(0, ErrorDetailLimit) + "…";

    /// <summary>各提供方共用的 HttpClient：同一个 UA 口径、同一个 12s 超时。</summary>
    internal static HttpClient CreateClient(string userAgent, int timeoutSeconds = 12)
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return client;
    }
}
