#include "setup.h"

#include "log.h"
#include "payload.h"
#include "runtime.h"
#include "util.h"
#include "version.h"

#include <shlobj.h>

#include <cstdio>

#pragma comment(lib, "advapi32.lib")

namespace mp {
namespace {

const wchar_t* kUninstallKey =
    L"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MirrorpondHUD";
const wchar_t* kAppDisplayName = L"MirrorpondHUD 镜潭一览";
const wchar_t* kPublisher = L"CRITTIof";
const wchar_t* kShortcutName = L"MirrorpondHUD.lnk";
const wchar_t* kAppExeName = L"MirrorpondHUD.exe";
const wchar_t* kMarkerName = L"installed.marker";

// 临时工作目录守卫：无论从哪条失败路径返回都清掉半成品。
struct WorkDirGuard
{
    std::wstring path;
    explicit WorkDirGuard(std::wstring p) : path(std::move(p)) {}
    ~WorkDirGuard()
    {
        if (!path.empty()) DeleteTree(path);
    }
    // 提前清理：workDir 现在放在安装目录里，不清掉会被算进 EstimatedSize。
    void Cleanup()
    {
        if (!path.empty())
        {
            DeleteTree(path);
            path.clear();
        }
    }
};

bool RegSetString(HKEY key, const wchar_t* name, const std::wstring& value)
{
    return RegSetValueExW(key, name, 0, REG_SZ, reinterpret_cast<const BYTE*>(value.c_str()),
                          static_cast<DWORD>((value.size() + 1) * sizeof(wchar_t))) == ERROR_SUCCESS;
}

bool WriteUninstallEntry(const std::wstring& installDir, const std::wstring& version, DWORD sizeKb,
                         std::wstring& err)
{
    HKEY key = nullptr;
    LSTATUS st = RegCreateKeyExW(HKEY_CURRENT_USER, kUninstallKey, 0, nullptr, 0, KEY_WRITE, nullptr,
                                 &key, nullptr);
    if (st != ERROR_SUCCESS)
    {
        err = L"无法创建卸载注册项（" + FormatWinError(st) + L"）";
        return false;
    }
    bool ok = true;
    ok = RegSetString(key, L"DisplayName", kAppDisplayName) && ok;
    ok = RegSetString(key, L"DisplayVersion", version) && ok;
    ok = RegSetString(key, L"Publisher", kPublisher) && ok;
    ok = RegSetString(key, L"InstallLocation", installDir) && ok;
    ok = RegSetString(key, L"DisplayIcon", JoinPath(installDir, kAppExeName) + L",0") && ok;
    ok = RegSetString(key, L"UninstallString",
                      QuoteArg(JoinPath(installDir, L"uninstall.exe")) + L" --uninstall") &&
         ok;
    ok = RegSetString(key, L"QuietUninstallString",
                      QuoteArg(JoinPath(installDir, L"uninstall.exe")) + L" --uninstall --silent") &&
         ok;
    DWORD estimated = sizeKb;
    ok = RegSetValueExW(key, L"EstimatedSize", 0, REG_DWORD, reinterpret_cast<const BYTE*>(&estimated),
                        sizeof(estimated)) == ERROR_SUCCESS &&
         ok;
    DWORD flags = 1;
    ok = RegSetValueExW(key, L"NoModify", 0, REG_DWORD, reinterpret_cast<const BYTE*>(&flags),
                        sizeof(flags)) == ERROR_SUCCESS &&
         ok;
    ok = RegSetValueExW(key, L"NoRepair", 0, REG_DWORD, reinterpret_cast<const BYTE*>(&flags),
                        sizeof(flags)) == ERROR_SUCCESS &&
         ok;
    RegCloseKey(key);
    if (!ok)
    {
        err = L"写入卸载注册项失败（" + FormatWinError(GetLastError()) + L"）";
    }
    return ok;
}

bool ReadInstallLocation(std::wstring& out)
{
    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, kUninstallKey, 0, KEY_READ, &key) != ERROR_SUCCESS) return false;
    wchar_t buf[1024] = {0};
    DWORD len = sizeof(buf);
    DWORD type = 0;
    LSTATUS st = RegQueryValueExW(key, L"InstallLocation", nullptr, &type,
                                  reinterpret_cast<BYTE*>(buf), &len);
    RegCloseKey(key);
    if (st != ERROR_SUCCESS || type != REG_SZ) return false;
    out = buf;
    return !out.empty();
}

