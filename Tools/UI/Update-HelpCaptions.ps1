param(
    [Parameter(Mandatory)] [string]$SourceLibrary,
    [Parameter(Mandatory)] [string]$OutputLibrary,
    [string]$Captions,
    [scriptblock]$Renderer,
    [switch]$PassThruBytes
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (!$Captions) { $Captions = Join-Path $PSScriptRoot 'HelpCaptions.zh-CN.tsv' }

function Edit-CaptionBitmap([Drawing.Bitmap]$bitmap, [object[]]$captionRows) {
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $format = [Drawing.StringFormat]::GenericTypographic
    try {
        $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $format.LineAlignment = [Drawing.StringAlignment]::Center
        $format.FormatFlags = [Drawing.StringFormatFlags]::NoWrap
        foreach ($row in $captionRows) {
            $box = [Drawing.Rectangle]::new([int]$row.X, [int]$row.Y, [int]$row.Width, [int]$row.Height)
            if (!$bitmap.Size.Width -or !$bitmap.Size.Height -or $box.Width -lt 1 -or $box.Height -lt 1 -or
                !( [Drawing.Rectangle]::new(0, 0, $bitmap.Width, $bitmap.Height).Contains($box) )) {
                throw "Caption outside the bitmap: $($row.Index) $box"
            }

            $background = switch ($row.Style) {
                'b' {
                    $bitmap.GetPixel([Math]::Min($box.Right, $bitmap.Width - 1), $box.Top)
                }
                'h' { [Drawing.Color]::FromArgb(255, 237, 235, 223) }
                'c' { [Drawing.Color]::FromArgb(255, 35, 29, 22) }
                default { [Drawing.Color]::FromArgb(255, 16, 20, 24) }
            }
            $foreground = switch ($row.Style) {
                'g' { [Drawing.Color]::FromArgb(255, 252, 217, 97) }
                'c' { [Drawing.Color]::FromArgb(255, 246, 222, 161) }
                'h' { [Drawing.Color]::FromArgb(255, 34, 31, 28) }
                'r' { [Drawing.Color]::FromArgb(255, 255, 138, 116) }
                't' { [Drawing.Color]::FromArgb(255, 246, 222, 161) }
                default { [Drawing.Color]::FromArgb(255, 244, 240, 230) }
            }
            $back = [Drawing.SolidBrush]::new($background)
            try {
                $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
                if ($row.Style -eq 't') {
                    for ($y = $box.Top; $y -lt $box.Bottom; $y++) {
                        $back.Color = $bitmap.GetPixel([Math]::Min($box.Right, $bitmap.Width - 1), $y)
                        $graphics.FillRectangle($back, $box.Left, $y, $box.Width, 1)
                    }
                } else {
                    $graphics.FillRectangle($back, $box)
                }
            } finally { $back.Dispose() }
            if (!$row.Text) { continue }

            $text = $row.Text.Replace('\n', [Environment]::NewLine)
            $textBox = [Drawing.RectangleF]::new($box.X + 1, $box.Y, $box.Width - 2, $box.Height)
            $format.Alignment = if ($row.Style -in 'c','t') { [Drawing.StringAlignment]::Center } else { [Drawing.StringAlignment]::Near }
            $ink = [Drawing.SolidBrush]::new($foreground)
            try {
                $graphics.SetClip($box)
                $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceOver
                for ($pixels = 13; $pixels -ge 5; $pixels--) {
                    $font = [Drawing.Font]::new('Microsoft YaHei UI', $pixels, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
                    try {
                        $size = $graphics.MeasureString($text, $font, [Drawing.SizeF]::new(2048, 1024), $format)
                        if ($pixels -gt 5 -and ($size.Width -gt $textBox.Width -or $size.Height -gt $textBox.Height)) { continue }
                        $graphics.DrawString($text, $font, $ink, $textBox, $format)
                        break
                    } finally { $font.Dispose() }
                }
            } finally {
                $graphics.ResetClip()
                $ink.Dispose()
            }
        }
    } finally { $format.Dispose(); $graphics.Dispose() }
}

function Update-LibrarySlot([byte[]]$slot, [object[]]$captionRows) {
    $width = [BitConverter]::ToInt16($slot, 0)
    $height = [BitConverter]::ToInt16($slot, 2)
    $length = [BitConverter]::ToInt32($slot, 13)
    if ($width -lt 1 -or $height -lt 1 -or $length -lt 1 -or 17 + $length -gt $slot.Length) {
        throw "Invalid image payload at index $($captionRows[0].Index)."
    }
    $compressed = [IO.MemoryStream]::new($slot, 17, $length, $false)
    $source = [IO.Compression.GZipStream]::new($compressed, [IO.Compression.CompressionMode]::Decompress)
    $pixels = [IO.MemoryStream]::new()
    try { $source.CopyTo($pixels); $raw = $pixels.ToArray() }
    finally { $source.Dispose(); $compressed.Dispose(); $pixels.Dispose() }
    if ($raw.Length -ne $width * $height * 4) { throw 'Unexpected image layout.' }
    $originalPixels = $raw.Clone()

    $bitmap = [Drawing.Bitmap]::new($width, $height, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $area = [Drawing.Rectangle]::new(0, 0, $width, $height)
        $locked = $bitmap.LockBits($area, [Drawing.Imaging.ImageLockMode]::WriteOnly, $bitmap.PixelFormat)
        try {
            if ($locked.Stride -ne $width * 4) { throw 'Unexpected bitmap stride.' }
            [Runtime.InteropServices.Marshal]::Copy($raw, 0, $locked.Scan0, $raw.Length)
        } finally { $bitmap.UnlockBits($locked) }
        if ($Renderer) { & $Renderer $bitmap $captionRows }
        else { Edit-CaptionBitmap $bitmap $captionRows }
        $locked = $bitmap.LockBits($area, [Drawing.Imaging.ImageLockMode]::ReadOnly, $bitmap.PixelFormat)
        try { [Runtime.InteropServices.Marshal]::Copy($locked.Scan0, $raw, 0, $raw.Length) }
        finally { $bitmap.UnlockBits($locked) }
    } finally { $bitmap.Dispose() }

    foreach ($row in $captionRows) {
        if ($row.Opaque -eq 'True') { continue }
        $right = [int]$row.X + [int]$row.Width
        $bottom = [int]$row.Y + [int]$row.Height
        for ($y = [int]$row.Y; $y -lt $bottom; $y++) {
            for ($x = [int]$row.X; $x -lt $right; $x++) {
                $alpha = 4 * ($width * $y + $x) + 3
                $raw[$alpha] = $originalPixels[$alpha]
            }
        }
    }

    $data = [IO.MemoryStream]::new()
    $encoder = [IO.Compression.GZipStream]::new($data, [IO.Compression.CompressionMode]::Compress, $true)
    try { $encoder.Write($raw, 0, $raw.Length) }
    finally { $encoder.Dispose() }
    $newPayload = $data.ToArray()
    $data.Dispose()

    $result = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($result)
    try {
        $writer.Write($slot, 0, 13)
        $writer.Write([int]$newPayload.Length)
        $writer.Write($newPayload)
        $writer.Write($slot, 17 + $length, $slot.Length - 17 - $length)
        return ,$result.ToArray()
    } finally { $writer.Dispose(); $result.Dispose() }
}

$sourcePath = (Resolve-Path -LiteralPath $SourceLibrary).Path
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputLibrary)
if (Test-Path -LiteralPath $destination) { throw "Output already exists. $destination" }
$data = [IO.File]::ReadAllBytes($sourcePath)
$version = [BitConverter]::ToInt32($data, 0)
$count = [BitConverter]::ToInt32($data, 4)
if ($version -notin 2,3 -or $count -lt 1) { throw 'Expected a readable version 2 or 3 Crystal image library.' }
$headerLength = if ($version -eq 3) { 12 } else { 8 }
$originalFrameTable = if ($version -eq 3) { [BitConverter]::ToInt32($data, 8) } else { $data.Length }
$rows = Import-Csv -LiteralPath $Captions -Delimiter ([char]9) -Encoding UTF8
$groups = @{}
foreach ($row in $rows) {
    $index = [int]$row.Index
    if ($index -lt 0 -or $index -ge $count) { throw "Invalid caption index $index." }
    if (!$groups.ContainsKey($index)) { $groups[$index] = [Collections.Generic.List[object]]::new() }
    $groups[$index].Add($row)
}
$offsets = @(
    for ($i = 0; $i -lt $count; $i++) { [BitConverter]::ToInt32($data, $headerLength + 4 * $i) }
    $originalFrameTable
)

$binary = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($binary)
try {
    $writer.Write($version)
    $writer.Write($count)
    if ($version -eq 3) { $writer.Write([int]0) }
    for ($i = 0; $i -lt $count; $i++) { $writer.Write([int]0) }

    $newOffsets = for ($i = 0; $i -lt $count; $i++) {
        [int]$binary.Position
        $start = $offsets[$i]
        $length = $offsets[$i + 1] - $start
        if ($start -lt ($headerLength + 4 * $count) -or $length -lt 0 -or $start + $length -gt $originalFrameTable) {
            throw "Invalid indexed record $i."
        }
        if ($groups.ContainsKey($i)) {
            $captionRows = $groups[$i]
            $image = [byte[]]::new($length)
            [Array]::Copy($data, $start, $image, 0, $length)
            [byte[]]$replacement = Update-LibrarySlot $image $captionRows.ToArray()
            $writer.Write($replacement)
        } else {
            $writer.Write($data, $start, $length)
        }
    }
    $frameTable = [int]$binary.Position
    if ($version -eq 3) {
        $writer.Write($data, $originalFrameTable, $data.Length - $originalFrameTable)
        $binary.Position = 8
        $writer.Write($frameTable)
    }
    # v2 头部没有帧表指针，索引从第 8 字节开始。v3 从第 12 字节开始。
    $binary.Position = $headerLength
    foreach ($offset in $newOffsets) { $writer.Write([int]$offset) }
    if ($PassThruBytes) { return ,$binary.ToArray() }
    [IO.File]::WriteAllBytes($destination, $binary.ToArray())
} finally { $writer.Dispose(); $binary.Dispose() }
"Updated $($groups.Count) of $count images in $destination"
Get-FileHash -LiteralPath $destination -Algorithm SHA256
