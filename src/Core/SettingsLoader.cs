using System;
using System.Collections.Generic;
using System.Globalization;

namespace MirrorpondHUD.Core;

/// <summary>
/// 设置 JSON 读取。2.14.7 起不再按版本链迁移历史 Schema：
/// 只接受当前 <see cref="Settings.CurrentSchemaVersion"/>（以及缺版本号的当前格式）；
/// 例外是 2.24.0 的 v6→v7 一次性迁移（玻璃模糊字段合并 / GlassMode 更名 DesktopFeed /
/// 移除 Chat 模式别名，见 <see cref="MigrateV6ToV7"/>）、2.52 的 v7→v8 迁移
/// （外观参数改为外观包快照唯一 owner、历史外观 id 归一，见 <see cref="MigrateV7ToV8"/>），
/// 以及显示模式三态化后的旧 Overlay.Topmost 映射
/// （见 <see cref="ApplyDisplayModeMigration"/>，不升 SchemaVersion）。
/// 更旧的版本按损坏处理，由 ConfigStore 备份后使用默认设置；更高版本只读加载，避免降级覆盖。
/// </summary>
internal static class SettingsLoader
{
    public static Settings Load(string json, out bool needsSave, out bool corrupted) => Load(json, out needsSave, out corrupted, out var future);

    public static Settings Load(string json, out bool needsSave, out bool corrupted, out bool futureVersion)
    {
        needsSave = false;
        corrupted = false;
        futureVersion = false;

        if (!TryReadRoot(json, out var root) ||
            !TryReadVersion(root, out var version, out var hasVersion))
        {
            corrupted = true;
            Log.Warn("设置文件不是合法的 JSON 对象，按损坏处理");
            return new Settings();
        }

        try
        {
            if (hasVersion && version > Settings.CurrentSchemaVersion)
            {
                Settings future = Json.Deserialize<Settings>(json);
                if (future is null) throw new InvalidOperationException("设置根对象为空");
                futureVersion = true;
                Log.Warn($"设置来自更高 SchemaVersion {version}，只读加载，拒绝覆盖");
                return future;
            }

            if (hasVersion && version < Settings.CurrentSchemaVersion)
            {
                // 2.24.0 的唯一例外：v6 → v7 一次性迁移（字段合并 + 更名 + Chat 别名）。
                // 必须先把迁移后的 root 重新序列化再反序列化——原 json 里的旧键仍然存在，
                // 直接用原 json 会让被删掉的字段继续参与绑定（多套模糊参数并存）。
                if (version == 6)
                {
                    // v6 同样是 bool Topmost，三态化迁移必须早于序列化，随 v6→v7 一起落盘。
                    ApplyDisplayModeMigration(root);
                    // v6 文件会一路升到当前版本；视觉字段同样交给启动重放，这里只归一外观 id。
                    MigrateAppearanceIdentity(root);
                    string migratedJson = MigrateV6ToV7(root);
                    Settings migrated = Json.Deserialize<Settings>(migratedJson);
                    if (migrated is null) throw new InvalidOperationException("设置根对象为空");

                    needsSave = true;
                    Log.Info($"设置已从 SchemaVersion 6 迁移到 {Settings.CurrentSchemaVersion}：玻璃模糊合并为 BlurRadius / BlurFps，GlassMode 归一为 DesktopFeed / Compat / System，Chat 模式别名改为 Context，外观参数改为外观包快照");
                    return migrated;
                }

                // 2.52：v7 → v8。外观参数从「增量可残留」改为「外观包快照唯一 owner」，
                // 旧 id（endfield 族 / 空 / 未知）归一到 modern；视觉字段本身由启动重放写入。
                if (version == 7)
                {
                    ApplyDisplayModeMigration(root);
                    MigrateV7ToV8(root);
                    Settings migrated = Json.Deserialize<Settings>(Json.Serialize(root));
                    if (migrated is null) throw new InvalidOperationException("设置根对象为空");

                    needsSave = true;
                    Log.Info($"设置已从 SchemaVersion 7 迁移到 {Settings.CurrentSchemaVersion}：外观包 id 归一（arknights / wuling 保留，其余 → {AppearanceCatalog.DefaultId}），视觉字段按包快照在启动时重放");
                    return migrated;
                }

                // 不再做 0/1/2/3/4/5 → 6/7/8 的迁移；旧文件直接备份后用默认设置。
                corrupted = true;
                Log.Warn($"旧 SchemaVersion {version} 已不再支持（当前 {Settings.CurrentSchemaVersion}），按损坏处理");
                return new Settings();
            }

            // 旧配置只有 bool Topmost、没有 DisplayMode：直接在原 JSON 上反序列化会静默忽略旧键，
            // 把“仅桌面”悄悄变成默认的“置顶”。先在 root 上改写键，再按改写后的 JSON 反序列化。
            bool displayModeMigrated = ApplyDisplayModeMigration(root);
            Settings current = displayModeMigrated
                ? Json.Deserialize<Settings>(Json.Serialize(root))
                : Json.Deserialize<Settings>(json);
            if (current is null) throw new InvalidOperationException("设置根对象为空");

            if (displayModeMigrated) needsSave = true;

            if (!hasVersion)
            {
                needsSave = true;
                Log.Warn("设置缺少 SchemaVersion，按当前格式补写版本号");
            }

            return current;
        }
        catch (Exception ex)
        {
            corrupted = true;
            needsSave = false;
            futureVersion = false;
            Log.Warn($"设置解析失败，按损坏处理: {ex.Message}");
            return new Settings();
        }
    }

