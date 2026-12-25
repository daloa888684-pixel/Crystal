param(
    [string]$OutputDirectory = 'D:\雄哥引擎\work\自动测试',
    [ValidateRange(1, 2147483647)][int]$PullRequest
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($output.StartsWith('D:\', [StringComparison]::OrdinalIgnoreCase)) {
    $drive = [IO.DriveInfo]::new('D:\')
    if ($drive.AvailableFreeSpace -lt 50GB -or $drive.AvailableFreeSpace / $drive.TotalSize -lt 0.15) {
        throw 'D 盘剩余空间不足，停止合并门禁'
    }
}
if (Test-Path -LiteralPath (Join-Path $output '共享隔离区')) {
    throw '共享隔离区正在使用或需要恢复'
}

function Read-Git([string[]]$Arguments) {
    $result = & git -C $root @Arguments
    if ($LASTEXITCODE) { throw "Git 返回 $LASTEXITCODE" }
    $result
}

function Assert-Clean([string]$Head) {
    if ((Read-Git @('rev-parse','HEAD')) -ne $Head -or
        (Read-Git @('status','--porcelain','--untracked-files=all'))) {
        throw '工作区有改动或候选提交已变化'
    }
}

$head = [string](Read-Git @('rev-parse','HEAD'))
Assert-Clean $head
$base = $null
if ($PullRequest) {
    $origin = [string](Read-Git @('remote','get-url','origin'))
    if ($origin -notmatch '^(?:https://github\.com/|git@github\.com:)([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+?)(?:\.git)?/?$') {
        throw '合并门禁仅处理 origin 上的 GitHub 仓库'
    }
    $repository = $Matches[1]
    $gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
    if (!$gh) { $gh = 'D:\雄哥引擎\work\迁移续作\归档\work\PR31工具\bin\gh.exe' }
    if (!(Test-Path -LiteralPath $gh -PathType Leaf)) { throw '找不到 GitHub CLI' }
    $env:Path = "$(Split-Path -Parent $gh);$env:Path"
    function Read-PullRequest {
        $value = & $gh pr view $PullRequest --repo $repository --json state,isDraft,baseRefName,baseRefOid,headRefOid
        if ($LASTEXITCODE) { throw '无法读取待合并 PR' }
        $value | ConvertFrom-Json
    }
    function Assert-PullRequest([string]$Base) {
        $pr = Read-PullRequest
        if ($pr.state -ne 'OPEN' -or $pr.isDraft -or $pr.baseRefName -ne 'zh-cn' -or
            $pr.baseRefOid -ne $Base -or $pr.headRefOid -ne $head) {
            throw 'PR 状态、远端基线或提交与本机门禁目标不符'
        }
    }
    Read-Git @('fetch','origin') | Out-Host
    $base = [string](Read-Git @('rev-parse','origin/zh-cn'))
    if ((Read-Git @('merge-base',$base,$head)) -ne $base) { throw '先把最新 zh-cn 合入当前功能分支' }
    Assert-PullRequest $base
}

$stamp = Get-Date -Format yyyyMMdd_HHmmss
$evidence = Join-Path $output ('门禁_{0}_{1}' -f $stamp,$PID)
[void][IO.Directory]::CreateDirectory($evidence)
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (!$dotnet) {
    $sdk = 'D:\雄哥引擎\work\迁移续作\归档\work\PR31工具'
    $dotnet = Join-Path $sdk 'dotnet-8.0.428\dotnet.exe'
    if (!(Test-Path -LiteralPath $dotnet -PathType Leaf)) { throw '找不到 .NET 8 SDK' }
    $env:NUGET_PACKAGES = Join-Path $sdk 'nuget-packages'
}
$env:DOTNET_CLI_HOME = Join-Path $output 'dotnet'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:TEMP = Join-Path $output '临时'
$env:TMP = $env:TEMP
[void][IO.Directory]::CreateDirectory($env:TEMP)
foreach ($build in @(@('服务端','Server.MirForms/Server.csproj'),@('客户端','Client/Client.csproj'))) {
    $name,$project = $build
    & $dotnet build (Join-Path $root $project) -c Release *> (Join-Path $evidence "$name-Release.log")
    if ($LASTEXITCODE) { throw "$name Release 失败，详情在 $evidence" }
}

$runner = Join-Path $PSScriptRoot 'Run.ps1'
$hostExecutable = (Get-Process -Id $PID).Path
$started = [datetime]::UtcNow
$console = Join-Path $evidence '固定场景.log'
& $hostExecutable -NoProfile -File $runner -Mode All -OutputDirectory $output 2>&1 |
    Tee-Object -FilePath $console | Out-Host
if ($LASTEXITCODE) { throw "固定场景失败，详情在 $console" }
$reports = @(Get-Content -LiteralPath $console | ForEach-Object {$_.Trim()} |
    Where-Object {$_ -match '报告_\d{8}_\d{6}\.md$' -and [IO.Path]::IsPathFullyQualified($_)})
if ($reports.Count -ne 1) { throw '未取得唯一的本轮场景报告' }
$report = Get-Item -LiteralPath $reports[0]
if ($report.DirectoryName -ne $output -or $report.LastWriteTimeUtc -lt $started) { throw '报告不属于本次门禁' }
$date = $report.BaseName.Substring('报告_'.Length)
$result = Join-Path $output "证据_$date/结果.json"
$rows = @(Get-Content -LiteralPath $result -Raw | ConvertFrom-Json)
if (!$rows.Count -or ($rows | Where-Object { $_.Passed -ne $true -or !$_.Name })) {
    throw '报告没有完整的通过结果'
}
Assert-Clean $head
$receipt = [pscustomobject]@{
    Head = $head
    Tree = [string](Read-Git @('rev-parse','HEAD^{tree}'))
    Base = $base
    PullRequest = $PullRequest
    Passed = $rows.Count
    Report = $report.FullName
    Utc = [datetime]::UtcNow
}
$receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence '通过.json') -Encoding utf8
"本机合并门禁通过 $($rows.Count) 项，提交 $head"
if (!$PullRequest) { return }

Read-Git @('fetch','origin') | Out-Host
if ((Read-Git @('rev-parse','origin/zh-cn')) -ne $base) { throw '验收期间远端基线变化，请重新验证' }
Assert-Clean $head
Assert-PullRequest $base
$tag = "backup-zh-cn-before-pr-$PullRequest-$($base.Substring(0,8))"
if (!(Read-Git @('tag','--list',$tag))) {
    Read-Git @('-c','user.name=Codex','-c','user.email=codex@users.noreply.github.com',
        'tag','-a',$tag,$base,'-m',"PR $PullRequest 本机回归合并前备份") | Out-Host
}
if ((Read-Git @('rev-parse',"$tag^{}")) -ne $base) { throw '备份标签未指向合并前的 zh-cn' }
Read-Git @('-c','credential.helper=','-c','credential.helper=!gh auth git-credential',
    'push','origin',"refs/tags/$tag") | Out-Host
$remoteTag = [string](Read-Git @('ls-remote','origin',"refs/tags/$tag^{}"))
if (($remoteTag -split '\s+')[0] -ne $base) { throw '远端未验证到合并前备份标签' }
Assert-PullRequest $base
& $gh pr merge $PullRequest --repo $repository --merge --match-head-commit $head
if ($LASTEXITCODE) { throw 'GitHub 合并未完成' }
Read-Git @('fetch','origin') | Out-Host
$merged = [string](Read-Git @('rev-parse','origin/zh-cn'))
if ((Read-Git @('rev-parse','origin/zh-cn^{tree}')) -ne $receipt.Tree) { throw '远端合并后的树与验收候选不同' }
[pscustomobject]@{
    PullRequest = $PullRequest; Commit = $merged; BackupTag = $tag
    Head = $head; Tree = $receipt.Tree; Report = $receipt.Report; Passed = $receipt.Passed
} | ConvertTo-Json | Tee-Object -FilePath (Join-Path $evidence '合并.json')
