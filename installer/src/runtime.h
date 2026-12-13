#pragma once

#include "log.h"

namespace mp {

struct RuntimeProbe
{
    bool found = false;
    std::wstring version;
    std::wstring source; // registry / dir
};

// 检测口径（设计文档 §3）：注册表 sharedfx\Microsoft.WindowsDesktop.App 下有 8.x 值，
// 或 %ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\8.* 目录存在。
RuntimeProbe ProbeDesktopRuntime();

struct RuntimePrepResult
{
    bool ok = false;
    int exitCode = kExitRuntimeFailed;
    std::wstring reason;   // 失败原因（已写日志，可直接给用户看）
    bool denied = false;   // 用户拒绝 UAC
    std::wstring usedExe;  // 实际使用的运行时安装包
};

// 保证 .NET 8 桌面运行时可用：本地显式/同目录安装包 → 固定 HTTPS 下载（SHA256 校验）→ 提权安装 → 复检。
RuntimePrepResult EnsureRuntime(const std::wstring& setupDir, const std::wstring& workDir);

// 同目录找 windowsdesktop-runtime-*-win-x64.exe（或 arm64，本轮只认 x64）；没有返回空。
std::wstring FindNearbyRuntimeInstaller(const std::wstring& setupDir);

} // namespace mp