bool DeleteUninstallEntry(std::wstring& err)
{
    LSTATUS st = RegDeleteTreeW(HKEY_CURRENT_USER, kUninstallKey);
    if (st == ERROR_SUCCESS || st == ERROR_FILE_NOT_FOUND || st == ERROR_PATH_NOT_FOUND) return true;
    err = L"删除卸载注册项失败（" + FormatWinError(st) + L"）";
    return false;
}

bool CreateShellLink(const std::wstring& linkPath, const std::wstring& target,
                     const std::wstring& workingDir, const std::wstring& description,
                     const std::wstring& icon, std::wstring& err)
{
    IShellLinkW* link = nullptr;
    HRESULT hr = CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_IShellLinkW,
                                  reinterpret_cast<void**>(&link));
    if (FAILED(hr) || link == nullptr)
    {
        err = L"创建快捷方式对象失败";
        return false;
    }
    link->SetPath(target.c_str());
    link->SetWorkingDirectory(workingDir.c_str());
    link->SetDescription(description.c_str());
    if (!icon.empty()) link->SetIconLocation(icon.c_str(), 0);
    IPersistFile* persist = nullptr;
    bool ok = false;
    hr = link->QueryInterface(IID_IPersistFile, reinterpret_cast<void**>(&persist));
    if (SUCCEEDED(hr) && persist != nullptr)
    {
        EnsureDir(ParentDir(linkPath));
        ok = SUCCEEDED(persist->Save(linkPath.c_str(), TRUE));
        persist->Release();
    }
    link->Release();
    if (!ok) err = L"写入快捷方式失败：" + linkPath;
    return ok;
}

std::vector<std::wstring> ShortcutPaths()
{
    std::vector<std::wstring> out;
    std::wstring programs = KnownFolder(FOLDERID_Programs);
    if (!programs.empty()) out.push_back(JoinPath(programs, kShortcutName));
    std::wstring desktop = KnownFolder(FOLDERID_Desktop);
    if (!desktop.empty()) out.push_back(JoinPath(desktop, kShortcutName));
    return out;
}

// 逐层复制目录：目标已有同名文件一律保留（不覆盖用户当前配置/卡片状态），只补缺失项。
// 单层复制会漏掉卡状态里的嵌套目录，所以递归；深度上限防符号链接环。
void CopyTreeSkipExisting(const std::wstring& srcDir, const std::wstring& dstDir, int& copied,
                          int& skipped, int& failed, int depth)
{
    if (depth > 8) return;
    EnsureDir(dstDir);
    for (const std::wstring& entry : ListEntries(srcDir))
    {
        std::wstring src = JoinPath(srcDir, entry);
        std::wstring dst = JoinPath(dstDir, entry);
        if (DirExists(src))
        {
            CopyTreeSkipExisting(src, dst, copied, skipped, failed, depth + 1);
        }
        else if (FileExists(src))
        {
            if (FileExists(dst))
            {
                ++skipped;
                continue;
            }
            if (CopyFileTo(src, dst, false))
                ++copied;
            else
                ++failed;
        }
    }
}

