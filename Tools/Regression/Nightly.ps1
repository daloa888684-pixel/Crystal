param(
    [string]$OutputDirectory = 'D:\雄哥引擎\work\自动测试',
    [string]$Git = 'git'
)
$ErrorActionPreference = 'Stop'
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
    $head = & $Git -c ('safe.directory=' + $root) -C $root rev-parse HEAD
    if ($LASTEXITCODE) { throw '读取待验提交失败' }
    $changes = & $Git -c ('safe.directory=' + $root) -C $root status --porcelain --untracked-files=all
    if ($LASTEXITCODE -or $changes -or $head -notmatch '^[0-9a-f]{40}$') { throw '夜间回归要求干净的源码目录' }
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
    [IO.File]::Move($temp, $Path, $true)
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
        $label = if ($name -eq 'All') {'全部固定场景'} else {'50 机器人连续压测 1 小时'}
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
    if ($Name -eq 'Load') { $runnerArguments += @('-LoadSeconds','3600') }
    & $hostExecutable @runnerArguments *> $phaseLog
    $code = $LASTEXITCODE
    $paths = @(Get-Content -LiteralPath $phaseLog | ForEach-Object {$_.Trim()} |
        Where-Object {$_ -match '报告_\d{8}_\d{6}\.md$' -and [IO.Path]::IsPathFullyQualified($_)})
    if ($paths.Count -ne 1 -or $code -notin 0,1) { throw "$Name 未完成，日志 $phaseLog" }
    $report = Get-Item -LiteralPath $paths[0]
    if ($report.DirectoryName -ne $output -or $report.LastWriteTimeUtc -lt $started) { throw "$Name 没有本次运行报告" }
    $date = $report.BaseName.Substring('报告_'.Length)
    $rows = @(Get-Content -LiteralPath (Join-Path $output "证据_$date/结果.json") -Raw | ConvertFrom-Json)
    if (!$rows.Count -or ($rows | Where-Object { !$_.Name -or $_.Passed -isnot [bool] })) {
        throw "$Name 没有完整结果"
    }
    if ($Name -eq 'Load' -and ($rows.Count -ne 1 -or $rows[0].Name -ne '50 机器人 3600 秒压测')) {
        throw '压测报告没有匹配的样本规模和连续时长'
    }
    if ((Get-Revision) -ne $state.Head) { throw '待验提交在运行期间变化，续跑时将重跑固定场景' }
    $state.Results[$Name] = @{ Passed = $code -eq 0; Report = $report.Name }
}

try {
    $now = Get-Date
    $date = $now.ToString('yyyyMMdd')
    $state = if (Test-Path -LiteralPath $statePath) { Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json -AsHashtable }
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
            Phase = 'All'; Restarts = 0; Results = @{}; Note = '' }
    } else {
        $state.Restarts++
        $state.Note = '检测到未完成批次，已从上一个阶段检查点续跑。中断的压测重新采满连续一小时。'
        if ($state.Head -ne $head) {
            $state.Head = $head
            $state.Phase = 'All'
            $state.Results = @{}
            $state.Note = '提交有变化，已从固定场景重新运行。'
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