    /// <summary>
    /// v6 → v7 一次性迁移（2.24.0）。返回迁移后的 JSON 文本，调用方必须用它重新反序列化。
    ///
    /// 1) 玻璃模糊：v6 有 AcrylicBlur / AcrylicFps（兼容取样）与 GlassBlur / GlassFps（桌面取样）两套，
    ///    按旧 GlassMode 选一套合并到 BlurRadius / BlurFps（桌面模式缺省 18 / 10，其余 12 / 15）；
    /// 2) GlassMode：Dwm / Acrylic 等旧值归一为 DesktopFeed，Compat 族保持 Compat，其余回落 System；
    /// 3) Chat：Cards[].Extras.chat.Mode 的 continuous / poll / polling 改写成 Context，其余值原样保留；
    /// 4) 删掉 Style 里的四个旧模糊键，SchemaVersion 写成当前版本。
    /// </summary>
    static string MigrateV6ToV7(Dictionary<string, object> root)
    {
        Dictionary<string, object> style = GetMap(root, "Style");
        if (style is not null)
        {
            string oldMode = GetString(style, "GlassMode");
            bool desktop = IsDesktopGlassMode(oldMode);

            style["BlurRadius"] = ReadInt(style, desktop ? "GlassBlur" : "AcrylicBlur", desktop ? 18 : 12);
            style["BlurFps"] = ReadInt(style, desktop ? "GlassFps" : "AcrylicFps", desktop ? 10 : 15);
            style["GlassMode"] = Settings.NormalizeGlassMode(oldMode);

            // C-24：两套模糊参数合并时，被丢弃的那一套以前完全静默。
            var dropped = new List<string>();
            foreach (string key in new[] { "AcrylicBlur", "AcrylicFps", "GlassBlur", "GlassFps" })
            {
                if (style.TryGetValue(key, out object value) && value is not null)
                    dropped.Add($"{key}={value}");
            }
            Log.Info($"Schema v6→v7：GlassMode={oldMode} 合并为 BlurRadius={style["BlurRadius"]}, BlurFps={style["BlurFps"]}；" +
                     (dropped.Count == 0 ? "没有旧模糊键需要丢弃" : $"丢弃 {string.Join(", ", dropped)}"));

            RemoveKey(style, "AcrylicBlur");
            RemoveKey(style, "AcrylicFps");
            RemoveKey(style, "GlassBlur");
            RemoveKey(style, "GlassFps");
        }

        List<object> cards = GetList(root, "Cards");
        if (cards is not null)
        {
            foreach (object node in cards)
            {
                Dictionary<string, object> card = node as Dictionary<string, object>;
                if (card is null) continue;

                Dictionary<string, object> extras = GetMap(card, "Extras");
                if (extras is null) continue;

                string chatKey = FindKey(extras, "chat");
                if (chatKey is null) continue;

                Dictionary<string, object> chat = extras[chatKey] as Dictionary<string, object>;
                if (chat is null) continue;

                string modeKey = FindKey(chat, "Mode");
                if (modeKey is null) continue;

                string mode = chat[modeKey] as string;
                switch ((mode ?? "").Trim().ToLowerInvariant())
                {
                    case "continuous":
                    case "poll":
                    case "polling":
                        // 2.24.0 起运行期只认 Context；旧别名在这里一次性改写，
                        // 之后 ChatSettings.NormalizeMode 不再兼容这些值。
                        chat[modeKey] = "Context";
                        break;
                }
            }
        }

        SetSchemaVersion(root);

        return Json.Serialize(root);
    }

