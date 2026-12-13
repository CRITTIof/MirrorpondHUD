#include "runtime.h"

#include "util.h"
#include "version.h"

#include <bcrypt.h>
#include <winhttp.h>

#include <string>
#include <vector>

#pragma comment(lib, "winhttp.lib")
#pragma comment(lib, "bcrypt.lib")

namespace mp {
namespace {

const wchar_t* kSharedFxKey =
    L"SOFTWARE\\dotnet\\Setup\\InstalledVersions\\x64\\sharedfx\\Microsoft.WindowsDesktop.App";

std::wstring HexFromBytes(const unsigned char* data, size_t len)
{
    static const wchar_t* digits = L"0123456789abcdef";
    std::wstring out;
    out.reserve(len * 2);
    for (size_t i = 0; i < len; ++i)
    {
        out.push_back(digits[(data[i] >> 4) & 0x0F]);
        out.push_back(digits[data[i] & 0x0F]);
    }
    return out;
}

// 读注册表判断已装 8.x：值名就是版本号（8.0.34），数据非 0 才算真装。
bool ProbeRegistry(std::wstring& version)
{
    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, kSharedFxKey, 0, KEY_READ | KEY_WOW64_64KEY, &key) !=
        ERROR_SUCCESS)
    {
        return false;
    }
    bool found = false;
    for (DWORD index = 0;; ++index)
    {
        wchar_t name[256] = {0};
        DWORD nameLen = static_cast<DWORD>(std::size(name));
        DWORD type = 0;
        BYTE data[16] = {0};
        DWORD dataLen = sizeof(data);
        LSTATUS st = RegEnumValueW(key, index, name, &nameLen, nullptr, &type, data, &dataLen);
        if (st == ERROR_NO_MORE_ITEMS) break;
        if (st != ERROR_SUCCESS)
        {
            break; // 枚举中断：宁可让上层走“未检测到”，也不谎报已装
        }
        std::wstring nameText(name, nameLen);
        if (!nameText.empty() && nameText[0] == L'8' && nameText.size() > 1 && nameText[1] == L'.')
        {
            // REG_DWORD 的值非 0 表示该版本已安装；REG_SZ 只作为存在性（极少数写入方式）。
            if (type == REG_DWORD)
            {
                if (dataLen >= 4 && *reinterpret_cast<DWORD*>(data) != 0)
                {
                    found = true;
                    version = nameText;
                    break;
                }
            }
            else if (type == REG_SZ || type == REG_EXPAND_SZ)
            {
                found = true;
                version = nameText;
                break;
            }
        }
    }
    RegCloseKey(key);
    return found;
}

// 目录兜底：%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\8.* 
bool ProbeDirectory(std::wstring& version)
{
    std::wstring programFiles = EnvVar(L"ProgramFiles");
    if (programFiles.empty()) return false;
    std::wstring shared = JoinPath(JoinPath(JoinPath(programFiles, L"dotnet"), L"shared"),
                                   L"Microsoft.WindowsDesktop.App");
    for (const std::wstring& entry : ListEntries(shared))
    {
        if (entry.size() > 2 && entry[0] == L'8' && entry[1] == L'.' && DirExists(JoinPath(shared, entry)))
        {
            version = entry;
            return true;
        }
    }
    return false;
}

