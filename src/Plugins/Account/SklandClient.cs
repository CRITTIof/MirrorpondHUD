using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>一条森空岛绑定（一个游戏下的一个角色）。只有展示用字段，不含任何凭据。</summary>
public sealed class SklandBinding
{
    /// <summary>游戏标识：arknights / endfield。</summary>
    public string AppCode = "";
    public string GameName = "";
    /// <summary>方舟角色 UID（uid）；终末地为空。</summary>
    public string Uid = "";
    public string NickName = "";
    /// <summary>终末地角色 roleId / serverId；方舟为空。</summary>
    public string RoleId = "";
    public string ServerId = "";
    public int Level;
    public bool IsDefault;
}

/// <summary>
/// binding 接口的解析结果：按 appCode 分组，绝不靠"响应里第一个 uid"猜。
/// 真实响应里方舟条目有 uid，终末地条目的角色在 defaultRole / roles[] 里，
/// 混在一起找字段会先命中方舟（历史坑）。
/// </summary>
public sealed class SklandBindings
{
    public List<SklandBinding> All = new();
    public SklandBinding Arknights;
    public SklandBinding Endfield;
}

/// <summary>森空岛响应的宽容读取：数字偶尔是字符串，字段缺失给默认值而不是抛。</summary>
internal static class SklandJson
{
    public static string FirstNonEmpty(params string[] values) => ProviderJson.FirstNonEmpty(values);

    public static string String(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    /// <summary>同一字段既可能是字符串也可能是数字（roleId / serverId / uid）。</summary>
    public static string StringOrNumber(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.ToString(),
            _ => ""
        };
    }

    public static int Int(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out int number)
            ? number
            : 0;

    public static long Long(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out long number)
            ? number
            : 0;

    /// <summary>同 <see cref="Long"/>，但数字字符串也接受（终末地 curStamina / maxStamina 就是字符串）。</summary>
    public static long LongLoose(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return 0;
        if (value.ValueKind == JsonValueKind.Number)
            return value.TryGetInt64(out long number) ? number : 0;
        if (value.ValueKind != JsonValueKind.String) return 0;
        return long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : 0;
    }

    /// <summary>取 int，数字 / 数字字符串都接受；缺失或非法给 0（卡片显示 0，不抛）。</summary>
    public static int IntLoose(JsonElement obj, string name)
    {
        long value = LongLoose(obj, name);
        if (value > int.MaxValue) return int.MaxValue;
        if (value < int.MinValue) return int.MinValue;
        return (int)value;
    }