    /// <summary>
    /// v7 → v8 一次性迁移（2.52）。外观参数改由外观包快照唯一拥有（设计文档 §7）：
    /// 这里只把 id 归一，60+ 个视觉字段交给 <see cref="AppearanceStartup.Reapply"/> 按现代包快照重放。
    ///
    /// 为什么不在 JSON 里逐字段重写：这些字段的默认值 = 现代包基线，两处各写一遍迟早漂移；
    /// 重放走的是与「切包 / 启动」同一条代码路径，迁移结果与手动切包逐字段一致，自检也只需断言一处。
    /// </summary>
    static void MigrateV7ToV8(Dictionary<string, object> root)
    {
        MigrateAppearanceIdentity(root);
        SetSchemaVersion(root);
    }

    /// <summary>
    /// 外观 id 归一（§7.1 方案 A）：卡片层 <c>Style.AppearanceId</c> 与设置页
    /// <c>Behavior.SettingsAppearanceId</c> 都写。只有两个风格化包（arknights / wuling）原样保留，
    /// endfield 族 / 空串（历史上代表自定义）/ 未知 id 一律落到默认包；
    /// 因为 v8 的字段默认值已是现代包，保留旧 id 会得到「现代数值 + 旧 id」的错位身份。
    /// </summary>
    static bool MigrateAppearanceIdentity(Dictionary<string, object> root)
    {
        bool changed = false;
        string before = "";

        Dictionary<string, object> style = GetMap(root, "Style");
        if (style is not null)
        {
            before = GetString(style, "AppearanceId");
            string id = MigrateAppearanceId(before);
            if (!string.Equals(before, id, StringComparison.Ordinal))
            {
                style[FindKey(style, "AppearanceId") ?? "AppearanceId"] = id;
                changed = true;
            }
        }

        Dictionary<string, object> behavior = GetMap(root, "Behavior");
        if (behavior is not null)
        {
            string raw = GetString(behavior, "SettingsAppearanceId");
            if (before.Length == 0) before = raw;
            string id = MigrateAppearanceId(raw);
            if (!string.Equals(raw, id, StringComparison.Ordinal))
            {
                behavior[FindKey(behavior, "SettingsAppearanceId") ?? "SettingsAppearanceId"] = id;
                changed = true;
            }
        }

        if (changed)
            Log.Info($"Schema v7→v8：外观包 id「{before}」→ 内置包（arknights / wuling 保留，其余 {AppearanceCatalog.DefaultId}）");

        return changed;
    }

    static string MigrateAppearanceId(string raw)
    {
        string id = AppearanceCatalog.NormalizeId(raw);
        if (string.Equals(id, "arknights", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "wuling", StringComparison.OrdinalIgnoreCase))
            return id;

        return AppearanceCatalog.DefaultId;
    }

    static void SetSchemaVersion(Dictionary<string, object> root) =>
        root[FindKey(root, "SchemaVersion") ?? "SchemaVersion"] = Settings.CurrentSchemaVersion;

    /// <summary>
    /// 旧 Overlay.Topmost（bool，两项时代）映射成三态 DisplayMode。
    /// 只在“有旧键、没有新键”时改写：用户已经选过普通模式后不能被旧值再覆盖回去；
    /// false 对应旧的“仅桌面”，true（含无法解析的值）对应“置顶”。改完删旧键并让调用方落盘，
    /// 否则每次启动都会重新命中这条迁移，日志和 needsSave 一直重复。
    /// 不升 SchemaVersion：v7→v8 会把所有现有 v7 配置按“更高版本只读”/“旧版本损坏”挡掉。
    /// </summary>
    static bool ApplyDisplayModeMigration(Dictionary<string, object> root)
    {
        Dictionary<string, object> overlay = GetMap(root, "Overlay");
        if (overlay is null) return false;

        string topmostKey = FindKey(overlay, "Topmost");
        if (topmostKey is null) return false;

        // DisplayMode 已经写成非空字符串时说明用户选过三态，旧 Topmost 只是没删干净的残留，
        // 不能再拿它覆盖；空字符串 / null 视为“没选过”，仍按旧值迁移。
        string displayKey = FindKey(overlay, "DisplayMode");
        if (displayKey is not null && overlay[displayKey] is string existing && !string.IsNullOrWhiteSpace(existing))
            return false;

        object raw = overlay[topmostKey];
        bool? topmost = ReadBool(raw);
        string mode = topmost == false ? Settings.DisplayModeDesktop : Settings.DisplayModeTopmost;

        // 键名大小写可能被手改过，写回已有键而不是再造一个同名不同大小写的键。
        overlay[displayKey ?? "DisplayMode"] = mode;
        overlay.Remove(topmostKey);

        // 手改成 "false"/0 之类也算有效输入；完全无法解析时按历史默认（置顶）处理并留痕。
        if (topmost is null)
            Log.Warn($"设置迁移：旧 Overlay.Topmost 的值 {raw} 无法解析为布尔值，显示模式按置顶处理");
        Log.Info($"设置迁移：旧 Overlay.Topmost={(topmost is null ? "未知" : topmost.Value.ToString())} 映射为显示模式 {mode}");
        return true;
    }