// 便携版迁移：只在 Setup 同目录确实像便携版时逐项复制，目标已存在一律保留目标。
void MigratePortableData(const std::wstring& setupDir, const std::wstring& dataDir, int& migrated,
                         int& skipped, int& failed)
{
    migrated = 0;
    skipped = 0;
    failed = 0;
    if (setupDir.empty() || dataDir.empty() || EqualsNoCase(setupDir, dataDir)) return;
    if (!DirExists(setupDir)) return;

    EnsureDir(dataDir);
    const wchar_t* files[] = {L"settings.json", L"layouts.json"};
    for (const wchar_t* name : files)
    {
        std::wstring src = JoinPath(setupDir, name);
        if (!FileExists(src)) continue;
        std::wstring dst = JoinPath(dataDir, name);
        if (FileExists(dst))
        {
            ++skipped;
            g_log.Warn(L"migrate", std::wstring(name) + L" 已存在于数据目录，保留目标");
            continue;
        }
        if (CopyFileTo(src, dst, false))
        {
            ++migrated;
            g_log.Info(L"migrate", std::wstring(name) + L" 已复制到数据目录");
        }
        else
        {
            ++failed;
            g_log.Warn(L"migrate", std::wstring(name) + L" 复制失败，跳过");
        }
    }

    // cards/<id>/...：递归复制、逐文件 skip-existing，不删目标里多余文件。
    std::wstring srcCards = JoinPath(setupDir, L"cards");
    if (DirExists(srcCards))
    {
        int copied = 0;
        CopyTreeSkipExisting(srcCards, JoinPath(dataDir, L"cards"), copied, skipped, failed, 0);
        migrated += copied;
    }

    // plugins/<id>/：内置卡（builtin.*）随 payload 进程序目录，复制过来会触发重复 id 拒绝加载。
    std::wstring srcPlugins = JoinPath(JoinPath(setupDir, L"plugins"), L"cards");
    if (DirExists(srcPlugins))
    {
        std::wstring dstPlugins = JoinPath(JoinPath(dataDir, L"plugins"), L"cards");
        for (const std::wstring& entry : ListEntries(srcPlugins))
        {
            if (StartsWithNoCase(entry, L"builtin.")) continue;
            std::wstring srcSub = JoinPath(srcPlugins, entry);
            std::wstring dstSub = JoinPath(dstPlugins, entry);
            if (!DirExists(srcSub)) continue;
            if (DirExists(dstSub))
            {
                ++skipped;
                g_log.Warn(L"migrate", L"插件目录 " + entry + L" 已存在，保留目标");
                continue;
            }
            int copied = 0;
            CopyTreeSkipExisting(srcSub, dstSub, copied, skipped, failed, 0);
            if (copied > 0)
            {
                ++migrated;
                g_log.Info(L"migrate", L"插件 " + entry + L" 已复制");
            }
        }
    }

    if (migrated + skipped + failed > 0)
    {
        g_log.Write(L"INFO", L"migrate", L"ok", 0,
                    L"迁移 " + std::to_wstring(migrated) + L" 项，跳过 " +
                        std::to_wstring(skipped) + L" 项，失败 " + std::to_wstring(failed) + L" 项");
    }
}

std::wstring FindNearbySelfContained(const std::wstring& setupDir)
{
    for (const std::wstring& name : ListEntries(setupDir))
    {
        std::wstring lower = ToLower(name);
        if (lower.rfind(L"mirrorpondhud-", 0) != 0) continue;
        if (lower.size() < 4 || lower.substr(lower.size() - 4) != L".zip") continue;
        if (lower.find(L"selfcontained") == std::wstring::npos) continue;
        std::wstring full = JoinPath(setupDir, name);
        if (FileExists(full)) return full;
    }
    return std::wstring();
}

// 解压后清掉旧的 builtin.* 卡目录：payload 里是新版本，残留旧目录会变成重复 id。
void RemoveStaleBuiltinCards(const std::wstring& installDir)
{
    std::wstring cards = JoinPath(JoinPath(installDir, L"plugins"), L"cards");
    for (const std::wstring& entry : ListEntries(cards))
    {
        if (!StartsWithNoCase(entry, L"builtin.")) continue;
        std::wstring full = JoinPath(cards, entry);
        if (DirExists(full) && DeleteTree(full))
        {
            g_log.Info(L"cleanup", L"移除旧内置卡目录 " + entry);
        }
    }
}

