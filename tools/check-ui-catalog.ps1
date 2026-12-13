# A1-06 / A3-09：UiKit 公开类型登记棘轮（ratchet）
#
# 背景：AGENTS §4.1 第 6 条要求「新增公开 UiKit 类型必须在速查表登记」，但一直没人守。
# 2026-12-13 审阅实测：音频可视化整栈（采集 / 格式化 / 频谱 / 视图 / 设置）与 UiLoadShed
# 等 15 个公开类型从未登记，find-control.ps1 对它们零命中——下一个要写频谱、采集、
# 掉帧降级的人只会看到「未登记」兜底列表，于是写出第二份。
#
# 规则：src\UiKit 的公开类型（class / struct / enum / interface / record）必须出现在
# 速查表某张表的首列（反引号包裹）。缺失数 > 基线 → exit 1；低于基线 → 提示下调。
# 基线只降不升：修好一批就把 tools\ui-catalog-baseline.txt 调小并提交。
#
# 用法：powershell -NoProfile -File tools\check-ui-catalog.ps1
# 退出码：0 = 通过；1 = 缺失超过基线；2 = 环境错误。

param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$BaselineFile = (Join-Path $PSScriptRoot 'ui-catalog-baseline.txt')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $BaselineFile)) {
    Write-Error "缺少公开类型登记基线: $BaselineFile"
    exit 2
}

$baselineText = (Get-Content -LiteralPath $BaselineFile -Raw).Trim()
$baseline = 0
if (-not [int]::TryParse($baselineText, [ref]$baseline)) {
    Write-Error "基线文件内容必须是整数，实际: '$baselineText'"
    exit 2
}

$uiKitDir = Join-Path $Root 'src\UiKit'
$catalogPath = Join-Path $Root 'docs\guides\ui-control-catalog-UiKit控件速查表.md'
if (-not (Test-Path -LiteralPath $uiKitDir)) {
    Write-Error "找不到 src\UiKit 目录: $uiKitDir"
    exit 2
}
if (-not (Test-Path -LiteralPath $catalogPath)) {
    Write-Error "找不到控件速查表: $catalogPath"
    exit 2
}

# 只认行首声明：本仓库统一 file-scoped namespace，嵌套公开类型为 0；
# 缩进声明若是将来的嵌套类型，不应算作需要登记的可复用控件。
$declPattern = '^public\s+(?:[A-Za-z]+\s+)*(?:class|struct|enum|interface|record)\s+([A-Za-z_][A-Za-z0-9_]*)'

$declared = New-Object 'System.Collections.Generic.List[string]'
Get-ChildItem -LiteralPath $uiKitDir -Recurse -Filter *.cs -File | ForEach-Object {
    $text = [IO.File]::ReadAllText($_.FullName, [Text.Encoding]::UTF8)
    foreach ($line in ($text -split "`r?`n")) {
        $m = [regex]::Match($line, $declPattern)
        if ($m.Success) { $declared.Add($m.Groups[1].Value) }
    }
}

# 登记口径：表行首列里所有反引号类型名（合并单元格 "A / B" 两个名字都算）。
# 正文里顺带提到的名字不算——§14 第 5 条要求「首列必须是反引号包裹的类型名」。
$namePattern = '`([^`]+)`'
$registered = New-Object 'System.Collections.Generic.HashSet[string]'
$docLines = [IO.File]::ReadAllLines($catalogPath, [Text.Encoding]::UTF8)
foreach ($line in $docLines) {
    if (-not $line.StartsWith('|')) { continue }
    $cells = $line.Split('|')
    if ($cells.Count -lt 5) { continue }
    $first = $cells[1].Trim()
    if (-not $first.StartsWith('`')) { continue }
    foreach ($m in [regex]::Matches($first, $namePattern)) { [void]$registered.Add($m.Groups[1].Value) }
}

$missing = New-Object 'System.Collections.Generic.List[string]'
foreach ($name in ($declared | Sort-Object -Unique)) {
    if (-not $registered.Contains($name)) { $missing.Add($name) }
}

Write-Host ('UiKit 公开类型: {0} 个；速查表首列登记的类型名: {1} 个；未登记: {2} 个（基线 {3}）。' -f `
    ($declared | Sort-Object -Unique).Count, $registered.Count, $missing.Count, $baseline)

if ($missing.Count -gt $baseline) {
    Write-Host '未登记的公开类型（补一行到速查表对应分类，状态列按实际消费者填）:'
    foreach ($name in $missing) { Write-Host ('  - {0}' -f $name) }
    Write-Host '见 AGENTS §4.1 第 6 条与 docs\guides\ui-control-catalog-UiKit控件速查表.md §14。'
    exit 1
}

if ($missing.Count -lt $baseline) {
    Write-Host ('登记已补齐：实际 {0} < 基线 {1}，请把 tools\ui-catalog-baseline.txt 下调到 {0}（棘轮只降不升）。' -f $missing.Count, $baseline)
}

exit 0