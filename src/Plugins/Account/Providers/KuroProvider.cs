using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MirrorpondHUD.Cards;

/// <summary>鸣潮（库街区）只读快照：akuBox/baseData 的账号级聚合 + 角色列表里的名字。</summary>
internal sealed class KuroSnapshot
{
    public string RoleName = "";
    public int Level;
    public int WorldLevel;
    public int ActiveDays;
    public int RoleNum;
    public int AchievementCount;
    public List<AccountRow> Rows = new();
    public string Detail = "";

    public string DisplayName => string.IsNullOrWhiteSpace(RoleName) ? "鸣潮角色" : RoleName;

    public string Meta
    {
        get
        {
            string meta = $"Lv.{Level}";
            if (WorldLevel > 0) meta += $" · 索拉 {WorldLevel}";
            return meta;
        }
    }
}

/// <summary>库洛账号下的一个鸣潮角色（findRoleList 只读结果）。</summary>
internal sealed class KuroRole
{
    public string RoleId = "";
    public string RoleName = "";
    public string ServerId = "";
    public string ServerName = "";
    public int Level;
}

/// <summary>
/// 鸣潮只读客户端（库街区）。按 docs/research/kuro-account-data-research.md：
///  · POST /aki/roleBox/akiBox/baseData（token + source + devCode，body gameId=3 / roleId / serverId）；
///  · data 可能是「字符串包裹的 JSON」，需二次解析；业务码成功是 200 而不是 0；
///  · serverId 传错不报错、返回全 null —— 所以「空数据」必须判失败，不能当 0 展示。
/// 不实现任何签到 / 写接口。
/// </summary>
internal static class KuroProvider
{
    const string Base = "https://api.kurobbs.com";
    const string BaseDataPath = "/aki/roleBox/akiBox/baseData";
    const string RoleListPath = "/gamer/role/list";

    static readonly HttpClient Http = CreateClient();

    public static async Task<(KuroSnapshot Snapshot, string Error)> FetchAsync(
        string token, string roleId, string serverId, string devCode, CancellationToken cancel)
    {
        if (string.IsNullOrWhiteSpace(token)) return (null, "未填写库街区 token");
        if (string.IsNullOrWhiteSpace(roleId) || string.IsNullOrWhiteSpace(serverId))
            return (null, "未填写鸣潮角色 roleId / serverId");

        string effectiveDevCode = string.IsNullOrWhiteSpace(devCode) ? Guid.NewGuid().ToString("N") : devCode.Trim();

        (string baseJson, string baseError) = await PostAsync(
            BaseDataPath,
            "{\"gameId\":3,\"roleId\":\"" + JsonEscape(roleId.Trim()) + "\",\"serverId\":\"" + JsonEscape(serverId.Trim()) + "\"}",
            token, effectiveDevCode, cancel);
        if (baseJson is null) return (null, baseError);

        KuroSnapshot snapshot = ParseBaseData(baseJson, out string parseError);
        if (snapshot is null) return (null, parseError);

        // 角色名是可选增强：拿不到只写进 Detail，不影响主数据。
        (string listJson, string listError) = await PostAsync(
            RoleListPath, "{\"gameId\":3}", token, effectiveDevCode, cancel);
        if (listJson is not null)
            ApplyRoleName(listJson, roleId.Trim(), serverId.Trim(), snapshot);
        else if (!string.IsNullOrEmpty(listError))
            snapshot.Detail = Append(snapshot.Detail, "角色名读取失败：" + listError);

        return (snapshot, null);
    }

    /// <summary>解析 baseData 的 data（已去掉外层 code/message）。</summary>
    internal static KuroSnapshot ParseBaseData(string json, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json ?? "");
            JsonElement data = doc.RootElement;
            if (data.ValueKind != JsonValueKind.Object) { error = "鸣潮 baseData 不是对象"; return null; }

            var snapshot = new KuroSnapshot
            {
                Level = Int(data, "level"),
                WorldLevel = Int(data, "worldLevel"),
                ActiveDays = Int(data, "activeDays"),
                RoleNum = Int(data, "roleNum"),
                AchievementCount = Int(data, "achievementCount")
            };

