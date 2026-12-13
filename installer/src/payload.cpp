#include "payload.h"

#include "log.h"
#include "resource_ids.h"
#include "util.h"

namespace mp {

bool ExtractEmbeddedPayload(const std::wstring& destZip, std::wstring& err)
{
    HRSRC res = FindResourceW(nullptr, MAKEINTRESOURCEW(IDR_PAYLOAD), RT_RCDATA);
    if (res == nullptr)
    {
        err = L"安装包损坏：找不到内嵌 payload（RCDATA）";
        return false;
    }
    DWORD size = SizeofResource(nullptr, res);
    HGLOBAL loaded = LoadResource(nullptr, res);
    const void* data = loaded != nullptr ? LockResource(loaded) : nullptr;
    if (data == nullptr || size == 0)
    {
        err = L"安装包损坏：无法读取内嵌 payload";
        return false;
    }
    HANDLE h = CreateFileW(destZip.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
    {
        err = L"无法写入临时 payload：" + destZip + L"（" + FormatWinError(GetLastError()) + L"）";
        return false;
    }
    const BYTE* cursor = static_cast<const BYTE*>(data);
    DWORD remain = size;
    bool ok = true;
    while (remain > 0)
    {
        DWORD chunk = remain > (1u << 20) ? (1u << 20) : remain;
        DWORD written = 0;
        if (!WriteFile(h, cursor, chunk, &written, nullptr) || written != chunk)
        {
            ok = false;
            break;
        }
        cursor += chunk;
        remain -= chunk;
    }
    CloseHandle(h);
    if (!ok)
    {
        DeleteFileW(destZip.c_str());
        err = L"写入内嵌 payload 失败（磁盘空间或权限）";
        return false;
    }
    g_log.Info(L"payload", L"内嵌 payload 已释放 " + std::to_wstring(size) + L" 字节 -> " + destZip);
    return true;
}

bool ExtractZipWithTar(const std::wstring& zipPath, const std::wstring& destDir, DWORD& tarExit,
                       std::wstring& err)
{
    tarExit = 0;
    std::wstring tar = JoinPath(System32Dir(), L"tar.exe");
    if (!FileExists(tar))
    {
        err = L"系统缺少 tar.exe（需要 Windows 10 1803 及以上）";
        return false;
    }
    if (!FileExists(zipPath))
    {
        err = L"解压源不存在：" + zipPath;
        return false;
    }
    if (!EnsureDir(destDir))
    {
        err = L"无法创建安装目录：" + destDir;
        return false;
    }
    std::wstring args = L"-xf " + QuoteArg(zipPath) + L" -C " + QuoteArg(destDir);
    std::wstring runErr;
    // 大包解压慢一些，给 10 分钟；它不是安装器逻辑的一部分，超时只可能是磁盘异常。
    bool ran = RunProcess(tar, args, 10 * 60 * 1000, tarExit, runErr);
    if (!ran || tarExit != 0)
    {
        err = L"解压失败（tar 退出码 " + std::to_wstring(tarExit) + L"）" +
              (runErr.empty() ? std::wstring() : L"：" + runErr);
        return false;
    }
    return true;
}

} // namespace mp
