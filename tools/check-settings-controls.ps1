# 设置页控件棘轮（ratchet）：只报告，不阻断默认构建。
#
# 背景：设置页控件套件（Task 1–7）把颜色行收敛到 CardColorPicker、复选框收敛到全局 CheckBox 样式，
# 但 SettingsWindow.xaml 里仍有 31 个裸 <CheckBox（23 个分区未迁）。逐个重写风险高，
# 所以先做“只降不升”的棘轮，与 tools/check-empty-catches.ps1 同模式：
#   - 统计 SettingsWindow.xaml 的裸 <CheckBox / SettingsColorRow / 颜色行「选择…」；
#   - 超过 tools/settings-control-baseline.txt 或命中禁用模式 → 输出 文件:行 并 exit 1；
#   - -ReportOnly 只输出（违规时 exit 0；环境/基线文件错误仍 exit 2），用于迁移过程中看进度，不作为 CI 门禁；
#   - -SelfTest 在临时目录造越界夹具，验证“越界真的会 exit 1”（门禁不是摆设）。
# 修掉一批裸控件后把基线调小并提交（棘轮只会向下走）。
#
# 用法：
#   powershell -NoProfile -File tools/check-settings-controls.ps1 -ReportOnly
#   powershell -NoProfile -File tools/check-settings-controls.ps1
#   powershell -NoProfile -File tools/check-settings-controls.ps1 -SelfTest
#
# 退出码：0 = 通过；1 = 超基线或命中禁用模式；2 = 环境/基线文件错误。
# -ReportOnly 恒为 0（只报告；环境/基线文件错误仍返回 2）；-SelfTest 自身通过 0、夹具行为异常 1。

