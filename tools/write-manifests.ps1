param(
    [Parameter(Mandatory=$true)][string]$Version,
    [Parameter(Mandatory=$true)][string]$Source,
    [Parameter(Mandatory=$true)][string]$Dest
)

# 2.48.1：卡片拥有独立版本（version，从 1.0.0 开始，由插件自己维护）；
# appVersion 记录本次构建匹配的宿主软件版本（$(Version)），用于诊断“卡片是否针对当前宿主构建”。
# 源码 manifest 保留 id/name/version/apiVersion/entryType/assembly/author。
$ErrorActionPreference = 'Stop'
$count = 0
Get-ChildItem -Path $Source -Directory | ForEach-Object {
    $manifest = Join-Path $_.FullName 'manifest.json'
    if (-not (Test-Path $manifest)) { return }

    $data = Get-Content $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $data.PSObject.Properties['version'] -or [string]::IsNullOrWhiteSpace($data.version)) {
        $data.version = '1.0.0'
    }
    if ($data.version -notmatch '^\d+\.\d+\.\d+') {
        throw "manifest version 必须是 x.y.z: $manifest = $($data.version)"
    }
    $data | Add-Member -NotePropertyName appVersion -NotePropertyValue $Version -Force
    # 2.49.10（深度审阅 W6-02）：contractsVersion 与 appVersion 一样由构建写入，覆盖源码里手写的值。
    # 内置卡与宿主同一次构建，Contracts 版本即宿主版本。不覆盖的后果实测过：9 份 manifest 停在
    # 2.45.1 / 2.46.8 / 2.49.5，全部低于宿主，每次启动刷 9 条“针对较旧 Contracts 编译”的误报。
    $data | Add-Member -NotePropertyName contractsVersion -NotePropertyValue $Version -Force

    $targetDir = Join-Path $Dest $data.id
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
    $json = $data | ConvertTo-Json -Depth 8
    Set-Content -Path (Join-Path $targetDir 'manifest.json') -Value $json -Encoding UTF8
    $count++
}
# A2-12：BundledCardPluginFile 仍是逐卡手写的 id→dll 映射，漏一条的后果是“卡片静默不被发布”
# （构建成功、运行时才发现缺卡）。这里用 manifest 里的 assembly 反查 DLL，把漏配变成构建失败。
$missing = @()
Get-ChildItem -Path $Source -Directory | ForEach-Object {
    $manifest = Join-Path $_.FullName 'manifest.json'
    if (-not (Test-Path $manifest)) { return }
    $data = Get-Content $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
    # manifest 的 assembly 字段自带扩展名（MirrorpondHUD.Cards.Chat.dll），不要再拼一次。
    $dll = Join-Path (Join-Path $Dest $data.id) $data.assembly
    if (-not (Test-Path $dll)) { $missing += ($data.id + ' -> ' + $dll) }
}
if ($missing.Count -gt 0) {
    throw ("插件 DLL 未复制到输出目录（检查 MirrorpondHUD.csproj 的 BundledCardPluginFile）：`n  " + ($missing -join "`n  "))
}
Write-Host "[OK] generated $count card manifest(s) version=$Version"
