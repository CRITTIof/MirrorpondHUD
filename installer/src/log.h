#pragma once

#include "common.h"

namespace mp {

// 安装/卸载日志：%LocalAppData%\MirrorpondHUD\install.log（UTF-8 无 BOM，追加写，每条立即落盘）。
// 字段固定 step / result / code / detail，失败必须有一条 ERROR 或“WARN + 明确回退”。
class InstallLog
{
public:
    InstallLog();
    ~InstallLog();
    InstallLog(const InstallLog&) = delete;
    InstallLog& operator=(const InstallLog&) = delete;

    bool Open(const std::wstring& preferredPath, const std::wstring& banner);
    bool opened() const { return _opened; }
    const std::wstring& path() const { return _path; }

    void Write(const wchar_t* level, const wchar_t* step, const wchar_t* result, int code,
               const std::wstring& detail);
    void Info(const wchar_t* step, const std::wstring& detail);
    void Warn(const wchar_t* step, const std::wstring& detail);
    void Error(const wchar_t* step, int code, const std::wstring& detail);

private:
    bool OpenAt(const std::wstring& path);
    std::wstring _path;
    bool _opened = false;
    CRITICAL_SECTION _cs;
    bool _csReady = false;
};

extern InstallLog g_log;

} // namespace mp
