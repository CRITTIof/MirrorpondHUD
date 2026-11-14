using System;
using System.IO;
using System.Security;

namespace MirrorpondHUD.Core;

/// <summary>
/// 「这个目录能不能写」的唯一实现（W2-10）。
/// 以前 <see cref="Log"/> 选日志目录、ConfigStore 选设置文件目录各写了一份探针，
/// 连探针文件名都不一样；行为相同但改一处容易忘另一处，所以收敛成一处、另一个调用。
/// internal：只有宿主需要它（InternalsVisibleTo("MirrorpondHUD")），插件不参与目录选址，不进插件 ABI。
/// </summary>
internal static class DirectoryProbe
{
    /// <summary>
    /// 在目标目录建一个临时文件再删掉。任何失败（含路径非法、盘符不存在）都算「不可写」：
    /// 这是判定结果而非错误，调用方会降级到下一个候选目录并把最终位置记进日志。
    /// 这里刻意不写日志——<see cref="Log"/> 自己的目录选址也走这里，记日志会绕回来递归。
    /// </summary>
    public static bool CanWrite(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;

        try
        {
            string probe = Path.Combine(dir, $".write-probe-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException
                                      or UnauthorizedAccessException
                                      or SecurityException
                                      or NotSupportedException
                                      or ArgumentException)
        {
            // 只读盘 / 权限不足 / 网络盘抖动 / 路径非法：都按「不可写」处理。
            return false;
        }
    }
}
