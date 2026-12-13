#pragma once

#include "common.h"

namespace mp {

std::wstring ExePath();
std::wstring ExeDirectory();
std::wstring JoinPath(const std::wstring& a, const std::wstring& b);
std::wstring ParentDir(const std::wstring& path);
std::wstring BaseName(const std::wstring& path);
std::wstring QuoteArg(const std::wstring& arg);

bool FileExists(const std::wstring& path);
bool DirExists(const std::wstring& path);
bool EnsureDir(const std::wstring& path, DWORD* lastError = nullptr);
bool IsDirWritable(const std::wstring& dir);
bool IsFileLocked(const std::wstring& path);

std::wstring EnvVar(const wchar_t* name);
std::wstring LocalAppDataDir();
std::wstring TempDir();
std::wstring System32Dir();
std::wstring KnownFolder(REFKNOWNFOLDERID id); // 失败返回空
bool MakeAbsolute(const std::wstring& in, std::wstring& out);

std::wstring FormatWinError(DWORD code);
std::wstring NowStamp();      // 2026-12-13 16:41:02.113
std::wstring NowIso8601();    // 2026-12-13T16:41:02+08:00

std::wstring ToLower(std::wstring s);
bool StartsWithNoCase(const std::wstring& s, const std::wstring& prefix);
bool EqualsNoCase(const std::wstring& a, const std::wstring& b);
std::wstring Trim(const std::wstring& s);

bool DeleteTree(const std::wstring& dir);
// 仅当目录为空时删除；用于清理 installer-tmp 这类空壳父目录，非空时返回 false 且不动它。
bool RemoveDirIfEmpty(const std::wstring& dir);
bool CopyFileTo(const std::wstring& src, const std::wstring& dst, bool overwrite);
std::uint64_t DirectorySize(const std::wstring& dir);

// 起进程并等待。exe 为完整路径（不依赖 PATH），args 为不含 exe 的参数串。
bool RunProcess(const std::wstring& exe, const std::wstring& args, DWORD timeoutMs,
                DWORD& exitCode, std::wstring& err);
// 以管理员身份运行（UAC）。用户拒绝时 lastError=ERROR_CANCELLED(1223)。
bool RunProcessElevated(const std::wstring& exe, const std::wstring& args, DWORD timeoutMs,
                        DWORD& exitCode, DWORD& lastError, std::wstring& err);

bool WriteAllTextUtf8(const std::wstring& path, const std::wstring& text, bool append);
bool FileSha256(const std::wstring& path, std::wstring& hex);
bool LooksLikePeFile(const std::wstring& path);

// 目录枚举（不递归排序），用于找同目录运行时 / 统计内置卡目录。
std::vector<std::wstring> ListEntries(const std::wstring& dir);

} // namespace mp
