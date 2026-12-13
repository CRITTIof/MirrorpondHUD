#pragma once

#include "common.h"

namespace mp {

// 非静默模式的安装窗口（白底、黑底白字主按钮）。返回进程退出码。
int RunUi();

// 静默模式/--help 的控制台输出：附着到父控制台，没有控制台时静默丢弃。
void EnsureConsoleAttached();
void ConsoleWriteLine(const std::wstring& line);

} // namespace mp