void WriteMarker(const std::wstring& installDir, const std::wstring& flavor)
{
    std::wstring text =
        L"# MirrorpondHUD 安装标记：存在即表示“安装版”，数据/日志固定 %LocalAppData%\\MirrorpondHUD。\r\n"
        L"# 删除本文件会让程序按便携版处理（数据回到 exe 同目录）。\r\n"
        L"version=" + std::wstring(MIRRORPOND_VERSION) + L"\r\n"
        L"flavor=" + flavor + L"\r\n"
        L"installed_at=" + NowIso8601() + L"\r\n"
        L"install_dir=" + installDir + L"\r\n";
    std::wstring marker = JoinPath(installDir, kMarkerName);
    if (!WriteAllTextUtf8(marker, text, false))
    {
        g_log.Error(L"marker", kExitWriteFailed, L"写入 installed.marker 失败：" + marker);
    }
    else
    {
        g_log.Info(L"marker", L"已写入 installed.marker");
    }
}

} // namespace

std::wstring ResolveInstallDir()
{
    if (!g_opt.dir.empty())
    {
        std::wstring abs;
        if (MakeAbsolute(g_opt.dir, abs)) return abs;
        return g_opt.dir;
    }
    return JoinPath(JoinPath(LocalAppDataDir(), L"Programs"), L"MirrorpondHUD");
}

std::wstring ResolveDataDir()
{
    if (!g_opt.dataDir.empty())
    {
        std::wstring abs;
        if (MakeAbsolute(g_opt.dataDir, abs)) return abs;
        return g_opt.dataDir;
    }
    std::wstring fromEnv = EnvVar(L"MIRRORPONDHUD_DATA_DIR");
    if (!fromEnv.empty())
    {
        std::wstring abs;
        if (MakeAbsolute(fromEnv, abs)) return abs;
        return fromEnv;
    }
    return JoinPath(LocalAppDataDir(), L"MirrorpondHUD");
}

std::wstring ResolveLogPath(const std::wstring& dataDir)
{
    if (!g_opt.logPath.empty())
    {
        std::wstring abs;
        if (MakeAbsolute(g_opt.logPath, abs)) return abs;
        return g_opt.logPath;
    }
    return JoinPath(dataDir, L"install.log");
}

