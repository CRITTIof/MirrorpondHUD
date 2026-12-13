#pragma once

// 安装器公共定义：Win32 头、退出码、命令行选项、进度/取消通道。
// 纯 Win32 + 标准库，不引入任何第三方库（AGENTS 零依赖；C++ 工具链只是构建期依赖）。

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define _WIN32_WINNT 0x0A00

#include <windows.h>
#include <objbase.h>
#include <shellapi.h>
#include <shlobj.h>

#include <cstdint>
#include <string>
#include <vector>

namespace mp {

// 退出码与设计文档 §12 一一对应；测试与批处理只看这个值。
enum ExitCode : int
{
    kExitOk = 0,           // 成功（可能带 WARN）
    kExitFail = 1,         // 未归类的一般失败
    kExitBadArgs = 2,      // 参数错误
    kExitNoRuntime = 3,    // 运行时缺失且无回退
    kExitExtractFailed = 4,// payload 解压失败（含缺少 tar.exe）
    kExitWriteFailed = 5,  // 文件/目录写入失败
    kExitCancelled = 6,    // 用户取消
    kExitHashMismatch = 7, // SHA256 校验失败
    kExitRuntimeFailed = 8,// 运行时安装失败/被拒绝且无回退
    kExitAppRunning = 9,   // 应用正在运行，文件被占用
    kExitLaunchFailed = 10 // 已安装但启动失败
};

struct Options
{
    bool silent = false;
    bool noLaunch = false;
    bool noShortcut = false;
    bool noRegistry = false;   // 测试隔离：不写 HKCU 卸载项
    bool uninstall = false;    // 卸载入口（会先把自己复制到 %TEMP% 再执行）
    bool uninstallRun = false; // 临时副本内部使用：真正执行卸载
    bool help = false;
    bool preview = false;      // 只显示窗口，不做改动（截图/自查）
    bool forceRuntime = false; // 测试：跳过“已装”快速路径，强制走运行时准备流程
    std::wstring dir;          // --dir 安装目录
    std::wstring dataDir;      // --data-dir 数据目录（测试隔离）
    std::wstring logPath;      // --log 日志路径
    std::wstring runtimePath;  // --runtime 显式运行时安装包
    std::wstring runtimeSha;   // --runtime-sha256 显式哈希
    std::wstring selfContained;// --self-contained 自带运行时 ZIP
};

// 全局选项（main 解析后只读使用；UI 线程与安装线程都只读）。
extern Options g_opt;

// 进度与取消：安装线程写，UI 通过回调投递到窗口；silent 模式下回调为空。
typedef void (*ProgressSink)(int percent);
void SetProgressSink(ProgressSink sink);
void ReportProgress(int percent);

void RequestCancel();
bool IsCancelRequested();

// UI 与静默流程共用的结果结构：成功/失败都要能在界面上说清楚。
struct InstallResult
{
    int code = kExitOk;
    std::wstring message;  // 最终展示给用户的一句话
    std::wstring detail;   // 失败时的技术细节（同时已进日志）
};

} // namespace mp
