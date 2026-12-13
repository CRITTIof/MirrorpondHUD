# MirrorpondHUD-Setup.exe 构建脚本（纯 Win32 C++，无第三方依赖）
#
# 流程：读版本 -> dotnet publish(framework-dependent) -> 打包 payload.zip ->
#       生成 version.generated.h 与 payload 资源 -> rc 编译资源 -> cl 编译链接。
# 工具链只需 VS2022 BuildTools（vswhere + vcvars64），dotnet SDK 用来发布应用本体。
#
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1
#   -SkipAppPublish        复用上一次 publish 的 payload（只改 C++ 时用，快很多）
#   -RuntimeVersion/-RuntimeUrl/-RuntimeSha256  覆盖内嵌的 .NET 运行时来源与哈希
#   -Sign                  构建后调用仓库根的 sign.ps1 自签（需要证书已存在）

param(
    [string]$Configuration = "Release",
    [switch]$SkipAppPublish,
    [string]$RuntimeVersion = "",
    [string]$RuntimeUrl = "",
    [string]$RuntimeSha256 = "",
    [switch]$Sign
)

$ErrorActionPreference = "Stop"
$installerDir = $PSScriptRoot
$root = Split-Path -Parent $installerDir
$srcDir = Join-Path $installerDir "src"
$buildDir = Join-Path $installerDir "build"
$payloadDir = Join-Path $buildDir "payload"
$generatedDir = Join-Path $buildDir "generated"
$payloadZip = Join-Path $buildDir "payload.zip"
$outExe = Join-Path $buildDir "MirrorpondHUD-Setup.exe"