InstallResult RunInstallFlow()
{
    InstallResult result;
    std::wstring installDir = ResolveInstallDir();
    std::wstring dataDir = ResolveDataDir();
    std::wstring setupDir = ExeDirectory();
    g_log.Info(L"install", L"安装目录 " + installDir);
    g_log.Info(L"install", L"数据目录 " + dataDir);

    // 应用在运行时 exe 被占用，继续解压会写坏正在运行的程序。
    if (IsFileLocked(JoinPath(installDir, kAppExeName)))
    {
        result.code = kExitAppRunning;
        result.message = L"MirrorpondHUD 正在运行，请先退出后再安装。";
        g_log.Error(L"precheck", kExitAppRunning, L"目标 exe 被占用：" + installDir);
        return result;
    }

    if (!EnsureDir(installDir))
    {
        result.code = kExitWriteFailed;
        result.message = L"无法创建安装目录：" + installDir;
        g_log.Error(L"precheck", kExitWriteFailed, result.message);
        return result;
    }
    if (!IsDirWritable(installDir))
    {
        result.code = kExitWriteFailed;
        result.message = L"无法写入安装目录：" + installDir + L"，请换一个目录或检查权限。";
        g_log.Error(L"precheck", kExitWriteFailed, result.message);
        return result;
    }

    // 临时工作目录放在安装目录里而不是 %TEMP%：同卷、肯定有写权限，
    // 也避免杀软把“解压到 TEMP 再搬走”当成可疑行为；名字带 pid 防并发。
    std::wstring workDir =
        JoinPath(installDir, L".installer-tmp-" + std::to_wstring(GetCurrentProcessId()));
    WorkDirGuard guard(workDir);
    DWORD workErr = ERROR_SUCCESS;
    if (!EnsureDir(workDir, &workErr))
    {
        result.code = kExitWriteFailed;
        result.message = L"无法创建临时目录：" + workDir + L"（" + FormatWinError(workErr) + L"）";
        g_log.Error(L"precheck", kExitWriteFailed, result.message);
        return result;
    }

    bool useSelfContained = false;
    std::wstring payloadZip;

    if (!g_opt.selfContained.empty())
    {
        std::wstring abs;
        payloadZip = MakeAbsolute(g_opt.selfContained, abs) ? abs : g_opt.selfContained;
        if (!FileExists(payloadZip))
        {
            result.code = kExitNoRuntime;
            result.message = L"--self-contained 指定的 ZIP 不存在：" + payloadZip;
            g_log.Error(L"runtime", kExitNoRuntime, result.message);
            return result;
        }
        useSelfContained = true;
        g_log.Info(L"runtime", L"显式使用自带运行时安装包 " + payloadZip);
    }
    else
    {
        ReportProgress(2);
        RuntimePrepResult prep = EnsureRuntime(setupDir, workDir);
        if (!prep.ok)
        {
            g_log.Warn(L"runtime-fallback", prep.reason);
            std::wstring nearby = FindNearbySelfContained(setupDir);
            if (!nearby.empty())
            {
                useSelfContained = true;
                payloadZip = nearby;
                g_log.Info(L"runtime-fallback", L"改用同目录自带运行时安装包 " + BaseName(nearby));
            }
            else
            {
                result.code = prep.exitCode == kExitOk ? kExitRuntimeFailed : prep.exitCode;
                result.message = prep.reason +
                                 L"；也没有找到自带运行时的安装包（MirrorpondHUD-*-selfcontained.zip）。"
                                 L"可改用便携版，或在安装包旁放置 windowsdesktop-runtime-8.0.34-win-x64.exe 后重试。";
                return result;
            }
        }
    }

    if (IsCancelRequested())
    {
        result.code = kExitCancelled;
        result.message = L"安装已取消。";
        g_log.Warn(L"install", L"用户取消");
        return result;
    }

    if (!useSelfContained)
    {
        payloadZip = JoinPath(workDir, L"payload.zip");
        std::wstring err;
        if (!ExtractEmbeddedPayload(payloadZip, err))
        {
            result.code = kExitExtractFailed;
            result.message = L"安装包解压失败：" + err;
            g_log.Error(L"payload", kExitExtractFailed, err);
            return result;
        }
    }

    ReportProgress(45);
    DWORD tarExit = 0;
    std::wstring extractError;
    if (!ExtractZipWithTar(payloadZip, installDir, tarExit, extractError))
    {
        result.code = kExitExtractFailed;
        result.message = L"安装包解压失败：" + extractError;
        g_log.Error(L"extract", kExitExtractFailed, extractError);
        return result;
    }
    g_log.Info(L"extract", L"payload 解压完成（tar exit=0）");
    guard.Cleanup();

    if (!FileExists(JoinPath(installDir, kAppExeName)))
    {
        result.code = kExitExtractFailed;
        result.message = L"安装包内容异常：解压后没有找到 " + std::wstring(kAppExeName);
        g_log.Error(L"extract", kExitExtractFailed, result.message);
        return result;
    }

    RemoveStaleBuiltinCards(installDir);
    WriteMarker(installDir, useSelfContained ? L"self-contained" : L"framework-dependent");

    // 卸载器 = 安装器自身副本：卸载不依赖下载或外部文件。
    std::wstring uninstallExe = JoinPath(installDir, L"uninstall.exe");
    if (!CopyFileTo(ExePath(), uninstallExe, true))
    {
        g_log.Warn(L"uninstall-copy", L"复制 uninstall.exe 失败：" + uninstallExe);
    }
    else
    {
        g_log.Info(L"uninstall-copy", L"已写入 uninstall.exe");
    }

    ReportProgress(70);
    int warnings = 0;

    if (!g_opt.noShortcut)
    {
        for (const std::wstring& link : ShortcutPaths())
        {
            std::wstring err;
            if (CreateShellLink(link, JoinPath(installDir, kAppExeName), installDir,
                                kAppDisplayName, JoinPath(installDir, kAppExeName), err))
            {
                g_log.Info(L"shortcut", L"已创建快捷方式 " + link);
            }
            else
            {
                ++warnings;
                g_log.Warn(L"shortcut", err);
            }
        }
    }
    else
    {
        g_log.Info(L"shortcut", L"--no-shortcut：跳过快捷方式");
    }

    if (!g_opt.noRegistry)
    {
        std::uint64_t bytes = DirectorySize(installDir);
        DWORD sizeKb = static_cast<DWORD>((bytes + 1023) / 1024);
        std::wstring regError;
        if (WriteUninstallEntry(installDir, MIRRORPOND_VERSION, sizeKb, regError))
        {
            g_log.Info(L"registry", L"已写 HKCU 卸载项（EstimatedSize=" +
                                        std::to_wstring(sizeKb) + L" KB）");
        }
        else
        {
            ++warnings;
            g_log.Warn(L"registry", regError);
        }
    }
    else
    {
        g_log.Info(L"registry", L"--no-registry：跳过卸载注册项");
    }

    ReportProgress(85);
    int migrated = 0;
    int skipped = 0;
    int failed = 0;
    MigratePortableData(setupDir, dataDir, migrated, skipped, failed);
    if (failed > 0)
    {
        ++warnings;
    }

    ReportProgress(100);
    if (warnings > 0)
    {
        result.message = L"安装完成（" + std::to_wstring(warnings) + L" 项警告，详见 install.log）：" + installDir;
        g_log.Warn(L"done", result.message);
    }
    else
    {
        result.message = L"安装完成：" + installDir;
        g_log.Info(L"done", result.message);
    }
    result.code = kExitOk;

    if (!g_opt.noLaunch)
    {
        HINSTANCE launched = ShellExecuteW(nullptr, L"open", JoinPath(installDir, kAppExeName).c_str(),
                                          nullptr, installDir.c_str(), SW_SHOWNORMAL);
        if (reinterpret_cast<INT_PTR>(launched) <= 32)
        {
            result.code = kExitLaunchFailed;
            result.message += L"；但启动失败，请双击快捷方式或安装目录里的 " +
                              std::wstring(kAppExeName);
            g_log.Error(L"launch", kExitLaunchFailed, result.message);
        }
        else
        {
            g_log.Info(L"launch", L"已启动应用");
        }
    }

    return result;
}

