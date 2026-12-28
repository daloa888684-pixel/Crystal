param(
    [ValidateSet('All','Night','Load')]
    [string]$Mode = 'All',
    [string]$OutputDirectory,
    [ValidateRange(10, 7200)][int]$LoadSeconds = 7200,
    [ValidatePattern('^[0-9a-f]{32}$')][string]$NightRunId
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (!$OutputDirectory) {
    $local = 'D:\雄哥引擎\work\自动测试'
    if ((Test-Path -LiteralPath 'D:\雄哥引擎\AGENTS.md') -and $repo.StartsWith('D:\雄哥引擎\', [StringComparison]::OrdinalIgnoreCase)) {
        $OutputDirectory = $local
    } else {
        $OutputDirectory = Join-Path $repo '自动测试报告'
    }
}
$destination = [IO.Path]::GetFullPath($OutputDirectory)
if ($destination.StartsWith('D:\', [StringComparison]::OrdinalIgnoreCase)) {
    $disk = [IO.DriveInfo]::new('D:\')
    if ($disk.AvailableFreeSpace -lt 50GB -or $disk.AvailableFreeSpace / $disk.TotalSize -lt 0.15) {
        throw 'D 盘剩余不足 50 GiB 或 15%，已停止自动测试'
    }
}
[void][IO.Directory]::CreateDirectory($destination)
try {
    $launchLease = [IO.File]::Open((Join-Path $destination '.regression-launch.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
} catch [IO.IOException] {
    throw '另一个测试阶段正在使用共享隔离区'
}
try {
    $lab = Join-Path $destination '共享隔离区'
    if (Test-Path -LiteralPath $lab) {
        $marker = Join-Path $lab '.nightly-owner'
        if (!$NightRunId -or !(Test-Path -LiteralPath $marker -PathType Leaf) -or
            [IO.File]::ReadAllText($marker) -cne $NightRunId) {
            throw '共享隔离区已有任务或上次留下的存档，当前夜间批次无权清理'
        }
        $labItem = Get-Item -LiteralPath $lab -Force
        if (!$labItem.PSIsContainer -or $labItem.Parent.FullName -ne $destination -or
            ($labItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw '隔离区目录无法验证' }
        $runLease = [IO.File]::Open((Join-Path $destination '.regression-run.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
        try {
            $listeners = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
            # 保留旧端口保护，另核对 LabPorts 的 32 组三节点候选端口。
            if ($listeners | Where-Object {
                $_.Port -in 17741,17742,17743 -or
                ($_.Port -ge 28741 -and $_.Port -le 31843 -and ($_.Port - 28741) % 100 -in 0,1,2)
            }) {
                throw '隔离服仍在监听，保留存档等待下次续跑'
            }
            $inventory = @(Get-ChildItem -LiteralPath $labItem.FullName -Recurse -Force -ErrorAction Stop)
            if ($inventory | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
                throw '隔离区包含链接，保留存档待人工检查'
            }
            $inventoryPath = Join-Path $destination "夜间恢复清理_$((Get-Date).ToString('yyyyMMdd_HHmmss_fff')).csv"
            $inventory | Select-Object FullName,Length | Export-Csv -NoTypeInformation -Encoding utf8 -LiteralPath $inventoryPath
            Remove-Item -LiteralPath $labItem.FullName -Recurse -Force -ErrorAction Stop
        } finally {
            $runLease.Dispose()
        }
    }
    if ($NightRunId) { $env:ENGINE_REGRESSION_NIGHT = $NightRunId }
    else { Remove-Item Env:ENGINE_REGRESSION_NIGHT -ErrorAction SilentlyContinue }

    $dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
    if (!$dotnet) {
        $sdk = 'D:\雄哥引擎\work\迁移续作\归档\work\PR31工具'
        $dotnet = Join-Path $sdk 'dotnet-8.0.428\dotnet.exe'
        if (!(Test-Path -LiteralPath $dotnet)) { throw '请安装或配置 .NET 8 SDK' }
        $env:NUGET_PACKAGES = Join-Path $sdk 'nuget-packages'
    }
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    $env:DOTNET_CLI_HOME = Join-Path $destination 'dotnet'
    $env:TEMP = Join-Path $destination '临时'
    $env:TMP = $env:TEMP
    [void][IO.Directory]::CreateDirectory($env:TEMP)
    $publish = Join-Path $destination '运行构建'
    & $dotnet build (Join-Path $PSScriptRoot 'Regression.csproj') -c Release -o $publish
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    $arguments = @((Join-Path $publish 'Regression.dll'), ('--' + $Mode.ToLowerInvariant()), $destination)
    if ($Mode -eq 'Load') { $arguments += @('--seconds', [string]$LoadSeconds) }
    try {
        $ErrorActionPreference = 'Continue'
        & $dotnet @arguments
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    exit $code
} finally {
    $launchLease.Dispose()
}
