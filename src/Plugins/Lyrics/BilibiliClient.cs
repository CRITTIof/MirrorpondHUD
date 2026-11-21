using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>B 站链路失败类型；文案在客户端统一给，界面只负责显示。</summary>
internal enum BiliFailKind
{
    Ok,
    BadInput,
    NotFound,
    RateLimited,
    NoSubtitle,
    NoBgm,
    NoMatch,
    Network
}

internal sealed class BiliResult<T>
{
    public BiliFailKind Kind = BiliFailKind.Network;
    public string Error = "";
    public T Data;

    public bool Ok => Kind == BiliFailKind.Ok;

    internal static BiliResult<T> Success(T data) => new() { Kind = BiliFailKind.Ok, Data = data };

    internal static BiliResult<T> Fail(BiliFailKind kind, string error) =>
        new() { Kind = kind, Error = error ?? "" };
}

internal sealed class BiliCandidate
{
    public string Bvid = "";
    public string Title = "";
    public string Author = "";
    public string Type = "";
    public double Duration;
}

internal sealed class BiliPageInfo
{
    public long Cid;
    public int Page;
    public string Part = "";
    public double Duration;
}

internal sealed class BiliSubtitleTrack
{
    public string Lan = "";
    public string LanDoc = "";
    public string Url = "";
}

internal sealed class BiliViewData
{
    public string Bvid = "";
    public long Aid;
    public long Cid;
    public string Title = "";
    public string Owner = "";
    public double Duration;
    public int SubtitleCount;
    public List<BiliPageInfo> Pages = new();
    public List<BiliSubtitleTrack> SubtitleList = new();
}

internal sealed class BiliPlayerData
{
    public bool NeedLoginSubtitle;
    public List<BiliSubtitleTrack> Subtitles = new();
    public string BgmTitle = "";
}

/// <summary>
/// B 站字幕 / BGM 的数据链路（2.49.x，只读插件内部实现）。
///
/// 依据 docs/research/bilibili-subtitle-lyrics-B站字幕与歌词.md：
///  · <c>view?bvid=</c> 未登录也能拿到 cid / pages / 字幕条目数量；
///  · <c>player/v2?bvid=&amp;cid=</c> 未登录返回 need_login_subtitle=true、subtitles=[]、bgm_info；
///  · 有 SESSDATA 时 subtitles[].subtitle_url 才非空，下载需要 Referer + 同一 Cookie；
///  · 搜索接口有 412 风控，自动匹配由调用方做 30s 限流与缓存。
///
/// 约束：所有 HTTP 都走内置 HttpClient（零 NuGet）；UA / Referer 固定为浏览器形态；
/// 不打印响应体（player/v2 会回显客户端 IP 与城市）；SESSDATA 只放在请求头里，
/// 绝不写日志、绝不明文落盘（磁盘上是 SecretStore 的 DPAPI 串）。
/// </summary>
internal static class BilibiliClient
{
    const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
        "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 MirrorpondHUD";

    const int MaxMatchCache = 32;

    static readonly HttpClient Http = CreateHttp();
    static readonly object CacheSync = new();
    static readonly Dictionary<string, string> MatchCache = new(StringComparer.Ordinal);
    static readonly Queue<string> MatchCacheOrder = new();
    static readonly Regex HtmlTag = new("<[^>]+>", RegexOptions.Compiled);
    static readonly Regex BracketTitle = new("《([^》]{1,120})》", RegexOptions.Compiled);

