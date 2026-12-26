#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$SourceDirectory,
    [Parameter(Mandatory)] [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# 坐标适用于已替换第一批通用按钮的 Title 和配套 Prguse。禁止拿另一版图集直接套用。
$baseline = [ordered]@{
    Title = 'EDB8160BA117FC42FD41D4C8C3C910181D729453680C1A98BEEC24B74C6FD9E5'
    Prguse = '584B67694A420A29C98F51B04CDF681ACF1ED071C15C57014FDFD59C762A3C96'
}
foreach ($name in $baseline.Keys) {
    $path = Join-Path $SourceDirectory "$name.Lib"
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $baseline[$name]) {
        throw "$path 与登录、选角的原始图集不匹配，已停止。"
    }
    $output = Join-Path $OutputDirectory "$name.Lib"
    if (Test-Path -LiteralPath $output) { throw "输出已存在，不会覆盖 $output" }
}

# 保持按钮原来的横向明暗纹理。每行从文字区域内侧的干净边缘取色。
function Clear-LoginCaption([Drawing.Bitmap]$Bitmap, [Drawing.Graphics]$G, [Drawing.Rectangle]$Box, $Style) {
    $G.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
    if ($Style -in 'heading','loading') {
        # 这几帧本身就是独立文字图。改字时重建字形 Alpha，不填底色。
        $G.Clear([Drawing.Color]::Transparent)
        return
    }
    if ($Style -eq 'mode') {
        $G.Clear([Drawing.Color]::White)
        $orange = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(232, 104, 0))
        try { $G.FillRectangle($orange, 7, 7, 86, 86) }
        finally { $orange.Dispose() }
        return
    }
    if ($Style -eq 'embedded') {
        # 这两块标题的底纹较明显，从标题左边的空白位置镜像平铺。
        $strip = $Bitmap.Clone([Drawing.Rectangle]::new($Box.Left - 27, $Box.Top, 27, $Box.Height), $Bitmap.PixelFormat)
        $texture = [Drawing.TextureBrush]::new($strip, [Drawing.Drawing2D.WrapMode]::TileFlipX)
        try {
            $texture.TranslateTransform($Box.Left, $Box.Top)
            $G.FillRectangle($texture, $Box)
        } finally { $texture.Dispose(); $strip.Dispose() }
        return
    }
    $paint = [Drawing.SolidBrush]::new([Drawing.Color]::Black)
    try {
        for ($y = $Box.Top; $y -lt $Box.Bottom; $y++) {
            $x = if ($Style -in 'field','id') { $Box.Left } else { $Box.Right - 1 }
            $paint.Color = $Bitmap.GetPixel($x, $y)
            $G.FillRectangle($paint, $Box.Left, $y, $Box.Width, 1)
        }
    } finally { $paint.Dispose() }
}