// 系统代理（WinHTTP）：静态代理 / 自动检测 / PAC。失败只记 WARN，退回 WinHTTP 默认行为。
void ApplySystemProxy(HINTERNET session, const std::wstring& url, std::wstring& desc)
{
    desc = L"default";
    WINHTTP_CURRENT_USER_IE_PROXY_CONFIG cfg{};
    if (!WinHttpGetIEProxyConfigForCurrentUser(&cfg))
    {
        g_log.Warn(L"runtime", L"读取系统代理失败，按 WinHTTP 默认直连处理");
        return;
    }
    if (cfg.lpszProxy != nullptr && cfg.lpszProxy[0] != L'\0')
    {
        WINHTTP_PROXY_INFO info{};
        info.dwAccessType = WINHTTP_ACCESS_TYPE_NAMED_PROXY;
        info.lpszProxy = cfg.lpszProxy;
        info.lpszProxyBypass = cfg.lpszProxyBypass;
        if (WinHttpSetOption(session, WINHTTP_OPTION_PROXY, &info, sizeof(info)))
        {
            desc = L"static";
        }
    }
    else if (cfg.lpszAutoConfigUrl != nullptr || cfg.fAutoDetect)
    {
        WINHTTP_AUTOPROXY_OPTIONS options{};
        if (cfg.lpszAutoConfigUrl != nullptr)
        {
            options.dwFlags = WINHTTP_AUTOPROXY_CONFIG_URL;
            options.lpszAutoConfigUrl = cfg.lpszAutoConfigUrl;
        }
        else
        {
            options.dwFlags = WINHTTP_AUTOPROXY_AUTO_DETECT;
            options.dwAutoDetectFlags = WINHTTP_AUTO_DETECT_TYPE_DHCP | WINHTTP_AUTO_DETECT_TYPE_DNS_A;
        }
        options.fAutoLogonIfChallenged = TRUE;
        WINHTTP_PROXY_INFO info{};
        if (WinHttpGetProxyForUrl(session, url.c_str(), &options, &info) && info.lpszProxy != nullptr)
        {
            WinHttpSetOption(session, WINHTTP_OPTION_PROXY, &info, sizeof(info));
            desc = cfg.lpszAutoConfigUrl != nullptr ? L"pac" : L"auto";
        }
        if (info.lpszProxy != nullptr) GlobalFree(info.lpszProxy);
        if (info.lpszProxyBypass != nullptr) GlobalFree(info.lpszProxyBypass);
    }
    if (cfg.lpszProxy != nullptr) GlobalFree(cfg.lpszProxy);
    if (cfg.lpszProxyBypass != nullptr) GlobalFree(cfg.lpszProxyBypass);
    if (cfg.lpszAutoConfigUrl != nullptr) GlobalFree(cfg.lpszAutoConfigUrl);
}

struct DownloadSink
{
    HANDLE file = INVALID_HANDLE_VALUE;
    BCRYPT_HASH_HANDLE hash = nullptr;
    std::uint64_t total = 0;
    std::uint64_t received = 0;
};

