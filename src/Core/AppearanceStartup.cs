using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 启动重放（外观包三层 Schema §5.4）。外观包是「快照唯一 owner」：
/// 只要 <see cref="StyleSettings.AppearanceId"/> 指向一个内置包，启动时就把该包的快照整块写回，
/// 用户手改过的视觉字段会被覆盖回包值——这是 I2（幂等）的代价，也是「包」这个概念的语义。
///
/// 三条边界（不要放宽）：
/// 1. 空 id = 用户显式改成「自定义」，不重放，也不能把默认包偷偷塞回去；
/// 2. 找不到包（安装不完整 / 手改 id）= Warn 后按自定义加载，不猜一个包替换用户外观；
/// 3. 只写视觉字段（<see cref="AppearanceBaseline.Apply"/>），布局 / 卡片 / 热键 / 行为数据原样。
///
/// 调用点：<see cref="ConfigStore"/> 加载收尾、截图前（<c>--screenshot-*</c> 用的是同一棵设置树），
/// 以及切包（<see cref="AppearanceRuntime.TryApply"/>）——三处共用快照，所以行为一致。
/// </summary>
public static class AppearanceStartup
{
    /// <summary>重放并返回被改动的字段名（空表 = 已经与包一致，或无需重放）。</summary>
    public static List<string> Reapply(Settings settings)
    {
        var changed = new List<string>();
        if (settings?.Style is null) return changed;

        string raw = (settings.Style.AppearanceId ?? "").Trim();
        if (raw.Length == 0) return changed;

        string id = AppearanceCatalog.NormalizeId(raw);
        AppearancePack pack = AppearanceCatalog.Find(id);
        if (pack is null || pack.StyleSnapshot is null
            || !string.Equals(pack.Id, id, StringComparison.OrdinalIgnoreCase))
        {
            Log.Warn($"外观包「{raw}」找不到（或主题资源缺失），按自定义外观加载，不做启动重放");
            return changed;
        }

        changed.AddRange(AppearanceBaseline.Apply(
            settings, pack.StyleSnapshot, pack.CliSnapshot, pack.CornerRadius, pack.Shadow));

        settings.Style.AppearanceId = pack.Id;
        settings.Style.ThemeName = pack.Name;

        if (changed.Count > 0)
        {
            List<string> preview = changed.GetRange(0, Math.Min(8, changed.Count));
            string suffix = changed.Count > preview.Count ? " 等" : "";
            Log.Info($"外观包「{pack.Name}」在启动时重置了 {changed.Count} 个字段：{string.Join("、", preview)}{suffix}");
        }

        return changed;
    }
}