function Step($text) { Write-Host ""; Write-Host "[build] $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host "[build][ERROR] $text" -ForegroundColor Red; exit 1 }

# 1. 版本号唯一来源：Directory.Build.props 的 <Version>
$propsPath = Join-Path $root "Directory.Build.props"
if (-not (Test-Path $propsPath)) { Fail "找不到 Directory.Build.props" }
[xml]$props = Get-Content -LiteralPath $propsPath -Raw
$versionNode = @($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1)
if ($versionNode.Count -eq 0) { Fail "Directory.Build.props 里没有 <Version>" }
$version = $versionNode[0].Version.Trim()
$parts = $version.Split(".")
if ($parts.Count -lt 2) { Fail "版本号格式异常：$version" }
$major = [int]$parts[0]
$minor = [int]$parts[1]
$patch = 0
if ($parts.Count -gt 2) { $patch = [int]$parts[2] }

# 2. 运行时来源：默认从 version.h 读（源码里的默认值就是发布事实），参数可覆盖
$versionHeader = Get-Content -LiteralPath (Join-Path $srcDir "version.h") -Raw
function ReadHeaderDefault($name) {
    $pattern = '#define\s+' + $name + '\s+L"([^"]+)"'
    if ($versionHeader -match $pattern) { return $Matches[1] }
    return ""
}
if (-not $RuntimeVersion) { $RuntimeVersion = ReadHeaderDefault "MIRRORPOND_RUNTIME_VERSION" }
if (-not $RuntimeUrl) { $RuntimeUrl = ReadHeaderDefault "MIRRORPOND_RUNTIME_URL" }
if (-not $RuntimeSha256) { $RuntimeSha256 = ReadHeaderDefault "MIRRORPOND_RUNTIME_SHA256" }
if (-not $RuntimeVersion -or -not $RuntimeUrl) { Fail "无法确定 .NET 运行时版本/URL" }
if ($RuntimeUrl -notmatch '^https://') { Fail "运行时必须是固定 HTTPS 地址：$RuntimeUrl" }
if ($RuntimeSha256 -notmatch '^[0-9a-fA-F]{64}$') {
    Fail "运行时 SHA256 必须是 64 位十六进制（拿到真实值后写进 version.h 或传 -RuntimeSha256）：$RuntimeSha256"
}
# 下载地址必须和版本号自洽，避免手改一半导致装错版本。
if ($RuntimeUrl -notmatch [regex]::Escape("windowsdesktop-runtime-$RuntimeVersion-win-x64.exe")) {
    Fail "运行时 URL 与版本 $RuntimeVersion 不匹配：$RuntimeUrl"
}

Step "版本 $version，.NET 桌面运行时 $RuntimeVersion"

# 3. 准备目录
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null
New-Item -ItemType Directory -Force -Path $generatedDir | Out-Null

# 4. 发布应用本体（framework-dependent：主路径需要用户机器有 .NET 8 桌面运行时）
if (-not $SkipAppPublish) {
    Step "dotnet publish framework-dependent -> installer/build/payload"
    if (Test-Path $payloadDir) { Remove-Item -Recurse -Force $payloadDir }
    Push-Location $root
    try {
        # framework-dependent 不能开 EnableCompressionInSingleFile（NETSDK1176：压缩只支持 self-contained）。
        & dotnet publish "MirrorpondHUD.csproj" -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $payloadDir
        if ($LASTEXITCODE -ne 0) { Fail "dotnet publish 失败（exit=$LASTEXITCODE）" }
    } finally {
        Pop-Location
    }
} else {
    Step "-SkipAppPublish：复用现有 payload"
}

$appExe = Join-Path $payloadDir "MirrorpondHUD.exe"
if (-not (Test-Path $appExe)) { Fail "payload 里没有 MirrorpondHUD.exe：$payloadDir" }

# 5. 打包 payload（ZIP 由目标机的 tar.exe 解开；保留 plugins/cards 与全部资源）
Step "压缩 payload.zip"
if (Test-Path $payloadZip) { Remove-Item -Force $payloadZip }
Compress-Archive -Path (Join-Path $payloadDir "*") -DestinationPath $payloadZip -CompressionLevel Optimal
$zipSize = (Get-Item -LiteralPath $payloadZip).Length
Write-Host ("[build] payload.zip = {0:N1} MB" -f ($zipSize / 1MB))

# 6. 生成头文件与资源脚本
Step "生成 version.generated.h 与 payload 资源"
$generatedHeader = Join-Path $generatedDir "version.generated.h"
# here-string 一次写整块：数组元素里用 + 拼字符串会被 PowerShell 当成分隔项（踩过）。
$headerText = @"
#pragma once
// 构建时生成，不要手改：版本来自 Directory.Build.props，运行时来源来自 build.ps1 参数/version.h。
#define MIRRORPOND_VERSION L"$version"
#define MIRRORPOND_VERSION_COMMA $major, $minor, $patch, 0
#define MIRRORPOND_VERSION_DOTTED "$major.$minor.$patch.0"
#define MIRRORPOND_RUNTIME_VERSION L"$RuntimeVersion"
#define MIRRORPOND_RUNTIME_URL L"$RuntimeUrl"
#define MIRRORPOND_RUNTIME_SHA256 L"$RuntimeSha256"
"@
Set-Content -LiteralPath $generatedHeader -Value $headerText -Encoding UTF8

# payload 资源放在 payload.zip 同目录，rc 里只写相对文件名：rc 字符串的反斜杠转义
# 在不同版本上表现不一致，相对路径最稳。
$generatedRc = Join-Path $buildDir "payload.generated.rc"
$rcText = @"
#include "resource_ids.h"
IDR_PAYLOAD RCDATA "payload.zip"
"@
Set-Content -LiteralPath $generatedRc -Value $rcText -Encoding ASCII

# 版本信息资源：rc 不认识 __has_include，所以由构建脚本写死具体数字。
$generatedVersionRc = Join-Path $generatedDir "version.generated.rc"
$versionRcText = @"
#include <windows.h>

VS_VERSION_INFO VERSIONINFO
 FILEVERSION $major,$minor,$patch,0
 PRODUCTVERSION $major,$minor,$patch,0
 FILEFLAGSMASK 0x3fL
 FILEFLAGS 0x0L
 FILEOS VOS_NT_WINDOWS32
 FILETYPE VFT_APP
 FILESUBTYPE VFT2_UNKNOWN
BEGIN
    BLOCK "StringFileInfo"
    BEGIN
        BLOCK "080404b0"
        BEGIN
            VALUE "CompanyName", "CRITTIof"
            VALUE "FileDescription", "MirrorpondHUD Setup"
            VALUE "FileVersion", "$major.$minor.$patch.0"
            VALUE "InternalName", "MirrorpondHUD-Setup"
            VALUE "LegalCopyright", "Copyright (C) CRITTIof"
            VALUE "OriginalFilename", "MirrorpondHUD-Setup.exe"
            VALUE "ProductName", "MirrorpondHUD"
            VALUE "ProductVersion", "$major.$minor.$patch.0"
        END
    END
    BLOCK "VarFileInfo"
    BEGIN
        VALUE "Translation", 0x804, 1200
    END
END
"@
Set-Content -LiteralPath $generatedVersionRc -Value $versionRcText -Encoding ASCII

# 7. 找 VS2022 工具链
Step "定位 VS2022 BuildTools / vcvars64.bat"
$programFilesX86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
$vswhere = Join-Path $programFilesX86 "Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { $vswhere = "C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe" }
if (-not (Test-Path $vswhere)) { Fail "找不到 vswhere.exe（需要 VS2022 BuildTools）" }
$vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vsPath) { Fail "vswhere 没找到带 C++ 工具链的 VS 安装" }
$vcvars = Join-Path $vsPath.Trim() "VC\Auxiliary\Build\vcvars64.bat"
if (-not (Test-Path $vcvars)) { Fail "找不到 vcvars64.bat：$vcvars" }
Write-Host "[build] vcvars64 = $vcvars"