    public static bool Bool(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out JsonElement value)
        && (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        && value.GetBoolean();

    public static int Code(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("code", out JsonElement code)
        && code.ValueKind == JsonValueKind.Number
        && code.TryGetInt32(out int number)
            ? number
            : -1;

    public static string Message(JsonElement root, string fallback)
    {
        if (root.ValueKind != JsonValueKind.Object) return fallback;
        string message = String(root, "message");
        if (message.Length > 0) return message;
        message = String(root, "msg");
        return message.Length > 0 ? message : fallback;
    }
}

/// <summary>
/// 森空岛只读客户端：cred + salt 换取 binding / player/info / teenager / endfield card/detail。
/// 只实现 GET；不封装签到、战斗、抽卡等任何写操作或非公开协议。
/// </summary>
public sealed class SklandClient : IDisposable
{
    const string Base = "https://zonai.skland.com";
    const string ArknightsAppCode = "arknights";
    const string EndfieldAppCode = "endfield";

    readonly HttpClient _http;
    readonly string _cred;
    string _salt;

    public SklandClient(string cred, string salt)
    {
        _cred = (cred ?? "").Trim();
        _salt = (salt ?? "").Trim();
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Skland/1.0.0 (com.hypergryph.skland; build:100000; Android 33; ) Okhttp/4.11.0");
    }

    public bool Configured => _cred.Length > 0 && _salt.Length > 0;

    /// <summary>当前签名 salt；401/10000 自动刷新后会变化，调用方据此写回本地设置。</summary>
    public string CurrentSalt => _salt;

    /// <summary>读取绑定列表并按 appCode 分组；失败返回 null + 原因。</summary>
    public async Task<(SklandBindings Bindings, string Error)> GetBindingsAsync(CancellationToken token)
    {
        if (!Configured) return (null, "未填写 cred / salt");
        (JsonDocument doc, string error) = await SendAsync("/api/v1/game/player/binding", "", token);
        if (doc is null) return (null, error);

        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (SklandJson.Code(root) != 0) return (null, SklandJson.Message(root, "森空岛返回业务错误"));
            try
            {
                SklandBindings bindings = ParseBindings(root, out string parseError);
                return bindings is null ? (null, parseError) : (bindings, null);
            }
            catch (Exception ex)
            {
                return (null, "解析绑定列表失败: " + ex.Message);
            }
        }
    }

    /// <summary>从绑定列表里找方舟角色 UID；失败返回 null + 原因。</summary>
    public async Task<(string Uid, string Nick, string Error)> FindArknightsUidAsync(CancellationToken token)
    {
        (SklandBindings bindings, string error) = await GetBindingsAsync(token);
        if (bindings is null) return (null, null, error);

        SklandBinding role = bindings.Arknights;
        return role is null || role.Uid.Length == 0
            ? (null, null, "绑定列表中没有方舟角色")
            : (role.Uid, role.NickName, null);
    }

    /// <summary>读取方舟 player/info；返回原始 JSON 文本与错误。</summary>
    public async Task<(string Json, string Error)> GetArknightsInfoAsync(string uid, CancellationToken token)
    {
        if (!Configured) return (null, "未填写 cred / salt");
        if (string.IsNullOrWhiteSpace(uid)) return (null, "未填写 UID");
        string query = "?uid=" + Uri.EscapeDataString(uid.Trim());
        (JsonDocument doc, string error) = await SendAsync("/api/v1/game/player/info", query, token);
        if (doc is null) return (null, error);

        using (doc)
        {
            JsonElement root = doc.RootElement;
            int code = SklandJson.Code(root);
            if (code != 0) return (null, SklandJson.Message(root, $"森空岛业务错误 {code}"));
            return (root.GetRawText(), null);
        }
    }

    /// <summary>
    /// 取 data.teenager.userId：终末地 card/detail 的 userId 只能是它，
    /// 用方舟角色 uid 会稳定 403 / code 10001。
    /// </summary>
    public async Task<(string UserId, string Error)> GetTeenagerUserIdAsync(CancellationToken token)
    {
        if (!Configured) return (null, "未填写 cred / salt");
        (JsonDocument doc, string error) = await SendAsync("/api/v1/user/teenager", "", token);
        if (doc is null) return (null, error);

        using (doc)
        {
            JsonElement root = doc.RootElement;
            int code = SklandJson.Code(root);
            if (code != 0) return (null, SklandJson.Message(root, $"森空岛业务错误 {code}"));
            if (!root.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
                return (null, "teenager 响应缺少 data");

            if (data.TryGetProperty("teenager", out JsonElement teenager) && teenager.ValueKind == JsonValueKind.Object)
            {
                string userId = SklandJson.StringOrNumber(teenager, "userId");
                if (userId.Length > 0) return (userId, null);
            }

            string fallback = SklandJson.StringOrNumber(data, "userId");
            return fallback.Length > 0 ? (fallback, null) : (null, "teenager 响应缺少 data.teenager.userId");
        }
    }

    /// <summary>
    /// 读取终末地 card/detail。query 会原样参与 V2 签名（body = 去掉前导 ? 的 query），
    /// 同时必须带 <c>sk-game-role: 3_{roleId}_{serverId}</c>。
    /// </summary>
    public async Task<(string Json, string Error)> GetEndfieldCardAsync(
        string roleId, string serverId, string userId, CancellationToken token)
    {
        if (!Configured) return (null, "未填写 cred / salt");

        roleId = (roleId ?? "").Trim();
        serverId = (serverId ?? "").Trim();
        userId = (userId ?? "").Trim();
        if (roleId.Length == 0 || serverId.Length == 0) return (null, "终末地角色信息不完整（缺少 roleId / serverId）");
        if (userId.Length == 0) return (null, "终末地缺少 teenager userId");

        string query = "?roleId=" + Uri.EscapeDataString(roleId)
                       + "&serverId=" + Uri.EscapeDataString(serverId)
                       + "&userId=" + Uri.EscapeDataString(userId);
        string gameRole = "3_" + roleId + "_" + serverId;
        (JsonDocument doc, string error) = await SendAsync(
            "/api/v1/game/endfield/card/detail", query, token, gameRole);
        if (doc is null) return (null, error);

        using (doc)
        {
            JsonElement root = doc.RootElement;
            int code = SklandJson.Code(root);
            if (code != 0) return (null, SklandJson.Message(root, $"森空岛业务错误 {code}"));
            return (root.GetRawText(), null);
        }
    }

    /// <summary>
    /// 绑定列表解析。真实响应是 <c>data.list[]</c>（按游戏分组的数组），每组有自己的
    /// appCode / gameName / defaultUid 与 <c>bindingList[]</c>；组顺序不固定（终末地可能在前），
    /// 所以必须按 appCode 分组，绝不能"找响应里第一个 uid"。
    /// 方舟角色在 binding 层（uid / nickName）；终末地角色在 binding.defaultRole 或 binding.roles[]。
    /// 返回 null 表示没有任何可用角色，原因写进 error。
    /// </summary>
    internal static SklandBindings ParseBindings(JsonElement root, out string error)
    {
        error = null;

        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("data", out JsonElement data)
            || data.ValueKind != JsonValueKind.Object)
        {
            error = "绑定响应缺少 data";
            return null;
        }
        if (!data.TryGetProperty("list", out JsonElement groups) || groups.ValueKind != JsonValueKind.Array)
        {
            error = "绑定响应缺少 data.list";
            return null;
        }

        var bindings = new SklandBindings();
        var seenRoles = new HashSet<string>(StringComparer.Ordinal);

        foreach (JsonElement group in groups.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object) continue;
            string appCode = SklandJson.String(group, "appCode").Trim();
            if (appCode.Length == 0) continue;

            string gameName = SklandJson.String(group, "gameName");
            string defaultUid = SklandJson.StringOrNumber(group, "defaultUid");

            if (!group.TryGetProperty("bindingList", out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array)
                continue;

            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;

                string uid = SklandJson.StringOrNumber(entry, "uid");
                string nickName = SklandJson.FirstNonEmpty(
                    SklandJson.String(entry, "nickName"), SklandJson.String(entry, "nickname"));
                bool defaultEntry = SklandJson.Bool(entry, "isDefault")
                                    || (defaultUid.Length > 0
                                        && string.Equals(uid, defaultUid, StringComparison.Ordinal));

                if (string.Equals(appCode, ArknightsAppCode, StringComparison.OrdinalIgnoreCase))
                {
                    if (uid.Length == 0) continue;
                    var arknights = new SklandBinding
                    {
                        AppCode = ArknightsAppCode,
                        GameName = gameName,
                        Uid = uid,
                        NickName = nickName,
                        IsDefault = defaultEntry
                    };
                    bindings.All.Add(arknights);
                    if (bindings.Arknights is null || arknights.IsDefault) bindings.Arknights = arknights;
                    continue;
                }

                bool firstRole = true;
                foreach (JsonElement role in RoleCandidates(entry))
                {
                    var binding = new SklandBinding
                    {
                        AppCode = appCode,
                        GameName = gameName,
                        NickName = SklandJson.FirstNonEmpty(
                            SklandJson.String(role, "nickname"), SklandJson.String(role, "nickName")),
                        RoleId = SklandJson.StringOrNumber(role, "roleId"),
                        ServerId = SklandJson.StringOrNumber(role, "serverId"),
                        Level = SklandJson.Int(role, "level"),
                        // defaultRole 永远排在 roles[] 前；它就是这个 binding 的默认角色。
                        IsDefault = SklandJson.Bool(role, "isDefault") || (defaultEntry && firstRole)
                    };
                    firstRole = false;
                    if (binding.RoleId.Length == 0) continue;
                    if (!seenRoles.Add(binding.AppCode + "|" + binding.RoleId + "|" + binding.ServerId)) continue;

                    bindings.All.Add(binding);
                    if (string.Equals(appCode, EndfieldAppCode, StringComparison.OrdinalIgnoreCase)
                        && (bindings.Endfield is null || binding.IsDefault))
                        bindings.Endfield = binding;
                }
            }
        }

        if (bindings.Arknights is null && bindings.Endfield is null)
        {
            error = "绑定列表中没有可用的方舟或终末地角色";
            return null;
        }
        return bindings;
    }

