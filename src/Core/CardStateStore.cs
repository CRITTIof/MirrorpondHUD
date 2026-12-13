using System;
using System.IO;
using System.Text;

namespace MirrorpondHUD.Core;

/// <summary>
/// 每张卡片自己的状态文件（中转站的文件列表、画板的草稿……）。
///
/// 位置：<c>&lt;settings.json 所在目录&gt;\cards\&lt;卡片 Id&gt;\</c>——和配置一起便携，
/// 不塞进 <c>settings.json</c>（否则配置越读越大，还会和 Normalize 打架）。
/// 写入走「临时文件 + 替换」，中途崩溃不会留下半个文件。
/// </summary>
public static class CardStateStore
{
    static readonly object WriteSync = new();
    // 状态文件只可能是小 JSON；超过 4MB 视为异常，避免一次读爆内存（C-12）。
    const long MaxStateBytes = 4 * 1024 * 1024;
    /// <summary>这张卡片的状态目录（不存在时返回路径，不创建）。Id 非法时返回 null。</summary>
    public static string DirectoryFor(string cardId)
    {
        string id = SanitizeId(cardId);
        if (id is null) return null;

        string settings = ConfigStore.Path;
        string root = Path.Combine(Path.GetDirectoryName(settings) ?? ".", "cards");
        return Path.Combine(root, id);
    }

    /// <summary>读状态文件；主文件不存在或不是合法 JSON 时回退 .bak；都失败返回 null。</summary>
    public static string Read(string cardId, string fileName)
    {
        string path = Resolve(cardId, fileName);
        if (path is null) return null;

        try
        {
            if (File.Exists(path))
            {
                string text = ReadTextBounded(path);
                if (text is not null && LooksLikeJson(text, path)) return text;

                // A4-05：先隔离再读 .bak。只隔离「读到了但确认不是合法 JSON」的主文件：
                // 读不出来（IO 抖动、被杀软短暂占用）时不动它，把瞬时失败当成损坏去改名，
                // 风险比留着一个可能还能读的文件更大。隔离必须搬走主文件，否则下一次写入的
                // File.Replace 会把它顶成 .bak，覆盖刚用来恢复的好备份。
                if (text is not null) AtomicFile.QuarantineBroken(path);
                Log.Warn($"卡片状态主文件损坏，尝试 .bak({fileName})");
            }

            string backup = $"{path}.bak";
            if (File.Exists(backup))
            {
                string text = ReadTextBounded(backup);
                if (text is not null && LooksLikeJson(text, backup))
                {
                    Log.Warn($"已从卡片状态 .bak 恢复({fileName})");
                    return text;
                }
            }
            return null;
        }
        catch (Exception ex)
        {
            Log.Warn($"读取卡片状态失败({fileName}): {ex.Message}");
            return null;
        }
    }

    static bool LooksLikeJson(string text, string context)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            Json.Parse(text);
            return true;
        }
        catch (Exception ex)
        {
            // 返回 false 会让调用方回退 .bak；但"为什么不是合法 JSON"必须留痕，
            // 否则用户报"卡片状态没保存"时日志里只有一句笼统的"主文件损坏"。
            // context 带上具体文件（主文件 / .bak），便于定位是哪一个坏了。
            Log.Warn($"卡片状态不是合法 JSON({context}): {ex.Message}");
            return false;
        }
    }

    /// <summary>原子写状态文件（临时文件 + Replace），并保留上一版 .bak。</summary>
    public static bool Write(string cardId, string fileName, string text)
    {
        string path = Resolve(cardId, fileName);
        if (path is null) return false;

        lock (WriteSync)
        {
            return WriteCore(path, text);
        }
    }

    static bool WriteCore(string path, string text)
    {
        // 临时文件 → Replace（生成 .bak）→ 失败回退 Copy+Move 的细节统一在 AtomicFile；
        // 这里只保留卡片状态自己的日志上下文（文件名）。
        AtomicFile.WriteResult result = AtomicFile.Write(path, text, true);

        if (result.ReplaceError is not null)
            Log.Warn($"卡片状态原子替换失败，回退到备份+覆盖: {result.ReplaceError.Message}");

        if (result.BackupError is not null)
        {
            Log.Error($"卡片状态回退备份失败，已中止写入({fileNameOf(path)})", result.BackupError);
            return false;
        }

        if (!result.Success)
        {
            string message = result.Error is not null ? result.Error.Message : "未知错误";
            Log.Warn($"写入卡片状态失败({fileNameOf(path)}): {message}");
            return false;
        }

        return true;
    }

    static string fileNameOf(string path) => Path.GetFileName(path);

    /// <summary>删掉一个状态文件（连同 .bak；不存在也算成功）。</summary>
    public static bool Delete(string cardId, string fileName)
    {
        string path = Resolve(cardId, fileName);
        if (path is null) return false;

        try
        {
            // 与 Write 共用同一把写锁：删除落在 AtomicFile 的 Replace/.bak 之间时，
            // Replace 会失败、回退 Copy 又 FileNotFound，最后被误报成“备份失败”。
            lock (WriteSync)
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists($"{path}.bak")) File.Delete($"{path}.bak");
            }
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"删除卡片状态失败({fileName}): {ex.Message}");
            return false;
        }
    }

    static string Resolve(string cardId, string fileName)
    {
        string dir = DirectoryFor(cardId);
        if (dir is null || !IsSafeFileName(fileName)) return null;
        return Path.Combine(dir, fileName);
    }

    /// <summary>卡片 Id 只允许字母 / 数字 / 短横线 / 下划线；其余一律拒绝，避免路径穿越。</summary>
    static string SanitizeId(string cardId)
    {
        string id = (cardId ?? "").Trim();
        if (id.Length == 0 || id.Length > 64) return null;

        foreach (char c in id)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                      (c >= '0' && c <= '9') || c == '-' || c == '_';
            if (!ok) return null;
        }

        return id;
    }

    /// <summary>有上限地读文本；超限 / 读失败返回 null，由调用方回退 .bak。</summary>
    static string ReadTextBounded(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            if (info.Length > MaxStateBytes)
            {
                Log.Warn($"卡片状态文件过大，拒绝读取({path}，{info.Length} 字节)");
                return null;
            }
            return File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Log.Warn($"读取卡片状态文件失败({path}): {ex.Message}");
            return null;
        }
    }

    /// <summary>状态文件名：单层文件名，不含目录分隔符，也不允许 ".." 或 Windows 保留设备名。</summary>
    static bool IsSafeFileName(string fileName)
    {
        string name = (fileName ?? "").Trim();
        if (name.Length == 0 || name.Length > 100) return false;
        if (name == "." || name == "..") return false;

        if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0) return false;
        if (name.IndexOf(':') >= 0) return false;

        // CON / NUL / COM1 等保留设备名即使带扩展名也会被 Windows 解释成设备（C-12）。
        string stem = name.Split('.')[0].ToUpperInvariant();
        switch (stem)
        {
            case "CON":
            case "PRN":
            case "AUX":
            case "NUL":
            case "COM1":
            case "COM2":
            case "COM3":
            case "COM4":
            case "COM5":
            case "COM6":
            case "COM7":
            case "COM8":
            case "COM9":
            case "LPT1":
            case "LPT2":
            case "LPT3":
            case "LPT4":
            case "LPT5":
            case "LPT6":
            case "LPT7":
            case "LPT8":
            case "LPT9":
                return false;
        }
        return true;
    }
}
