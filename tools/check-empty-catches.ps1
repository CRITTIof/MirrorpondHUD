# X-9：空 catch 棘轮（ratchet）。
#
# 背景：审阅发现全仓 138+ 处 `catch { }`，其中 Dispose / 释放路径是合法的，
# 业务路径（加载、解码、采样、UI 状态）吞错则违反 AGENTS §5。
# 逐个改写风险高（AGENTS §4.1 明确禁止批量合并/删除空 catch），
# 所以这里做“只降不升”的棘轮：
#   - 计数全仓 src/**/*.cs 里的空 catch 块；
#   - 超过 tools/empty-catch-baseline.txt 的数量就让 CI 失败；
#   - 新增代码请用 SafeRelease.Run(...) 或带日志的 catch，不要新增空 catch。
# 修复一批后，把基线数字调小并提交（棘轮只会向下走）。

param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$BaselineFile = (Join-Path $PSScriptRoot 'empty-catch-baseline.txt'),
    [string]$SilentBaselineFile = (Join-Path $PSScriptRoot 'silent-catch-baseline.txt')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $BaselineFile)) {
    Write-Error "缺少空 catch 基线文件: $BaselineFile"
    exit 2
}

$baselineText = (Get-Content -LiteralPath $BaselineFile -Raw).Trim()
$baseline = 0
if (-not [int]::TryParse($baselineText, [ref]$baseline)) {
    Write-Error "基线文件内容必须是整数，实际: '$baselineText'"
    exit 2
}

$srcDir = Join-Path $Root 'src'
if (-not (Test-Path -LiteralPath $srcDir)) {
    Write-Error "找不到 src 目录: $srcDir"
    exit 2
}

# 匹配 catch / catch (Exception) / catch (Exception ex) 且方法体为空（允许空白与换行）。
$pattern = 'catch\s*(\([^)]*\))?\s*\{\s*\}'