    /// <summary>一个 binding 条目里的角色：先 defaultRole，再 roles[]（同一角色按 roleId+serverId 去重）。</summary>
    static IEnumerable<JsonElement> RoleCandidates(JsonElement entry)
    {
        if (entry.TryGetProperty("defaultRole", out JsonElement defaultRole)
            && defaultRole.ValueKind == JsonValueKind.Object)
            yield return defaultRole;

        if (!entry.TryGetProperty("roles", out JsonElement roles) || roles.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (JsonElement role in roles.EnumerateArray())
            if (role.ValueKind == JsonValueKind.Object)
                yield return role;
    }

    Task<(JsonDocument Doc, string Error)> SendAsync(string path, string query, CancellationToken token) =>
        SendAsync(path, query, token, null, true);

    Task<(JsonDocument Doc, string Error)> SendAsync(
        string path, string query, CancellationToken token, string gameRole) =>
        SendAsync(path, query, token, gameRole, true);

    async Task<(JsonDocument Doc, string Error)> SendAsync(
        string path, string query, CancellationToken token, string gameRole, bool allowRefresh)
    {
        string error;
        try
        {
            string timestamp = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1).ToString(CultureInfo.InvariantCulture);
            // player/info 与 endfield card/detail 都走 V2 签名；GET 带参时签名 body 是**去掉前导 ? 的 query**，
            // binding / teenager 无参则为空串。仍按 V1 签会稳定得到 HTTP 401 / code 10000。
            string body = query is not null && query.StartsWith("?", StringComparison.Ordinal)
                ? query.Substring(1)
                : (query ?? "");
            string headerJson = "{\"platform\":\"3\",\"timestamp\":\"" + timestamp
                + "\",\"dId\":\"\",\"vName\":\"1.0.0\"}";
            string message = path + body + timestamp + headerJson;
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_salt));
            string hex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(message))).ToLowerInvariant();
            string sign = Md5(hex);

            using var request = new HttpRequestMessage(HttpMethod.Get, Base + path + query);
            request.Headers.TryAddWithoutValidation("cred", _cred);
            request.Headers.TryAddWithoutValidation("sign", sign);
            request.Headers.TryAddWithoutValidation("platform", "3");
            request.Headers.TryAddWithoutValidation("timestamp", timestamp);
            request.Headers.TryAddWithoutValidation("dId", "");
            request.Headers.TryAddWithoutValidation("vName", "1.0.0");
            if (!string.IsNullOrEmpty(gameRole))
                request.Headers.TryAddWithoutValidation("sk-game-role", gameRole);

            using HttpResponseMessage response = await _http.SendAsync(request, token);
            string text = await response.Content.ReadAsStringAsync(token);

            if (!response.IsSuccessStatusCode)
            {
                // cred 字符串比 salt 活得久：salt 过期时所有业务接口一起 401/10000。
                // 官方 /api/v1/auth/refresh 只用 cred 头即可换新 salt，重试一次而不是逼用户重扫码。
                if (response.StatusCode == HttpStatusCode.Unauthorized
                    && allowRefresh && await TryRefreshSaltAsync(token))
                {
                    return await SendAsync(path, query, token, gameRole, false);
                }
                // A5-04：错误文本只留 HTTP 状态码 + 业务 msg。响应体可能是网关错误页，
                // 那里会原样回显请求头里的 cred 与会话内容；一旦拼进状态行，就会随卡片日志
                // 落进 mirrorpond.log —— 凭据只应存在于本机设置，不能再被日志复制一份。
                return (null, HttpFailureText(response.StatusCode, text));
            }

            JsonDocument doc = JsonDocument.Parse(text);
            if (allowRefresh && SklandJson.Code(doc.RootElement) == 10000
                && await TryRefreshSaltAsync(token))
            {
                doc.Dispose();
                return await SendAsync(path, query, token, gameRole, false);
            }
            return (doc, null);
        }
        catch (OperationCanceledException)
        {
            // 隐藏 / 重建卡片时会取消刷新：交给上层按"正常收尾"处理，不能伪装成网络失败。
            throw;
        }
        catch (Exception ex)
        {
            error = "请求森空岛失败: " + ex.Message;
            return (null, error);
        }
    }

    /// <summary>
    /// 用长期 cred 换新 salt。失败不抛出：调用方会拿到原始 401 / 10000，
    /// 卡片状态行仍显示真实原因；这里只 Debug 留痕，避免每 5 分钟刷 Warn。
    /// </summary>
    async Task<bool> TryRefreshSaltAsync(CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Base + "/api/v1/auth/refresh");
            // 刷新端点只认 cred，不参与 sign 校验（也不带 sign / platform / timestamp）。
            request.Headers.TryAddWithoutValidation("cred", _cred);
            using HttpResponseMessage response = await _http.SendAsync(request, token);
            string text = await response.Content.ReadAsStringAsync(token);
            if (!response.IsSuccessStatusCode)
            {
                Log.Debug($"森空岛 salt 刷新失败: HTTP {(int)response.StatusCode}");
                return false;
            }

            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement root = doc.RootElement;
            int code = SklandJson.Code(root);
            if (code != 0)
            {
                Log.Debug($"森空岛 salt 刷新失败: {SklandJson.Message(root, "业务错误")}");
                return false;
            }
            if (!root.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
            {
                Log.Debug("森空岛 salt 刷新失败: 响应缺少 data");
                return false;
            }

            string fresh = SklandJson.String(data, "token");
            if (fresh.Length == 0)
            {
                Log.Debug("森空岛 salt 刷新失败: 响应缺少 data.token");
                return false;
            }

            _salt = fresh;
            Log.Info("森空岛 cred 已刷新，后续请求使用新 salt");
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Debug($"森空岛 salt 刷新失败: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 失败文案的唯一出口（A5-04）：只留状态码 + 业务 msg，响应体一概不取。
    /// 与 SklandLogin.FailureMessageOf 同一口径：两边都不把正文带进状态行或持久日志。
    /// </summary>
    static string HttpFailureText(HttpStatusCode status, string body)
    {
        string message = BusinessMessageOf(body);
        return message.Length > 0
            ? $"HTTP {(int)status}：{ProviderJson.Shorten(message)}"
            : $"HTTP {(int)status}：接口返回错误页（非 JSON），响应体已忽略";
    }

    /// <summary>只从错误响应里取 msg / message（含 data 内层），其它字段一律不读（A5-04）。</summary>
    static string BusinessMessageOf(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            JsonElement root = document.RootElement;
            string message = SklandJson.Message(root, "");
            if (message.Length > 0) return message;
            return root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("data", out JsonElement data)
                   && data.ValueKind == JsonValueKind.Object
                ? SklandJson.Message(data, "")
                : "";
        }
        catch (JsonException)
        {
            // allow-silent-catch: 非 JSON 错误页（网关 HTML）可能原样回显请求里的 cred / salt，
            // 响应体绝不能进日志；可见结论由 HttpFailureText 的固定文案承担，所以这里只返回空串。
            return "";
        }
    }

    static string Md5(string text)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes(text ?? ""));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    static string Shorten(string text) => ProviderJson.Shorten(text);

    public void Dispose() => _http.Dispose();
}
