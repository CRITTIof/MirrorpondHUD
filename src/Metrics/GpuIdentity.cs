using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Core;

/// <summary>
/// 多 GPU 序号口径的唯一入口（A4-04）。
///
/// 背景：同一个 <c>Settings.Data.GpuIndex</c> 被三处按不同含义消费，稍不注意就会「设置页选第 1 张，
/// 指标卡显示第 2 张」：
/// 1) 利用率（MetricEngine.SampleGpu）：把 PDH「GPU Engine」实例名里的 LUID 去重、按 LUID 字符串
///    排序后取第 index 个。同机多次运行稳定，但与物理插槽无关。
/// 2) nvidia-smi（NvidiaSmi.Parse）：过去直接按 CSV 行号取第 index 行。行号是 nvidia-smi 自己的
///    发现顺序，会被 CUDA_VISIBLE_DEVICES / MIG / 驱动重排改变，与 (1) 没有换算关系。
/// 3) 设置页下拉（SettingsDeviceCatalog.GetGpuOptions）：用 GetGpuCount() 的「LUID 去重个数」
///    生成「GPU 0/1/…」，序号含义与 (1) 相同，但文案里没有可核对的物理卡身份。
///
/// 本轮能做到的：把 (1)(3) 的 LUID 去重 + 排序收敛到本类；(2) 改为使用 nvidia-smi 自己返回的
/// index 列，序号不连续时 Warn，不再静默拿行号当卡号。
///
/// 仍未统一、且不能靠猜补齐的部分：
/// · 本机实测（GTX 1660 SUPER）：nvidia-smi 拒绝 --query-gpu=luid（"Field \"luid\" is not a
///   valid field to query."），只提供 pci.bus_id；而 DXGI 只给 LUID（DXGI_ADAPTER_DESC1），
///   LUID → bus id 的反查要经 DisplayConfig / SetupAPI，宿主目前没有这层封装；
/// · 设置页只有「GPU i」文案，用户无法核对 i 是哪张物理卡，改文案要同时动设置页目录（不在本次写域）；
/// · PDH 的 GPU Engine 实例只反映有活动的引擎，完全空转的卡可能不出现，所以 GetGpuCount() 与
///   nvidia-smi 的张数在极端情况下本来就可能不同——这也是不能拿两边张数互相校验的原因。
/// 在这些前提满足前，任何「看起来对齐了」的换算都是伪修。
/// </summary>
internal static class GpuIdentity
{
    /// <summary>
    /// 把 LUID 去重并按 LUID 字符串排序，得到稳定的 0..N-1 序号（忽略空值）。
    /// 排序而不是沿用 PDH 枚举顺序：枚举顺序会随进程 / 引擎增减变化，同一次运行里两次采样都可能不同。
    /// </summary>
    internal static List<string> OrderedLuids(IEnumerable<string> luids)
    {
        var ordered = new List<string>();
        if (luids is null) return ordered;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string luid in luids)
        {
            if (string.IsNullOrEmpty(luid)) continue;
            if (seen.Add(luid)) ordered.Add(luid);
        }

        ordered.Sort(StringComparer.OrdinalIgnoreCase);
        return ordered;
    }
}