// 边下边写边算 SHA256：单遍完成，避免“先写盘后重读”时被换文件。
bool DownloadAndHash(const std::wstring& url, const std::wstring& dest, std::wstring& sha256,
                     std::wstring& err)
{
    sha256.clear();
    std::wstring host;
    std::wstring path;
    URL_COMPONENTS parts{};
    parts.dwStructSize = sizeof(parts);
    parts.dwHostNameLength = static_cast<DWORD>(-1);
    parts.dwUrlPathLength = static_cast<DWORD>(-1);
    parts.dwExtraInfoLength = static_cast<DWORD>(-1);
    if (!WinHttpCrackUrl(url.c_str(), 0, 0, &parts))
    {
        err = L"下载地址无法解析";
        return false;
    }
    host.assign(parts.lpszHostName, parts.dwHostNameLength);
    path.assign(parts.lpszUrlPath, parts.dwUrlPathLength);
    if (parts.lpszExtraInfo != nullptr && parts.dwExtraInfoLength > 0)
    {
        path.append(parts.lpszExtraInfo, parts.dwExtraInfoLength);
    }
    bool secure = parts.nScheme == INTERNET_SCHEME_HTTPS;

    HINTERNET session = WinHttpOpen(L"MirrorpondHUD-Setup/2.0",
                                    WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, WINHTTP_NO_PROXY_NAME,
                                    WINHTTP_NO_PROXY_BYPASS, 0);
    if (session == nullptr)
    {
        err = L"WinHTTP 初始化失败（" + FormatWinError(GetLastError()) + L"）";
        return false;
    }
    WinHttpSetTimeouts(session, 30000, 30000, 60000, 180000);

    std::wstring proxyDesc;
    ApplySystemProxy(session, url, proxyDesc);
    g_log.Info(L"runtime", L"下载运行时（代理=" + proxyDesc + L"）");

    HINTERNET connect = WinHttpConnect(session, host.c_str(), parts.nPort, 0);
    HINTERNET request = nullptr;
    bool ok = false;
    std::wstring readError;
    if (connect != nullptr)
    {
        request = WinHttpOpenRequest(connect, L"GET", path.c_str(), nullptr, WINHTTP_NO_REFERER,
                                     WINHTTP_DEFAULT_ACCEPT_TYPES,
                                     secure ? WINHTTP_FLAG_SECURE : 0);
    }
    if (request != nullptr)
    {
        DWORD redirect = WINHTTP_OPTION_REDIRECT_POLICY_ALWAYS;
        WinHttpSetOption(request, WINHTTP_OPTION_REDIRECT_POLICY, &redirect, sizeof(redirect));
        if (!WinHttpSendRequest(request, WINHTTP_NO_ADDITIONAL_HEADERS, 0, WINHTTP_NO_REQUEST_DATA, 0,
                                0, 0) ||
            !WinHttpReceiveResponse(request, nullptr))
        {
            readError = L"下载请求失败（" + FormatWinError(GetLastError()) + L"）";
        }
        else
        {
            DWORD status = 0;
            DWORD len = sizeof(status);
            WinHttpQueryHeaders(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
                                WINHTTP_HEADER_NAME_BY_INDEX, &status, &len, WINHTTP_NO_HEADER_INDEX);
            if (status != 200)
            {
                readError = L"下载服务器返回 HTTP " + std::to_wstring(status);
            }
            else
            {
                DownloadSink sink;
                DWORD contentLen = 0;
                len = sizeof(contentLen);
                if (WinHttpQueryHeaders(request, WINHTTP_QUERY_CONTENT_LENGTH | WINHTTP_QUERY_FLAG_NUMBER,
                                        WINHTTP_HEADER_NAME_BY_INDEX, &contentLen, &len,
                                        WINHTTP_NO_HEADER_INDEX))
                {
                    sink.total = contentLen;
                }
                sink.file = CreateFileW(dest.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                                        FILE_ATTRIBUTE_NORMAL, nullptr);
                BCRYPT_ALG_HANDLE alg = nullptr;
                DWORD objectLen = 0;
                DWORD cb = 0;
                std::vector<unsigned char> hashObject;
                std::vector<unsigned char> digest(32);
                bool hashReady = false;
                if (sink.file != INVALID_HANDLE_VALUE &&
                    BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) == 0 &&
                    BCryptGetProperty(alg, BCRYPT_OBJECT_LENGTH,
                                      reinterpret_cast<PUCHAR>(&objectLen), sizeof(objectLen), &cb,
                                      0) == 0)
                {
                    hashObject.resize(objectLen);
                    hashReady = BCryptCreateHash(alg, &sink.hash, hashObject.data(), objectLen,
                                                 nullptr, 0, 0) == 0;
                }
                if (sink.file != INVALID_HANDLE_VALUE && hashReady)
                {
                    std::vector<unsigned char> buffer(64 * 1024);
                    for (;;)
                    {
                        if (IsCancelRequested())
                        {
                            readError = L"用户取消下载";
                            break;
                        }
                        DWORD read = 0;
                        if (!WinHttpReadData(request, buffer.data(),
                                             static_cast<DWORD>(buffer.size()), &read))
                        {
                            readError = L"下载中断（" + FormatWinError(GetLastError()) + L"）";
                            break;
                        }
                        if (read == 0) break;
                        DWORD written = 0;
                        if (!WriteFile(sink.file, buffer.data(), read, &written, nullptr) ||
                            written != read)
                        {
                            readError = L"写入下载文件失败（" + FormatWinError(GetLastError()) + L"）";
                            break;
                        }
                        if (BCryptHashData(sink.hash, buffer.data(), read, 0) != 0)
                        {
                            readError = L"计算下载文件哈希失败";
                            break;
                        }
                        sink.received += read;
                        if (sink.total > 0)
                        {
                            ReportProgress(static_cast<int>(sink.received * 100 / sink.total));
                        }
                    }
                    if (readError.empty() &&
                        BCryptFinishHash(sink.hash, digest.data(),
                                         static_cast<ULONG>(digest.size()), 0) == 0)
                    {
                        sha256 = HexFromBytes(digest.data(), digest.size());
                        ok = true;
                    }
                    else if (readError.empty())
                    {
                        readError = L"完成哈希计算失败";
                    }
                }
                else if (readError.empty())
                {
                    readError = L"无法创建下载文件或哈希上下文";
                }
                if (sink.hash != nullptr) BCryptDestroyHash(sink.hash);
                if (alg != nullptr) BCryptCloseAlgorithmProvider(alg, 0);
                if (sink.file != INVALID_HANDLE_VALUE) CloseHandle(sink.file);
                if (!ok)
                {
                    DeleteFileW(dest.c_str());
                }
            }
        }
    }
    else if (readError.empty())
    {
        readError = L"无法建立下载连接（" + FormatWinError(GetLastError()) + L"）";
    }
    if (request != nullptr) WinHttpCloseHandle(request);
    if (connect != nullptr) WinHttpCloseHandle(connect);
    WinHttpCloseHandle(session);
    if (!ok)
    {
        err = readError.empty() ? std::wstring(L"下载失败") : readError;
    }
    return ok;
}