    static HttpClient CreateHttp()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Referrer = new Uri("https://www.bilibili.com/");
        return client;
    }

    // ==================== 入口：bvid / 短链 ====================

    /// <summary>
    /// 从用户输入里取 BV 号：支持裸 BV、完整视频 URL（含 ?p= 等参数）、分享文案里夹带的链接。
    /// 取不到返回 null；b23.tv 短链需要 <see cref="ResolveBvidAsync"/> 走一次 HTTP 跳转。
    /// </summary>
    public static string ParseBvid(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        string text = input.Trim();
        for (int i = 0; i + 12 <= text.Length; i++)
        {
            if (text[i] != 'B' && text[i] != 'b') continue;
            if (text[i + 1] != 'V' && text[i + 1] != 'v') continue;

            string candidate = text.Substring(i, 12);
            if (IsBvid(candidate)) return "BV" + candidate.Substring(2);
        }
        return null;
    }

    static bool IsBvid(string value)
    {
        if (value is null || value.Length != 12) return false;
        for (int i = 2; i < value.Length; i++)
        {
            char c = value[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>
    /// W6-01：判定一段用户输入是不是 b23 短链。只认 Host，**不看整串子串**——
    /// 旧实现用 `input.IndexOf("b23.tv")`，于是 `https://b23.tv.evil.tld/x`（子域名伪装）
    /// 与 `https://evil.tld/?u=b23.tv`（查询串夹带）都被当成短链，随后的请求会把
    /// SESSDATA 明文发给攻击者控制的主机。界面层（设置校验、主链路提示）也统一走这里。
    /// </summary>
    public static bool LooksLikeB23Link(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return false;
        return Uri.TryCreate(NormalizeUrl(input), UriKind.Absolute, out Uri uri)
            && IsShortLinkHost(uri);
    }

    /// <summary>
    /// W6-01：Cookie / 请求目标的域名白名单。只放行 b23.tv 与 B 站的 .bilibili.com /
    /// .hdslb.com（字幕、封面等静态域）。域名后缀必须带前导点，避免 `evilbilibili.com` 混进来。
    /// </summary>
    static bool IsBilibiliHost(Uri uri)
    {
        if (uri is null || !uri.IsAbsoluteUri) return false;
        string host = uri.Host;
        if (string.IsNullOrEmpty(host)) return false;
        if (string.Equals(host, "b23.tv", StringComparison.OrdinalIgnoreCase)) return true;
        return host.EndsWith(".bilibili.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".hdslb.com", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsShortLinkHost(Uri uri) =>
        uri is not null && uri.IsAbsoluteUri && string.Equals(uri.Host, "b23.tv", StringComparison.OrdinalIgnoreCase);

    /// <summary>用户可能只粘贴 `b23.tv/xxx`（没有 scheme），补 https 后再交给 Uri 解析。</summary>
    static string NormalizeUrl(string input)
    {
        string text = (input ?? "").Trim();
        return text.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? text : "https://" + text;
    }

    /// <summary>b23.tv 短链：跟随一次跳转，从最终 URL 里取 BV；解析失败返回 null。</summary>
    public static async Task<string> ResolveBvidAsync(string input, string sessData, CancellationToken token)
    {
        string direct = ParseBvid(input);
        if (direct is not null) return direct;
        if (!LooksLikeB23Link(input)) return null;
        if (!Uri.TryCreate(NormalizeUrl(input), UriKind.Absolute, out Uri uri) || !IsShortLinkHost(uri)) return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            AddCookie(request, sessData);
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            Uri final = response.RequestMessage?.RequestUri;
            if (final is null) return null;
            // 默认 HttpClient 会跟随 302：首跳合法不代表落点合法，落点必须再过一次白名单。
            if (!IsBilibiliHost(final))
            {
                Log.Warn($"B 站短链跳转到了白名单外的主机，已放弃解析: {final.Host}");
                return null;
            }
            return ParseBvid(final.AbsoluteUri);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (HttpRequestException ex)
        {
            Log.Warn($"B 站短链解析失败: {ex.Message}");
            return null;
        }
    }

    // ==================== view / player / subtitle / search ====================

    public static async Task<BiliResult<BiliViewData>> GetViewAsync(string bvid, string sessData, CancellationToken token)
    {
        if (!IsBvid(bvid ?? "")) return BiliResult<BiliViewData>.Fail(BiliFailKind.BadInput, "BV 号格式不正确");

        string url = "https://api.bilibili.com/x/web-interface/view?bvid=" + Uri.EscapeDataString(bvid);
        var (kind, error, doc) = await GetJsonAsync(url, sessData, token);
        if (kind != BiliFailKind.Ok) return BiliResult<BiliViewData>.Fail(kind, error);
        using (doc) return ParseView(doc.RootElement);
    }

    public static async Task<BiliResult<BiliPlayerData>> GetPlayerAsync(string bvid, long cid, string sessData, CancellationToken token)
    {
        if (!IsBvid(bvid ?? "") || cid <= 0) return BiliResult<BiliPlayerData>.Fail(BiliFailKind.BadInput, "视频信息不完整");

        string url = "https://api.bilibili.com/x/player/v2?bvid=" + Uri.EscapeDataString(bvid)
                   + "&cid=" + cid.ToString(CultureInfo.InvariantCulture);
        var (kind, error, doc) = await GetJsonAsync(url, sessData, token);
        if (kind != BiliFailKind.Ok) return BiliResult<BiliPlayerData>.Fail(kind, error);
        using (doc) return ParsePlayer(doc.RootElement);
    }

    /// <summary>下载字幕 JSON（from/to/content，秒）；防盗链要求 Referer + 同一 SESSDATA。</summary>
    public static async Task<BiliResult<List<LyricLine>>> GetSubtitleAsync(string subtitleUrl, string sessData, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(subtitleUrl))
            return BiliResult<List<LyricLine>>.Fail(BiliFailKind.NoSubtitle, "字幕地址为空");

        string url = subtitleUrl.StartsWith("//", StringComparison.Ordinal) ? "https:" + subtitleUrl : subtitleUrl;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddCookie(request, sessData);
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode == 403)
                return BiliResult<List<LyricLine>>.Fail(BiliFailKind.NoSubtitle, "字幕下载被拒绝，检查登录态");

            if (!response.IsSuccessStatusCode)
                return BiliResult<List<LyricLine>>.Fail(BiliFailKind.Network, $"字幕下载 HTTP {(int)response.StatusCode}");

            string json = await response.Content.ReadAsStringAsync(token);
            return ParseSubtitle(json);
        }
        catch (OperationCanceledException)
        {
            return BiliResult<List<LyricLine>>.Fail(BiliFailKind.Network, "字幕下载超时");
        }
        catch (HttpRequestException ex)
        {
            return BiliResult<List<LyricLine>>.Fail(BiliFailKind.Network, "字幕下载失败: " + ex.Message);
        }
    }

    /// <summary>标题搜索（自动匹配用）。调用方负责 30s 限流；搜索接口会 412。</summary>
    public static async Task<BiliResult<List<BiliCandidate>>> SearchAsync(string keyword, string sessData, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return BiliResult<List<BiliCandidate>>.Fail(BiliFailKind.BadInput, "标题为空");

        string url = "https://api.bilibili.com/x/web-interface/search/type?search_type=video&keyword=" +
                     Uri.EscapeDataString(keyword.Trim());
        var (kind, error, doc) = await GetJsonAsync(url, sessData, token);
        if (kind != BiliFailKind.Ok) return BiliResult<List<BiliCandidate>>.Fail(kind, error);
        using (doc) return ParseSearch(doc.RootElement);
    }

    // ==================== 纯解析（自检直接用内嵌 JSON） ====================

    public static BiliResult<BiliViewData> ParseView(JsonElement root)
    {
        BiliFailKind kind = ReadCode(root, out string error);
        if (kind != BiliFailKind.Ok) return BiliResult<BiliViewData>.Fail(kind, error);

        if (!TryGet(root, "data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
            return BiliResult<BiliViewData>.Fail(BiliFailKind.Network, "view 响应缺少 data");

        var view = new BiliViewData
        {
            Bvid = Str(data, "bvid"),
            Aid = Long(data, "aid"),
            Cid = Long(data, "cid"),
            Title = Str(data, "title"),
            Duration = Num(data, "duration")
        };
        if (TryGet(data, "owner", out JsonElement owner)) view.Owner = Str(owner, "name");

        if (TryGet(data, "pages", out JsonElement pages) && pages.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement page in pages.EnumerateArray())
            {
                view.Pages.Add(new BiliPageInfo
                {
                    Cid = Long(page, "cid"),
                    Page = (int)Num(page, "page"),
                    Part = Str(page, "part"),
                    Duration = Num(page, "duration")
                });
            }
        }

        if (TryGet(data, "subtitle", out JsonElement subtitle)
            && TryGet(subtitle, "list", out JsonElement list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in list.EnumerateArray())
            {
                view.SubtitleList.Add(new BiliSubtitleTrack
                {
                    Lan = Str(item, "lan"),
                    LanDoc = Str(item, "lan_doc"),
                    Url = Str(item, "subtitle_url")
                });
            }
            view.SubtitleCount = view.SubtitleList.Count;
        }

        return BiliResult<BiliViewData>.Success(view);
    }

    public static BiliResult<BiliPlayerData> ParsePlayer(JsonElement root)
    {
        BiliFailKind kind = ReadCode(root, out string error);
        if (kind != BiliFailKind.Ok) return BiliResult<BiliPlayerData>.Fail(kind, error);

        if (!TryGet(root, "data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
            return BiliResult<BiliPlayerData>.Fail(BiliFailKind.Network, "player 响应缺少 data");

        var player = new BiliPlayerData
        {
            NeedLoginSubtitle = Bool(data, "need_login_subtitle")
        };

        if (TryGet(data, "subtitle", out JsonElement subtitle)
            && TryGet(subtitle, "subtitles", out JsonElement subtitles)
            && subtitles.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in subtitles.EnumerateArray())
            {
                player.Subtitles.Add(new BiliSubtitleTrack
                {
                    Lan = Str(item, "lan"),
                    LanDoc = Str(item, "lan_doc"),
                    Url = Str(item, "subtitle_url")
                });
            }
        }

        if (TryGet(data, "bgm_info", out JsonElement bgm)) player.BgmTitle = Str(bgm, "music_title");
        return BiliResult<BiliPlayerData>.Success(player);
    }

    public static BiliResult<List<LyricLine>> ParseSubtitle(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return BiliResult<List<LyricLine>>.Fail(BiliFailKind.NoSubtitle, "字幕内容为空");

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!TryGet(doc.RootElement, "body", out JsonElement body) || body.ValueKind != JsonValueKind.Array)
                return BiliResult<List<LyricLine>>.Fail(BiliFailKind.NoSubtitle, "字幕没有 body");

            var lines = new List<LyricLine>();
            foreach (JsonElement item in body.EnumerateArray())
            {
                string content = Str(item, "content").Trim();
                if (content.Length == 0) continue;

                lines.Add(new LyricLine { Time = Num(item, "from"), Text = content });
            }

            if (lines.Count == 0)
                return BiliResult<List<LyricLine>>.Fail(BiliFailKind.NoSubtitle, "字幕没有可用行");

            lines.Sort((a, b) => a.Time.CompareTo(b.Time));
            return BiliResult<List<LyricLine>>.Success(lines);
        }
        catch (JsonException)
        {
            return BiliResult<List<LyricLine>>.Fail(BiliFailKind.Network, "字幕 JSON 解析失败");
        }
    }

    public static BiliResult<List<BiliCandidate>> ParseSearch(JsonElement root)
    {
        BiliFailKind kind = ReadCode(root, out string error);
        if (kind != BiliFailKind.Ok) return BiliResult<List<BiliCandidate>>.Fail(kind, error);

        var result = new List<BiliCandidate>();
        if (!TryGet(root, "data", out JsonElement data)
            || !TryGet(data, "result", out JsonElement items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return BiliResult<List<BiliCandidate>>.Success(result);
        }

        foreach (JsonElement item in items.EnumerateArray())
        {
            result.Add(new BiliCandidate
            {
                Type = Str(item, "type"),
                Bvid = Str(item, "bvid"),
                Title = StripHtml(Str(item, "title")),
                Author = StripHtml(Str(item, "author")),
                Duration = ParseDurationText(Str(item, "duration"))
            });
        }
        return BiliResult<List<BiliCandidate>>.Success(result);
    }

    // ==================== 纯匹配 / 清洗（自检覆盖） ====================

    /// <summary>多 P 视频按标题 / 时长选 cid；单 P 直接用顶层 cid。</summary>
    public static long SelectCid(BiliViewData view, string title, double durationSeconds)
    {
        if (view is null) return 0;
        if (view.Pages is null || view.Pages.Count <= 1) return view.Cid;

        long bestCid = view.Cid;
        double bestScore = double.MinValue;
        foreach (BiliPageInfo page in view.Pages)
        {
            if (page.Cid <= 0) continue;

            double titleScore = Similarity(NormalizeTitle(title), NormalizeTitle(page.Part));
            double durationScore = durationSeconds > 0 && page.Duration > 0
                ? Math.Max(0, 1.0 - Math.Abs(page.Duration - durationSeconds) / 30.0)
                : 0.5;
            double score = titleScore * 0.7 + durationScore * 0.3;
            if (score > bestScore)
            {
                bestScore = score;
                bestCid = page.Cid;
            }
        }
        return bestCid;
    }

    /// <summary>
    /// 标题自动匹配：只接受 type=video；时长差 ≤2s 是硬门槛；标题相似度 &lt;0.6 直接淘汰；
    /// 综合分低于 0.65 宁可不匹配（错配字幕比没有字幕更糟）。
    /// </summary>
    public static BiliCandidate PickBestMatch(IReadOnlyList<BiliCandidate> candidates,
                                              string title, string artist, double durationSeconds)
    {
        if (candidates is null || candidates.Count == 0) return null;

        string normalizedTitle = NormalizeTitle(title);
        string normalizedArtist = NormalizeTitle(artist);
        if (normalizedTitle.Length == 0) return null;

        BiliCandidate best = null;
        double bestScore = 0;
        foreach (BiliCandidate candidate in candidates)
        {
            if (candidate is null || string.IsNullOrEmpty(candidate.Bvid)) continue;
            if (!string.Equals(candidate.Type, "video", StringComparison.OrdinalIgnoreCase)) continue;

            if (durationSeconds > 0 && candidate.Duration > 0
                && Math.Abs(candidate.Duration - durationSeconds) > 2.0) continue;

            double titleScore = Similarity(normalizedTitle, NormalizeTitle(candidate.Title));
            if (titleScore < 0.6) continue;

            double authorScore = normalizedArtist.Length == 0
                ? 0
                : Similarity(normalizedArtist, NormalizeTitle(candidate.Author));
            // 没有 UP 主信息时不惩罚标题匹配（浏览器有时不填 Artist）：只用标题分。
            double score = normalizedArtist.Length == 0
                ? titleScore
                : titleScore * 0.7 + authorScore * 0.3;
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return bestScore >= 0.65 ? best : null;
    }

    public static string CacheKey(string title, string artist, double durationSeconds) =>
        NormalizeTitle(title) + "|" + NormalizeTitle(artist) + "|" +
        Math.Round(Math.Max(0, durationSeconds), 0).ToString(CultureInfo.InvariantCulture);

    public static bool TryGetCachedMatch(string key, out string bvid)
    {
        lock (CacheSync)
        {
            if (key is not null && MatchCache.TryGetValue(key, out bvid)) return true;
        }
        bvid = null;
        return false;
    }

    public static void CacheMatch(string key, string bvid)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(bvid)) return;

        lock (CacheSync)
        {
            if (MatchCache.ContainsKey(key)) return;
            MatchCache[key] = bvid;
            MatchCacheOrder.Enqueue(key);
            while (MatchCacheOrder.Count > MaxMatchCache)
            {
                string oldest = MatchCacheOrder.Dequeue();
                MatchCache.Remove(oldest);
            }
        }
    }

    /// <summary>`发现《Never gonna give you up》` → `Never gonna give you up`；没有书名号则去前缀。</summary>
    public static string CleanMusicTitle(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";

        string text = raw.Trim();
        Match match = BracketTitle.Match(text);
        if (match.Success) return match.Groups[1].Value.Trim();

        foreach (string prefix in new[] { "发现", "BGM", "背景音乐", "配乐" })
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(prefix.Length).Trim(' ', ':', '：', '-', '—', '《', '》');
                break;
            }
        }
        return text.Trim();
    }

    public static string StripHtml(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";

        string text = HtmlTag.Replace(html, "");
        return text.Replace("&amp;", "&")
                   .Replace("&lt;", "<")
                   .Replace("&gt;", ">")
                   .Replace("&quot;", "\"")
                   .Replace("&#39;", "'")
                   .Replace("&nbsp;", " ")
                   .Trim();
    }

    /// <summary>标题归一化：去标签、全角转半角、小写、只保留字母 / 数字 / 汉字。</summary>
    public static string NormalizeTitle(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";

        string text = StripHtml(raw);
        var builder = new StringBuilder(text.Length);
        foreach (char rawChar in text)
        {
            char c = rawChar;
            if (c >= '\uFF01' && c <= '\uFF5E') c = (char)(c - 0xFEE0);
            else if (c == '\u3000') c = ' ';

            c = char.ToLowerInvariant(c);
            bool keep = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || (c >= '\u4E00' && c <= '\u9FFF');
            if (keep) builder.Append(c);
        }
        return builder.ToString();
    }

    /// <summary>`1:30` / `10:38` / `1:02:03` → 秒；非法返回 0。</summary>
    public static double ParseDurationText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;

        string[] parts = text.Trim().Split(':');
        double total = 0;
        foreach (string part in parts)
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) return 0;
            total = total * 60 + value;
        }
        return total > 0 && parts.Length <= 3 ? total : 0;
    }

    /// <summary>1 - 归一化编辑距离 / 最大长度；两端都为空返回 0。</summary>
    public static double Similarity(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0;
        if (string.Equals(a, b, StringComparison.Ordinal)) return 1;

        int max = Math.Max(a.Length, b.Length);
        int distance = Levenshtein(a, b);
        return Math.Max(0, 1.0 - (double)distance / max);
    }

    static int Levenshtein(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }

    // ==================== 自检（内嵌 JSON，不依赖网络） ====================

    internal const string SampleViewJson = """
        {"code":0,"data":{"bvid":"BV1GJ411x7h7","aid":80433022,"cid":137649199,"videos":2,"duration":213,
        "title":"【官方 MV】Never Gonna Give You Up - Rick Astley","owner":{"mid":1,"name":"索尼音乐中国"},
        "pages":[{"cid":137649199,"page":1,"part":"Never Gonna Give You Up - Rick Astley","duration":213},
                 {"cid":137649200,"page":2,"part":"Live 现场版","duration":180}],
        "subtitle":{"allow_submit":false,"list":[{"lan":"zh-CN","lan_doc":"中文（中国）","subtitle_url":""},
                                               {"lan":"en-US","lan_doc":"English","subtitle_url":""}]}}}
        """;

    internal const string SamplePlayerNeedLoginJson = """
        {"code":0,"data":{"aid":80433022,"bvid":"BV1GJ411x7h7","cid":137649199,"login_mid":0,
        "need_login_subtitle":true,"subtitle":{"lan":"","lan_doc":"","subtitles":[]},
        "bgm_info":{"music_id":"MA1","music_title":"发现《Never gonna give you up》"}}}
        """;

    internal const string SamplePlayerWithSubtitleJson = """
        {"code":0,"data":{"login_mid":123,"need_login_subtitle":false,
        "subtitle":{"subtitles":[{"lan":"zh-CN","lan_doc":"中文（中国）",
        "subtitle_url":"https://aisubtitle.hdslb.com/bfs/subtitle/sample.json"}]},"bgm_info":{}}}
        """;

    internal const string SamplePlayerNoSubtitleJson = """
        {"code":0,"data":{"login_mid":123,"need_login_subtitle":false,
        "subtitle":{"subtitles":[]},"bgm_info":{}}}
        """;

    internal const string SampleSubtitleJson = """
        {"font_size":0.4,"body":[{"from":2.5,"to":5.0,"content":"第二句"},
        {"from":0.0,"to":2.5,"content":"第一句"},{"from":5.0,"to":7.0,"content":""}]}
        """;

    internal const string SampleSearchJson = """
        {"code":0,"data":{"result":[
        {"type":"video","bvid":"BV1GJ411x7h7","title":"<em class=\"keyword\">Never</em> Gonna Give You Up",
         "author":"索尼音乐中国","duration":"3:33"},
        {"type":"ketang","bvid":"","title":"课程：音乐欣赏","author":"某 UP","duration":"10:00"},
        {"type":"video","bvid":"BV1xx411c7mD","title":"完全不同的视频","author":"别人","duration":"1:30"}]}}
        """;

    internal const string SampleNotFoundJson = """{"code":-404,"message":"啥都木有"}""";
    internal const string SampleRateLimitedJson = """{"code":-412,"message":"请求被拦截"}""";

    /// <summary>纯逻辑自检：解析、选 P、匹配阈值、清洗、缓存。返回 null = 通过。</summary>
    internal static string RunSelfTest()
    {
        // bvid / URL
        if (ParseBvid("BV1GJ411x7h7") != "BV1GJ411x7h7") return "裸 BV 解析失败";
        if (ParseBvid("https://www.bilibili.com/video/BV1GJ411x7h7/?p=2&t=3") != "BV1GJ411x7h7") return "URL 提取 BV 失败";
        if (ParseBvid("随便一句话没有视频号") is not null) return "无 BV 的文本不应解析出 BV";
        if (ParseBvid("BV1GJ411x7h") is not null) return "长度不足的 BV 不应通过";
        if (ParseDurationText("3:33") != 213 || ParseDurationText("1:02:03") != 3723) return "时长字符串解析失败";

        // view / 多 P
        BiliResult<BiliViewData> view = ParseView(JsonDocument.Parse(SampleViewJson).RootElement);
        if (!view.Ok) return "view 样例解析失败: " + view.Error;
        if (view.Data.Cid != 137649199 || view.Data.Pages.Count != 2 || view.Data.SubtitleCount != 2)
            return "view 字段解析不完整";
        if (SelectCid(view.Data, "Live 现场版", 180) != 137649200) return "多 P 按标题选 cid 失败";
        if (SelectCid(view.Data, "Never Gonna Give You Up - Rick Astley", 213) != 137649199) return "多 P 按标题选 cid 失败（P1）";

        // player：需要登录 / 有字幕
        BiliResult<BiliPlayerData> needLogin = ParsePlayer(JsonDocument.Parse(SamplePlayerNeedLoginJson).RootElement);
        if (!needLogin.Ok || !needLogin.Data.NeedLoginSubtitle || needLogin.Data.Subtitles.Count != 0)
            return "need_login_subtitle 解析失败";
        if (CleanMusicTitle(needLogin.Data.BgmTitle) != "Never gonna give you up") return "BGM 标题清洗失败";

        BiliResult<BiliPlayerData> logged = ParsePlayer(JsonDocument.Parse(SamplePlayerWithSubtitleJson).RootElement);
        if (!logged.Ok || logged.Data.NeedLoginSubtitle || logged.Data.Subtitles.Count != 1
            || logged.Data.Subtitles[0].Url.Length == 0)
            return "登录态字幕列表解析失败";

        BiliResult<BiliPlayerData> noSubtitle = ParsePlayer(JsonDocument.Parse(SamplePlayerNoSubtitleJson).RootElement);
        if (!noSubtitle.Ok || noSubtitle.Data.NeedLoginSubtitle || noSubtitle.Data.Subtitles.Count != 0
            || noSubtitle.Data.BgmTitle.Length != 0)
            return "无字幕 / 无 BGM 的 player 解析失败";

        // 字幕 JSON → LyricLine
        BiliResult<List<LyricLine>> subtitle = ParseSubtitle(SampleSubtitleJson);
        if (!subtitle.Ok || subtitle.Data.Count != 2) return "字幕 body 解析失败";
        if (subtitle.Data[0].Time != 0 || subtitle.Data[0].Text != "第一句"
            || subtitle.Data[1].Time != 2.5 || subtitle.Data[1].Text != "第二句")
            return "字幕时间轴 / 空行过滤失败";
        if (ParseSubtitle("{\"body\":[]}").Ok) return "空字幕不应判定为成功";

        // 搜索 + 匹配：ketang 过滤、时长硬门槛、标题阈值
        BiliResult<List<BiliCandidate>> search = ParseSearch(JsonDocument.Parse(SampleSearchJson).RootElement);
        if (!search.Ok || search.Data.Count != 3) return "搜索结果解析失败";
        if (search.Data[0].Title != "Never Gonna Give You Up") return "搜索标题去 <em> 标签失败";
        BiliCandidate best = PickBestMatch(search.Data, "Never Gonna Give You Up - Rick Astley", "索尼音乐中国", 213);
        if (best is null || best.Bvid != "BV1GJ411x7h7") return "自动匹配选中错误视频";
        if (PickBestMatch(search.Data, "Never Gonna Give You Up", "", 400) is not null) return "时长不符仍被匹配";
        if (PickBestMatch(search.Data, "完全无关的标题", "", 90) is not null) return "低相似度仍被匹配";
        if (PickBestMatch(new List<BiliCandidate>
            {
                new() { Type = "ketang", Bvid = "BV1GJ411x7h7", Title = "Never Gonna Give You Up", Duration = 213 }
            }, "Never Gonna Give You Up", "", 213) is not null) return "课程结果不应参与匹配";

        // 标题清洗 / 相似度
        if (StripHtml("<em class=\"keyword\">豆包</em>&amp;测试") != "豆包&测试") return "HTML 标签 / 实体清洗失败";
        if (NormalizeTitle("【官方 MV】Never—Gonna（完整版）") != "官方mvnevergonna完整版") return "标题归一化失败";
        if (Similarity("nevergonna", "nevergonna") != 1) return "相同标题相似度不是 1";

        // 错误码映射
        BiliResult<BiliViewData> missing = ParseView(JsonDocument.Parse(SampleNotFoundJson).RootElement);
        if (missing.Kind != BiliFailKind.NotFound) return "-404 没有映射成 NotFound";
        BiliResult<BiliViewData> limited = ParseView(JsonDocument.Parse(SampleRateLimitedJson).RootElement);
        if (limited.Kind != BiliFailKind.RateLimited) return "-412 没有映射成 RateLimited";

        // 自动匹配缓存：LRU 不超过 32 条
        for (int i = 0; i < 40; i++) CacheMatch("selftest|key|" + i, "BV1GJ411x7h" + (i % 10));
        if (!TryGetCachedMatch("selftest|key|39", out _)) return "自动匹配缓存淘汰了新条目";
        if (TryGetCachedMatch("selftest|key|0", out _)) return "自动匹配缓存没有被 LRU 淘汰";

        return null;
    }

    // ==================== HTTP / JSON 基础设施 ====================

    static async Task<(BiliFailKind kind, string error, JsonDocument doc)> GetJsonAsync(
        string url, string sessData, CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddCookie(request, sessData);
            using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            int status = (int)response.StatusCode;
            // 412 是 B 站风控的挑战页（HTML），不是"没有视频"；必须单独降级。
            if (status == 412) return (BiliFailKind.RateLimited, "B 站暂时限制了请求，稍后再试", null);
            if (!response.IsSuccessStatusCode) return (BiliFailKind.Network, $"B 站 HTTP {status}", null);

            string json = await response.Content.ReadAsStringAsync(token);
            // 不打印响应体：player/v2 会回显客户端 IP / 城市。
            try
            {
                return (BiliFailKind.Ok, "", JsonDocument.Parse(json));
            }
            catch (JsonException)
            {
                return (BiliFailKind.Network, "B 站响应不是 JSON", null);
            }
        }
        catch (OperationCanceledException)
        {
            return (BiliFailKind.Network, "B 站请求超时", null);
        }
        catch (HttpRequestException ex)
        {
            return (BiliFailKind.Network, "B 站请求失败: " + ex.Message, null);
        }
    }

    /// <summary>
    /// W6-01：登录态唯一附加点。请求地址可能来自用户输入（短链）或远端响应体（字幕地址），
    /// 所以白名单校验必须放在**这里**统一做，而不是指望每个调用点自己记得查——
    /// 旧实现无任何 host 判断，任何一处地址被污染就等于把 SESSDATA 明文外发。
    /// </summary>
    static void AddCookie(HttpRequestMessage request, string sessData)
    {
        if (string.IsNullOrEmpty(sessData)) return;

        Uri target = request?.RequestUri;
        if (target is null || !IsBilibiliHost(target))
        {
            // 不附加 Cookie 是安全默认值；但降级原因必须可见（AGENTS §5）。
            Log.Warn($"B 站登录态未附加：目标主机不在 B 站域名白名单内（{(target is null ? "无请求地址" : target.Host)}）");
            return;
        }

        request.Headers.TryAddWithoutValidation("Cookie", "SESSDATA=" + sessData);
    }

    static BiliFailKind ReadCode(JsonElement root, out string error)
    {
        error = "";
        int code = (int)Num(root, "code");
        if (code == 0) return BiliFailKind.Ok;
        if (code == -404)
        {
            error = "找不到这个视频";
            return BiliFailKind.NotFound;
        }
        if (code is -403 or -412)
        {
            error = "B 站暂时拒绝了请求，稍后再试";
            return BiliFailKind.RateLimited;
        }
        error = "B 站返回 code=" + code.ToString(CultureInfo.InvariantCulture);
        return BiliFailKind.Network;
    }

    static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value);
    }

    static string Str(JsonElement element, string name) =>
        TryGet(element, name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    static double Num(JsonElement element, string name)
    {
        if (!TryGet(element, name, out JsonElement value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number)) return number;
        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            return number;
        return 0;
    }

    static long Long(JsonElement element, string name) => (long)Num(element, name);

    static bool Bool(JsonElement element, string name)
    {
        if (!TryGet(element, name, out JsonElement value)) return false;
        return value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number != 0);
    }
}