            // 结晶波片：energy / maxEnergy；上限缺失时条只显示当前值。
            AddMeter(snapshot, "energy", "结晶波片", Int(data, "energy"), Int(data, "maxEnergy"));
            // 结晶单质：storeEnergy / storeEnergyLimit（上限 480）。
            AddMeter(snapshot, "store", "结晶单质", Int(data, "storeEnergy"), Int(data, "storeEnergyLimit"));
            // 周本：周本收取次数 / 上限（文档写成 weeklyInstCount / Limit，上限名兼容两种写法）。
            int weeklyLimit = data.TryGetProperty("weeklyInstLimit", out _) ? Int(data, "weeklyInstLimit") : Int(data, "Limit");
            AddMeter(snapshot, "weekly", "周本收取", Int(data, "weeklyInstCount"), weeklyLimit);
            // 成就 / 活跃天数 / 角色数属于次要信息，不占进度条。
            if (snapshot.ActiveDays > 0)
                snapshot.Rows.Add(Info("active", "活跃天数", snapshot.ActiveDays.ToString(CultureInfo.InvariantCulture) + " 天"));
            if (snapshot.RoleNum > 0)
                snapshot.Rows.Add(Info("roles", "角色数", snapshot.RoleNum.ToString(CultureInfo.InvariantCulture)));
            if (snapshot.AchievementCount > 0)
                snapshot.Rows.Add(Info("achievement", "成就数", snapshot.AchievementCount.ToString(CultureInfo.InvariantCulture)));

