#pragma once

// 版本与 .NET 运行时来源常量。
// build.ps1 读 Directory.Build.props 的 <Version> 后生成 build/generated/version.generated.h，
// 把这三个值以宏形式覆盖掉；源码里的默认值必须与当前仓库版本一致，且运行时 SHA256 必须是
// 真实值（见 docs/design/installer-安装器设计.md §4.1 的更新步骤）。
#if defined(__has_include)
#  if __has_include("version.generated.h")
#    include "version.generated.h"
#  endif
#endif

#ifndef MIRRORPOND_VERSION
#define MIRRORPOND_VERSION L"2.52.0"
#endif

// 资源版本号是纯数字四段，用来写 VS_VERSIONINFO；字符串形式给“应用和功能”显示。
#ifndef MIRRORPOND_VERSION_COMMA
#define MIRRORPOND_VERSION_COMMA 2, 52, 0, 0
#endif
#ifndef MIRRORPOND_VERSION_DOTTED
#define MIRRORPOND_VERSION_DOTTED "2.52.0.0"
#endif

#ifndef MIRRORPOND_RUNTIME_VERSION
#define MIRRORPOND_RUNTIME_VERSION L"8.0.34"
#endif
#ifndef MIRRORPOND_RUNTIME_URL
#define MIRRORPOND_RUNTIME_URL L"https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.34/windowsdesktop-runtime-8.0.34-win-x64.exe"
#endif
// 8.0.34 win-x64 的真实 SHA256：本地下载后计算，并与 release-metadata 8.0 的 SHA512 交叉核对。
#ifndef MIRRORPOND_RUNTIME_SHA256
#define MIRRORPOND_RUNTIME_SHA256 L"37aa8a02acc1973ddd7e3de993a02007ccef26b48fa35b09d087fa8ab4602795"
#endif