    /// <summary>JSON 里的布尔可能被手改成字符串或数字；读不出返回 null，交给调用方决定回落。</summary>
    static bool? ReadBool(object raw)
    {
        if (raw is bool value) return value;
        if (raw is string text && bool.TryParse(text.Trim(), out bool parsed)) return parsed;
        if (raw is double number && !double.IsNaN(number) && !double.IsInfinity(number)) return number != 0;
        if (raw is int integer) return integer != 0;
        if (raw is long longValue) return longValue != 0;
        return null;
    }

    /// <summary>v6 的桌面取样模式（Dwm 及其更早别名）；System / Compat / 缺省都按兼容取样那一套取值。</summary>
    static bool IsDesktopGlassMode(string mode)
    {
        switch ((mode ?? "").Trim().ToLowerInvariant())
        {
            case "dwm":
            case "acrylic":
            case "desktop":
            case "multiwindow":
            case "multi-window":
            case "desktopfeed":
            case "desktop-feed":
                return true;
            default:
                return false;
        }
    }

    /// <summary>按字段名找键：先精确匹配，再忽略大小写（手改配置可能改了大小写）。</summary>
    static string FindKey(Dictionary<string, object> map, string key)
    {
        if (map is null || key is null) return null;
        if (map.ContainsKey(key)) return key;

        foreach (string existing in map.Keys)
        {
            if (string.Equals(existing, key, StringComparison.OrdinalIgnoreCase)) return existing;
        }
        return null;
    }

    static void RemoveKey(Dictionary<string, object> map, string key)
    {
        string actual = FindKey(map, key);
        if (actual is not null) map.Remove(actual);
    }

    static Dictionary<string, object> GetMap(Dictionary<string, object> map, string key)
    {
        string actual = FindKey(map, key);
        if (actual is null) return null;
        return map[actual] as Dictionary<string, object>;
    }

    static List<object> GetList(Dictionary<string, object> map, string key)
    {
        string actual = FindKey(map, key);
        if (actual is null) return null;
        return map[actual] as List<object>;
    }

    static string GetString(Dictionary<string, object> map, string key)
    {
        string actual = FindKey(map, key);
        if (actual is null) return "";
        string value = map[actual] as string;
        return value is null ? "" : value;
    }

    /// <summary>读旧配置里的整数（JSON 数字解析成 double，手改也可能是字符串）；缺失 / 非法回落默认值。</summary>
    static int ReadInt(Dictionary<string, object> map, string key, int fallback)
    {
        string actual = FindKey(map, key);
        if (actual is null) return fallback;

        object raw = map[actual];
        double value;
        if (raw is double) value = (double)raw;
        else if (raw is int) value = (int)raw;
        else if (raw is long) value = (long)raw;
        else if (raw is float) value = (float)raw;
        else if (raw is string)
        {
            if (!double.TryParse((string)raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return fallback;
        }
        else
        {
            return fallback;
        }

        // v6 的 GlassBlur / GlassFps 是 int，手改偶尔会写小数或超大数；夹到 int 范围后再四舍五入。
        if (double.IsNaN(value) || double.IsInfinity(value) ||
            value < int.MinValue || value > int.MaxValue)
            return fallback;

        return (int)Math.Round(value);
    }

    static bool TryReadRoot(string json, out Dictionary<string, object> root)
    {
        root = null;
        try
        {
            root = Json.Parse(json) as Dictionary<string, object>;
            return root is not null;
        }
        catch
        {
            return false;
        }
    }

    static bool TryReadVersion(Dictionary<string, object> root, out int version, out bool hasVersion)
    {
        version = 0;
        hasVersion = false;

        // 大小写必须与其它字段一致地忽略（FindKey 的注释说明手改配置可能改了大小写）。
        // 这里曾直接用字典精确取键：键写成 "schemaversion" 时 hasVersion=false，
        // 会绕过「更高版本只读」保护，随后被自动落盘重写成当前版本。
        string key = FindKey(root, "SchemaVersion");
        if (key is null || root[key] is null)
            return true;

        object raw = root[key];

        hasVersion = true;
        try
        {
            double value = Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (double.IsNaN(value) || double.IsInfinity(value) ||
                value < 0 || value > 1_000_000)
                return false;

            version = (int)Math.Round(value);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
