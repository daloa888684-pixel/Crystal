param(
    [Parameter(Mandatory = $true)]
    [string]$ServerPublish,
    [Parameter(Mandatory = $true)]
    [string]$ClientPublish,
    [Parameter(Mandatory = $true)]
    [string]$ArchivePath,
    [string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
. (Join-Path $PSScriptRoot 'Assert-SingleFileBundle.ps1')
$sdk = (Get-Command $DotNet -CommandType Application).Source
$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$revision = (git -C $repository rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[a-f0-9]{40}$') {
    throw 'Could not identify the source revision.'
}

$publishFolders = [ordered]@{
    '服务端' = $ServerPublish
    '客户端' = $ClientPublish
}
$files = [ordered]@{}
foreach ($role in $publishFolders.Keys) {
    $folder = (Resolve-Path -LiteralPath $publishFolders[$role]).Path
    $program = @(Get-ChildItem -LiteralPath $folder -Filter '*.exe' -File)
    if ($program.Count -ne 1 -or !(($program[0].VersionInfo.ProductVersion).EndsWith("+$revision"))) {
        throw "Expected one program built from $revision in $folder."
    }
    Assert-SingleFileBundle -Path $program[0].FullName -DotNet $sdk -Client:($role -eq '客户端')

    $files["$role/$($program[0].Name)"] = $program[0].FullName
    $languageFolder = Join-Path $folder 'Localization'
    foreach ($file in Get-ChildItem -LiteralPath $languageFolder -File -Recurse | Sort-Object FullName) {
        $name = $file.FullName.Substring($folder.Length + 1).Replace('\', '/')
        if ($name -notin @('Localization/Chinese.json', 'Localization/Chinese.UI.json') -and
            !$name.StartsWith('Localization/Chinese/', [StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        $files["$role/$name"] = $file.FullName
    }
    if (!$files.Contains("$role/Localization/Chinese.json")) {
        throw "Missing Chinese localization in $folder."
    }

    $logging = Join-Path $folder 'log4net.config'
    if (Test-Path -LiteralPath $logging -PathType Leaf) {
        $files["$role/log4net.config"] = $logging
    }
}

$files['架设说明.md'] = Join-Path $repository 'docs\v8-upgrade.md'
foreach ($filename in 'LICENSE', 'LICENSE-GPL-3.0.txt', 'LICENSE-MIT.txt', 'THIRD-PARTY-NOTICES.md') {
    $files["Licenses/$filename"] = Join-Path $repository $filename
}
$files['Tools/Fix-GreatGhoulDrops.ps1'] = Join-Path $PSScriptRoot 'Fix-GreatGhoulDrops.ps1'

$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath)
if ([IO.Path]::GetExtension($output) -ne '.zip') { throw 'ArchivePath must end in .zip.' }
if (Test-Path -LiteralPath $output) { throw "Archive exists: $output" }

$archive = [IO.Compression.ZipFile]::Open($output, [IO.Compression.ZipArchiveMode]::Create)
try {
    $checksums = foreach ($entryName in $files.Keys) {
        $file = $files[$entryName]
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $file, $entryName, [IO.Compression.CompressionLevel]::Optimal)
        "$hash *$entryName"
    }
    $entry = $archive.CreateEntry('SHA256SUMS.txt')
    $writer = [IO.StreamWriter]::new($entry.Open(), [Text.UTF8Encoding]::new($false))
    try {
        $writer.WriteLine("# Crystal source revision $revision")
        foreach ($line in $checksums) { $writer.WriteLine($line) }
    }
    finally { $writer.Dispose() }
}
finally { $archive.Dispose() }

Write-Output $output
