# M3：UiKit 控件检索（防止重复造轮子）。
#
# 背景：AGENTS §4.1 要求"添加功能前先查速查表"，但那张表 220 行、靠人通读，
# 检索成本高到实际没人查——2026-11-18 实测：音频可视化子系统的 9 个公开类型
# 自 2.49.5 落地后一直没登记，表里 0 处提及"音频"，后来者查不到就会重写一套。
# 这里把"查表"从"读一篇文档"降成"跑一条命令"，3 秒出结果。
#
# 用法：
#   tools\find-control.ps1 进度
#   tools\find-control.ps1 圆环 分段     # 多个关键词 = 同时命中；全不中时自动退化为"任一命中"
#   tools\find-control.ps1 toast -Max 3
#
# 退出码：0 = 表内命中；1 = 表内无命中（源码里有同名/同类类型时额外提示"未登记"）；2 = 环境或参数错误。
# 注：本脚本只做检索，不阻断构建；"新增公开类型必须登记"的硬门禁由 M1 的检查脚本负责。

[CmdletBinding()]
param(
    # 故意不加 Mandatory：Mandatory 在无参数时会弹交互提示把脚本挂住，
    # 命令行工具的用法错误必须是"打印用法 + 退出码 2"，不能等人输入。
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)]
    [string[]]$Keywords,

    [string]$Root,
    [int]$Max = 5
)

$ErrorActionPreference = 'Stop'

# 不要在 param() 里写 (Split-Path -Parent $PSScriptRoot)：带 ValueFromRemainingArguments 的脚本
# 在 PS 5.1 下会在 $PSScriptRoot 就绪之前求值参数默认值，直接拿空串去调 Split-Path 就报错
# （2026-11-18 实测；去掉 CmdletBinding 也一样，触发条件是 ValueFromRemainingArguments 本身）。
if ([string]::IsNullOrEmpty($Root)) {
    $Root = Split-Path -Parent $PSScriptRoot
}

if ($Max -lt 1) {
    Write-Error "参数 -Max 必须大于 0，实际: $Max" -ErrorAction Continue
    exit 2
}

$catalogPath = Join-Path $Root 'docs\guides\ui-control-catalog-UiKit控件速查表.md'
if (-not (Test-Path -LiteralPath $catalogPath)) {
    Write-Error "找不到控件速查表: $catalogPath" -ErrorAction Continue
    exit 2
}

function Shorten([string]$Text, [int]$Length) {
    if ([string]::IsNullOrEmpty($Text)) { return '' }
    if ($Text.Length -le $Length) { return $Text }
    return $Text.Substring(0, $Length) + '…'
}

# 表格首列可能是 "`HudDialogButtons` / `HudDialogResult`" 这种合并单元格，
# 所以按反引号把所有类型名都取出来，一个名字算一行。
$rows = New-Object 'System.Collections.Generic.List[object]'
$section = ''
$lines = [IO.File]::ReadAllLines($catalogPath, [Text.Encoding]::UTF8)

foreach ($line in $lines) {
    if ($line -match '^##\s+(.+)$') {
        $section = $Matches[1].Trim()
        continue
    }

    $trimmed = $line.Trim()
    if (-not $trimmed.StartsWith('|')) { continue }
    if ($trimmed -match '^\|[\s:\-|]+\|$') { continue }   # 表头分隔行

    $cells = @($trimmed.Trim('|') -split '\|' | ForEach-Object { $_.Trim() })
    if ($cells.Count -lt 3) { continue }

    # 只认首列带反引号的类型名表；§0 的"需求 → 用这个"、§1 的状态统计表首列没有反引号，自然跳过。
    $names = @([regex]::Matches($cells[0], '`([A-Za-z_][A-Za-z0-9_.]*)`') |
        ForEach-Object { $_.Groups[1].Value })
    if ($names.Count -eq 0) { continue }

    $location = $cells[1].Trim('`')
    $summary = $cells[2]
    $members = ''
    $status = ''
    $verdict = ''

    # 主表 6 列（类型/文件:行/用途/关键成员/状态/结论）；§11、§12 是 3 列简表，没有成员与状态。
    if ($cells.Count -ge 6) {
        $members = $cells[3]
        $status = $cells[4]
        $verdict = $cells[5]
    }
    elseif ($cells.Count -eq 5) {
        $members = $cells[3]
        $status = $cells[4]
    }
    elseif ($cells.Count -eq 4) {
        $status = $cells[3]
    }

    foreach ($name in $names) {
        $rows.Add([pscustomobject]@{
            Name     = $name
            Location = $location
            Summary  = $summary
            Members  = $members
            Status   = $status
            Verdict  = $verdict
            Section  = $section
        })
    }
}