InstallResult RunUninstallFlow()
{
    InstallResult result;
    std::wstring installDir = ResolveInstallDir();
    std::wstring dataDir = ResolveDataDir();
    g_log.Info(L"uninstall", L"卸载目录 " + installDir);

    if (IsFileLocked(JoinPath(installDir, kAppExeName)))
    {
        result.code = kExitAppRunning;
        result.message = L"MirrorpondHUD 正在运行，请先退出后再卸载。";
        g_log.Error(L"uninstall", kExitAppRunning, result.message);
        return result;
    }

    int warnings = 0;
    for (const std::wstring& link : ShortcutPaths())
    {
        if (!FileExists(link)) continue;
        SetFileAttributesW(link.c_str(), FILE_ATTRIBUTE_NORMAL);
        if (DeleteFileW(link.c_str()))
        {
            g_log.Info(L"shortcut", L"已删除快捷方式 " + link);
        }
        else
        {
            ++warnings;
            g_log.Warn(L"shortcut", L"删除快捷方式失败：" + link);
        }
    }

    if (!g_opt.noRegistry)
    {
        std::wstring regError;
        if (DeleteUninstallEntry(regError))
        {
            g_log.Info(L"registry", L"已删除 HKCU 卸载项");
        }
        else
        {
            ++warnings;
            g_log.Warn(L"registry", regError);
        }
    }

    if (!DirExists(installDir))
    {
        result.code = kExitOk;
        result.message = L"安装目录已不存在，无需卸载：" + installDir;
        g_log.Warn(L"uninstall", result.message);
        return result;
    }

    if (!DeleteTree(installDir))
    {
        result.code = kExitWriteFailed;
        result.message = L"部分文件未能删除：" + installDir +
                         L"（可能被杀毒软件占用，重启后再试或手动删除该目录）。";
        g_log.Error(L"uninstall", kExitWriteFailed, result.message);
        return result;
    }

    result.code = kExitOk;
    result.message = warnings > 0
                         ? L"卸载完成（" + std::to_wstring(warnings) + L" 项警告，详见 install.log）。用户数据保留在：" + dataDir
                         : L"卸载完成。用户数据保留在：" + dataDir;
    g_log.Info(L"uninstall", result.message);
    return result;
}