[CmdletBinding()]
param(
    [string]$Root,
    [switch]$ReportOnly,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$Utf8 = New-Object System.Text.UTF8Encoding($false)

if ([string]::IsNullOrEmpty($Root)) {
    # 默认从脚本位置推仓库根，不写死绝对路径（脚本可整体挪到其它 checkout）。
    $Root = Split-Path -Parent $PSScriptRoot
}
if (-not (Test-Path -LiteralPath $Root)) {
    Write-Error "找不到仓库根目录: $Root" -ErrorAction Continue
    exit 2
}
$Root = (Resolve-Path -LiteralPath $Root).Path
$baselinePath = Join-Path $Root (Join-Path 'tools' 'settings-control-baseline.txt')

function Read-Utf8([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return [IO.File]::ReadAllText($Path, $Utf8)
}

function Get-RelativePath([string]$FullName) {
    return $FullName.Substring($Root.Length).TrimStart('\', '/')
}

# 枚举源码文件：bin/obj 是构建产物，.git 是元数据，都不该被棘轮扫到。
function Get-SourceFiles {
    param([string]$Directory, [string]$Filter)
    if (-not (Test-Path -LiteralPath $Directory)) { return @() }
    return @(Get-ChildItem -LiteralPath $Directory -Recurse -Filter $Filter -File |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj|\.git)[\\/]' })
}

# 按行扫描并返回 { Line, Count, Text }。
# 注释必须排除：AGENTS/速查表/设计文档会引用这些写法做示例，一条“不要写 new CheckBox(”
# 的说明不该自己触发门禁。只处理行首注释与块注释（本项目注释都从行首开始）。
function Get-MatchLines {
    param(
        [string]$Path,
        [string]$Pattern,
        [ValidateSet('cs', 'xaml')][string]$CommentStyle = 'cs'
    )

    $found = New-Object System.Collections.Generic.List[object]
    $text = Read-Utf8 $Path
    if ($null -eq $text) { return ,$found }

    $lines = $text -split "`r?`n"
    $inBlock = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $trimmed = $lines[$i].TrimStart()
        if ($inBlock) {
            if (($CommentStyle -eq 'xaml' -and $trimmed.Contains('-->')) -or
                ($CommentStyle -eq 'cs' -and $trimmed.Contains('*/'))) { $inBlock = $false }
            continue
        }
        if ($CommentStyle -eq 'xaml' -and $trimmed.StartsWith('<!--')) {
            if (-not $trimmed.Contains('-->')) { $inBlock = $true }
            continue
        }
        if ($CommentStyle -eq 'cs' -and $trimmed.StartsWith('//')) { continue }
        if ($CommentStyle -eq 'cs' -and $trimmed.StartsWith('/*')) {
            if (-not $trimmed.Contains('*/')) { $inBlock = $true }
            continue
        }

        $scan = $lines[$i]
        if ($CommentStyle -eq 'xaml') { $scan = [regex]::Replace($scan, '<!--.*?-->', '') }
        $matches = [regex]::Matches($scan, $Pattern)
        if ($matches.Count -eq 0) { continue }
        $found.Add([pscustomobject]@{ Line = $i + 1; Count = $matches.Count; Text = $lines[$i].Trim() })
    }

    return ,$found
}

function Sum-Matches($Items) {
    $total = 0
    foreach ($item in $Items) { $total += $item.Count }
    return $total
}

# 颜色行的“选择…”按钮：迁移前是 TextBox + Button Content="选择…" Click="Pick*ColorClick"。
# 背景图片 / 文件选择按钮长得一样（PickBackgroundImageClick），按处理名里的 Image/File 排除；
# 其余“选择…”按钮一律按颜色行处理——Task 6 之后这里应当是 0。
function Get-ColorRowPickButtons([string]$Path) {
    $found = New-Object System.Collections.Generic.List[object]
    $text = Read-Utf8 $Path
    if ($null -eq $text) { return ,$found }

    $lines = $text -split "`r?`n"
    $inBlock = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $trimmed = $lines[$i].TrimStart()
        if ($inBlock) { if ($trimmed.Contains('-->')) { $inBlock = $false }; continue }
        if ($trimmed.StartsWith('<!--')) {
            if (-not $trimmed.Contains('-->')) { $inBlock = $true }
            continue
        }

        $scan = [regex]::Replace($lines[$i], '<!--.*?-->', '')
        if ($scan -notmatch 'Content\s*=\s*"选择…"') { continue }
        $handler = ''
        $m = [regex]::Match($scan, 'Click\s*=\s*"([A-Za-z0-9_]+)"')
        if ($m.Success) { $handler = $m.Groups[1].Value }
        if ($handler -match '(?i)(image|file)') { continue }
        $found.Add([pscustomobject]@{ Line = $i + 1; Count = 1; Text = $lines[$i].Trim() })
    }

    return ,$found
}

function Read-Baseline([string]$Path) {
    $values = @{
        'settingswindow.bare-checkbox'         = 0
        'settingswindow.bare-select'           = 0
        'settingswindow.bare-slider'           = 0
        'settingswindow.settings-color-row'    = 0
        'settingswindow.color-row-pick-button' = 0
    }
    if (-not (Test-Path -LiteralPath $Path)) {
        Write-Error "缺少设置页控件基线文件: $Path" -ErrorAction Continue
        exit 2
    }
    foreach ($line in [IO.File]::ReadAllLines($Path, $Utf8)) {
        $text = $line.Trim()
        if ($text -eq '' -or $text.StartsWith('#')) { continue }
        $sep = $text.IndexOf('=')
        if ($sep -le 0) {
            Write-Error "基线行格式应为 key=value，实际: '$text'" -ErrorAction Continue
            exit 2
        }
        $key = $text.Substring(0, $sep).Trim()
        $valueText = $text.Substring($sep + 1).Trim()
        $value = 0
        if (-not [int]::TryParse($valueText, [ref]$value)) {
            Write-Error "基线值必须是整数，$key = '$valueText'" -ErrorAction Continue
            exit 2
        }
        if (-not $values.ContainsKey($key)) {
            Write-Error "基线里出现未知 key: $key" -ErrorAction Continue
            exit 2
        }
        $values[$key] = $value
    }
    return $values
}

function New-FixtureFile {
    param([string]$Base, [string]$Relative, [string]$Content)
    $path = Join-Path $Base $Relative
    $dir = Split-Path -Parent $path
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($path, $Content, $Utf8)
}

function Invoke-RatchetProbe {
    param([string]$ScriptPath, [string]$FixtureRoot)
    $psExe = Join-Path $PSHOME 'powershell.exe'
    $output = & $psExe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath -Root $FixtureRoot 2>&1
    return [pscustomobject]@{
        ExitCode = $LASTEXITCODE
        Output   = ($output | Out-String)
    }
}

# -SelfTest：在临时目录造两套夹具（干净 / 越界），用子进程跑本脚本，验证退出码。
# 用子进程而不是内部函数，是因为这里要验证的正是“脚本退出码”——门禁的对外契约。
function Invoke-SelfTest {
    $scriptPath = $PSCommandPath
    $base = Join-Path ([IO.Path]::GetTempPath()) ('mirrorpond-settings-ratchet-selftest-' + [Guid]::NewGuid().ToString('N'))
    $cleanRoot = Join-Path $base 'clean'
    $badRoot = Join-Path $base 'bad'
    $problems = New-Object System.Collections.Generic.List[string]

    try {
        # 干净夹具：只有允许的写法（注释里的示例、图片选择按钮、CardColorPicker 内的取色调用、Theme.xaml 的模板）。
        New-FixtureFile -Base $cleanRoot -Relative 'tools\settings-control-baseline.txt' -Content @'
settingswindow.bare-checkbox=0
settingswindow.settings-color-row=0
settingswindow.color-row-pick-button=0
'@
        New-FixtureFile -Base $cleanRoot -Relative 'src\Ui\SettingsWindow.xaml' -Content @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
  <!-- 注释里的 <CheckBox 与 SettingsColorRow 不应触发棘轮 -->
  <ui:CardColorPicker x:Name="AccentColorBox" Layout="Fixed248" />
  <Button Content="选择…" Click="PickBackgroundImageClick" />
</Window>
'@
        New-FixtureFile -Base $cleanRoot -Relative 'src\UiKit\CardFormControls.cs' -Content @'
namespace Fixture;

// 注释里的示例不算：HudColorPicker.Pick 与 new CheckBox( 写在这里也不该触发。
public sealed class CardColorPicker
{
    public static string PickOne() => HudColorPicker.Pick(null, "", false, null);

    // 允许：非 CheckBox 模板（只拦 CheckBox 的第二套模板）。
    const string SliderTemplate = "<ControlTemplate TargetType=\"Slider\"><Border/></ControlTemplate>";
}
'@
        New-FixtureFile -Base $cleanRoot -Relative 'src\Ui\Theme.xaml' -Content @'
<ResourceDictionary>
  <ControlTemplate TargetType="CheckBox" />
</ResourceDictionary>
'@

        # 越界夹具：裸 CheckBox / SettingsColorRow / 颜色行选择按钮 / 模块裸控件 / 越界取色 / 越界模板。
        New-FixtureFile -Base $badRoot -Relative 'tools\settings-control-baseline.txt' -Content @'
settingswindow.bare-checkbox=0
settingswindow.settings-color-row=0
settingswindow.color-row-pick-button=0
'@
        New-FixtureFile -Base $badRoot -Relative 'src\Ui\SettingsWindow.xaml' -Content @'
<Window>
  <CheckBox x:Name="LegacyToggle" />
  <ui:SettingsColorRow Label="强调色" />
  <Button Content="选择…" Click="PickAccentColorClick" />
  <Button Content="选择…" Click="PickBackgroundImageClick" />
  <Button Content="选择…" Click="PickFileClick" />
</Window>
'@
        New-FixtureFile -Base $badRoot -Relative 'src\Ui\Settings\SettingsBad.cs' -Content @'
namespace Fixture;

internal sealed class SettingsBad
{
    readonly object _badCheck = new CheckBox();
    readonly object _badCombo = new ComboBox();
    readonly object _badSlider = new Slider();
    // allow-settings-control: 自检夹具，验证标记豁免
    readonly object _allowed = new CheckBox();
    readonly object _badRow = new SettingsColorRow();
}
'@
        New-FixtureFile -Base $badRoot -Relative 'src\Ui\AnotherPicker.cs' -Content @'
namespace Fixture;

internal static class AnotherPicker
{
    internal static string Go() => HudColorPicker.Pick(null, "", false, null);
}
'@
        New-FixtureFile -Base $badRoot -Relative 'src\UiKit\BadToggleTemplate.cs' -Content @'
namespace Fixture;

internal static class BadToggleTemplate
{
    // 越界：C# 里用 XamlReader.Parse 拼第二套 CheckBox 模板（转义引号写法）。
    const string Template = "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"{x:Type CheckBox}\"><Border/></ControlTemplate>";
}
'@
        New-FixtureFile -Base $badRoot -Relative 'src\Ui\Theme2.xaml' -Content @'
<ResourceDictionary>
  <ControlTemplate TargetType="CheckBox" />
</ResourceDictionary>
'@

        $clean = Invoke-RatchetProbe -ScriptPath $scriptPath -FixtureRoot $cleanRoot
        $bad = Invoke-RatchetProbe -ScriptPath $scriptPath -FixtureRoot $badRoot

        Write-Host ('[INFO] SelfTest：干净夹具预期 exit 0，实际 {0}' -f $clean.ExitCode)
        if ($clean.ExitCode -ne 0) {
            $problems.Add(('干净夹具误报：exit {0}' -f $clean.ExitCode))
            Write-Host $clean.Output
        }
        elseif (-not $clean.Output.Contains('[OK]')) {
            $problems.Add('干净夹具缺少 [OK] 输出')
        }

        Write-Host ('[INFO] SelfTest：越界夹具预期 exit 1，实际 {0}' -f $bad.ExitCode)
        if ($bad.ExitCode -ne 1) {
            $problems.Add(('越界夹具未被拦截：exit {0}（预期 1）' -f $bad.ExitCode))
            Write-Host $bad.Output
        }
        # 只断言 ASCII 片段：子进程输出的中文编码随控制台代码页变化，断言中文会假失败。
        foreach ($needle in @('LegacyToggle', 'PickAccentColorClick', 'SettingsBad.cs', '_badCheck', '_badCombo', '_badSlider', '_badRow', 'AnotherPicker.cs', 'BadToggleTemplate.cs', 'Theme2.xaml', '[ERROR]')) {
            if (-not $bad.Output.Contains($needle)) {
                $problems.Add(("越界夹具输出缺少 '$needle'（file:line 没打印出来）"))
            }
        }

        Write-Host ('[INFO] SelfTest：越界夹具命中摘要（前 6 行）')
        $bad.Output -split "`r?`n" | Where-Object { $_.Trim() -ne '' } | Select-Object -First 6 | ForEach-Object { Write-Host ('       ' + $_) }
    }
    finally {
        if (Test-Path -LiteralPath $base) {
            Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    if ($problems.Count -gt 0) {
        Write-Host ('[ERROR] SelfTest 失败：{0} 项' -f $problems.Count) -ForegroundColor Red
        foreach ($problem in $problems) { Write-Host ('       ' + $problem) -ForegroundColor Red }
        return 1
    }

    Write-Host '[OK] SelfTest 通过：干净夹具 exit 0，越界夹具 exit 1。'
    return 0
}

if ($SelfTest) {
    exit (Invoke-SelfTest)
}

# ---------- 主扫描 ----------

$baseline = Read-Baseline $baselinePath
$xamlPath = Join-Path $Root (Join-Path 'src' (Join-Path 'Ui' 'SettingsWindow.xaml'))
if (-not (Test-Path -LiteralPath $xamlPath)) {
    Write-Error "找不到设置窗 XAML: $xamlPath" -ErrorAction Continue
    exit 2
}
$xamlRel = Get-RelativePath $xamlPath
$srcDir = Join-Path $Root 'src'
if (-not (Test-Path -LiteralPath $srcDir)) {
    Write-Error "找不到 src 目录: $srcDir" -ErrorAction Continue
    exit 2
}

$bareItems = Get-MatchLines -Path $xamlPath -Pattern '<CheckBox(?![A-Za-z0-9_])' -CommentStyle xaml
$bareCount = Sum-Matches $bareItems

# A6-03：棘轮口径原先只统计裸 CheckBox，XAML 里的裸 ComboBox / Slider 完全不计。
# 这两类同样绕开 SettingsSelect / SettingsSlider 样式与 CardSettingsForm 的行距/联动，一起进棘轮（只降不升）。
$bareSelectItems = Get-MatchLines -Path $xamlPath -Pattern '<ComboBox(?![A-Za-z0-9_])' -CommentStyle xaml
$bareSelectCount = Sum-Matches $bareSelectItems
$bareSliderItems = Get-MatchLines -Path $xamlPath -Pattern '<Slider(?![A-Za-z0-9_])' -CommentStyle xaml
$bareSliderCount = Sum-Matches $bareSliderItems

$colorRowItems = Get-MatchLines -Path $xamlPath -Pattern '\bSettingsColorRow\b' -CommentStyle xaml
$colorRowCount = Sum-Matches $colorRowItems

$pickItems = Get-ColorRowPickButtons $xamlPath
$pickCount = Sum-Matches $pickItems
$imagePickCount = 0
foreach ($line in (Read-Utf8 $xamlPath) -split "`r?`n") {
    if ($line -match 'Content\s*=\s*"选择…"') {
        $m = [regex]::Match($line, 'Click\s*=\s*"([A-Za-z0-9_]+)"')
        if ($m.Success -and $m.Groups[1].Value -match '(?i)(image|file)') { $imagePickCount++ }
    }
}

# 设置分区模块里禁止直接 new 原生控件；特殊控件用 // allow-settings-control: 原因 标记并登记例外。
$moduleDir = Join-Path $srcDir (Join-Path 'Ui' 'Settings')
$moduleItems = New-Object System.Collections.Generic.List[object]
$moduleExemptCount = 0
foreach ($file in (Get-SourceFiles -Directory $moduleDir -Filter '*.cs')) {
    $hits = Get-MatchLines -Path $file.FullName -Pattern 'new\s+(CheckBox|ComboBox|Slider)\s*\(' -CommentStyle cs
    if ($hits.Count -eq 0) { continue }
    $rel = Get-RelativePath $file.FullName
    $fileLines = (Read-Utf8 $file.FullName) -split "`r?`n"
    foreach ($hit in $hits) {
        $exempt = $hit.Text.Contains('allow-settings-control')
        if ((-not $exempt) -and ($hit.Line -ge 2) -and $fileLines[$hit.Line - 2].Contains('allow-settings-control')) {
            $exempt = $true
        }
        if ($exempt) {
            $moduleExemptCount++
            continue
        }
        $moduleItems.Add([pscustomobject]@{ File = $rel; Line = $hit.Line; Text = $hit.Text })
    }
}

$csFiles = Get-SourceFiles -Directory $srcDir -Filter '*.cs'

# 类型已删除，全仓 src 都不该再 new SettingsColorRow。
$deletedTypeItems = New-Object System.Collections.Generic.List[object]
foreach ($file in $csFiles) {
    $hits = Get-MatchLines -Path $file.FullName -Pattern 'new\s+SettingsColorRow\b' -CommentStyle cs
    if ($hits.Count -eq 0) { continue }
    $rel = Get-RelativePath $file.FullName
    foreach ($hit in $hits) { $deletedTypeItems.Add([pscustomobject]@{ File = $rel; Line = $hit.Line; Text = $hit.Text }) }
}

# HudColorPicker.Pick 只允许出现在声明 CardColorPicker 的文件里；截图面板用 CreatePanel，天然不命中。
$pickerOwnerFiles = @()
foreach ($file in $csFiles) {
    $text = Read-Utf8 $file.FullName
    if ($null -ne $text -and $text -match '\bclass\s+CardColorPicker\b') { $pickerOwnerFiles += $file.FullName.ToLowerInvariant() }
}
$pickerItems = New-Object System.Collections.Generic.List[object]
foreach ($file in $csFiles) {
    if ($pickerOwnerFiles -contains $file.FullName.ToLowerInvariant()) { continue }
    $hits = Get-MatchLines -Path $file.FullName -Pattern 'HudColorPicker\.Pick\s*\(' -CommentStyle cs
    if ($hits.Count -eq 0) { continue }
    $rel = Get-RelativePath $file.FullName
    foreach ($hit in $hits) { $pickerItems.Add([pscustomobject]@{ File = $rel; Line = $hit.Line; Text = $hit.Text }) }
}

# CheckBox 模板只允许在主题里定义一次（设计 §6.1 规则 5）。
# 除了 .xaml，还要扫 C#：CardToggle 曾在代码里用 XamlReader.Parse 拼第二套模板，
# 只看 XAML 会漏掉字符串里的 ControlTemplate TargetType=\"CheckBox\"（转义 / 双引号两种写法）。
$themeXaml = [IO.Path]::GetFullPath((Join-Path $srcDir (Join-Path 'Ui' 'Theme.xaml'))).ToLowerInvariant()
$templateItems = New-Object System.Collections.Generic.List[object]
foreach ($file in (Get-SourceFiles -Directory $srcDir -Filter '*.xaml')) {
    if ($file.FullName.ToLowerInvariant() -eq $themeXaml) { continue }
    $hits = Get-MatchLines -Path $file.FullName -Pattern 'ControlTemplate\s+TargetType="CheckBox"' -CommentStyle xaml
    if ($hits.Count -eq 0) { continue }
    $rel = Get-RelativePath $file.FullName
    foreach ($hit in $hits) { $templateItems.Add([pscustomobject]@{ File = $rel; Line = $hit.Line; Text = $hit.Text }) }
}
# C# 里模板是字符串：常规转义写法 TargetType=\"CheckBox\"，逐字字符串写法 TargetType=""CheckBox""。
$csTemplatePattern = 'ControlTemplate.*TargetType\s*=\s*\\?"{1,2}(\{x:Type\s+CheckBox\}|CheckBox)'
foreach ($file in (Get-SourceFiles -Directory $srcDir -Filter '*.cs')) {
    $hits = Get-MatchLines -Path $file.FullName -Pattern $csTemplatePattern -CommentStyle cs
    if ($hits.Count -eq 0) { continue }
    $rel = Get-RelativePath $file.FullName
    foreach ($hit in $hits) { $templateItems.Add([pscustomobject]@{ File = $rel; Line = $hit.Line; Text = $hit.Text }) }
}

# ---------- 报告 ----------

$baseBare = $baseline['settingswindow.bare-checkbox']
$baseSelect = $baseline['settingswindow.bare-select']
$baseSlider = $baseline['settingswindow.bare-slider']
$baseColorRow = $baseline['settingswindow.settings-color-row']
$basePick = $baseline['settingswindow.color-row-pick-button']

Write-Host ('[INFO] 设置页控件棘轮（基线：{0}）' -f (Get-RelativePath $baselinePath).Replace('\', '/'))
Write-Host '[INFO] 扫描：SettingsWindow.xaml、src/Ui/Settings/**/*.cs、src/**/*.cs 的取色调用与 CheckBox 模板、src/**/*.xaml 的 CheckBox 模板'
Write-Host ('       裸 <CheckBox（{0}）：{1} / 基线 {2}' -f $xamlRel, $bareCount, $baseBare)
Write-Host ('       裸 <ComboBox（{0}）：{1} / 基线 {2}' -f $xamlRel, $bareSelectCount, $baseSelect)
Write-Host ('       裸 <Slider（{0}）：{1} / 基线 {2}' -f $xamlRel, $bareSliderCount, $baseSlider)
Write-Host ('       SettingsColorRow 引用（{0}）：{1} / 基线 {2}' -f $xamlRel, $colorRowCount, $baseColorRow)
Write-Host ('       颜色行 Button Content="选择…"（{0}）：{1} / 基线 {2}（另有 {3} 处图片/文件选择不计）' -f $xamlRel, $pickCount, $basePick, $imagePickCount)
Write-Host ('       模块裸控件 new CheckBox/ComboBox/Slider（src/Ui/Settings）：{0} 处（禁用；allow-settings-control 豁免 {1} 处）' -f $moduleItems.Count, $moduleExemptCount)
Write-Host ('       new SettingsColorRow（src/**/*.cs）：{0} 处（禁用，类型已删除）' -f $deletedTypeItems.Count)
Write-Host ('       HudColorPicker.Pick 越界调用（CardColorPicker 之外）：{0} 处（禁用）' -f $pickerItems.Count)
Write-Host ('       Theme.xaml 之外的 CheckBox 模板（.xaml + C# 字符串）：{0} 处（禁用）' -f $templateItems.Count)

$violations = New-Object System.Collections.Generic.List[string]
$groups = 0

if ($bareCount -gt $baseBare) {
    $groups++
    $violations.Add(('[超基线] 裸 <CheckBox：{0} 处 > 基线 {1}。新增设置行请用 CardSettingsForm / CardToggle。' -f $bareCount, $baseBare))
    foreach ($item in $bareItems) { $violations.Add(('       {0}:{1}  {2}' -f $xamlRel, $item.Line, $item.Text)) }
}
if ($bareSelectCount -gt $baseSelect) {
    $groups++
    $violations.Add(('[超基线] 裸 <ComboBox：{0} 处 > 基线 {1}。设置行请用 CardSelect（或 CardSettingsForm 的 Add*）。' -f $bareSelectCount, $baseSelect))
    foreach ($item in $bareSelectItems) { $violations.Add(('       {0}:{1}  {2}' -f $xamlRel, $item.Line, $item.Text)) }
}
if ($bareSliderCount -gt $baseSlider) {
    $groups++
    $violations.Add(('[超基线] 裸 <Slider：{0} 处 > 基线 {1}。设置行请用 CardSlider（或 CardSettingsForm 的 Add*）。' -f $bareSliderCount, $baseSlider))
    foreach ($item in $bareSliderItems) { $violations.Add(('       {0}:{1}  {2}' -f $xamlRel, $item.Line, $item.Text)) }
}
if ($colorRowCount -gt $baseColorRow) {
    $groups++
    $violations.Add(('[超基线] SettingsColorRow 引用：{0} 处 > 基线 {1}。该类型已删除，颜色行只用 CardColorPicker。' -f $colorRowCount, $baseColorRow))
    foreach ($item in $colorRowItems) { $violations.Add(('       {0}:{1}  {2}' -f $xamlRel, $item.Line, $item.Text)) }
}
if ($pickCount -gt $basePick) {
    $groups++
    $violations.Add(('[超基线] 颜色行 Button Content="选择…"：{0} 处 > 基线 {1}。颜色行交给 CardColorPicker（Fixed248）自带取色按钮。' -f $pickCount, $basePick))
    foreach ($item in $pickItems) { $violations.Add(('       {0}:{1}  {2}' -f $xamlRel, $item.Line, $item.Text)) }
}
if ($moduleItems.Count -gt 0) {
    $groups++
    $violations.Add(('[禁用] 设置分区模块直接 new 原生控件：{0} 处。请用 CardSettingsForm 的 Add* / Card* 控件。' -f $moduleItems.Count))
    foreach ($item in $moduleItems) { $violations.Add(('       {0}:{1}  {2}' -f $item.File, $item.Line, $item.Text)) }
}
if ($deletedTypeItems.Count -gt 0) {
    $groups++
    $violations.Add(('[禁用] new SettingsColorRow：{0} 处。类型已删除，请改用 CardColorPicker。' -f $deletedTypeItems.Count))
    foreach ($item in $deletedTypeItems) { $violations.Add(('       {0}:{1}  {2}' -f $item.File, $item.Line, $item.Text)) }
}
if ($pickerItems.Count -gt 0) {
    $groups++
    $violations.Add(('[禁用] HudColorPicker.Pick 出现在 CardColorPicker 之外：{0} 处。取色模态只能由 CardColorPicker 调用（截图 CreatePanel 例外）。' -f $pickerItems.Count))
    foreach ($item in $pickerItems) { $violations.Add(('       {0}:{1}  {2}' -f $item.File, $item.Line, $item.Text)) }
}
if ($templateItems.Count -gt 0) {
    $groups++
    $violations.Add(('[禁用] Theme.xaml 之外的 CheckBox ControlTemplate（.xaml / C# 字符串）：{0} 处。全局复选框模板只能有一份。' -f $templateItems.Count))
    foreach ($item in $templateItems) { $violations.Add(('       {0}:{1}  {2}' -f $item.File, $item.Line, $item.Text)) }
}

if ($groups -gt 0) {
    Write-Host ''
    Write-Host ('[ERROR] 发现 {0} 类设置页控件违规：' -f $groups) -ForegroundColor Red
    foreach ($violation in $violations) { Write-Host $violation -ForegroundColor Red }
}

if ($ReportOnly) {
    Write-Host ''
    if ($groups -gt 0) {
        Write-Host '[WARN] -ReportOnly：以上违规只报告，退出码 0。' -ForegroundColor Yellow
    }
    else {
        Write-Host '[OK] 未发现设置页控件违规（-ReportOnly）。'
    }
    exit 0
}

if ($groups -gt 0) {
    Write-Host ''
    Write-Host ('[ERROR] 设置页控件棘轮失败（{0} 类违规）。' -f $groups) -ForegroundColor Red
    Write-Host '        新设置行请用 CardSettingsForm / CardToggle / CardColorPicker；'
    Write-Host '        确需裸控件时加 // allow-settings-control: 原因 注释并登记例外。'
    exit 1
}

if ($bareCount -lt $baseBare) {
    Write-Host ('[INFO] 裸 <CheckBox 已少于基线（{0} → {1}），请把 tools/settings-control-baseline.txt 调小到 {1}。' -f $baseBare, $bareCount) -ForegroundColor Yellow
}
if ($bareSelectCount -lt $baseSelect) {
    Write-Host ('[INFO] 裸 <ComboBox 已少于基线（{0} → {1}），请把 tools/settings-control-baseline.txt 调小到 {1}。' -f $baseSelect, $bareSelectCount) -ForegroundColor Yellow
}
if ($bareSliderCount -lt $baseSlider) {
    Write-Host ('[INFO] 裸 <Slider 已少于基线（{0} → {1}），请把 tools/settings-control-baseline.txt 调小到 {1}。' -f $baseSlider, $bareSliderCount) -ForegroundColor Yellow
}
if ($colorRowCount -lt $baseColorRow) {
    Write-Host ('[INFO] SettingsColorRow 引用已少于基线（{0} → {1}），请同步调小基线。' -f $baseColorRow, $colorRowCount) -ForegroundColor Yellow
}
if ($pickCount -lt $basePick) {
    Write-Host ('[INFO] 颜色行「选择…」已少于基线（{0} → {1}），请同步调小基线。' -f $basePick, $pickCount) -ForegroundColor Yellow
}

Write-Host '[OK] 设置页控件棘轮通过。'
exit 0