// 校验文件哈希；expect 为空时不校验（显式 --runtime 且未给哈希的情形）。
bool VerifyHash(const std::wstring& file, const std::wstring& expect, std::wstring& actual,
                std::wstring& err)
{
    actual.clear();
    if (expect.empty()) return true;
    if (!FileSha256(file, actual))
    {
        err = L"无法读取文件计算 SHA256：" + file;
        return false;
    }
    if (!EqualsNoCase(actual, expect))
    {
        err = L"SHA256 不匹配（期望 " + expect + L"，实际 " + actual + L"）";
        return false;
    }
    return true;
}

} // namespace

RuntimeProbe ProbeDesktopRuntime()
{
    RuntimeProbe probe;
    std::wstring version;
    if (ProbeRegistry(version))
    {
        probe.found = true;
        probe.version = version;
        probe.source = L"registry";
    }
    else if (ProbeDirectory(version))
    {
        probe.found = true;
        probe.version = version;
        probe.source = L"dir";
    }
    return probe;
}

std::wstring FindNearbyRuntimeInstaller(const std::wstring& setupDir)
{
    for (const std::wstring& name : ListEntries(setupDir))
    {
        std::wstring lower = ToLower(name);
        if (lower.rfind(L"windowsdesktop-runtime-", 0) != 0) continue;
        if (lower.size() < 4 || lower.substr(lower.size() - 4) != L".exe") continue;
        if (lower.find(L"win-x64") == std::wstring::npos) continue;
        std::wstring full = JoinPath(setupDir, name);
        if (FileExists(full)) return full;
    }
    return std::wstring();
}

