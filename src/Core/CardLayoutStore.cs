using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MirrorpondHUD.Core;

/// <summary>
/// 单个卡片的布局快照。
///
/// **只记录布局相关字段**：Id / Kind / Resident / Hotkey / Spacing。
/// 绝不写 Content、Extras 或任何凭据（API Key、账号、cookie）——布局文件可能被用户复制分享，
/// 内容与凭据必须留在 settings.json / DPAPI 里，否则一次「保存布局」就会把密钥带出去。
/// </summary>
public sealed class CardLayoutEntry
{
    public string Id = "";
    /// <summary>仅用于「布局里的卡片已不存在」时给用户看的提示；恢复时不改写 Caps 的 Kind。</summary>
    public string Kind = "";
    public bool Resident;
    public string Hotkey = "";
    public double Spacing;
}

/// <summary>一份命名布局：名称 + 保存时间 + 卡片顺序与布局字段。</summary>
public sealed class CardLayoutPreset
{
    public string Name = "";
    /// <summary>保存时间，仅用于界面提示（不是排序依据）。</summary>
    public string SavedAt = "";
    public List<CardLayoutEntry> Cards = new();
}

/// <summary>layouts.json 的根对象。</summary>
public sealed class CardLayoutDocument
{
    public int Version = 1;
    public List<CardLayoutPreset> Layouts = new();
}

/// <summary>
/// 卡片布局快照的存取（P10）：与 settings.json 同目录的 <c>layouts.json</c>，原子写 + .bak。
///
/// 为什么单独一个文件而不是塞进 Settings：
/// · 布局是「可丢弃的视图状态」，和配置的生命周期不同（配置有 SchemaVersion / 归一化 / 只读保护，
///   布局坏了只需要退回空列表，不该让整份设置进入只读）；
/// · 一份快照里可能有十几张卡片，塞进 settings.json 会让配置随布局数量膨胀；
/// · 文件损坏时只丢布局，不碰用户真正的卡片内容与凭据。
/// </summary>
public static class CardLayoutStore
{
    /// <summary>最多保留多少份布局；超出后 UI 拒绝保存并提示先删一个，避免文件无限增长。</summary>
    public const int MaxLayouts = 12;

    const string FileName = "layouts.json";
    // 布局文件只可能是小 JSON；超过 1 MB 视为异常，避免一次读爆内存。
    const long MaxLayoutBytes = 1024 * 1024;

    static readonly object WriteSync = new();

    /// <summary>布局文件路径：与 ConfigStore 的 settings.json 同目录（便携 / 只读回退语义一致）。</summary>
    public static string FilePath
    {
        get
        {
            string settings = ConfigStore.Path;
            string dir = Path.GetDirectoryName(settings);
            return Path.Combine(string.IsNullOrEmpty(dir) ? "." : dir, FileName);
        }
    }

    /// <summary>最近一次读取是否发生过回退 / 损坏；正常为空。</summary>
    public static string LastLoadWarning { get; private set; } = "";

    /// <summary>
    /// 读取全部布局。文件不存在返回空列表（不算错误）；
    /// 主文件损坏时尝试 .bak；都失败返回空列表 + warning，绝不抛给 UI。
    /// </summary>
    public static List<CardLayoutPreset> Load(out string warning)
    {
        warning = "";
        LastLoadWarning = "";

        string path = FilePath;
        bool hasMain = File.Exists(path);
        bool hasBackup = File.Exists($"{path}.bak");
        if (!hasMain && !hasBackup) return new List<CardLayoutPreset>();

        if (hasMain)
        {
            string text = ReadBounded(path);
            List<CardLayoutPreset> layouts = text is null ? null : TryParse(text, ref warning);
            if (layouts is not null)
            {
                // A4-06：清洗阶段的丢弃（超上限 / 重名 / 空名）要和解析告警一起进可见状态，
                // 否则用户保存的布局会在下一次启动时无声消失。
                List<CardLayoutPreset> kept = Sanitize(layouts, ref warning);
                LastLoadWarning = warning;
                if (warning.Length > 0) Log.Warn(warning);
                return kept;
            }

            // A4-05：主文件读到了但不是合法布局，先隔离再读 .bak。必须搬走主文件：
            // AtomicFile.MoveIntoPlace 在 createBackup=true 时用 File.Replace，会把「当前主文件」
            // 顶成 .bak；坏文件留在原地的话，下一次保存就把唯一的好备份覆盖成坏内容。
            // 读失败（text 为 null，可能是瞬时占用）不隔离，避免把还能读的文件改名。
            if (text is not null) AtomicFile.QuarantineBroken(path);
        }

        // 主文件损坏 / 读失败 / 缺失：尝试 .bak。
        string reason = warning;
        string backupText = ReadBounded($"{path}.bak");
        List<CardLayoutPreset> recovered = backupText is null ? null : TryParse(backupText, ref warning);
        if (recovered is not null)
        {
            warning = hasMain
                ? $"布局文件损坏，已从 .bak 恢复{FormatSuffix(reason)}"
                : $"布局主文件缺失，已从 .bak 恢复{FormatSuffix(warning)}";
            List<CardLayoutPreset> kept = Sanitize(recovered, ref warning);
            LastLoadWarning = warning;
            Log.Warn(warning);
            return kept;
        }

        warning = hasMain
            ? $"布局文件损坏，已忽略{FormatSuffix(reason)}"
            : "读取布局文件失败，已忽略";
        LastLoadWarning = warning;
        Log.Warn(warning);
        return new List<CardLayoutPreset>();
    }

