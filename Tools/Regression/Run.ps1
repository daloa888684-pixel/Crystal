param(
    [ValidateSet('All','Night','Load')]
    [string]$Mode = 'All',
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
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
if (Test-Path -LiteralPath (Join-Path $destination '共享隔离区')) {
    throw '共享隔离区已有运行任务或上次异常留下的存档'
}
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
& $dotnet (Join-Path $publish 'Regression.dll') ('--' + $Mode.ToLowerInvariant()) $destination
exit $LASTEXITCODE
