param(
    [Parameter(Mandatory = $true)] [string]$OutputDirectory,
    [string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Assert-SingleFileBundle.ps1')
$sdk = (Get-Command $DotNet -CommandType Application).Source
$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ((Test-Path -LiteralPath $destination) -and (Get-ChildItem -LiteralPath $destination -Force)) {
    throw "The publish output directory must be empty: $destination"
}
$intermediate = "$destination.build"
$projects = [ordered]@{
    '服务端' = @{ Project = 'Server.MirForms\Server.csproj'; Program = '雄哥引擎服务端.exe' }
    '客户端' = @{ Project = 'Client\Client.csproj'; Program = '雄哥引擎客户端.exe' }
}

$manifest = foreach ($role in $projects.Keys) {
    $entry = $projects[$role]
    $folder = Join-Path $destination $role
    $project = Join-Path $repository $entry.Project
    & $sdk publish $project -c Release -r win-x64 --self-contained true `
        -p:PublishProfile=WinX64SingleFile --artifacts-path $intermediate -o $folder | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $role." }

    $exe = Join-Path $folder $entry.Program
    Assert-SingleFileBundle -Path $exe -DotNet $sdk -Client:($role -eq '客户端')
    $loose = @(Get-ChildItem -LiteralPath $folder -File -Recurse | Where-Object {
        (($_.Extension -in '.exe', '.dll') -and $_.FullName -ne $exe) -or
        $_.Name.EndsWith('.runtimeconfig.json') -or $_.Name.EndsWith('.deps.json')
    })
    if ($loose.Count) { throw "Unexpected separate program dependencies: $($loose.FullName -join ', ')" }

    [pscustomobject]@{
        Program = "$role/$($entry.Program)"
        Target = 'win-x64'
        SelfContained = $true
        ProductVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
        Bytes = (Get-Item -LiteralPath $exe).Length
        SHA256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $destination '单文件发布清单.json') -Encoding UTF8
$manifest