$counts = @{}
$total = 0
Get-ChildItem -LiteralPath $srcDir -Recurse -Filter *.cs -File | ForEach-Object {
    $text = Get-Content -LiteralPath $_.FullName -Raw
    $lines = $text -split "`r?`n"
    $matches = [regex]::Matches($text, $pattern)
    $real = 0
    foreach ($m in $matches) {
        # 注释里的示例（如 /// 说明不要写 catch { }）不是真实 catch，别计入棘轮。
        $lineNo = ($text.Substring(0, $m.Index) -split "`n").Count
        $line = if ($lineNo -le $lines.Count) { $lines[$lineNo - 1] } else { "" }
        if ($line.TrimStart().StartsWith('//')) { continue }
        $real++
    }
    if ($real -gt 0) {
        $relative = $_.FullName.Substring($Root.Length).TrimStart('\', '/')
        $area = ($relative -split '[\\/]')[1]
        if (-not $counts.ContainsKey($area)) { $counts[$area] = 0 }
        $counts[$area] += $real
        $total += $real
    }
}

# 2026-11-14（深度审阅 W3-10 / 工具链小节）：`catch (T) { // 只有注释 }` 不会被上面的空块正则命中，
# 于是这类写法完全隐身——`GlassBackdrop.IsTransparencyEnabled` 就是借此把注册表读取失败静默吞掉。
# 这里单独统计并逐条列出「文件:行」，让注释体 catch 无处躲。
# 但基线仍只对"裸空 catch"计数：某个注释体 catch 是不是良性竞态需要人判断，
# 自动把它计入并抬高基线，等于把真实债务洗白成"已接受"。
$commentPattern = 'catch\s*(\([^)]*\))?\s*\{([^}]*)\}'
$commentOnly = @()
Get-ChildItem -LiteralPath $srcDir -Recurse -Filter *.cs -File | ForEach-Object {
    $text = Get-Content -LiteralPath $_.FullName -Raw
    foreach ($m in [regex]::Matches($text, $commentPattern)) {
        $body = $m.Groups[2].Value
        if ($body.Trim() -eq '') { continue }        # 裸空 catch，已由上面的棘轮计数
        $effective = @(($body -split "`r?`n") | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' -and -not $_.StartsWith('//') })
        if ($effective.Count -ne 0) { continue }     # 体内有真实语句，不是空 catch
        $lineNo = ($text.Substring(0, $m.Index) -split "`n").Count
        $relative = $_.FullName.Substring($Root.Length).TrimStart('\', '/')
        $commentOnly += ("{0}:{1}" -f $relative, $lineNo)
    }
}

Write-Host "[INFO] 空 catch 统计（$total 处，基线 $baseline）"
$counts.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object {
    Write-Host ("       {0,-12} {1}" -f $_.Key, $_.Value)
}
if ($commentOnly.Count -gt 0) {
    Write-Host "[INFO] 注释体 catch（不计入基线，需人判断是否良性竞态）：$($commentOnly.Count) 处"
    $commentOnly | Sort-Object | ForEach-Object { Write-Host "       $_" }
}

# 2026-12-13（一致性与模块化审阅 A4-03）：空块正则只认「体内什么都没有」，
# catch { return ""; } / catch { return false; } 这类「非空但静默」的吞错完全隐身。
# 补一条独立棘轮：体内有真实语句、却既没日志也没重新抛出、也没有 allow 标记 → 静默 catch。
# 用独立基线（silent-catch-baseline.txt），不抬高上面的空 catch 基线。
if (-not (Test-Path -LiteralPath $SilentBaselineFile)) {
    Write-Error "缺少静默 catch 基线文件: $SilentBaselineFile"
    exit 2
}
$silentText = ((Get-Content -LiteralPath $SilentBaselineFile -Raw -Encoding UTF8) -split "\r?\n" | Where-Object { $_.Trim() -ne '' -and -not $_.Trim().StartsWith('#') } | Select-Object -First 1).Trim()
$silentBaseline = 0
if (-not [int]::TryParse($silentText, [ref]$silentBaseline)) {
    Write-Error "静默 catch 基线文件内容必须是整数，实际: '$silentText'"
    exit 2
}

$silentItems = New-Object System.Collections.Generic.List[string]
$silentPattern = 'catch\b[^{;]*\{'
$silentLogPattern = '(?i)(Log\.|LogThrottle|Trace\.|Debug\.|throw\b|LastError|\.Message|FailFor|ReportFailure|allow-silent-catch)'
foreach ($file in (Get-ChildItem -LiteralPath $srcDir -Recurse -Filter *.cs -File)) {
    $text = Get-Content -LiteralPath $file.FullName -Raw
    $fileLines = $text -split "\r?\n"
    foreach ($m in [regex]::Matches($text, $silentPattern)) {
        $lineNo = ($text.Substring(0, $m.Index) -split "\r?\n").Count
        $lineText = if ($lineNo -le $fileLines.Count) { $fileLines[$lineNo - 1] } else { '' }
        if ($lineText.TrimStart().StartsWith("//")) { continue }

        $open = $m.Index + $m.Length - 1
        $depth = 0
        $end = -1
        for ($i = $open; $i -lt $text.Length; $i++) {
            $ch = $text[$i]
            if ($ch -eq '{') { $depth++ }
            elseif ($ch -eq '}') {
                $depth--
                if ($depth -eq 0) { $end = $i; break }
            }
        }
        if ($end -lt 0) { continue }
        $body = $text.Substring($open + 1, $end - $open - 1)
        if ($body.Trim() -eq '') { continue }
        if ($body -match $silentLogPattern) { continue }
        $effective = @(($body -split "\r?\n") | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' -and -not $_.StartsWith("//") })
        if ($effective.Count -eq 0) { continue }

        $relative = $file.FullName.Substring($Root.Length).TrimStart('\', '/')
        $silentItems.Add(('{0}:{1}' -f $relative, $lineNo))
    }
}

$silentItems = @($silentItems | Sort-Object)
Write-Host "[INFO] 静默 catch（体内有语句、无日志/无抛出）：$($silentItems.Count) 处，基线 $silentBaseline"
foreach ($item in $silentItems) { Write-Host "       $item" }

if ($total -gt $baseline) {
    Write-Host "[ERROR] 空 catch 数量比基线多了 $($total - $baseline) 处。" -ForegroundColor Red
    Write-Host "        新代码请用 SafeRelease.Run(...) 或带 Log.Warn/Error 的 catch；"
    Write-Host "        确实合法（Dispose 收尾）的，请放到 SafeRelease 调用里，不要新增裸 catch。"
    exit 1
}

if ($total -lt $baseline) {
    Write-Host "[INFO] 空 catch 已少于基线，请把 tools/empty-catch-baseline.txt 更新为 $total。" -ForegroundColor Yellow
}

if ($silentItems.Count -gt $silentBaseline) {
    Write-Host "[ERROR] 静默 catch 比基线多了 $($silentItems.Count - $silentBaseline) 处。" -ForegroundColor Red
    Write-Host "        catch 里要么 Log.Warn/Error，要么 throw，要么收窄异常并加 // allow-silent-catch: 原因。"
    exit 1
}
if ($silentItems.Count -lt $silentBaseline) {
    Write-Host "[INFO] 静默 catch 已少于基线，请把 tools/silent-catch-baseline.txt 更新为 $($silentItems.Count)。" -ForegroundColor Yellow
}

Write-Host "[OK] 空 catch 棘轮通过。"
exit 0
