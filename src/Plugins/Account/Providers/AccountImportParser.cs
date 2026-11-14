using System;
using System.Collections.Generic;
using System.Text;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>一次凭据导入的解析结果：只装识别出的字段，不覆盖未识别的已有值。</summary>
internal sealed class AccountImportResult
{
    public string MiCookie = "";
    public List<string> MiCookieKeys = new();
    public string KuroToken = "";
    public string KuroDevCode = "";
    public string SklandCred = "";
    public string SklandSalt = "";
    /// <summary>给人看的中文摘要标签（不含凭据内容）。</summary>
    public List<string> Recognized = new();
    public string Error = "";
}

/// <summary>导入写入结果：只记录字段名与失败字段名，不含凭据内容。</summary>
internal sealed class AccountImportApplied
{
    public List<string> Fields = new();
    public List<string> Failed = new();
}

/// <summary>
/// 凭据导入解析器（纯函数，可在离线自检里单测）。支持 Windows 下常见复制形态：
///  · cURL：`^` 续行、反斜杠续行、`$'...'` 引号、`-H "Cookie: ..."` / `-H "token: ..."`；
///  · `Cookie:` 请求头；
///  · 裸 Cookie 串（`ltoken_v2=...; ltuid_v2=...`）；
///  · JSON 片段（cred / salt / token / devCode / cookie）；
///  · `token:` / `Authorization: Bearer ...` 头。
/// 认不出来就返回明确错误，绝不猜、不覆盖已有凭据；错误信息里不出现凭据内容。
/// </summary>
internal static class AccountImportParser
{
    static readonly string[] CookieKeys =
    {
        "ltoken_v2", "ltoken", "cookie_token", "cookie_token_v2", "ltuid_v2", "ltuid",
        "account_id", "account_id_v2", "login_ticket"
    };

    public static AccountImportResult Parse(string raw)
    {
        var result = new AccountImportResult();
        string text = Normalize(raw);
        if (text.Length == 0)
        {
            result.Error = "剪贴板内容为空";
            return result;
        }

        _ = TryJsonObject(text, out Dictionary<string, object> json);

        // ── Cookie：请求头 / JSON cookie 字段 / 裸串 ──
        string headerCookie = ExtractHeader(text, "cookie");
        string jsonCookie = json is null ? "" : FindString(json, "cookie");
        string cookieCandidate = FirstNonEmpty(headerCookie, jsonCookie);
        if (cookieCandidate.Length == 0 && LooksLikeBareCookie(text)) cookieCandidate = text;
        cookieCandidate = TrimCookie(cookieCandidate);
        if (cookieCandidate.Length > 0)
        {
            List<string> keys = CookieKeyNames(cookieCandidate);
            if (keys.Count > 0)
            {
                result.MiCookie = cookieCandidate;
                result.MiCookieKeys = keys;
            }
        }

        // ── JSON / query / 头里的非 Cookie 字段 ──
        if (json is not null)
        {
            result.SklandCred = FindString(json, "cred");
            result.SklandSalt = FindString(json, "salt");
            result.KuroToken = FirstNonEmpty(
                FindString(json, "token"), FindString(json, "access_token"), FindString(json, "kuroToken"));
            result.KuroDevCode = FirstNonEmpty(FindString(json, "devCode"), FindString(json, "deviceCode"));
        }
        if (result.KuroToken.Length == 0)
        {
            result.KuroToken = FirstNonEmpty(
                ExtractHeader(text, "token"),
                ExtractBearer(text),
                ExtractQueryValue(text, "token"));
        }
        if (result.KuroDevCode.Length == 0)
        {
            result.KuroDevCode = FirstNonEmpty(
                ExtractHeader(text, "devCode"),
                ExtractQueryValue(text, "devCode"),
                ExtractQueryValue(text, "device_code"));
        }
        if (result.SklandCred.Length == 0)
            result.SklandCred = FirstNonEmpty(ExtractQueryValue(text, "cred"), ExtractHeader(text, "cred"));
        if (result.SklandSalt.Length == 0)
            result.SklandSalt = FirstNonEmpty(ExtractQueryValue(text, "salt"), ExtractHeader(text, "salt"));

        // token 必须像 token：防止把 Cookie 的某一段误当库洛 token。
        if (result.KuroToken.Length > 0 && !LooksLikeToken(result.KuroToken)) result.KuroToken = "";

        result.SklandCred = result.SklandCred.Trim();
        result.SklandSalt = result.SklandSalt.Trim();
        result.KuroToken = result.KuroToken.Trim();
        result.KuroDevCode = result.KuroDevCode.Trim();

        BuildRecognized(result);
        if (result.Recognized.Count == 0)
            result.Error = "没有识别到凭据（支持 cURL / Cookie 头 / 裸 Cookie / JSON / token 头），请检查粘贴内容";
        return result;
    }