            if (snapshot.Rows.Count == 0)
            {
                error = "鸣潮 baseData 没有可识别字段（serverId / roleId 可能不匹配）";
                return null;
            }
            return snapshot;
        }
        catch (Exception ex)
        {
            error = "鸣潮 baseData 解析失败: " + ex.Message;
            return null;
        }
    }

    /// <summary>在角色列表里按 roleId + serverId 找角色名；找不到就保持空白（不报错）。</summary>
    internal static void ApplyRoleName(string json, string roleId, string serverId, KuroSnapshot snapshot)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json ?? "");
            foreach (JsonElement role in ObjectsWith(doc.RootElement, "roleId", "serverId"))
            {
                if (!string.Equals(Text(role, "roleId"), roleId, StringComparison.Ordinal)) continue;
                if (!string.Equals(Text(role, "serverId"), serverId, StringComparison.Ordinal)) continue;
                snapshot.RoleName = FirstNonEmpty(Text(role, "roleName"), Text(role, "nickName"));
                return;
            }
        }
        catch (Exception ex)
        {
            snapshot.Detail = Append(snapshot.Detail, "角色列表解析失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 库街区角色列表（只读）：POST /user/role/findRoleList，body {"gameId":3}。
    /// 只用于导入时让用户选角色，不触发任何游戏数据请求。
    /// </summary>
    internal static async Task<(List<KuroRole> Roles, string Error)> FindRolesAsync(
        string token, string devCode, CancellationToken cancel)
    {
        if (string.IsNullOrWhiteSpace(token)) return (null, "未填写库街区 token");
        string effectiveDevCode = string.IsNullOrWhiteSpace(devCode) ? Guid.NewGuid().ToString("N") : devCode.Trim();
        (string json, string error) = await PostAsync(
            "/user/role/findRoleList", "{\"gameId\":3}", token, effectiveDevCode, cancel);
        if (json is null) return (null, error);

        List<KuroRole> roles = ParseRoleList(json, out string parseError);
        return roles is null ? (null, parseError) : (roles, null);
    }

    /// <summary>
    /// 解析角色列表 data：容器字段在不同版本里叫 roleList / list / roles，
    /// 统一按「字段名优先 + 结构兜底」找。空数组是合法结果（账号没有绑定鸣潮角色），不是错误。
    /// </summary>
    internal static List<KuroRole> ParseRoleList(string json, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json ?? "");
            List<KuroRole> roles = ReadRoles(doc.RootElement, out bool found);
            if (found) return roles;

            // 兜底：任何「第一个元素含 roleId + serverId」的数组。
            foreach (JsonElement array in ArraysWithRoleObjects(doc.RootElement))
            {
                roles = new List<KuroRole>();
                AppendRoles(array, roles);
                return roles;
            }
            error = "响应里没有角色列表（roleList）";
            return null;
        }
        catch (Exception ex)
        {
            error = "解析库洛角色列表失败: " + ex.Message;
            return null;
        }
    }

    static List<KuroRole> ReadRoles(JsonElement node, out bool found)
    {
        found = false;
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in node.EnumerateObject())
            {
                if (property.Name is "roleList" or "list" or "roles"
                    && property.Value.ValueKind == JsonValueKind.Array)
                {
                    var roles = new List<KuroRole>();
                    AppendRoles(property.Value, roles);
                    found = true;
                    return roles;
                }
            }
            foreach (JsonProperty property in node.EnumerateObject())
            {
                List<KuroRole> nested = ReadRoles(property.Value, out bool nestedFound);
                if (nestedFound) { found = true; return nested; }
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in node.EnumerateArray())
            {
                List<KuroRole> nested = ReadRoles(item, out bool nestedFound);
                if (nestedFound) { found = true; return nested; }
            }
        }
        return new List<KuroRole>();
    }

    static void AppendRoles(JsonElement array, List<KuroRole> roles)
    {
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var role = new KuroRole
            {
                RoleId = Text(item, "roleId"),
                RoleName = Text(item, "roleName"),
                ServerId = Text(item, "serverId"),
                ServerName = Text(item, "serverName"),
                Level = Int(item, "gameLevel")
            };
            if (role.Level <= 0) role.Level = Int(item, "level");
            if (role.RoleId.Length == 0) continue;
            roles.Add(role);
        }
    }

    static IEnumerable<JsonElement> ArraysWithRoleObjects(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in node.EnumerateObject())
                foreach (JsonElement found in ArraysWithRoleObjects(property.Value))
                    yield return found;
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            bool hasRole = node.GetArrayLength() > 0;
            if (hasRole)
            {
                JsonElement first = node[0];
                hasRole = first.ValueKind == JsonValueKind.Object
                          && first.TryGetProperty("roleId", out _)
                          && first.TryGetProperty("serverId", out _);
            }
            if (hasRole) yield return node;
            foreach (JsonElement item in node.EnumerateArray())
                foreach (JsonElement found in ArraysWithRoleObjects(item))
                    yield return found;
        }
    }

    static async Task<(string DataJson, string Error)> PostAsync(
        string path, string body, string token, string devCode, CancellationToken cancel)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Base + path)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            // 文档：库街区没有签名，只要 source + token + devCode；其余头是「像真机」的填充项。
            request.Headers.TryAddWithoutValidation("source", "android");
            request.Headers.TryAddWithoutValidation("token", token);
            request.Headers.TryAddWithoutValidation("devCode", devCode);
            request.Headers.TryAddWithoutValidation("version", "1.0.0");
            request.Headers.TryAddWithoutValidation("lang", "zh-Hans");
            request.Headers.TryAddWithoutValidation("User-Agent", "okhttp/3.12.0");

            using HttpResponseMessage response = await Http.SendAsync(request, cancel);
            string text = await response.Content.ReadAsStringAsync(cancel);
            if (!response.IsSuccessStatusCode)
                return (null, $"HTTP {(int)response.StatusCode}：{Shorten(text)}");

            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement root = doc.RootElement;
            int code = Int(root, "code", -1);
            // 库街区成功码是 200；少数接口返回 0，两者都接受。
            if (code != 200 && code != 0)
                return (null, $"库街区业务错误 {code}：{FirstNonEmpty(Text(root, "msg"), Text(root, "message"), "未知错误")}");

            if (!root.TryGetProperty("data", out JsonElement data)) return (null, "响应缺少 data");
            if (data.ValueKind == JsonValueKind.Null) return (null, "接口返回空数据（serverId / roleId 可能不匹配）");
            return (data.ValueKind == JsonValueKind.String ? (data.GetString() ?? "") : data.GetRawText(), null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (null, "请求库街区失败: " + ex.Message);
        }
    }

    static void AddMeter(KuroSnapshot snapshot, string key, string label, int current, int total)
    {
        if (total <= 0 && current <= 0) return;
        snapshot.Rows.Add(new AccountRow { Key = key, Label = label, Current = current, Total = total });
    }

    static AccountRow Info(string key, string label, string text) =>
        new() { Key = key, Label = label, Text = text, Meter = false };

    // ===== 宽容读取（字段缺失给 0，字符串数字也接受） =====

    internal static int Int(JsonElement obj, string name, int fallback = 0)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value)) return fallback;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)) return number;
        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return parsed;
        return fallback;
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

    /// <summary>深度遍历找「同时含 roleId 与 serverId 的对象」——角色列表的容器形态在不同版本里变过。</summary>
    static IEnumerable<JsonElement> ObjectsWith(JsonElement node, string first, string second)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if (node.TryGetProperty(first, out _) && node.TryGetProperty(second, out _))
                yield return node;
            foreach (JsonProperty property in node.EnumerateObject())
                foreach (JsonElement found in ObjectsWith(property.Value, first, second))
                    yield return found;
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in node.EnumerateArray())
                foreach (JsonElement found in ObjectsWith(item, first, second))
                    yield return found;
        }
    }

    static string Append(string detail, string extra) =>
        string.IsNullOrEmpty(detail) ? extra : detail + " · " + extra;

    static string JsonEscape(string value) => (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    static string Shorten(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= 160 ? text : text.Substring(0, 160) + "…";

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("okhttp/3.12.0");
        return client;
    }
}
