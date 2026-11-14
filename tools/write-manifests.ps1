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

    $targetDir = Join-Path $Dest $data.id
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
    $json = $data | ConvertTo-Json -Depth 8
    Set-Content -Path (Join-Path $targetDir 'manifest.json') -Value $json -Encoding UTF8
    $count++
}
Write-Host "[OK] generated $count card manifest(s) version=$Version"
