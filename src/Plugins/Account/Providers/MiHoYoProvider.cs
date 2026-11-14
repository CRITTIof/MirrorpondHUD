using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MirrorpondHUD.Cards;

/// <summary>米哈游三款游戏（原神 / 星铁 / 绝区零）的只读快照。</summary>
internal sealed class MiHoYoSnapshot
{
    public string Game = MiHoYoProvider.GameGenshin;
    public string NickName = "";
    public int Level;
    public int AvatarCount;
    public string Server = "";
    public List<AccountRow> Rows = new();
    public string Detail = "";

    public string GameLabel => Game switch
    {
        MiHoYoProvider.GameStarRail => "崩坏：星穹铁道",
        MiHoYoProvider.GameZenless => "绝区零",
        _ => "原神"
    };

    public string DisplayName => string.IsNullOrWhiteSpace(NickName) ? GameLabel : NickName;

    public string Meta
    {
        get
        {
            string meta = Level > 0 ? $"Lv.{Level}" : "";
            if (!string.IsNullOrWhiteSpace(Server)) meta = string.IsNullOrEmpty(meta) ? Server : meta + " · " + Server;
            return meta;
        }
    }
}

/// <summary>
/// 米哈游只读客户端。按 docs/research/mihoyo-account-data-research.md：
///  · 便笺（原神 dailyNote / 星铁 note / 绝区零 note）走 Cookie，**不带 DS**；
///  · 账号概览 index 需要 DS2（salt = 文档 §6.2 的 4x 值，salt 与 x-rpc-app_version 必须成对）；
///  · 星铁 / 绝区零的便笺字段名文档没有给出 —— 只按 current_X / max_X 结构配对，并在卡片上标注「未核实」，
///    不硬编码任何猜测出来的字段名。
/// 不实现签到 / 抽卡 / 任何写接口。
/// </summary>
internal static class MiHoYoProvider
{
    public const string GameGenshin = "genshin";
    public const string GameStarRail = "hsr";
    public const string GameZenless = "zzz";

    const string RecordHost = "https://api-takumi-record.mihoyo.com";
    // 文档 §6.2：DS2 通用 salt（4x，⚠️ 社区两个独立来源一致）。salt 随米游社版本轮换，
    // 所以 AppVersion 做成设置项，用户可自行改成与 salt 成对的版本号。
    const string DsSalt = "xV8v4Qu54lUKrEYFZkJhB8cuOh9Asafs";
    const string ClientType = "5";

    static readonly HttpClient Http = CreateClient();

    public static bool IsMiHoYo(string game) =>
        string.Equals(game, GameGenshin, StringComparison.OrdinalIgnoreCase)
        || string.Equals(game, GameStarRail, StringComparison.OrdinalIgnoreCase)
        || string.Equals(game, GameZenless, StringComparison.OrdinalIgnoreCase);

    public static string NormalizeGame(string game) =>
        string.Equals(game, GameStarRail, StringComparison.OrdinalIgnoreCase) ? GameStarRail
        : string.Equals(game, GameZenless, StringComparison.OrdinalIgnoreCase) ? GameZenless
        : GameGenshin;

    public static async Task<(MiHoYoSnapshot Snapshot, string Error)> FetchAsync(
        string game, string cookie, string roleId, string server, string appVersion, CancellationToken cancel)
    {
        game = NormalizeGame(game);
        if (string.IsNullOrWhiteSpace(cookie)) return (null, "未填写米游社 Cookie");
        if (string.IsNullOrWhiteSpace(roleId)) return (null, "未填写角色 role_id");
        if (string.IsNullOrWhiteSpace(server)) return (null, "未填写区服 server");

        string version = string.IsNullOrWhiteSpace(appVersion) ? "2.56.1" : appVersion.Trim();
        string query = "server=" + Uri.EscapeDataString(server.Trim())
                       + "&role_id=" + Uri.EscapeDataString(roleId.Trim());

        (string noteJson, string noteError) = await GetAsync(
            NotePath(game), query, cookie, version, null, cancel);
        if (noteJson is null) return (null, noteError);

        MiHoYoSnapshot snapshot;
        string parseError;
        if (game == GameGenshin)
            snapshot = ParseGenshinNote(noteJson, out parseError);
        else
            snapshot = ParseGenericNote(noteJson, game, out parseError);

        if (snapshot is null) return (null, parseError);
        snapshot.Game = game;
        snapshot.Server = server.Trim();

        // 原神 index：拿昵称 / 等级 / 角色数（需要 DS2）。失败只写进 Detail，便笺数据照常展示。
        if (game == GameGenshin)
        {
            string indexQuery = query;
            (string indexJson, string indexError) = await GetAsync(
                "/game_record/app/genshin/api/index", indexQuery, cookie, version, Ds2(indexQuery), cancel);
            if (indexJson is not null)
                ApplyGenshinIndex(indexJson, snapshot);
            else if (!string.IsNullOrEmpty(indexError))
                snapshot.Detail = Append(snapshot.Detail, "账号概要读取失败：" + indexError);
        }
        return (snapshot, null);
    }

