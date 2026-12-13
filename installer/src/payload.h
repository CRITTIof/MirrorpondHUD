#pragma once

#include "common.h"

namespace mp {

// 把 RC 里内嵌的 payload.zip 写到 destZip（RCDATA -> 文件）。
bool ExtractEmbeddedPayload(const std::wstring& destZip, std::wstring& err);

// 用 %SystemRoot%\System32\tar.exe -xf 解压 ZIP。刻意不用 PowerShell/Expand-Archive：
// 依赖外部策略与执行语言，且启动成本高；tar.exe 从 Win10 1803 起是系统自带。
bool ExtractZipWithTar(const std::wstring& zipPath, const std::wstring& destDir, DWORD& tarExit,
                       std::wstring& err);

} // namespace mp
