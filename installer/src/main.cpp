#include "common.h"

#include "log.h"
#include "payload.h"
#include "runtime.h"
#include "setup.h"
#include "ui.h"
#include "util.h"
#include "version.h"

#include <cstdio>

namespace mp {

Options g_opt;

namespace {

ProgressSink g_sink = nullptr;
volatile LONG g_cancel = 0;

} // namespace

void SetProgressSink(ProgressSink sink)
{
    g_sink = sink;
}

void ReportProgress(int percent)
{
    if (percent < 0) percent = 0;
    if (percent > 100) percent = 100;
    if (g_sink != nullptr) g_sink(percent);
}

void RequestCancel()
{
    InterlockedExchange(&g_cancel, 1);
}

bool IsCancelRequested()
{
    return InterlockedCompareExchange(&g_cancel, 0, 0) != 0;
}

namespace {

const wchar_t* kUsage =
    L"MirrorpondHUD 镜潭一览 安装程序\n"
    L"\n"
    L"用法：MirrorpondHUD-Setup.exe [选项]\n"
    L"\n"
    L"安装选项：\n"
    L"  --silent                 静默安装，不显示窗口；结果只写日志与退出码\n"
    L"  --dir <路径>             安装目录（默认 %LocalAppData%\\Programs\\MirrorpondHUD）\n"
    L"  --data-dir <路径>        数据目录（默认 %LocalAppData%\\MirrorpondHUD，测试隔离用）\n"
    L"  --no-launch              安装完成后不启动应用\n"
    L"  --no-shortcut            不创建开始菜单/桌面快捷方式\n"
    L"  --no-registry            不写 HKCU 卸载注册项（测试隔离用）\n"
    L"  --runtime <exe>          指定本地 .NET 桌面运行时安装包（不下载）\n"
    L"  --runtime-sha256 <hex>   指定本地运行时安装包的 SHA256（可选，强校验）\n"
    L"  --self-contained <zip>   指定自带运行时的应用 ZIP；运行时装不上时装它\n"
    L"  --force-runtime-install  跳过“运行时已安装”判断，强制走运行时准备流程（测试用）\n"
    L"\n"
    L"卸载选项：\n"
    L"  --uninstall              卸载（保留用户数据目录）\n"
    L"\n"
    L"其他：\n"
    L"  --log <路径>             指定安装日志路径\n"
    L"  --ui-preview             只显示安装窗口，不做任何改动（自查用）\n"
    L"  --help                   显示本帮助\n"
    L"  --version                显示版本\n"
    L"\n"
    L"退出码：0 成功 / 1 一般失败 / 2 参数错误 / 3 缺运行时且无回退 / 4 解压失败 /\n"
    L"        5 写入失败 / 6 用户取消 / 7 SHA256 校验失败 / 8 运行时安装失败 /\n"
    L"        9 应用正在运行 / 10 已安装但启动失败\n"
    L"\n"
    L"日志：%LocalAppData%\\MirrorpondHUD\\install.log\n";

bool TakeValue(int argc, wchar_t** argv, int& i, std::wstring& out)
{
    if (i + 1 >= argc)
    {
        ConsoleWriteLine(std::wstring(L"参数缺少值：") + argv[i]);
        return false;
    }
    out = argv[++i];
    return true;
}

bool ParseCommandLine(int argc, wchar_t** argv, int& errorCode)
{
    errorCode = kExitOk;
    for (int i = 1; i < argc; ++i)
    {
        std::wstring arg = argv[i];
        std::wstring lowered = ToLower(arg);
        if (lowered == L"--silent")
            g_opt.silent = true;
        else if (lowered == L"--no-launch")
            g_opt.noLaunch = true;
        else if (lowered == L"--no-shortcut")
            g_opt.noShortcut = true;
        else if (lowered == L"--no-registry")
            g_opt.noRegistry = true;
        else if (lowered == L"--uninstall")
            g_opt.uninstall = true;
        else if (lowered == L"--uninstall-run")
            g_opt.uninstallRun = true;
        else if (lowered == L"--help" || lowered == L"-h" || lowered == L"-?" || lowered == L"/?")
            g_opt.help = true;
        else if (lowered == L"--version")
            g_opt.help = true; // 版本只是一行帮助的简化版，交给同一个分支
        else if (lowered == L"--ui-preview")
            g_opt.preview = true;
        else if (lowered == L"--force-runtime-install")
            g_opt.forceRuntime = true;
        else if (lowered == L"--dir")
        {
            if (!TakeValue(argc, argv, i, g_opt.dir)) return false;
        }
        else if (lowered == L"--data-dir")
        {
            if (!TakeValue(argc, argv, i, g_opt.dataDir)) return false;
        }
        else if (lowered == L"--log")
        {
            if (!TakeValue(argc, argv, i, g_opt.logPath)) return false;
        }
        else if (lowered == L"--runtime")
        {
            if (!TakeValue(argc, argv, i, g_opt.runtimePath)) return false;
        }
        else if (lowered == L"--runtime-sha256")
        {
            if (!TakeValue(argc, argv, i, g_opt.runtimeSha)) return false;
        }
        else if (lowered == L"--self-contained")
        {
            if (!TakeValue(argc, argv, i, g_opt.selfContained)) return false;
        }
        else
        {
            ConsoleWriteLine(std::wstring(L"未知参数：") + arg);
            ConsoleWriteLine(L"用 --help 查看可用参数。");
            errorCode = kExitBadArgs;
            return false;
        }
    }
    if (g_opt.uninstall && g_opt.uninstallRun)
    {
        ConsoleWriteLine(L"--uninstall 与 --uninstall-run 不能同时使用。");
        errorCode = kExitBadArgs;
        return false;
    }
    return true;
}

std::wstring ModeLabel()
{
    if (g_opt.uninstallRun) return L"uninstall-run";
    if (g_opt.uninstall) return L"uninstall";
    if (g_opt.preview) return L"preview";
    return g_opt.silent ? L"install-silent" : L"install";
}

} // namespace

int RunSilentInstall()
{
    InstallResult result = RunInstallFlow();
    ConsoleWriteLine(result.message);
    return result.code;
}

int RunSilentUninstall()
{
    int code = LaunchUninstallerCopy();
    if (code == kExitOk)
    {
        ConsoleWriteLine(L"卸载完成，用户数据已保留。");
    }
    else
    {
        ConsoleWriteLine(L"卸载失败（退出码 " + std::to_wstring(code) + L"），详见 install.log。");
    }
    return code;
}

int RunMain(int argc, wchar_t** argv)
{
    int parseError = kExitOk;
    bool parsed = ParseCommandLine(argc, argv, parseError);

    if (!parsed)
    {
        if (g_opt.silent) g_log.Open(ResolveLogPath(ResolveDataDir()), L"参数错误");
        return parseError;
    }

    EnsureConsoleAttached();

    if (g_opt.help)
    {
        ConsoleWriteLine(kUsage);
        return kExitOk;
    }

    // 预览模式不建立任何目录（截图自查不应该留下数据目录）。
    if (!g_opt.preview)
    {
        CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        std::wstring dataDir = ResolveDataDir();
        std::wstring logPath = ResolveLogPath(dataDir);
        std::wstring banner = L"MirrorpondHUD " + std::wstring(MIRRORPOND_VERSION) + L" 安装器 mode=" +
                              ModeLabel() + L" exe=" + ExePath();
        if (!g_log.Open(logPath, banner))
        {
            // 日志写不出来不是致命的（%TEMP% 有兜底），但不能阻断安装；UI 会显示日志路径。
        }
        g_log.Info(L"startup", L"silent=" + std::to_wstring(g_opt.silent ? 1 : 0) +
                                   L" installDir=" + ResolveInstallDir());
    }
    else
    {
        CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    }

    int code = kExitOk;
    if (g_opt.uninstallRun)
    {
        InstallResult result = RunUninstallFlow();
        ConsoleWriteLine(result.message);
        code = result.code;
    }
    else if (g_opt.uninstall)
    {
        code = g_opt.silent ? RunSilentUninstall() : RunUi();
    }
    else if (g_opt.preview)
    {
        code = RunUi();
    }
    else if (g_opt.silent)
    {
        code = RunSilentInstall();
    }
    else
    {
        code = RunUi();
    }

    if (g_log.opened())
    {
        g_log.Info(L"exit", L"code=" + std::to_wstring(code));
    }
    CoUninitialize();
    return code;
}

} // namespace mp

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int)
{
    int argc = 0;
    wchar_t** argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    int code = mp::RunMain(argc, argv);
    if (argv != nullptr) LocalFree(argv);
    return code;
}
