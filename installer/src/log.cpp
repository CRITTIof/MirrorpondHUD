#include "log.h"

#include "util.h"

#include <cstdio>

namespace mp {

InstallLog g_log;

InstallLog::InstallLog()
{
    InitializeCriticalSection(&_cs);
    _csReady = true;
}

InstallLog::~InstallLog()
{
    if (_csReady) DeleteCriticalSection(&_cs);
}

bool InstallLog::OpenAt(const std::wstring& path)
{
    std::wstring parent = ParentDir(path);
    if (!parent.empty()) EnsureDir(parent);
    // 先真写一行探测：只判断“目录存在”不够，安装目录可能被 ACL 拒绝。
    if (!WriteAllTextUtf8(path, L"", true)) return false;
    _path = path;
    _opened = true;
    return true;
}

bool InstallLog::Open(const std::wstring& preferredPath, const std::wstring& banner)
{
    if (!OpenAt(preferredPath))
    {
        // 首选位置不可写（只读盘/ACL）时退回临时目录；两处都失败也要继续安装，只是没日志。
        std::wstring fallback = JoinPath(JoinPath(TempDir(), L"MirrorpondHUD-Setup"), L"install.log");
        if (!OpenAt(fallback))
        {
            _path = preferredPath;
            _opened = false;
            return false;
        }
        Write(L"WARN", L"log", L"fallback", 0,
              L"首选日志位置不可写，改用 " + fallback);
    }
    Write(L"INFO", L"log", L"open", 0, banner);
    return true;
}

void InstallLog::Write(const wchar_t* level, const wchar_t* step, const wchar_t* result, int code,
                       const std::wstring& detail)
{
    if (!_opened) return;
    EnterCriticalSection(&_cs);
    std::wstring line = NowStamp();
    line += L" [";
    line += level;
    line += L"] step=";
    line += step;
    line += L" result=";
    line += result;
    line += L" code=";
    line += std::to_wstring(code);
    line += L" detail=";
    line += detail;
    line += L"\r\n";
    WriteAllTextUtf8(_path, line, true);
    LeaveCriticalSection(&_cs);
}

void InstallLog::Info(const wchar_t* step, const std::wstring& detail)
{
    Write(L"INFO", step, L"ok", 0, detail);
}

void InstallLog::Warn(const wchar_t* step, const std::wstring& detail)
{
    Write(L"WARN", step, L"skip", 0, detail);
}

void InstallLog::Error(const wchar_t* step, int code, const std::wstring& detail)
{
    Write(L"ERROR", step, L"fail", code, detail);
}

} // namespace mp