    /// <summary>写回全部布局（原子写 + .bak）。失败返回 false 并带原因，由设置窗状态行显示。</summary>
    public static bool TrySave(List<CardLayoutPreset> layouts, out string error)
    {
        error = "";

        if (layouts is null)
        {
            error = "布局列表为空";
            return false;
        }

        if (layouts.Count > MaxLayouts)
        {
            error = $"最多保留 {MaxLayouts} 个布局";
            return false;
        }

        var document = new CardLayoutDocument { Version = 1, Layouts = layouts };
        string text;
        try
        {
            text = Json.Serialize(document);
        }
        catch (Exception ex)
        {
            error = $"序列化布局失败：{ex.Message}";
            Log.Error("序列化布局失败", ex);
            return false;
        }

        lock (WriteSync)
        {
            AtomicFile.WriteResult result = AtomicFile.Write(FilePath, text, true);

            if (result.ReplaceError is not null)
                Log.Warn($"布局原子替换失败，回退到备份+覆盖: {result.ReplaceError.Message}");

            if (result.BackupError is not null)
            {
                error = "备份旧布局失败，已中止保存";
                Log.Error("备份旧布局失败，已中止保存（原文件未被覆盖）", result.BackupError);
                return false;
            }

            if (!result.Success)
            {
                error = result.Error is not null ? $"写入布局失败：{result.Error.Message}" : "写入布局失败：未知错误";
                Log.Warn(error);
                return false;
            }
        }

        return true;
    }

    /// <summary>从当前设置里的卡片生成一份快照（只含布局字段）。</summary>
    public static CardLayoutPreset Capture(string name, Settings settings)
    {
        var preset = new CardLayoutPreset
        {
            Name = (name ?? "").Trim(),
            SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };

        if (settings?.Cards is null) return preset;

        foreach (CardSettings card in settings.Cards)
        {
            if (card is null || string.IsNullOrWhiteSpace(card.Id)) continue;

            preset.Cards.Add(new CardLayoutEntry
            {
                Id = card.Id,
                Kind = card.Kind ?? "",
                Resident = card.Resident,
                Hotkey = card.Hotkey ?? "",
                Spacing = card.Spacing
            });
        }

        return preset;
    }

    /// <summary>
    /// 把布局应用到当前卡片：**只动顺序 / 常驻 / 热键 / 间距**，不增删卡片、不写 Content/Extras。
    ///
    /// 规则：
    /// · 按布局里的顺序排列仍然存在的卡片；
    /// · 布局里记录但当前已删除的 Id 直接忽略，并在 message 里说明张数；
    /// · 布局里没有的现有卡片保留，按原来的相对顺序排在后面（绝不因为恢复布局而删卡）；
    /// · 卡片的 Kind 不被改写（Id/Kind 是身份，不是布局）。
    /// </summary>
    public static bool Apply(CardLayoutPreset preset, Settings settings, out string message)
    {
        message = "";

        if (preset?.Cards is null || preset.Cards.Count == 0)
        {
            message = "这份布局里没有卡片，未做任何修改";
            return false;
        }

        if (settings?.Cards is null || settings.Cards.Count == 0)
        {
            message = "当前没有卡片，无法恢复布局";
            return false;
        }

        var byId = new Dictionary<string, CardSettings>(StringComparer.OrdinalIgnoreCase);
        foreach (CardSettings card in settings.Cards)
        {
            if (card is null || string.IsNullOrWhiteSpace(card.Id)) continue;
            if (!byId.ContainsKey(card.Id)) byId[card.Id] = card;
        }

        var ordered = new List<CardSettings>(settings.Cards.Count);
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int applied = 0;
        var missing = new List<string>();

        foreach (CardLayoutEntry entry in preset.Cards)
        {
            if (entry is null) continue;
            string id = (entry.Id ?? "").Trim();

            if (id.Length == 0 || !byId.TryGetValue(id, out CardSettings card))
            {
                missing.Add(string.IsNullOrWhiteSpace(entry.Kind) ? id : entry.Kind);
                continue;
            }

            // 同一 Id 在布局里重复出现时只认第一次，避免把卡片放两遍。
            if (!placed.Add(id)) continue;

            card.Resident = entry.Resident;
            card.Spacing = Math.Max(0, Math.Min(200, entry.Spacing));
            card.Hotkey = (entry.Hotkey ?? "").Trim();
            ordered.Add(card);
            applied++;
        }

        if (applied == 0)
        {
            message = $"布局「{preset.Name}」与当前卡片没有交集，未做任何修改";
            return false;
        }

        // 布局里没有的卡片：保留，按原相对顺序排在后面。
        foreach (CardSettings card in settings.Cards)
        {
            if (card is null) continue;
            string id = card.Id ?? "";
            if (id.Length > 0 && placed.Contains(id)) continue;
            ordered.Add(card);
        }

        // 保持 settings.Cards 的列表实例不换（插件可能持有同一引用的约定，AGENTS §6.2）。
        settings.Cards.Clear();
        settings.Cards.AddRange(ordered);

        var parts = new List<string> { $"已应用 {applied} 张卡片" };
        if (missing.Count > 0) parts.Add($"布局里的 {missing.Count} 张卡片当前不存在，已忽略");
        int extra = ordered.Count - applied;
        if (extra > 0) parts.Add($"布局外的 {extra} 张卡片保持原顺序排在后面");
        message = $"已恢复布局「{preset.Name}」：" + string.Join("；", parts);
        return true;
    }