    /// <summary>
    /// 只保留当前平台需要的字段（剪贴板自动识别用）：避免把别的游戏的凭据顺手写进来。
    /// </summary>
    public static AccountImportResult FilterForGame(AccountImportResult parsed, string game)
    {
        var filtered = new AccountImportResult();
        if (parsed is null) return filtered;
        switch (AccountExtras.NormalizeGame(game))
        {
            case AccountExtras.GameKuro:
                filtered.KuroToken = parsed.KuroToken;
                filtered.KuroDevCode = parsed.KuroDevCode;
                break;
            case AccountExtras.GameArknights:
            case AccountExtras.GameEndfield:
                filtered.SklandCred = parsed.SklandCred;
                filtered.SklandSalt = parsed.SklandSalt;
                break;
            default:
                filtered.MiCookie = parsed.MiCookie;
                break;
        }
        BuildRecognized(filtered);
        return filtered;
    }

    /// <summary>
    /// 把解析结果写进 Extras：只写识别出的字段（不覆盖其它值），敏感字段一律先 DPAPI 加密；
    /// 加密失败的字段不写、记进 <see cref="AccountImportApplied.Failed"/>。
    /// </summary>
    public static AccountImportApplied Apply(AccountImportResult parsed, AccountExtras extras)
    {
        var applied = new AccountImportApplied();
        if (parsed is null || extras is null) return applied;

        ApplySecret(parsed.SklandCred, AccountSecrets.CredField,
            () => extras.Cred, value => extras.Cred = value, extras, applied);
        ApplySecret(parsed.SklandSalt, AccountSecrets.SaltField,
            () => extras.Salt, value => extras.Salt = value, extras, applied);
        ApplySecret(parsed.KuroToken, AccountSecrets.KuroTokenField,
            () => extras.KuroToken, value => extras.KuroToken = value, extras, applied);
        ApplySecret(parsed.MiCookie, AccountSecrets.MiCookieField,
            () => extras.MiCookie, value => extras.MiCookie = value, extras, applied);

        if (!string.IsNullOrWhiteSpace(parsed.KuroDevCode)) extras.KuroDevCode = parsed.KuroDevCode.Trim();
        return applied;
    }

    static void ApplySecret(
        string plain, string field, Func<string> get, Action<string> set, AccountExtras extras,
        AccountImportApplied applied)
    {
        if (string.IsNullOrWhiteSpace(plain)) return;
        string stored = AccountSecrets.ProtectPlain(plain);
        if (stored.Length == 0)
        {
            applied.Failed.Add(field);
            return;
        }
        set(stored);
        AccountSecrets.ClearFailure(extras, field);
        applied.Fields.Add(field);
    }

    static void BuildRecognized(AccountImportResult result)
    {
        result.Recognized.Clear();
        if (result.MiCookie.Length > 0) result.Recognized.Add("米哈游 Cookie");
        if (result.KuroToken.Length > 0) result.Recognized.Add("库洛 token");
        if (result.SklandCred.Length > 0 && result.SklandSalt.Length > 0)
            result.Recognized.Add("方舟 / 终末地 登录凭据");
        else if (result.SklandCred.Length > 0) result.Recognized.Add("方舟 / 终末地 登录凭据（缺密钥）");
        else if (result.SklandSalt.Length > 0) result.Recognized.Add("方舟 / 终末地 登录密钥（缺凭据）");
        if (result.KuroDevCode.Length > 0) result.Recognized.Add("设备码 devCode");
    }

