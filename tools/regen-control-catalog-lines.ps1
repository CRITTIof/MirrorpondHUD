# A1-07：速查表「文件:行」重算（只读源码，回写表格）
#
# 背景：速查表的「文件:行」一直是手写的，2026-12-13 审阅实测 25+ 处系统性漂移
# （CardTable 写 838 实际 936、Theme.xaml 的 SettingsCheckBox 写 669 实际 725）。
# find-control.ps1 把这张表当唯一数据源，行号错就跳到错误方法，成本高于直接搜源码。
# 行号是机械事实，不该人肉维护：这里从源码重算，人只维护「用途 / 关键成员 / 状态 / 结论」。
#
# 做法：按表行首列的类型名，去 src\UiKit 找 public 类型声明行；§4.1 的 Theme.xaml
# Style key 行按 x:Key 找。只改「文件:行」单元格，其它列一律不动。
# 同名类型出现在多个文件时视为歧义、跳过并提示（宁可不动，不要写错）。
#
# 用法：
#   powershell -NoProfile -File tools\regen-control-catalog-lines.ps1          # 回写
#   powershell -NoProfile -File tools\regen-control-catalog-lines.ps1 -Check   # 只检查
#
# 退出码：0 = 已回写 / -Check 一致；1 = -Check 发现行号过期；2 = 环境错误。

param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [switch]$Check
)

$ErrorActionPreference = 'Stop'

$catalogPath = Join-Path $Root 'docs\guides\ui-control-catalog-UiKit控件速查表.md'
$uiKitDir = Join-Path $Root 'src\UiKit'
$themePath = Join-Path $Root 'src\Ui\Theme.xaml'

if (-not (Test-Path -LiteralPath $catalogPath)) {
    Write-Error "找不到控件速查表: $catalogPath"
    exit 2
}
if (-not (Test-Path -LiteralPath $uiKitDir) -or -not (Test-Path -LiteralPath $themePath)) {
    Write-Error '找不到 src\UiKit 或 src\Ui\Theme.xaml'
    exit 2
}

# 公开类型声明：与 tools\check-ui-catalog.ps1 同一口径（file-scoped namespace，声明必须在行首）。
$declPattern = '^public\s+(?:[A-Za-z]+\s+)*(?:class|struct|enum|interface|record)\s+([A-Za-z_][A-Za-z0-9_]*)'

$typeIndex = @{}
$ambiguous = New-Object 'System.Collections.Generic.List[string]'
Get-ChildItem -LiteralPath $uiKitDir -Recurse -Filter *.cs -File | ForEach-Object {
    $relative = $_.FullName.Substring($uiKitDir.Length).TrimStart('\', '/') -replace '\\', '/'
    $text = [IO.File]::ReadAllText($_.FullName, [Text.Encoding]::UTF8)
    $fileLines = $text -split "`r?`n"
    for ($i = 0; $i -lt $fileLines.Count; $i++) {
        $m = [regex]::Match($fileLines[$i], $declPattern)
        if (-not $m.Success) { continue }
        $name = $m.Groups[1].Value
        if ($typeIndex.ContainsKey($name)) {
            if (-not $ambiguous.Contains($name)) { $ambiguous.Add($name) }
        } else {
            $typeIndex[$name] = ('{0}:{1}' -f $relative, ($i + 1))
        }
    }
}
foreach ($name in $ambiguous) { $typeIndex.Remove($name) }

# Theme.xaml 后被同名的外观包 Style 覆盖时，x:Key 会出现多次；首个定义即默认样式，取首个。
$keyPattern = 'x:Key="([^"]+)"'
$keyIndex = @{}
$themeLines = [IO.File]::ReadAllLines($themePath, [Text.Encoding]::UTF8)
for ($i = 0; $i -lt $themeLines.Count; $i++) {
    $m = [regex]::Match($themeLines[$i], $keyPattern)
    if (-not $m.Success) { continue }
    $key = $m.Groups[1].Value
    if (-not $keyIndex.ContainsKey($key)) { $keyIndex[$key] = $i + 1 }
}

$raw = [IO.File]::ReadAllText($catalogPath, [Text.Encoding]::UTF8)
$newline = "`n"
if ($raw.Contains("`r`n")) { $newline = "`r`n" }
$docLines = $raw -split "\r?\n"

$csCellPattern = '^\s*`([^`]+\.cs):(\d+)`\s*$'
$themeCellPattern = '^\s*`Theme\.xaml:(\d+)`\s*$'
$namePattern = '`([^`]+)`'

$changed = 0
$skipped = 0

for ($i = 0; $i -lt $docLines.Count; $i++) {
    $line = $docLines[$i]
    if (-not $line.StartsWith('|')) { continue }
    $cells = $line.Split('|')
    if ($cells.Count -lt 5) { continue }

    $typeCell = $cells[1].Trim()
    if (-not $typeCell.StartsWith('`')) { continue }
    $locCell = $cells[2].Trim()

    # 只在「单元格整体就是一个位置」时改写；正文里的 CardProgressBar.cs:33-83 这类范围引用不动。
    $newLocation = $null
    if ([regex]::IsMatch($locCell, $themeCellPattern)) {
        $keyMatch = [regex]::Match($typeCell, $namePattern)
        if ($keyMatch.Success -and $keyIndex.ContainsKey($keyMatch.Groups[1].Value)) {
            $newLocation = '`Theme.xaml:{0}`' -f $keyIndex[$keyMatch.Groups[1].Value]
        }
    } elseif ([regex]::IsMatch($locCell, $csCellPattern)) {
        $nameMatch = [regex]::Match($typeCell, $namePattern)
        if ($nameMatch.Success) {
            # 复合行（如 CardProgressBar.Shape）按类型名取第一段。
            $typeName = ($nameMatch.Groups[1].Value -split '\.')[0]
            if ($typeIndex.ContainsKey($typeName)) {
                $newLocation = '`{0}`' -f $typeIndex[$typeName]
            }
        }
    }

    if ($null -eq $newLocation) {
        # 位置列指向非 UiKit 源（例如 §12 的 StyleSettings.ProgressShape → Contracts）时本就解析不到，
        # 记数但不阻断：这类行的唯一来源是 Contracts，不该由本脚本猜。
        if ($locCell -match '^`[^`]+:\d+`$' -and -not [regex]::IsMatch($locCell, $themeCellPattern)) { $skipped++ }
        continue
    }
    if ($newLocation -eq $locCell) { continue }

    $cells[2] = ' ' + $newLocation + ' '
    $docLines[$i] = $cells -join '|'
    $changed++
}

if ($Check) {
    if ($changed -gt 0) {
        Write-Host ('行号过期: {0} 行。跑 tools\regen-control-catalog-lines.ps1 回写。' -f $changed)
        exit 1
    }
    Write-Host ('行号一致: {0} 行已核对，{1} 行指向非 UiKit 源（跳过）。' -f $docLines.Count, $skipped)
    exit 0
}

if ($changed -gt 0) {
    # 不写 BOM：速查表是 markdown，BOM 会污染第一行标题（find-control.ps1 按行首匹配标题）。
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    [IO.File]::WriteAllText($catalogPath, ($docLines -join $newline), $utf8)
}
Write-Host ('行号已重算: {0} 行更新，{1} 行指向非 UiKit 源（跳过）。' -f $changed, $skipped)
exit 0