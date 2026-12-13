#pragma once

#include "common.h"

namespace mp {

std::wstring ResolveInstallDir();
std::wstring ResolveDataDir();
std::wstring ResolveLogPath(const std::wstring& dataDir);

// 安装主流程（UI 线程之外调用；所有失败都已写日志并转成用户可读的 message）。
InstallResult RunInstallFlow();

// 真正执行卸载的进程（临时副本 --uninstall-run）。fromTempCopy 仅用于日志区分。
InstallResult RunUninstallFlow();

// --uninstall 入口：把自身复制到 %TEMP% 后启动临时副本，等待它删干净安装目录，再删副本。
int LaunchUninstallerCopy();

} // namespace mp