    static string NotePath(string game) => game switch
    {
        GameStarRail => "/game_record/app/hkrpg/api/note",
        GameZenless => "/event/game_record_zzz/api/zzz/note",
        _ => "/game_record/app/genshin/api/dailyNote"
    };

    /// <summary>原神便笺：字段见文档 §4.1（current_resin / max_resin / finished_task_num / resin_recovery_time）。</summary>
    internal static MiHoYoSnapshot ParseGenshinNote(string dataJson, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(dataJson ?? "");
            JsonElement data = doc.RootElement;
            if (data.ValueKind != JsonValueKind.Object) { error = "原神便笺不是对象"; return null; }

            var snapshot = new MiHoYoSnapshot { Game = GameGenshin };
            int resin = Int(data, "current_resin");
            int maxResin = Int(data, "max_resin");
            if (resin > 0 || maxResin > 0)
                snapshot.Rows.Add(new AccountRow { Key = "resin", Label = "原粹树脂", Current = resin, Total = maxResin });

            int commission = Int(data, "finished_task_num");
            if (commission > 0)
                snapshot.Rows.Add(Info("commission", "每日委托", commission.ToString(CultureInfo.InvariantCulture) + " 个已完成"));

            long recover = Long(data, "resin_recovery_time");
            if (recover > 0)
                snapshot.Rows.Add(Info("resin_full", "树脂回满", FormatAt(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + recover)));

            if (snapshot.Rows.Count == 0)
            {
                error = "原神便笺里没有可识别字段（Cookie / role_id / server 可能不匹配）";
                return null;
            }
            return snapshot;
        }
        catch (Exception ex)
        {
            error = "原神便笺解析失败: " + ex.Message;
            return null;
        }
    }

    /// <summary>
    /// 星铁 / 绝区零便笺：文档没有给出字段名，这里只按 current_X / max_X 结构配对，
    /// 不硬编码具体游戏字段；配对不到就报「字段未核实」而不是假装成功。
    /// </summary>
    internal static MiHoYoSnapshot ParseGenericNote(string dataJson, string game, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(dataJson ?? "");
            JsonElement data = doc.RootElement;
            if (data.ValueKind != JsonValueKind.Object) { error = GameLabelOf(game) + "便笺不是对象"; return null; }

            var snapshot = new MiHoYoSnapshot { Game = NormalizeGame(game) };
            foreach (JsonProperty property in data.EnumerateObject())
            {
                if (!property.Name.StartsWith("current_", StringComparison.Ordinal)) continue;
                string suffix = property.Name.Substring("current_".Length);
                if (suffix.Length == 0) continue;
                if (!data.TryGetProperty("max_" + suffix, out JsonElement maxNode)) continue;

                int current = Int(data, property.Name);
                int max = IntOf(maxNode);
                if (current <= 0 && max <= 0) continue;
                snapshot.Rows.Add(new AccountRow
                {
                    Key = suffix.ToLowerInvariant(),
                    Label = suffix,
                    Current = current,
                    Total = max
                });
            }

            if (snapshot.Rows.Count == 0)
            {
                error = GameLabelOf(game) + "便笺字段尚未核实（docs/research 未列出该游戏字段），也没有识别到 current_* / max_* 配对";
                return null;
            }
            snapshot.Detail = "字段名未核实：按 current_X / max_X 自动配对展示";
            return snapshot;
        }
        catch (Exception ex)
        {
            error = GameLabelOf(game) + "便笺解析失败: " + ex.Message;
            return null;
        }
    }

    /// <summary>原神 index：昵称 / 等级 / 角色数（字段来自文档对 index 能力的描述，缺失就保持默认）。</summary>
    internal static void ApplyGenshinIndex(string dataJson, MiHoYoSnapshot snapshot)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(dataJson ?? "");
            JsonElement data = doc.RootElement;
            if (data.ValueKind != JsonValueKind.Object) return;

            if (data.TryGetProperty("role", out JsonElement role) && role.ValueKind == JsonValueKind.Object)
            {
                snapshot.NickName = Text(role, "nickname");
                snapshot.Level = Int(role, "level");
            }
            if (snapshot.Level <= 0) snapshot.Level = Int(data, "level");
            if (snapshot.NickName.Length == 0) snapshot.NickName = Text(data, "nickname");

            if (data.TryGetProperty("stats", out JsonElement stats) && stats.ValueKind == JsonValueKind.Object)
                snapshot.AvatarCount = Int(stats, "avatar_number");
            if (snapshot.AvatarCount <= 0) snapshot.AvatarCount = Int(data, "avatar_number");

            if (snapshot.AvatarCount > 0)
                snapshot.Rows.Add(Info("avatars", "角色数", snapshot.AvatarCount.ToString(CultureInfo.InvariantCulture)));
        }
        catch (Exception ex)
        {
            snapshot.Detail = Append(snapshot.Detail, "账号概要解析失败：" + ex.Message);
        }
    }

    // ===== DS2（文档 §6.1）：GET 无 body，b 为空串；q 是 query 按 key 字典序重排 =====

    internal static string Ds2(string query)
    {
        long t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int r = Random.Shared.Next(100000, 200000);
        if (r == 100000) r += 542367;
        string q = CanonicalQuery(query);
        string ds = Md5($"salt={DsSalt}&t={t}&r={r}&b=&q={q}");
        return $"{t},{r},{ds}";
    }

    internal static string CanonicalQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return "";
        var pairs = new List<KeyValuePair<string, string>>();
        foreach (string part in query.Split('&'))
        {
            if (part.Length == 0) continue;
            int index = part.IndexOf('=');
            string key = index < 0 ? part : part.Substring(0, index);
            pairs.Add(new KeyValuePair<string, string>(key, part));
        }
        pairs.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        var builder = new StringBuilder();
        foreach (KeyValuePair<string, string> pair in pairs)
        {
            if (builder.Length > 0) builder.Append('&');
            builder.Append(pair.Value);
        }
        return builder.ToString();
    }

    static string Md5(string text) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(text ?? ""))).ToLowerInvariant();

    // ===== HTTP =====

    static async Task<(string DataJson, string Error)> GetAsync(
        string path, string query, string cookie, string appVersion, string ds, CancellationToken cancel)
    {
        try
        {
            string url = RecordHost + path + (string.IsNullOrEmpty(query) ? "" : "?" + query);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
            request.Headers.TryAddWithoutValidation("User-Agent", "okhttp/4.8.0");
            request.Headers.TryAddWithoutValidation("Referer", "https://app.mihoyo.com");
            request.Headers.TryAddWithoutValidation("X-Requested-With", "com.mihoyo.hyperion");
            request.Headers.TryAddWithoutValidation("x-rpc-app_version", appVersion);
            request.Headers.TryAddWithoutValidation("x-rpc-client_type", ClientType);
            if (!string.IsNullOrEmpty(ds)) request.Headers.TryAddWithoutValidation("DS", ds);

            using HttpResponseMessage response = await Http.SendAsync(request, cancel);
            string text = await response.Content.ReadAsStringAsync(cancel);
            if (!response.IsSuccessStatusCode)
                return (null, $"HTTP {(int)response.StatusCode}：{Shorten(text)}");

            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement root = doc.RootElement;
            int code = RetCode(root);
            if (code != 0)
                return (null, $"米游社错误 {code}：{FirstNonEmpty(Text(root, "message"), Text(root, "msg"), "未知错误")}");
            if (!root.TryGetProperty("data", out JsonElement data) || data.ValueKind == JsonValueKind.Null)
                return (null, "响应缺少 data（Cookie 可能已失效）");
            return (data.GetRawText(), null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (null, "请求米游社失败: " + ex.Message);
        }
    }

    /// <summary>米游社信封：新接口 retcode、老接口 code；有 data 但两者都没写时按成功处理。</summary>
    static int RetCode(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return -1;
        if (root.TryGetProperty("retcode", out JsonElement ret) && ret.ValueKind == JsonValueKind.Number
            && ret.TryGetInt32(out int retCode)) return retCode;
        if (root.TryGetProperty("code", out JsonElement code) && code.ValueKind == JsonValueKind.Number
            && code.TryGetInt32(out int plain)) return plain;
        return root.TryGetProperty("data", out _) ? 0 : -1;
    }

    // ===== 宽容读取 =====

    internal static int Int(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return 0;
        return IntOf(value);
    }

    static int IntOf(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)) return number;
        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return parsed;
        return 0;
    }

    static long Long(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)) return number;
        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)) return parsed;
        return 0;
    }

    static string Text(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out JsonElement value)
        && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? value.ToString()
            : "";

    static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value;
        return "";
    }

    static string GameLabelOf(string game) => NormalizeGame(game) switch
    {
        GameStarRail => "星铁",
        GameZenless => "绝区零",
        _ => "原神"
    };

    static AccountRow Info(string key, string label, string text) =>
        new() { Key = key, Label = label, Text = text, Meter = false };

    static string Append(string detail, string extra) =>
        string.IsNullOrEmpty(detail) ? extra : detail + " · " + extra;

    static string FormatAt(long unixSeconds)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds)
                .LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        }
        catch (ArgumentException)
        {
            return "";
        }
    }

    static string Shorten(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= 160 ? text : text.Substring(0, 160) + "…";

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("okhttp/4.8.0");
        return client;
    }
}