# 8. 编译资源与可执行文件（/utf-8 保证中文字面量按 UTF-8 读；/MT 免 VC 运行库依赖）
Step "rc + cl 编译链接"
$resApp = Join-Path $buildDir "resources.res"
$resPayload = Join-Path $buildDir "payload.res"
$resVersion = Join-Path $buildDir "version.res"
$appRc = Join-Path $installerDir "resources.rc"
$manifestPath = Join-Path $installerDir "installer.manifest"

$cppFiles = @(Get-ChildItem -LiteralPath $srcDir -Filter *.cpp | Sort-Object Name | ForEach-Object { $_.FullName })
if ($cppFiles.Count -eq 0) { Fail "installer/src 下没有 .cpp" }
$cppQuoted = ($cppFiles | ForEach-Object { '"' + $_ + '"' }) -join ' '

$clLine = 'cl /nologo /utf-8 /O2 /MT /std:c++17 /W4 /EHsc /DUNICODE /D_UNICODE /I "' + $srcDir + '" /I "' + $generatedDir + '" ' + $cppQuoted + ' "' + $resApp + '" "' + $resPayload + '" /Fe:"' + $outExe + '" /link /SUBSYSTEM:WINDOWS /MANIFEST:EMBED /MANIFESTINPUT:"' + $manifestPath + '" winhttp.lib bcrypt.lib shell32.lib ole32.lib comctl32.lib advapi32.lib shlwapi.lib user32.lib gdi32.lib kernel32.lib'

$commands = @(
    ('call "' + $vcvars + '" >nul'),
    ('rc /nologo /fo "' + $resApp + '" /I "' + $srcDir + '" /I "' + (Join-Path $root "assets") + '" "' + $appRc + '"'),
    ('rc /nologo /fo "' + $resVersion + '" "' + $generatedVersionRc + '"'),
    ('cd /d "' + $buildDir + '"'),
    ('rc /nologo /fo "' + $resPayload + '" /I "' + $srcDir + '" payload.generated.rc'),
    $clLine
)
$batch = $commands -join " && "
cmd /c $batch
if ($LASTEXITCODE -ne 0) { Fail "C++ 编译/链接失败（exit=$LASTEXITCODE）" }
if (-not (Test-Path $outExe)) { Fail "没有产出 $outExe" }

# 9. 可选自签（开发期；公开分发前必须换成正式证书）
if ($Sign) {
    $signScript = Join-Path $root "sign.ps1"
    if (Test-Path $signScript) {
        Step "自签（sign.ps1）"
        & powershell -NoProfile -ExecutionPolicy Bypass -File $signScript -Exe $outExe
        if ($LASTEXITCODE -ne 0) { Fail "签名失败（exit=$LASTEXITCODE）" }
    } else {
        Write-Host "[build][WARN] -Sign 已指定但仓库根没有 sign.ps1，跳过" -ForegroundColor Yellow
    }
}

$exeSize = (Get-Item -LiteralPath $outExe).Length
Write-Host ""
Write-Host "[build][OK] MirrorpondHUD-Setup.exe" -ForegroundColor Green
Write-Host ("  版本      : {0}（.NET 桌面运行时 {1}）" -f $version, $RuntimeVersion)
Write-Host ("  输出      : {0}" -f $outExe)
Write-Host ("  大小      : {0:N1} MB（内含 payload.zip {1:N1} MB）" -f ($exeSize / 1MB), ($zipSize / 1MB))
Write-Host "  自测建议  : MirrorpondHUD-Setup.exe --silent --dir .tmp\install-test --no-launch --no-shortcut --no-registry --self-contained installer\build\payload.zip"