    /// <summary>生成一个不重名的自动布局名（布局 1 / 布局 2 …）。</summary>
    public static string NextName(IReadOnlyList<CardLayoutPreset> layouts)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (layouts is not null)
        {
            foreach (CardLayoutPreset preset in layouts)
            {
                if (preset is not null && !string.IsNullOrWhiteSpace(preset.Name)) used.Add(preset.Name.Trim());
            }
        }

        for (int i = 1; i <= MaxLayouts + 1; i++)
        {
            string name = $"布局 {i}";
            if (!used.Contains(name)) return name;
        }

        return $"布局 {DateTime.Now:HHmmss}";
    }

    static List<CardLayoutPreset> TryParse(string text, ref string warning)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            warning = "布局文件是空的";
            return null;
        }

        CardLayoutDocument document;
        try
        {
            document = Json.Deserialize<CardLayoutDocument>(text);
        }
        catch (Exception ex)
        {
            warning = $"解析布局文件失败：{ex.Message}";
            return null;
        }

        if (document?.Layouts is null) return new List<CardLayoutPreset>();
        return document.Layouts;
    }

    /// <summary>读文本并做大小上限保护；读失败返回 null（由调用方决定是否回退 .bak）。</summary>
    static string ReadBounded(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            if (info.Length > MaxLayoutBytes)
            {
                Log.Warn($"布局文件过大，拒绝读取({path}，{info.Length} 字节)");
                return null;
            }
            return File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Log.Warn($"读取布局文件失败({path}): {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 把明显非法的条目清掉（空名 / 空 Id / 重复名），避免下拉出现空白项。
    ///
    /// A4-06：超上限以前是 if (result.Count >= MaxLayouts) break; 的静默截断——用户在旧版
    /// 或手改文件里多出来的布局会无声消失，且没有任何可见痕迹。现在把「丢弃了 N 条 + 原因」
    /// 累加进 warning（→ Load 的 out 参数 / LastLoadWarning → 设置窗状态行），落盘结构不变。
    /// </summary>
    static List<CardLayoutPreset> Sanitize(List<CardLayoutPreset> layouts, ref string warning)
    {
        var result = new List<CardLayoutPreset>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int unnamed = 0;
        int duplicated = 0;
        int overflow = 0;

        foreach (CardLayoutPreset preset in layouts)
        {
            if (preset is null) continue;

            string name = (preset.Name ?? "").Trim();
            if (name.Length == 0) { unnamed++; continue; }
            if (!names.Add(name)) { duplicated++; continue; }

            preset.Name = name;
            preset.Cards ??= new List<CardLayoutEntry>();
            preset.Cards.RemoveAll(entry => entry is null || string.IsNullOrWhiteSpace(entry.Id));

            // 继续扫完而不是 break：报告要写清「一共丢了几条」，半路退出只会低估。
            if (result.Count >= MaxLayouts) { overflow++; continue; }
            result.Add(preset);
        }

        var reasons = new List<string>(3);
        if (overflow > 0) reasons.Add($"超过 {MaxLayouts} 个上限，丢弃 {overflow} 个");
        if (duplicated > 0) reasons.Add($"名称重复，丢弃 {duplicated} 个");
        if (unnamed > 0) reasons.Add($"名称为空，丢弃 {unnamed} 个");
        if (reasons.Count > 0)
        {
            string dropped = "布局条目有丢弃：" + string.Join("；", reasons);
            warning = string.IsNullOrEmpty(warning) ? dropped : $"{warning}；{dropped}";
        }

        return result;
    }

    static string FormatSuffix(string warning) => string.IsNullOrEmpty(warning) ? "" : $"（{warning}）";
}