$tokens = @()
if ($null -ne $Keywords) {
    # 无参数时 $Keywords 是 $null，直接接管道会迭代出一个 $null 元素，
    # 再调 .Trim() 就抛 "cannot call a method on a null-valued expression"——
    # 于是用法错误会变成未捕获异常（exit 1），而不是约定的 exit 2。
    $tokens = @($Keywords |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
        ForEach-Object { $_.Trim() })
}

if ($tokens.Count -eq 0) {
    Write-Error "至少需要一个关键词。用法: tools\find-control.ps1 <关键词> [-Max 5]" -ErrorAction Continue
    exit 2
}

# 打分口径说明：类型名命中优先于用途，用途优先于关键成员，最后才是章节标题。
# 这样 "toast" 命中 CardToast 而不是"§6 浮层里提到 Toast 的那一行"。
function Measure-Hit([object]$Row, [string[]]$SearchTokens) {
    $hitCount = 0
    $score = 0

    foreach ($token in $SearchTokens) {
        $best = 0
        if ($Row.Name -eq $token) {
            $best = 100
        }
        elseif ($Row.Name.StartsWith($token, [StringComparison]::OrdinalIgnoreCase)) {
            $best = 90
        }
        elseif ($Row.Name.IndexOf($token, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $best = 80
        }
        elseif ($Row.Summary.IndexOf($token, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $best = 60
        }
        elseif ($Row.Members.IndexOf($token, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $best = 40
        }
        elseif ($Row.Section.IndexOf($token, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $best = 20
        }

        if ($best -gt 0) {
            $hitCount++
            $score += $best
        }
    }

    # 同分时让"首选/优先复用"和已被生产引用（🟢）的控件排前面：查"进度"时
    # CardMeterShape / CardProgressBar / CardStatus 都会命中 60 分，不加权就按字母序
    # 把唯一该用的 CardProgressBar 挤到第二位。加权上限 15，不会翻越"类型名命中"的 80 分。
    if ($score -gt 0) {
        if ($Row.Verdict -match '首选') { $score += 10 }
        if ($Row.Status -match '🟢') { $score += 5 }
    }

    return [pscustomobject]@{ Hits = $hitCount; Score = $score }
}

function Get-FieldCount([object]$Row) {
    $count = 0
    foreach ($value in @($Row.Summary, $Row.Members, $Row.Status, $Row.Verdict)) {
        if (-not [string]::IsNullOrWhiteSpace($value)) { $count++ }
    }
    return $count
}

$scored = foreach ($row in $rows) {
    $m = Measure-Hit $row $tokens
    [pscustomobject]@{ Row = $row; Hits = $m.Hits; Score = $m.Score }
}

$matched = @($scored | Where-Object { $_.Hits -eq $tokens.Count })
$mode = 'all'
if ($matched.Count -eq 0 -and $tokens.Count -gt 1) {
    $matched = @($scored | Where-Object { $_.Hits -ge 1 })
    $mode = 'any'
}
$matched = @($matched | Sort-Object -Property @{ Expression = 'Score'; Descending = $true },
    @{ Expression = { $_.Row.Name }; Descending = $false })

# 同一个类型会在主表和 §11/§12 简表里各出现一次（CardInlineRing 就是），只留信息最全的那条，
# 否则使用者看到两行不同描述，反而不知道该信哪个。
$deduped = [ordered]@{}
foreach ($item in $matched) {
    $key = $item.Row.Name
    if (-not $deduped.Contains($key)) {
        $deduped[$key] = $item
    }
    elseif ((Get-FieldCount $item.Row) -gt (Get-FieldCount $deduped[$key].Row)) {
        $deduped[$key] = $item
    }
}
$matched = @($deduped.Values)

if ($matched.Count -gt 0) {
    $shown = @($matched | Select-Object -First $Max)
    foreach ($item in $shown) {
        $row = $item.Row
        Write-Host ('{0}  —  {1}' -f $row.Name, (Shorten $row.Summary 60)) -ForegroundColor Cyan

        $meta = @($row.Location, $row.Status, $row.Verdict, $row.Section) |
            Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
        Write-Host ('  ' + ($meta -join ' · ')) -ForegroundColor DarkGray

        if (-not [string]::IsNullOrWhiteSpace($row.Members)) {
            Write-Host ('  关键成员 ' + (Shorten $row.Members 100)) -ForegroundColor DarkGray
        }
    }

    $tail = "共 $($matched.Count) 条，显示前 $($shown.Count) 条"
    if ($matched.Count -gt $shown.Count) { $tail += "（-Max 调整显示条数）" }
    if ($mode -eq 'any') { $tail += '；多关键词无同时命中，已按"任一命中"列出' }
    Write-Host $tail -ForegroundColor Yellow

    Write-Host '复用优先级：结论列"首选/优先复用" → 直接用；"候选废弃" → 先看同类更强实现。' -ForegroundColor DarkGray
    exit 0
}

# 表里查不到时，去源码里找一遍：这正是"轮子已经造好但没登记"的现场，
# 必须把文件名打出来，否则使用者会以为确实没有、然后重写一个。
$registered = @($rows | ForEach-Object { $_.Name })
$uikitDir = Join-Path $Root 'src\UiKit'
$unregistered = @()

if (Test-Path -LiteralPath $uikitDir) {
    $declarations = Get-ChildItem -LiteralPath $uikitDir -Recurse -Filter *.cs -File |
        Select-String -Pattern '^\s*public\s+(?:(?:sealed|abstract|static|partial|readonly|unsafe)\s+)*(?:class|struct|enum|interface|record)\s+([A-Za-z_][A-Za-z0-9_]*)'

    # 类型名是英文、速查表是中文，只按名字匹配永远搜不到"音频"这类词。
    # 所以再按文件内容兜一层：仓库注释是中文，`音频` 能落到 Audio/AudioCaptureService.cs。
    $escapedTokens = @($tokens | ForEach-Object { [regex]::Escape($_) })

    foreach ($fileGroup in @($declarations | Group-Object -Property Path)) {
        $unregisteredInFile = @($fileGroup.Group |
            ForEach-Object { $_.Matches[0].Groups[1].Value } |
            Sort-Object -Unique |
            Where-Object { $registered -notcontains $_ })
        if ($unregisteredInFile.Count -eq 0) { continue }

        $relative = $fileGroup.Name
        if ($relative.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase)) {
            $relative = $relative.Substring($Root.Length).TrimStart('\', '/')
        }

        $hitByPath = @($tokens | Where-Object {
                $relative.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0
            }).Count -gt 0

        $hitByName = @($unregisteredInFile | Where-Object {
                $typeName = $_
                @($tokens | Where-Object {
                        $typeName.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0
                    }).Count -gt 0
            }).Count -gt 0

        $hitByContent = $false
        if (-not ($hitByPath -or $hitByName)) {
            # 读失败只影响这条兜底提示，不影响检索主流程（表内命中早已提前返回）；
            # 用 -ErrorAction 而不是空 catch，符合 AGENTS §5。
            $hitByContent = [bool](Select-String -LiteralPath $fileGroup.Name -Pattern $escapedTokens -Quiet -ErrorAction SilentlyContinue)
        }

        if (-not ($hitByPath -or $hitByName -or $hitByContent)) { continue }

        foreach ($name in $unregisteredInFile) {
            $unregistered += [pscustomobject]@{ Name = $name; File = $relative }
        }
    }
}

Write-Host ("速查表里没有命中：{0}" -f ($tokens -join ' ')) -ForegroundColor Yellow

if ($unregistered.Count -gt 0) {
    Write-Host '但源码里有同类公开类型，且速查表未登记（先读它，别新写一套）：' -ForegroundColor Red
    foreach ($item in @($unregistered | Select-Object -First $Max)) {
        Write-Host ('  {0}  {1}' -f $item.Name, $item.File) -ForegroundColor Red
    }
    if ($unregistered.Count -gt $Max) {
        Write-Host ("  还有 {0} 个，用更具体的关键词或直接看目录。" -f ($unregistered.Count - $Max)) -ForegroundColor Red
    }
    Write-Host '按 AGENTS §4.1 第 3 步，用完后把它补进速查表（M1 门禁上线后会直接算失败）。' -ForegroundColor DarkGray
}
else {
    Write-Host '源码里也没有相关类型（类型名/文件路径/注释都未命中），可以评估新做控件或写一次性代码（见速查表 §0 判据）。' -ForegroundColor DarkGray
}

exit 1