int LaunchUninstallerCopy()
{
    std::wstring installDir = ResolveInstallDir();
    if (g_opt.dir.empty())
    {
        // 用户直接双击安装器 --uninstall：先看当前目录是不是安装目录，再看注册项。
        if (FileExists(JoinPath(ExeDirectory(), kMarkerName)))
        {
            installDir = ExeDirectory();
        }
        else
        {
            std::wstring fromRegistry;
            if (ReadInstallLocation(fromRegistry) && DirExists(fromRegistry))
            {
                installDir = fromRegistry;
            }
            else
            {
                g_log.Error(L"uninstall", kExitBadArgs,
                            L"找不到安装位置，请用 --dir 指定安装目录");
                return kExitBadArgs;
            }
        }
    }
    if (!DirExists(installDir))
    {
        g_log.Warn(L"uninstall", L"安装目录不存在，按已卸载处理：" + installDir);
        return kExitOk;
    }

    // 卸载器副本放在数据目录里而不是 %TEMP%：数据目录必然有写权限（日志就写在那儿），
    // 也不受 TEMP 清理策略影响；失败再退回 %TEMP%。
    std::wstring dataDir = ResolveDataDir();
    std::wstring tempRoot =
        JoinPath(JoinPath(dataDir, L"installer-tmp"),
                 L"uninstall-" + std::to_wstring(GetCurrentProcessId()));
    if (!EnsureDir(tempRoot))
    {
        std::wstring fallback =
            JoinPath(JoinPath(TempDir(), L"MirrorpondHUD-Setup"),
                     L"uninstall-" + std::to_wstring(GetCurrentProcessId()));
        if (!EnsureDir(fallback))
        {
            g_log.Error(L"uninstall", kExitWriteFailed,
                        L"无法创建卸载临时目录：" + tempRoot + L" / " + fallback);
            return kExitWriteFailed;
        }
        g_log.Warn(L"uninstall", L"数据目录不可写，卸载器副本改用 " + fallback);
        tempRoot = fallback;
    }
    std::wstring tempExe = JoinPath(tempRoot, L"MirrorpondHUD-Uninstall.exe");
    if (!CopyFileTo(ExePath(), tempExe, true))
    {
        g_log.Error(L"uninstall", kExitWriteFailed, L"无法复制卸载器到临时目录：" + tempExe);
        DeleteTree(tempRoot);
        return kExitWriteFailed;
    }

    // 临时副本一律静默：父进程已经有窗口/控制台，再开一个卸载窗口会叠两层。
    std::wstring args = L"--uninstall-run --silent --dir " + QuoteArg(installDir);
    if (g_opt.noRegistry) args += L" --no-registry";
    if (!g_opt.dataDir.empty()) args += L" --data-dir " + QuoteArg(g_opt.dataDir);
    if (!g_opt.logPath.empty()) args += L" --log " + QuoteArg(g_opt.logPath);

    DWORD exitCode = 0;
    std::wstring runError;
    bool ran = RunProcess(tempExe, args, 3 * 60 * 1000, exitCode, runError);
    if (!ran)
    {
        g_log.Error(L"uninstall", static_cast<int>(exitCode), runError);
    }
    DeleteTree(tempRoot);
    // uninstall-<pid> 删掉后 installer-tmp 只剩空壳，顺手清掉；用户数据目录本身不动。
    if (StartsWithNoCase(tempRoot, dataDir))
    {
        RemoveDirIfEmpty(ParentDir(tempRoot));
    }
    int code = ran ? static_cast<int>(exitCode) : kExitFail;
    return code;
}

} // namespace mp
