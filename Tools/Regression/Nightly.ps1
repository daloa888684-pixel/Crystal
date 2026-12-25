param(
    [string]$OutputDirectory = 'D:\雄哥引擎\work\自动测试',
    [string]$Git,
    [ValidateRange(10, 3600)][int]$LoadSeconds = 3600
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($output.StartsWith('D:\', [StringComparison]::OrdinalIgnoreCase)) {
    $drive = [IO.DriveInfo]::new('D:\')
    if ($drive.AvailableFreeSpace -lt 50GB -or $drive.AvailableFreeSpace / $drive.TotalSize -lt 0.15) {
        throw 'D 盘剩余空间不足，夜间回归保持待续跑'
    }
}
[void][IO.Directory]::CreateDirectory($output)
try {
    $lease = [IO.File]::Open((Join-Path $output '.nightly.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
} catch [IO.IOException] {
    throw '夜间运行由另一进程接管'
}
$statePath = Join-Path $output '夜间进度.json'

function Get-Revision {
    if ($Git) {
        $head = & $Git -c ('safe.directory=' + $root) -C $root rev-parse HEAD
        if ($LASTEXITCODE) { throw '读取待验提交失败' }
        $changes = & $Git -c ('safe.directory=' + $root) -C $root status --porcelain --untracked-files=all
        if ($LASTEXITCODE -or $changes) { throw '夜间回归要求干净的源码目录' }
    } else {
        $metadata = Join-Path $root '.git'
        if (Test-Path -LiteralPath (Join-Path $metadata 'index.lock')) { throw '源码版本正在更新' }
        $head = [IO.File]::ReadAllText((Join-Path $metadata 'HEAD')).Trim()
        if ($head -match '^ref: (refs/heads/[A-Za-z0-9_./-]+)$') {
            $ref = $Matches[1]
            $refPath = [IO.Path]::GetFullPath((Join-Path $metadata $ref))
            $heads = (Join-Path $metadata 'refs\heads') + [IO.Path]::DirectorySeparatorChar
            if (!$refPath.StartsWith($heads, [StringComparison]::OrdinalIgnoreCase)) { throw '源码分支指针无效' }
            if (Test-Path -LiteralPath $refPath -PathType Leaf) {
                $head = [IO.File]::ReadAllText($refPath).Trim()
            } else {
                $escaped = [regex]::Escape($ref)
                $line = @(Get-Content -LiteralPath (Join-Path $metadata 'packed-refs') -Encoding UTF8 |
                    Where-Object { $_ -match "^[0-9a-f]{40} $escaped$" })
                if ($line.Count -ne 1) { throw '无法从本地源码分支确认提交' }
                $head = $line[0].Substring(0, 40)
            }
        }
    }
    if ($head -notmatch '^[0-9a-f]{40}$') { throw '读取待验提交失败' }
    return [string]$head
}

function Save-Atomic([string]$Path, [string]$Text) {
    $temp = "$Path.tmp"
    $stream = [IO.File]::Open($temp, 'Create', 'Write', 'None')
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally {
        $stream.Dispose()
    }
    if ([IO.File]::Exists($Path)) {
        $prior = "$Path.previous"
        [IO.File]::Replace($temp, $Path, $prior)
        [IO.File]::Delete($prior)
    } else {
        [IO.File]::Move($temp, $Path)
    }
}

function Save-State {
    Save-Atomic $statePath ($state | ConvertTo-Json -Depth 8)
    $lines = @(
        '# 雄哥引擎夜间回归'
        ''
        ('夜间批次 {0}，提交 {1}，恢复或重试 {2} 次。' -f $state.Date, $state.Head, $state.Restarts)
        ''
    )
    foreach ($name in 'All','Load') {
        $label = if ($name -eq 'All') {'全部固定场景'} else {"50 机器人连续压测 $($state.Seconds) 秒"}
        $phase = $state.Results[$name]
        if ($phase) {
            $result = if ($phase.Passed) {'通过'} else {'失败'}
            $lines += "- $label $result，[$($phase.Report)]($($phase.Report))。"
        } else {
            $lines += "- $label 待完成。"
        }
    }
    if ($state.Note) { $lines += '', $state.Note }
    Save-Atomic (Join-Path $output "报告_$($state.Date)_夜间.md") ($lines -join [Environment]::NewLine)
}

function Start-Phase([string]$Name) {
    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss_fff'
    $phaseLog = Join-Path $output "夜间_$($state.Date)_$($Name)_$stamp.log"
    $hostExecutable = (Get-Process -Id $PID).Path
    $started = [datetime]::UtcNow
    $runnerArguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'Run.ps1'),'-Mode',$Name,
        '-OutputDirectory',$output,'-NightRunId',$state.Id)
    if ($Name -eq 'Load') { $runnerArguments += @('-LoadSeconds',[string]$state.Seconds) }
    $previousErrorPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $hostExecutable @runnerArguments *> $phaseLog
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorPreference
    }
    $paths = @(Get-Content -LiteralPath $phaseLog | ForEach-Object {$_.Trim()} |
        Where-Object {$_ -match '报告_\d{8}_\d{6}\.md$' -and ([IO.Path]::IsPathRooted($_))})
    if ($paths.Count -ne 1 -or $code -notin 0,1) { throw "$Name 未完成，日志 $phaseLog" }
    $report = Get-Item -LiteralPath $paths[0]
    if ($report.DirectoryName -ne $output -or $report.LastWriteTimeUtc -lt $started) { throw "$Name 没有本次运行报告" }
    $date = $report.BaseName.Substring('报告_'.Length)
    $decoded = Get-Content -LiteralPath (Join-Path $output "证据_$date/结果.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    $rows = @($decoded)
    if (!$rows.Count -or ($rows | Where-Object { !$_.Name -or $_.Passed -isnot [bool] })) {
        throw "$Name 没有完整结果"
    }
    if ($Name -eq 'Load' -and ($rows.Count -ne 1 -or $rows[0].Name -ne "50 机器人 $($state.Seconds) 秒压测")) {
        throw '压测报告没有匹配的样本规模和连续时长'
    }
    if ((Get-Revision) -ne $state.Head) { throw '待验提交在运行期间变化，续跑时将重跑固定场景' }
    $state.Results[$Name] = @{ Passed = $code -eq 0; Report = $report.Name }
}

try {
    $now = Get-Date
    $date = $now.ToString('yyyyMMdd')
    if (Test-Path -LiteralPath $statePath) {
        $saved = Get-Content -LiteralPath $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
        $results = @{}
        foreach ($phase in 'All','Load') {
            if ($saved.Results.$phase) { $results[$phase] = $saved.Results.$phase }
        }
        $seconds = if ($saved.Seconds) { [int]$saved.Seconds } else { 3600 }
        $state = @{ Id = [string]$saved.Id; Date = [string]$saved.Date; Head = [string]$saved.Head
            Phase = [string]$saved.Phase; Restarts = [int]$saved.Restarts; Results = $results
            Note = [string]$saved.Note; Seconds = $seconds }
    }
    if ($state -and ($state.Id -notmatch '^[0-9a-f]{32}$' -or $state.Date -notmatch '^\d{8}$' -or
        $state.Phase -notin 'All','Load','Finished')) { throw '夜间进度文件无法验证' }
    if ($state -and $state.Phase -eq 'Finished') {
        if ($state.Date -eq $date -or $now.Hour -lt 2) { return }
        $state = $null
    }
    if (!$state -and $now.Hour -lt 2) { return }
    $head = Get-Revision
    if (!$state) {
        $state = @{ Id = [guid]::NewGuid().ToString('N'); Date = $date; Head = $head
            Phase = 'All'; Restarts = 0; Results = @{}; Note = ''; Seconds = $LoadSeconds }
    } else {
        $state.Restarts++
        $state.Note = "检测到未完成批次，已从上一个阶段检查点续跑。中断的压测重新采满连续 $($state.Seconds) 秒。"
        if ($state.Head -ne $head -or $state.Seconds -ne $LoadSeconds) {
            $state.Head = $head
            $state.Seconds = $LoadSeconds
            $state.Phase = 'All'
            $state.Results = @{}
            $state.Note = '提交或压测时长有变化，已从固定场景重新运行。'
        }
    }
    Save-State
    foreach ($phase in 'All','Load') {
        if ($state.Phase -ne $phase) { continue }
        Start-Phase $phase
        $state.Phase = if ($phase -eq 'All') {'Load'} else {'Finished'}
        Save-State
    }
} catch {
    if ($state -and $state.Phase -ne 'Finished') {
        $state.Note = "运行中断，等待续跑。$($_.Exception.Message)"
        Save-State
    }
    throw
} finally {
    $lease.Dispose()
}
