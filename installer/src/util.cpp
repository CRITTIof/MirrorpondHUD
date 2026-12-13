#include "util.h"

#include <bcrypt.h>

#include <algorithm>
#include <cstdio>

#pragma comment(lib, "bcrypt.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "ole32.lib")

namespace mp {
namespace {

std::wstring Utf16FromBytesUtf8(const std::string& bytes)
{
    if (bytes.empty()) return std::wstring();
    int need = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
    std::wstring out(static_cast<size_t>(need), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), &out[0], need);
    return out;
}

std::string BytesUtf8FromUtf16(const std::wstring& text)
{
    if (text.empty()) return std::string();
    int need = WideCharToMultiByte(CP_UTF8, 0, text.data(), static_cast<int>(text.size()),
                                   nullptr, 0, nullptr, nullptr);
    std::string out(static_cast<size_t>(need), '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.data(), static_cast<int>(text.size()),
                        &out[0], need, nullptr, nullptr);
    return out;
}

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

// 递归删除：先清只读属性，避免 RemoveDirectory 因 FILE_ATTRIBUTE_READONLY 失败。
bool DeleteTreeInner(const std::wstring& dir, std::wstring& firstError);

bool DeleteEntry(const std::wstring& full, DWORD attrs, std::wstring& firstError)
{
    if (attrs & FILE_ATTRIBUTE_DIRECTORY)
    {
        return DeleteTreeInner(full, firstError);
    }
    SetFileAttributesW(full.c_str(), FILE_ATTRIBUTE_NORMAL);
    if (!DeleteFileW(full.c_str()))
    {
        if (firstError.empty())
        {
            firstError = full + L"（" + FormatWinError(GetLastError()) + L"）";
        }
        return false;
    }
    return true;
}

bool DeleteTreeInner(const std::wstring& dir, std::wstring& firstError)
{
    std::wstring pattern = JoinPath(dir, L"*");
    WIN32_FIND_DATAW fd{};
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    bool ok = true;
    if (h != INVALID_HANDLE_VALUE)
    {
        do
        {
            if (wcscmp(fd.cFileName, L".") == 0 || wcscmp(fd.cFileName, L"..") == 0) continue;
            std::wstring full = JoinPath(dir, fd.cFileName);
            if (!DeleteEntry(full, fd.dwFileAttributes, firstError)) ok = false;
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
    SetFileAttributesW(dir.c_str(), FILE_ATTRIBUTE_NORMAL);
    if (!RemoveDirectoryW(dir.c_str()))
    {
        DWORD err = GetLastError();
        if (err != ERROR_FILE_NOT_FOUND && err != ERROR_PATH_NOT_FOUND)
        {
            if (firstError.empty())
            {
                firstError = dir + L"（" + FormatWinError(err) + L"）";
            }
            ok = false;
        }
    }
    return ok;
}

std::uint64_t DirectorySizeInner(const std::wstring& dir);

std::uint64_t FileSizeOf(const std::wstring& full, DWORD attrs)
{
    if (attrs & FILE_ATTRIBUTE_DIRECTORY) return DirectorySizeInner(full);
    WIN32_FILE_ATTRIBUTE_DATA fad{};
    if (!GetFileAttributesExW(full.c_str(), GetFileExInfoStandard, &fad)) return 0;
    return (static_cast<std::uint64_t>(fad.nFileSizeHigh) << 32) | fad.nFileSizeLow;
}

std::uint64_t DirectorySizeInner(const std::wstring& dir)
{
    std::uint64_t total = 0;
    std::wstring pattern = JoinPath(dir, L"*");
    WIN32_FIND_DATAW fd{};
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return 0;
    do
    {
        if (wcscmp(fd.cFileName, L".") == 0 || wcscmp(fd.cFileName, L"..") == 0) continue;
        total += FileSizeOf(JoinPath(dir, fd.cFileName), fd.dwFileAttributes);
    } while (FindNextFileW(h, &fd));
    FindClose(h);
    return total;
}

} // namespace

std::wstring ExePath()
{
    std::wstring buf(MAX_PATH, L'\0');
    for (;;)
    {
        DWORD n = GetModuleFileNameW(nullptr, &buf[0], static_cast<DWORD>(buf.size()));
        if (n == 0) return std::wstring();
        if (n < buf.size())
        {
            buf.resize(n);
            return buf;
        }
        buf.resize(buf.size() * 2);
    }
}

std::wstring ExeDirectory() { return ParentDir(ExePath()); }

std::wstring ParentDir(const std::wstring& path)
{
    if (path.empty()) return path;
    size_t pos = path.find_last_of(L"\\/");
    if (pos == std::wstring::npos) return std::wstring();
    if (pos == 2 && path.size() > 2 && path[1] == L':') return path.substr(0, 3); // 盘符根，如 C:/
    return path.substr(0, pos);
}

std::wstring BaseName(const std::wstring& path)
{
    size_t pos = path.find_last_of(L"\\/");
    return pos == std::wstring::npos ? path : path.substr(pos + 1);
}

std::wstring JoinPath(const std::wstring& a, const std::wstring& b)
{
    if (a.empty()) return b;
    if (b.empty()) return a;
    wchar_t last = a.back();
    if (last == L'\\' || last == L'/') return a + b;
    return a + L"\\" + b;
}

std::wstring QuoteArg(const std::wstring& arg)
{
    if (arg.find_first_of(L" \t\"") == std::wstring::npos) return arg;
    std::wstring out = L"\"";
    for (wchar_t ch : arg)
    {
        if (ch == L'"') out += L"\\\"";
        else out.push_back(ch);
    }
    out += L"\"";
    return out;
}

bool FileExists(const std::wstring& path)
{
    DWORD attrs = GetFileAttributesW(path.c_str());
    return attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

bool DirExists(const std::wstring& path)
{
    DWORD attrs = GetFileAttributesW(path.c_str());
    return attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY) != 0;
}

bool EnsureDir(const std::wstring& path, DWORD* lastError)
{
    if (lastError != nullptr) *lastError = ERROR_SUCCESS;
    if (path.empty()) { if (lastError) *lastError = ERROR_INVALID_PARAMETER; return false; }
    if (DirExists(path)) return true;
    // 不用 SHCreateDirectoryExW：它失败时会弹 shell 错误框（静默安装里是事故），
    // 而且在这个项目里实测对 %TEMP% 子目录会莫名失败。逐段 CreateDirectoryW 行为可预期。
    if (CreateDirectoryW(path.c_str(), nullptr)) return true;
    DWORD err = GetLastError();
    if (err == ERROR_ALREADY_EXISTS) return DirExists(path);
    if (err == ERROR_PATH_NOT_FOUND || err == ERROR_FILE_NOT_FOUND)
    {
        std::wstring parent = ParentDir(path);
        if (!parent.empty() && parent != path && EnsureDir(parent))
        {
            if (CreateDirectoryW(path.c_str(), nullptr)) return true;
            err = GetLastError();
            if (err == ERROR_ALREADY_EXISTS) return DirExists(path);
        }
    }
    if (lastError != nullptr) *lastError = err;
    return DirExists(path);
}

bool IsDirWritable(const std::wstring& dir)
{
    if (!DirExists(dir)) return false;
    wchar_t name[64] = {0};
    swprintf_s(name, L".mp-write-%u.tmp", GetCurrentProcessId());
    std::wstring probe = JoinPath(dir, name);
    HANDLE h = CreateFileW(probe.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                           FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    CloseHandle(h);
    return true;
}

bool IsFileLocked(const std::wstring& path)
{
    if (!FileExists(path)) return false;
    HANDLE h = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
    {
        return GetLastError() == ERROR_SHARING_VIOLATION;
    }
    CloseHandle(h);
    return false;
}

std::wstring EnvVar(const wchar_t* name)
{
    DWORD need = GetEnvironmentVariableW(name, nullptr, 0);
    if (need == 0) return std::wstring();
    std::wstring out(need, L'\0');
    DWORD got = GetEnvironmentVariableW(name, &out[0], need);
    out.resize(got);
    return out;
}

std::wstring LocalAppDataDir() { return EnvVar(L"LOCALAPPDATA"); }

std::wstring TempDir()
{
    std::wstring buf(MAX_PATH, L'\0');
    DWORD n = GetTempPathW(static_cast<DWORD>(buf.size()), &buf[0]);
    if (n == 0) return EnvVar(L"TEMP");
    buf.resize(n);
    while (!buf.empty() && (buf.back() == L'\\' || buf.back() == L'/')) buf.pop_back();
    return buf;
}

std::wstring System32Dir()
{
    std::wstring buf(MAX_PATH, L'\0');
    UINT n = GetSystemDirectoryW(&buf[0], static_cast<UINT>(buf.size()));
    if (n == 0 || n >= buf.size()) return std::wstring();
    buf.resize(n);
    return buf;
}

std::wstring KnownFolder(REFKNOWNFOLDERID id)
{
    PWSTR raw = nullptr;
    if (FAILED(SHGetKnownFolderPath(id, 0, nullptr, &raw))) return std::wstring();
    std::wstring out(raw);
    CoTaskMemFree(raw);
    return out;
}

bool MakeAbsolute(const std::wstring& in, std::wstring& out)
{
    if (in.empty()) return false;
    DWORD need = GetFullPathNameW(in.c_str(), 0, nullptr, nullptr);
    if (need == 0) return false;
    std::wstring buf(need, L'\0');
    DWORD got = GetFullPathNameW(in.c_str(), need, &buf[0], nullptr);
    if (got == 0) return false;
    buf.resize(got);
    out = buf;
    return true;
}

std::wstring FormatWinError(DWORD code)
{
    wchar_t* msg = nullptr;
    DWORD n = FormatMessageW(FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_FROM_SYSTEM |
                                 FORMAT_MESSAGE_IGNORE_INSERTS,
                             nullptr, code, MAKELANGID(LANG_NEUTRAL, SUBLANG_DEFAULT),
                             reinterpret_cast<LPWSTR>(&msg), 0, nullptr);
    std::wstring out;
    if (n != 0 && msg != nullptr)
    {
        out.assign(msg, n);
        while (!out.empty() && (out.back() == L'\r' || out.back() == L'\n' || out.back() == L' '))
        {
            out.pop_back();
        }
    }
    if (msg != nullptr) LocalFree(msg);
    wchar_t codeText[32] = {0};
    swprintf_s(codeText, L"%lu", code);
    if (out.empty()) return std::wstring(codeText);
    return out + L"（" + codeText + L"）";
}

std::wstring NowStamp()
{
    SYSTEMTIME st{};
    GetLocalTime(&st);
    wchar_t buf[64] = {0};
    swprintf_s(buf, L"%04u-%02u-%02u %02u:%02u:%02u.%03u",
               st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond, st.wMilliseconds);
    return buf;
}

std::wstring NowIso8601()
{
    SYSTEMTIME utc{};
    GetSystemTime(&utc);
    SYSTEMTIME local{};
    SystemTimeToTzSpecificLocalTime(nullptr, &utc, &local);
    TIME_ZONE_INFORMATION tz{};
    DWORD tzId = GetTimeZoneInformation(&tz);
    int bias = tz.Bias;
    if (tzId == TIME_ZONE_ID_DAYLIGHT) bias += tz.DaylightBias;
    else if (tzId == TIME_ZONE_ID_STANDARD) bias += tz.StandardBias;
    int offsetMinutes = -bias;
    wchar_t sign = offsetMinutes >= 0 ? L'+' : L'-';
    int absMinutes = offsetMinutes >= 0 ? offsetMinutes : -offsetMinutes;
    wchar_t buf[64] = {0};
    swprintf_s(buf, L"%04u-%02u-%02uT%02u:%02u:%02u%c%02d:%02d",
               local.wYear, local.wMonth, local.wDay, local.wHour, local.wMinute, local.wSecond,
               sign, absMinutes / 60, absMinutes % 60);
    return buf;
}

std::wstring ToLower(std::wstring s)
{
    for (wchar_t& ch : s)
    {
        if (ch >= L'A' && ch <= L'Z') ch = static_cast<wchar_t>(ch - L'A' + L'a');
    }
    return s;
}

bool StartsWithNoCase(const std::wstring& s, const std::wstring& prefix)
{
    if (prefix.size() > s.size()) return false;
    return EqualsNoCase(s.substr(0, prefix.size()), prefix);
}

bool EqualsNoCase(const std::wstring& a, const std::wstring& b)
{
    if (a.size() != b.size()) return false;
    return CompareStringOrdinal(a.c_str(), static_cast<int>(a.size()), b.c_str(),
                                static_cast<int>(b.size()), TRUE) == CSTR_EQUAL;
}

std::wstring Trim(const std::wstring& s)
{
    size_t begin = 0;
    size_t end = s.size();
    while (begin < end && (s[begin] == L' ' || s[begin] == L'\t' || s[begin] == L'\r' || s[begin] == L'\n'))
    {
        ++begin;
    }
    while (end > begin && (s[end - 1] == L' ' || s[end - 1] == L'\t' || s[end - 1] == L'\r' || s[end - 1] == L'\n'))
    {
        --end;
    }
    return s.substr(begin, end - begin);
}

bool DeleteTree(const std::wstring& dir)
{
    if (!DirExists(dir)) return true;
    std::wstring firstError;
    bool ok = DeleteTreeInner(dir, firstError);
    return ok;
}

bool RemoveDirIfEmpty(const std::wstring& dir)
{
    if (dir.empty()) return false;
    // 非空目录会失败（ERROR_DIR_NOT_EMPTY），这正是“只在空壳时清掉”的保护，不需要额外判断。
    return RemoveDirectoryW(dir.c_str()) != 0;
}

bool CopyFileTo(const std::wstring& src, const std::wstring& dst, bool overwrite)
{
    std::wstring parent = ParentDir(dst);
    if (!parent.empty()) EnsureDir(parent);
    return CopyFileW(src.c_str(), dst.c_str(), overwrite ? FALSE : TRUE) != 0;
}

std::uint64_t DirectorySize(const std::wstring& dir)
{
    if (!DirExists(dir)) return 0;
    return DirectorySizeInner(dir);
}

bool RunProcess(const std::wstring& exe, const std::wstring& args, DWORD timeoutMs,
                DWORD& exitCode, std::wstring& err)
{
    exitCode = 0;
    std::wstring cmd = QuoteArg(exe);
    if (!args.empty()) cmd += L" " + args;
    std::vector<wchar_t> buf(cmd.begin(), cmd.end());
    buf.push_back(L'\0');

    STARTUPINFOW si{};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(exe.c_str(), buf.data(), nullptr, nullptr, FALSE,
                        CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi))
    {
        err = L"启动进程失败：" + exe + L"（" + FormatWinError(GetLastError()) + L"）";
        return false;
    }
    DWORD wait = WaitForSingleObject(pi.hProcess, timeoutMs);
    if (wait == WAIT_TIMEOUT)
    {
        err = L"进程超时未退出：" + exe;
        // 不擅自 TerminateProcess：被等待的可能是 MSI 安装器，半途强杀会留下半装状态。
        WaitForSingleObject(pi.hProcess, INFINITE);
    }
    DWORD code = 1;
    GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    exitCode = code;
    return wait != WAIT_TIMEOUT;
}

bool RunProcessElevated(const std::wstring& exe, const std::wstring& args, DWORD timeoutMs,
                        DWORD& exitCode, DWORD& lastError, std::wstring& err)
{
    exitCode = 0;
    lastError = 0;
    std::wstring params = args;
    SHELLEXECUTEINFOW sei{};
    sei.cbSize = sizeof(sei);
    sei.fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_FLAG_NO_UI;
    sei.lpVerb = L"runas";
    sei.lpFile = exe.c_str();
    sei.lpParameters = params.empty() ? nullptr : params.c_str();
    sei.nShow = SW_HIDE;
    if (!ShellExecuteExW(&sei))
    {
        lastError = GetLastError();
        err = L"提权启动失败（" + FormatWinError(lastError) + L"）";
        return false;
    }
    if (sei.hProcess == nullptr)
    {
        lastError = ERROR_INVALID_HANDLE;
        err = L"提权启动未返回进程句柄";
        return false;
    }
    DWORD wait = WaitForSingleObject(sei.hProcess, timeoutMs);
    DWORD code = 1;
    GetExitCodeProcess(sei.hProcess, &code);
    CloseHandle(sei.hProcess);
    exitCode = code;
    if (wait == WAIT_TIMEOUT)
    {
        err = L"运行时安装器超时未退出（已等待 " + std::to_wstring(timeoutMs / 60000) + L" 分钟）";
        return false;
    }
    return true;
}

bool WriteAllTextUtf8(const std::wstring& path, const std::wstring& text, bool append)
{
    std::string bytes = BytesUtf8FromUtf16(text);
    HANDLE h = CreateFileW(path.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ, nullptr,
                           append ? OPEN_ALWAYS : CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD written = 0;
    bool ok = true;
    size_t offset = 0;
    while (offset < bytes.size())
    {
        DWORD chunk = static_cast<DWORD>(std::min<size_t>(bytes.size() - offset, 1u << 20));
        if (!WriteFile(h, bytes.data() + offset, chunk, &written, nullptr) || written == 0)
        {
            ok = false;
            break;
        }
        offset += written;
    }
    CloseHandle(h);
    return ok;
}

bool FileSha256(const std::wstring& path, std::wstring& hex)
{
    hex.clear();
    HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                              FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return false;

    BCRYPT_ALG_HANDLE alg = nullptr;
    BCRYPT_HASH_HANDLE hash = nullptr;
    std::vector<unsigned char> object;
    std::vector<unsigned char> digest(32);
    bool ok = false;
    DWORD objectLen = 0;
    DWORD cb = 0;

    if (BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) == 0 &&
        BCryptGetProperty(alg, BCRYPT_OBJECT_LENGTH, reinterpret_cast<PUCHAR>(&objectLen),
                          sizeof(objectLen), &cb, 0) == 0)
    {
        object.resize(objectLen);
        if (BCryptCreateHash(alg, &hash, object.data(), objectLen, nullptr, 0, 0) == 0)
        {
            std::vector<unsigned char> buffer(64 * 1024);
            DWORD read = 0;
            ok = true;
            while (ReadFile(file, buffer.data(), static_cast<DWORD>(buffer.size()), &read, nullptr) && read > 0)
            {
                if (BCryptHashData(hash, buffer.data(), read, 0) != 0)
                {
                    ok = false;
                    break;
                }
            }
            if (ok && BCryptFinishHash(hash, digest.data(), static_cast<ULONG>(digest.size()), 0) != 0)
            {
                ok = false;
            }
        }
        if (hash != nullptr) BCryptDestroyHash(hash);
    }
    if (alg != nullptr) BCryptCloseAlgorithmProvider(alg, 0);
    CloseHandle(file);
    if (ok) hex = HexFromBytes(digest.data(), digest.size());
    return ok;
}

bool LooksLikePeFile(const std::wstring& path)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    unsigned char magic[2] = {0};
    DWORD read = 0;
    bool ok = ReadFile(h, magic, 2, &read, nullptr) && read == 2 && magic[0] == 'M' && magic[1] == 'Z';
    CloseHandle(h);
    return ok;
}

std::vector<std::wstring> ListEntries(const std::wstring& dir)
{
    std::vector<std::wstring> out;
    std::wstring pattern = JoinPath(dir, L"*");
    WIN32_FIND_DATAW fd{};
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return out;
    do
    {
        if (wcscmp(fd.cFileName, L".") == 0 || wcscmp(fd.cFileName, L"..") == 0) continue;
        out.push_back(fd.cFileName);
    } while (FindNextFileW(h, &fd));
    FindClose(h);
    return out;
}

} // namespace mp
