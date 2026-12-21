param(
    [Parameter(Mandatory = $true)]
    [string]$ServerRoot
)

$ErrorActionPreference = 'Stop'
$dropDirectory = Join-Path (Resolve-Path -LiteralPath $ServerRoot).Path 'Envir\Drops'
$encoding = [Text.Encoding]::GetEncoding(28591)

foreach ($name in @('HiGreatGhoul.txt', 'HiGreatGhoul0.txt')) {
    $path = Join-Path $dropDirectory $name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        Write-Output "Skipped missing file: $path"
        continue
    }

    # Round-trip byte-for-byte to preserve the original encoding and line endings.
    $original = $encoding.GetString([IO.File]::ReadAllBytes($path))
    $corrected = $original -creplace '(?m)^([ \t]*1/1)RedDagger(?=[ \t]+Q(?:[ \t]|\r?$))', '$1 RedDagger'
    if ($corrected -ceq $original) {
        Write-Output "No correction needed: $path"
        continue
    }

    [IO.File]::WriteAllBytes($path, $encoding.GetBytes($corrected))
    Write-Output "Corrected: $path"
}
