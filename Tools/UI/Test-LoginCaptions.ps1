#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$SourceDirectory,
    [Parameter(Mandatory)] [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'

function Read-UiLibrary([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).Path)
    $version = [BitConverter]::ToInt32($bytes, 0)
    $count = [BitConverter]::ToInt32($bytes, 4)
    if ($version -notin 2,3 -or $count -lt 1) { throw "无法读取 $Path 的图库头。" }
    $header = if ($version -eq 3) { 12 } else { 8 }
    $end = if ($version -eq 3) { [BitConverter]::ToInt32($bytes, 8) } else { $bytes.Length }
    if ($end -gt $bytes.Length -or $header + 4L * $count -gt $end) { throw "$Path 的帧表越界。" }
    $offsets = [int[]]::new($count + 1)
    $offsets[$count] = $end
    for ($i = $count - 1; $i -ge 0; $i--) {
        $offsets[$i] = [BitConverter]::ToInt32($bytes, $header + 4 * $i)
        if ($offsets[$i] -lt $header + 4 * $count -or $offsets[$i] -gt $offsets[$i + 1]) {
            throw "$Path 的第 $i 项索引无效。"
        }
    }
    [pscustomobject]@{ Data=$bytes; Version=$version; Count=$count; Offset=$offsets; Table=$end }
}

function Get-RangeHash([byte[]]$Bytes,[int]$Start,[int]$Length) {
    $stream = [IO.MemoryStream]::new($Bytes, $Start, $Length, $false)
    try { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
    finally { $stream.Dispose() }
}

function Read-UiImage($Library,[int]$Index) {
    $start = $Library.Offset[$Index]
    $length = $Library.Offset[$Index + 1] - $start
    $bytes = $Library.Data
    $w = [BitConverter]::ToInt16($bytes, $start)
    $h = [BitConverter]::ToInt16($bytes, $start+2)
    $size = [BitConverter]::ToInt32($bytes, $start+13)
    if ($w -lt 1 -or $h -lt 1 -or $size -lt 1 -or 17L + $size -gt $length) { throw "图号 $Index 数据不完整。" }
    $stream = [IO.MemoryStream]::new($bytes, $start+17, $size, $false)
    $gzip = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionMode]::Decompress)
    $raw = [IO.MemoryStream]::new()
    try {
        $gzip.CopyTo($raw)
        if ($raw.Length -ne 4L * $w * $h) { throw "图号 $Index 像素数量有误。" }
        [pscustomobject]@{
            Width=$w; Height=$h
            Header=Get-RangeHash $bytes $start 13
            Mask=Get-RangeHash $bytes ($start+17+$size) ($length-17-$size)
            Pixel=$raw.ToArray()
        }
    } finally { $raw.Dispose(); $gzip.Dispose(); $stream.Dispose() }
}

foreach ($name in 'Title','Prguse') {
    $from = Read-UiLibrary (Join-Path $SourceDirectory "$name.Lib")
    $to = Read-UiLibrary (Join-Path $OutputDirectory "$name.Lib")
    $before = Get-RangeHash $from.Data $from.Table ($from.Data.Length - $from.Table)
    $after = Get-RangeHash $to.Data $to.Table ($to.Data.Length - $to.Table)
    if ($from.Version -ne $to.Version -or $from.Count -ne $to.Count -or $before -ne $after) {
        throw "$name 的版本、槽位数量或帧表发生变化。"
    }

    $rows = Import-Csv -LiteralPath (Join-Path $PSScriptRoot "Login$name.zh-CN.tsv") -Delimiter ([char]9)
    $table = $rows | Group-Object Index -AsHashTable -AsString
    $changed = $transparent = 0
    foreach ($row in $rows | Where-Object Style -eq 'normal') {
        if ($name -ne 'Title') { continue }
        $n = [int]$row.Index
        if ($table[[string]($n+1)][0].Style -ne 'hover' -or $table[[string]($n+2)][0].Style -ne 'pressed' -or
            $table[[string]($n+1)][0].Text -ne $row.Text -or $table[[string]($n+2)][0].Text -ne $row.Text) {
            throw "$name 按钮 $n 的三态不一致。"
        }
    }
    for ($i = 0; $i -lt $from.Count; $i++) {
        $oldHash = Get-RangeHash $from.Data $from.Offset[$i] ($from.Offset[$i+1] - $from.Offset[$i])
        $newHash = Get-RangeHash $to.Data $to.Offset[$i] ($to.Offset[$i+1] - $to.Offset[$i])
        $group = $table[[string]$i]
        if (!$group) {
            if ($oldHash -ne $newHash) { throw "$name 图号 $i 不在改动清单内。" }
            continue
        }
        $old = Read-UiImage $from $i
        $new = Read-UiImage $to $i
        if ($old.Header -ne $new.Header -or $old.Mask -ne $new.Mask) { throw "$name 图号 $i 元数据或遮罩不同。" }

        $glyph = ($name -eq 'Title' -and $i -in 20,30,40) -or ($name -eq 'Prguse' -and $i -in 940..949)
        $mask = [bool[]]::new($old.Width * $old.Height)
        foreach ($entry in $group) {
            $x=[int]$entry.X; $y=[int]$entry.Y; $w=[int]$entry.Width; $h=[int]$entry.Height
            if ($x -lt 0 -or $y -lt 0 -or $w -lt 1 -or $h -lt 1 -or $x+$w -gt $old.Width -or $y+$h -gt $old.Height) {
                throw "$name 图号 $i 文字区越界。"
            }
            for ($j=$y; $j -lt $y+$h; $j++) { [Array]::Fill($mask, $true, ($j*$old.Width+$x), $w) }
        }
        $different = $ink = 0
        for ($p=0; $p -lt $mask.Length; $p++) {
            $offset = 4 * $p
            if ([BitConverter]::ToUInt32($old.Pixel, $offset) -ne [BitConverter]::ToUInt32($new.Pixel, $offset)) {
                if (!$mask[$p]) { throw "$name 图号 $i 文字区外有改动。" }
                $different++
            }
            if (!$glyph -and $old.Pixel[$offset+3] -ne $new.Pixel[$offset+3]) { throw "$name 图号 $i 透明度改变。" }
            if ($new.Pixel[$offset+3]) { $ink++ }
        }
        if (!$different) { throw "$name 图号 $i 未重画。" }
        if ($glyph) {
            if ($ink -eq 0 -or $ink -gt 0.8 * $mask.Length) { throw "$name 图号 $i 字形丢失或透明底被覆盖。" }
            $transparent++
        }
        $changed++
    }
    if ($changed -ne $table.Count) { throw "$name 存在不在图库中的图号。" }
    [pscustomobject]@{ 图库="$name.Lib"; 总槽位=$from.Count; 已改=$changed; 原始字节一致=$from.Count-$changed
        改字保留原透明度=$changed-$transparent; 透明字形重绘=$transparent }
}