    // ==================== 文本归一化（cURL 续行 / $'...'） ====================

    internal static string Normalize(string raw)
    {
        string text = (raw ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        text = UnescapeDollarQuotes(text);

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            // cmd 的续行符是行尾的 ^：吃掉 ^ 和换行，补一个空格。
            if (c == '^' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
                builder.Append(' ');
                continue;
            }
            // bash 的续行是行尾反斜杠。
            if (c == '\\' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
                builder.Append(' ');
                continue;
            }
            // 其它换行保留：多行请求头按行解析才不会被粘成一条。
            builder.Append(c);
        }
        return builder.ToString().Trim();
    }

    /// <summary>把 bash 的 <c>$'...'</c> 段展开成普通文本（只处理 \' 与 \\ 两种转义）。</summary>
    static string UnescapeDollarQuotes(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '$' && i + 1 < text.Length && text[i + 1] == '\'')
            {
                int cursor = i + 2;
                var content = new StringBuilder();
                bool closed = false;
                while (cursor < text.Length)
                {
                    if (text[cursor] == '\\' && cursor + 1 < text.Length
                        && (text[cursor + 1] == '\'' || text[cursor + 1] == '\\'))
                    {
                        content.Append(text[cursor + 1]);
                        cursor += 2;
                        continue;
                    }
                    if (text[cursor] == '\'') { closed = true; break; }
                    content.Append(text[cursor]);
                    cursor++;
                }
                if (closed)
                {
                    builder.Append(content);
                    i = cursor;
                    continue;
                }
            }
            builder.Append(text[i]);
        }
        return builder.ToString();
    }

    // ==================== 各类字段提取 ====================

    /// <summary>提取 <c>Name: value</c> 形式的头；值读到引号 / 行尾 / 续行符为止。</summary>
    internal static string ExtractHeader(string text, string name)
    {
        int index = 0;
        while (index < text.Length)
        {
            index = text.IndexOf(name, index, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return "";
            bool boundary = index == 0
                            || text[index - 1] is ' ' or '\t' or '\n' or '\r' or '"' or '\'' or ';' or ',' or '{' or '(';
            int cursor = index + name.Length;
            while (cursor < text.Length && char.IsWhiteSpace(text[cursor])) cursor++;
            if (boundary && cursor < text.Length && text[cursor] == ':')
            {
                int start = cursor + 1;
                int end = start;
                while (end < text.Length
                       && text[end] is not ('"' or '\'' or '\n' or '\r' or '^'))
                    end++;
                string value = text.Substring(start, end - start).Trim();
                if (value.Length > 0) return value;
            }
            index += name.Length;
        }
        return "";
    }

    static string ExtractBearer(string text)
    {
        string value = ExtractHeader(text, "authorization");
        if (value.Length == 0) return "";
        const string prefix = "Bearer ";
        return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? value.Substring(prefix.Length).Trim()
            : value.Trim();
    }

    /// <summary>从 query 串里取 <c>key=value</c>（URL / 复制出来的查询串）。</summary>
    internal static string ExtractQueryValue(string text, string key)
    {
        int index = 0;
        while (index < text.Length)
        {
            index = text.IndexOf(key, index, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return "";
            bool boundary = index == 0
                            || text[index - 1] is '?' or '&' or ';' or ' ' or '\t' or '"' or '\'' or '{' or ',';
            int cursor = index + key.Length;
            if (boundary && cursor < text.Length && text[cursor] == '=')
            {
                int start = cursor + 1;
                int end = start;
                while (end < text.Length
                       && text[end] is not ('&' or '"' or '\'' or ' ' or '\t' or '^' or '{' or '}' or ','))
                    end++;
                string value = text.Substring(start, end - start).Trim();
                if (value.Length > 0) return value;
            }
            index += key.Length;
        }
        return "";
    }

    static bool LooksLikeToken(string value)
    {
        string token = (value ?? "").Trim();
        if (token.Length < 20) return false;
        foreach (char c in token)
            if (char.IsWhiteSpace(c) || c is ';' or '=' or '"' or '\'') return false;
        int dots = 0;
        foreach (char c in token)
            if (c == '.') dots++;
        return dots >= 2 || token.Length >= 40;
    }

    // ==================== Cookie ====================

    static bool LooksLikeBareCookie(string text)
    {
        if (text.Length == 0 || text[0] == '{' || text[0] == '[') return false;
        foreach (string key in CookieKeys)
            if (text.IndexOf(key + "=", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    static string TrimCookie(string value)
    {
        string cookie = (value ?? "").Trim();
        if (cookie.Length == 0) return "";
        if (cookie.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
            cookie = cookie.Substring("Cookie:".Length).Trim();
        if (cookie.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
            cookie = cookie.Substring("cookie:".Length).Trim();
        return cookie.Trim().Trim('"', '\'').Trim();
    }

    static List<string> CookieKeyNames(string cookie)
    {
        var keys = new List<string>();
        foreach (string part in cookie.Split(';'))
        {
            int equals = part.IndexOf('=');
            if (equals <= 0) continue;
            string key = part.Substring(0, equals).Trim();
            foreach (string known in CookieKeys)
            {
                if (!string.Equals(key, known, StringComparison.OrdinalIgnoreCase)) continue;
                if (!keys.Contains(known)) keys.Add(known);
                break;
            }
        }
        return keys;
    }

    // ==================== JSON ====================

    static bool TryJsonObject(string text, out Dictionary<string, object> map)
    {
        map = null;
        string trimmed = text.TrimStart();
        if (!trimmed.StartsWith("{", StringComparison.Ordinal)) return false;
        try
        {
            map = Json.Parse(trimmed) as Dictionary<string, object>;
        }
        catch (Exception ex)
        {
            // 不是合法 JSON：交给其它形态判断，日志只记异常类型，不打印内容。
            Log.Debug("账号卡：导入文本不是 JSON（" + ex.GetType().Name + "）");
            return false;
        }
        return map is not null;
    }

    /// <summary>按 key 递归找第一个字符串值（JSON 片段可能嵌在 data / result 之类的对象里）。</summary>
    internal static string FindString(object node, string key)
    {
        if (node is Dictionary<string, object> map)
        {
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) && pair.Value is not null)
                {
                    if (pair.Value is string text) return text;
                    if (pair.Value is IConvertible convertible) return convertible.ToString();
                }
            foreach (KeyValuePair<string, object> pair in map)
            {
                string found = FindString(pair.Value, key);
                if (found.Length > 0) return found;
            }
        }
        else if (node is System.Collections.IEnumerable list && node is not string)
        {
            foreach (object item in list)
            {
                string found = FindString(item, key);
                if (found.Length > 0) return found;
            }
        }
        return "";
    }

    static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        return "";
    }
}

/// <summary>剪贴板自动识别的判定规则（纯函数，可在离线自检里单测）。</summary>
internal static class AccountImportRules
{
    /// <summary>解析结果里是否有「当前平台」的凭据。</summary>
    public static bool HasPlatformCredential(AccountImportResult result, string game)
    {
        if (result is null) return false;
        switch (AccountExtras.NormalizeGame(game))
        {
            case AccountExtras.GameKuro:
                return result.KuroToken.Length > 0;
            case AccountExtras.GameArknights:
            case AccountExtras.GameEndfield:
                return result.SklandCred.Length > 0 || result.SklandSalt.Length > 0;
            default:
                return result.MiCookie.Length > 0;
        }
    }

    /// <summary>
    /// 只有当前平台的凭据字段为空时才允许自动写入；已有凭据必须由用户点「从剪贴板导入凭据」手动替换，
    /// 避免自动监听把用户正在用的凭据静默换掉。
    /// </summary>
    public static bool CanAutoApply(string game, AccountExtras extras)
    {
        if (extras is null) return false;
        switch (AccountExtras.NormalizeGame(game))
        {
            case AccountExtras.GameKuro:
                return string.IsNullOrWhiteSpace(extras.KuroToken);
            case AccountExtras.GameArknights:
            case AccountExtras.GameEndfield:
                return string.IsNullOrWhiteSpace(extras.Cred) && string.IsNullOrWhiteSpace(extras.Salt);
            default:
                return string.IsNullOrWhiteSpace(extras.MiCookie);
        }
    }
}