function Write-LoginCaption([Drawing.Graphics]$G, [Drawing.Rectangle]$Box, $Row) {
    $G.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceOver
    $G.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $G.SetClip($Box)
    $format = [Drawing.StringFormat]::GenericTypographic
    $format.LineAlignment = [Drawing.StringAlignment]::Center
    $format.Alignment = [Drawing.StringAlignment]::Center
    $format.FormatFlags = [Drawing.StringFormatFlags]::NoWrap
    $style = $Row.Style
    $size = switch ($style) {
        'heading' { [Math]::Min(19, $Box.Height - 3) }
        'loading' { 15 }
        'embedded' { 19 }
        'field' { 14 }
        'mode' { 32 }
        'card' { 12 }
        'id' { 12 }
        'pass' { 12 }
        default { if ($Box.Height -gt 20) { 15 } else { 13 } }
    }
    $weight = if ($style -in 'card','field','id','pass') { 'Regular' } else { 'Bold' }
    $font = [Drawing.Font]::new('Microsoft YaHei UI', $size, [Drawing.FontStyle]$weight, [Drawing.GraphicsUnit]::Pixel)
    $ink = $null
    try {
        $rect = [Drawing.RectangleF]::new($Box.X, $Box.Y - 1, $Box.Width, $Box.Height)
        if ($style -eq 'mode') {
            $G.DrawString($Row.Text.Substring(0,2), $font, [Drawing.Brushes]::White,
                [Drawing.RectangleF]::new(7, 7, 86, 86), $format)
            $small = [Drawing.Font]::new('Microsoft YaHei UI', 15, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
            try {
                $G.DrawString($Row.Text.Substring(2), $small, [Drawing.Brushes]::Black,
                    [Drawing.RectangleF]::new(0, 93, 100, 23), $format)
            } finally { $small.Dispose() }
            return
        }
        if ($style -eq 'id') { $rect.X -= 3 }
        if ($style -eq 'pass') { $rect.X += 3 }
        # 登录页按非透明内容宽度居中，左边再留空会被计算两次。
        if ($style -eq 'heading' -and $Row.Index -eq '30') { $format.Alignment = [Drawing.StringAlignment]::Near }
        if ($style -eq 'pressed') { $rect.Y++ }
        if ($style -eq 'field') { $format.Alignment = [Drawing.StringAlignment]::Far }
        if ($style -eq 'loading') {
            # 依照原帧的蓝白亮带次序从左向右移动。949 为同组备用帧。
            $centre = @(2, 6, 13, 24, 36, 48, 60, 73, 84, 91)[[int]$Row.Index - 940]
            $ink = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(-30, 0, 152, 20),
                [Drawing.Color]::Black, [Drawing.Color]::White, [single]0)
            $blend = [Drawing.Drawing2D.ColorBlend]::new(7)
            $blend.Positions = [single[]]@(0, (($centre+5)/152), (($centre+19)/152), (($centre+30)/152),
                (($centre+41)/152), (($centre+55)/152), 1)
            $blend.Colors = [Drawing.Color[]]@('#344966','#344966','#76B6D3','#F8FCF8','#76B6D3','#344966','#344966').ForEach({
                [Drawing.ColorTranslator]::FromHtml($_)
            })
            $ink.InterpolationColors = $blend
        } elseif ($style -in 'heading','embedded') {
            $ink = [Drawing.Drawing2D.LinearGradientBrush]::new($Box, [Drawing.Color]::White,
                [Drawing.Color]::FromArgb(201, 164, 107), [single]90)
        } else {
            $color = switch ($style) {
                'normal'  { '#FFE5B1' }
                'hover'   { '#FFF9D9' }
                'pressed' { '#DAAF72' }
                'field'   { '#FFF7E5' }
                'id'      { '#FFECC6' }
                'pass'    { '#FFECC6' }
                'card'    { '#F1DDB4' }
                default   { throw "未知样式 $style" }
            }
            $ink = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
        }
        if ($style -notin 'loading','field') {
            $shadow = $rect
            $shadow.Offset([single]1, [single]1)
            $G.DrawString($Row.Text, $font, [Drawing.Brushes]::Black, $shadow, $format)
        }
        $G.DrawString($Row.Text, $font, $ink, $rect, $format)
    } finally {
        if ($ink) { $ink.Dispose() }
        $font.Dispose()
        $format.Dispose()
        $G.ResetClip()
    }
}

$draw = {
    param([Drawing.Bitmap]$Bitmap, [object[]]$Rows)
    $g = [Drawing.Graphics]::FromImage($Bitmap)
    $bounds = [Drawing.Rectangle]::new(0, 0, $Bitmap.Width, $Bitmap.Height)
    try {
        foreach ($row in $Rows) {
            $box = [Drawing.Rectangle]::new([int]$row.X, [int]$row.Y, [int]$row.Width, [int]$row.Height)
            $glyph = $row.Style -in 'heading','loading'
            if (!$bounds.Contains($box) -or $box.IsEmpty -or !$row.Text -or
                ($glyph -ne ($row.Opaque -eq 'True')) -or (($glyph -or $row.Style -eq 'mode') -and $box -ne $bounds)) {
                throw "图号 $($row.Index) 的文字范围或透明度标记不符。"
            }
            Clear-LoginCaption $Bitmap $g $box $row.Style
            Write-LoginCaption $g $box $row
        }
    } finally { $g.Dispose() }
}

# 两个库都在内存完成重建后再写文件。创建时独占，任意一个失败只撤销本次新建的输出。
$ready = [ordered]@{}
foreach ($name in $baseline.Keys) {
    $params = @{
        SourceLibrary = Join-Path $SourceDirectory "$name.Lib"
        OutputLibrary = Join-Path $OutputDirectory "$name.Lib"
        Captions = Join-Path $PSScriptRoot "Login$name.zh-CN.tsv"
        Renderer = $draw
        PassThruBytes = $true
    }
    [byte[]]$bytes = & (Join-Path $PSScriptRoot 'Update-HelpCaptions.ps1') @params
    $ready[$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($params.OutputLibrary)] = $bytes
}

[void][IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory))
$created = [Collections.Generic.List[string]]::new()
try {
    foreach ($path in $ready.Keys) {
        $stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
        try {
            $created.Add($path)
            $stream.Write($ready[$path], 0, $ready[$path].Length)
        } finally { $stream.Dispose() }
    }
} catch {
    if ($created.Count) {
        Write-Warning ("本轮生成中止，撤销以下新建文件： " + ($created -join '、'))
        foreach ($path in $created) { [IO.File]::Delete($path) }
    }
    throw
}
Get-FileHash -LiteralPath $created.ToArray() -Algorithm SHA256