RuntimePrepResult EnsureRuntime(const std::wstring& setupDir, const std::wstring& workDir)
{
    RuntimePrepResult result;

    if (!g_opt.forceRuntime)
    {
        RuntimeProbe probe = ProbeDesktopRuntime();
        if (probe.found)
        {
            g_log.Info(L"detect-runtime", L"已装 .NET 桌面运行时 " + probe.version + L"（" +
                                             probe.source + L"）");
            result.ok = true;
            result.reason = L"已检测到 .NET 8 桌面运行时 " + probe.version;
            return result;
        }
        g_log.Info(L"detect-runtime", L"未检测到 .NET 8 桌面运行时");
    }
    else
    {
        g_log.Warn(L"detect-runtime", L"测试开关 --force-runtime-install：跳过“已装”快速路径");
    }

    std::wstring candidate;
    std::wstring expectedSha;
    bool explicitRuntime = !g_opt.runtimePath.empty();

    if (explicitRuntime)
    {
        candidate = g_opt.runtimePath;
        if (!FileExists(candidate))
        {
            result.reason = L"--runtime 指定的文件不存在：" + candidate;
            g_log.Error(L"runtime-local", result.exitCode, result.reason);
            return result;
        }
        if (!LooksLikePeFile(candidate))
        {
            result.reason = L"--runtime 指定的文件不是可执行文件：" + candidate;
            g_log.Error(L"runtime-local", result.exitCode, result.reason);
            return result;
        }
        // 显式给定哈希时才强校验（内网分发常用别的补丁版本）。
        expectedSha = g_opt.runtimeSha;
    }
    else
    {
        candidate = FindNearbyRuntimeInstaller(setupDir);
        if (!candidate.empty())
        {
            std::wstring actual;
            std::wstring verifyError;
            if (VerifyHash(candidate, MIRRORPOND_RUNTIME_SHA256, actual, verifyError))
            {
                expectedSha = MIRRORPOND_RUNTIME_SHA256;
                g_log.Info(L"runtime-local", L"使用同目录运行时安装包 " + BaseName(candidate));
            }
            else
            {
                // 同目录放着别的补丁版本时不要硬装：记录 WARN，继续走固定源下载。
                g_log.Warn(L"runtime-local", L"同目录运行时包不可用，将尝试下载：" + verifyError);
                candidate.clear();
            }
        }
    }

    if (candidate.empty())
    {
        std::wstring downloadPath = JoinPath(workDir, L"windowsdesktop-runtime.exe");
        std::wstring sha;
        std::wstring err;
        g_log.Info(L"runtime-download", L"从固定源下载 " + std::wstring(MIRRORPOND_RUNTIME_URL));
        if (!DownloadAndHash(MIRRORPOND_RUNTIME_URL, downloadPath, sha, err))
        {
            result.exitCode = IsCancelRequested() ? kExitCancelled : kExitRuntimeFailed;
            result.reason = L"无法获取 .NET 运行时安装包：" + err;
            g_log.Error(L"runtime-download", result.exitCode, result.reason);
            return result;
        }
        candidate = downloadPath;
        expectedSha = MIRRORPOND_RUNTIME_SHA256;
        g_log.Info(L"runtime-download", L"下载完成，SHA256=" + sha);
    }

    std::wstring actualSha;
    std::wstring verifyError;
    if (!VerifyHash(candidate, expectedSha, actualSha, verifyError))
    {
        // 校验失败必须删掉，避免坏文件被后续流程/用户误用。
        DeleteFileW(candidate.c_str());
        result.exitCode = kExitHashMismatch;
        result.reason = verifyError;
        g_log.Error(L"runtime-sha256", kExitHashMismatch, verifyError);
        return result;
    }
    if (expectedSha.empty() && !actualSha.empty())
    {
        g_log.Info(L"runtime-sha256", L"--runtime 未提供哈希，仅记录实际值 " + actualSha);
    }

    g_log.Info(L"runtime-install", L"以管理员身份安装运行时（UAC）");
    DWORD exitCode = 0;
    DWORD lastError = 0;
    std::wstring runError;
    bool ran = RunProcessElevated(candidate, L"/install /quiet /norestart", 15 * 60 * 1000, exitCode,
                                  lastError, runError);
    if (!ran)
    {
        result.denied = (lastError == ERROR_CANCELLED);
        result.exitCode = kExitRuntimeFailed;
        result.reason = result.denied ? L"未获得管理员授权，无法安装 .NET 桌面运行时"
                                      : L"运行时安装器启动失败：" + runError;
        g_log.Error(L"runtime-install", result.exitCode,
                    result.reason + L"（Win32=" + std::to_wstring(lastError) + L"）");
        return result;
    }

    bool accepted = exitCode == 0 || exitCode == 3010;
    g_log.Write(accepted ? L"INFO" : L"ERROR", L"runtime-install", accepted ? L"ok" : L"fail",
                static_cast<int>(exitCode),
                L"运行时安装器退出码 " + std::to_wstring(exitCode));
    if (!accepted)
    {
        result.exitCode = kExitRuntimeFailed;
        result.reason = L"运行时安装失败（安装器退出码 " + std::to_wstring(exitCode) + L"）";
        return result;
    }
    if (exitCode == 3010)
    {
        g_log.Warn(L"runtime-install", L"运行时安装器要求重启（3010），仍先复检是否可用");
    }

    // 复检：安装器说成功不算数，必须真的能检测到 8.x。
    RuntimeProbe after = ProbeDesktopRuntime();
    if (!after.found)
    {
        result.exitCode = kExitRuntimeFailed;
        result.reason = L"运行时安装器报告成功，但仍未检测到 .NET 8 桌面运行时" +
                        (exitCode == 3010 ? std::wstring(L"（可能需要重启）") : std::wstring());
        g_log.Error(L"runtime-install", result.exitCode, result.reason);
        return result;
    }
    g_log.Info(L"runtime-install", L"运行时安装完成，复检通过 " + after.version);
    result.ok = true;
    result.usedExe = candidate;
    result.reason = L"运行时安装完成 " + after.version;
    return result;
}

} // namespace mp
