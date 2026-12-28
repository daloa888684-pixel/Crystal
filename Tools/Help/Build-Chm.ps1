param(
    [Parameter(Mandatory)] [string]$Compiler,
    [Parameter(Mandatory)] [string]$OutputPath,
    [Parameter(Mandatory)] [string]$WorkDirectory,
    [string]$DocumentationDirectory = (Join-Path $PSScriptRoot '..\..\docs'),
    [string]$BaseManual
)

$ErrorActionPreference = 'Stop'
$compilerPath = (Resolve-Path -LiteralPath $Compiler).Path
$documentationPath = (Resolve-Path -LiteralPath $DocumentationDirectory).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$workPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)
if ([IO.Path]::GetExtension($output) -ne '.chm') { throw 'Output must end in .chm.' }
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
if (Test-Path -LiteralPath $workPath) { throw "The compiler work directory must be new: $workPath" }

$files = @(
    if ($BaseManual) { Get-Item -LiteralPath $BaseManual }
    Get-ChildItem -LiteralPath $documentationPath -Filter '*.md' -File | Sort-Object Name
)
if (!$files.Count) { throw 'No Markdown topics were found.' }

[Text.Encoding]::RegisterProvider([Text.CodePagesEncodingProvider]::Instance)
$projectEncoding = [Text.Encoding]::GetEncoding(936)
$htmlEncoding = [Text.UTF8Encoding]::new($false)
New-Item -ItemType Directory -Path $workPath | Out-Null
$contents = [Collections.Generic.List[string]]::new()
$contents.Add('<LI><OBJECT type="text/sitemap"><param name="Name" value="全文搜索"><param name="Local" value="search.htm"></OBJECT>')
$searchTopics = [Collections.Generic.List[object]]::new()
$topicByFile = @{}
$pictureByFile = @{}
$images = Join-Path $documentationPath 'images'
for ($index = 0; $index -lt $files.Count; $index++) {
    if ($files[$index].DirectoryName -eq $documentationPath) {
        $topicByFile[$files[$index].Name] = 'topic-{0:000}.htm' -f $index
    }
}
$topics = for ($index = 0; $index -lt $files.Count; $index++) {
    $file = $files[$index]
    $markdown = Get-Content -LiteralPath $file.FullName -Raw -Encoding utf8
    $heading = [regex]::Match($markdown, '(?m)^#\s+(.+?)\s*$')
    $title = if ($heading.Success) { $heading.Groups[1].Value } else { $file.BaseName }
    if ($BaseManual -and $index -eq 0) { $title += '（基础手册）' }
    $searchTitle = $title
    $title = [Net.WebUtility]::HtmlEncode($title)
    $body = ($markdown | ConvertFrom-Markdown).Html
    if ($file.DirectoryName -eq $documentationPath) {
        $body = [regex]::Replace($body, '(?i)(<a\b[^>]*?\shref=")([^"#]+)(#[^"]*)?(")', {
            param($link)
            $relative = [Uri]::UnescapeDataString([Net.WebUtility]::HtmlDecode($link.Groups[2].Value))
            if ($relative.StartsWith('./')) { $relative = $relative.Substring(2) }
            if (!$topicByFile.ContainsKey($relative)) { return $link.Value }
            return $link.Groups[1].Value + $topicByFile[$relative] + $link.Groups[3].Value + $link.Groups[4].Value
        })
        # 老编译器不能稳定处理 UTF-8 文件名和图注。只给当前手册实际引用的图片分配包内名。
        $body = [regex]::Replace($body, '(?i)(<img\b[^>]*?\ssrc=")([^"]+)("[^>]*>)', {
            param($image)
            $relative = [Uri]::UnescapeDataString([Net.WebUtility]::HtmlDecode($image.Groups[2].Value))
            if ($relative.StartsWith('./')) { $relative = $relative.Substring(2) }
            if ($relative -notmatch '^images/') { return $image.Value }
            if ($relative -notmatch '^images/[\p{L}\p{Nd}_-]+\.png$') { throw "Invalid manual image: $relative" }
            if (!$pictureByFile.ContainsKey($relative)) {
                $picture = Get-Item -LiteralPath (Join-Path $documentationPath $relative)
                if ($picture.PSIsContainer -or ($picture.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    ((Get-Item -LiteralPath $images).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Invalid manual image: $relative"
                }
                $name = 'images/figure-{0:000}.png' -f $pictureByFile.Count
                [void][IO.Directory]::CreateDirectory((Join-Path $workPath 'images'))
                [IO.File]::Copy($picture.FullName, (Join-Path $workPath $name))
                $pictureByFile[$relative] = $name
            }
            $tag = $image.Groups[1].Value + $pictureByFile[$relative] + $image.Groups[3].Value
            return [regex]::Replace($tag, '[^\x00-\x7f]+', {
                param($value)
                [Text.Encodings.Web.HtmlEncoder]::Default.Encode($value.Value)
            })
        })
    }
    $name = 'topic-{0:000}.htm' -f $index
    # Keep block boundaries, but do not split identifiers across inline formatting.
    $blockTags = '(?i)</?(?:address|article|aside|blockquote|br|caption|dd|div|dl|dt|figcaption|figure|h[1-6]|header|hr|li|main|ol|p|pre|section|table|tbody|td|tfoot|th|thead|tr|ul)\b[^>]*>'
    $text = [regex]::Replace($body, $blockTags, ' ')
    $text = [Net.WebUtility]::HtmlDecode([regex]::Replace($text, '(?s)<!--.*?-->|<[^>]+>', ''))
    $text = [regex]::Replace($text, '\s+', ' ').Trim()
    $searchTopics.Add([ordered]@{ title = $searchTitle; file = $name; text = $text })
    $html = @"
<!doctype html>
<html lang="zh-CN">
<head>
<meta http-equiv="Content-Type" content="text/html; charset=utf-8">
<title>$title</title>
<style>
body { font: 15px "Microsoft YaHei UI", sans-serif; margin: 22px; line-height: 1.55; }
table { border-collapse: collapse; }
th, td { border: 1px solid #b8c0c9; padding: 4px 8px; }
pre { background: #f0f4f8; padding: 8px; }
</style>
</head>
<body>
$body
</body>
</html>
"@
    [IO.File]::WriteAllText((Join-Path $workPath $name), $html, $htmlEncoding)
    $contents.Add("<LI><OBJECT type=""text/sitemap""><param name=""Name"" value=""$title""><param name=""Local"" value=""$name""></OBJECT>")
    $name
}

$pictures = @($pictureByFile.Values | Sort-Object)
$searchFiles = @('search.htm', 'search.js', 'search-index.js')
[IO.File]::Copy((Join-Path $PSScriptRoot 'FullTextSearch.htm'), (Join-Path $workPath 'search.htm'))
[IO.File]::Copy((Join-Path $PSScriptRoot 'Search.js'), (Join-Path $workPath 'search.js'))
$data = [ordered]@{ topics = $searchTopics } | ConvertTo-Json -Depth 5 -Compress -EscapeHandling EscapeNonAscii
[IO.File]::WriteAllText((Join-Path $workPath 'search-index.js'), ('window.crystalHelpSearch = ' + $data + ';'), $htmlEncoding)

$toc = @"
<!DOCTYPE HTML PUBLIC "-//IETF//DTD HTML//EN">
<HTML><HEAD><META http-equiv="Content-Type" content="text/html; charset=gb2312"></HEAD>
<BODY><UL>
$($contents -join [Environment]::NewLine)
</UL></BODY></HTML>
"@
$project = @"
[OPTIONS]
Compatibility=1.1 or later
Compiled file=manual.chm
Contents file=contents.hhc
Default topic=search.htm
Display compile progress=No
Full-text search=Yes
Language=0x804 Chinese (PRC)
Title=雄哥引擎帮助文档

[FILES]
$((@($topics) + $searchFiles + $pictures) -join [Environment]::NewLine)
"@
[IO.File]::WriteAllText((Join-Path $workPath 'contents.hhc'), $toc, $projectEncoding)
[IO.File]::WriteAllText((Join-Path $workPath 'manual.hhp'), $project.ReplaceLineEndings([Environment]::NewLine) + [Environment]::NewLine, $projectEncoding)

# 便携版 HTML Help Workshop 的索引组件只对本次编译生效，无需注册到系统。
$compilerFolder = Split-Path -Parent $compilerPath
$runtime = $null
if ((Split-Path -Leaf $compilerPath) -ieq 'hhc.exe' -and
    (Test-Path -LiteralPath (Join-Path $compilerFolder 'itcc.dll') -PathType Leaf) -and
    (Test-Path -LiteralPath (Join-Path $compilerFolder 'hha.dll') -PathType Leaf)) {
    $runtime = Join-Path $workPath 'compiler'
    [void][IO.Directory]::CreateDirectory($runtime)
    foreach ($part in 'hhc.exe', 'hha.dll', 'itcc.dll') {
        [IO.File]::Copy((Join-Path $compilerFolder $part), (Join-Path $runtime $part))
    }
    $compilerPath = Join-Path $runtime 'hhc.exe'
    $manifest = @"
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity name="Crystal.HelpCompiler" type="win32" version="1.0.0.0" processorArchitecture="x86"/>
  <file name="itcc.dll">
    <comClass clsid="{4662DAA2-D393-11D0-9A56-00C04FB68BF7}" threadingModel="Both"/>
    <comClass clsid="{4662DAA3-D393-11D0-9A56-00C04FB68BF7}" threadingModel="Both"/>
    <comClass clsid="{4662DAA4-D393-11D0-9A56-00C04FB68BF7}" threadingModel="Both"/>
  </file>
</assembly>
"@
    [IO.File]::WriteAllText("$compilerPath.manifest", $manifest, $htmlEncoding)
}

$launch = @{
    FilePath = $compilerPath
    WorkingDirectory = $workPath
    ArgumentList = 'manual.hhp'
    WindowStyle = 'Hidden'
    Wait = $true
    PassThru = $true
    RedirectStandardOutput = (Join-Path $workPath 'compiler.out')
    RedirectStandardError = (Join-Path $workPath 'compiler.err')
}
try { $process = Start-Process @launch }
finally {
    if ($runtime) {
        foreach ($part in 'hhc.exe.manifest', 'hhc.exe', 'hha.dll', 'itcc.dll') {
            [IO.File]::Delete((Join-Path $runtime $part))
        }
        [IO.Directory]::Delete($runtime)
    }
}
$compiled = Join-Path $workPath 'manual.chm'
$diagnostics = Get-Content -LiteralPath $launch.RedirectStandardOutput -Raw
$errors = [regex]::Matches($diagnostics ?? '', '(?m)^HHC\d+:\s*Error:[^\r\n]*')
if (!(Test-Path -LiteralPath $compiled) -or $process.ExitCode -ne 1 -or $errors.Count) {
    throw "HTML Help Workshop failed (exit $($process.ExitCode)). Check $workPath. $($errors.Value -join ' ')"
}
$signature = [IO.File]::ReadAllBytes($compiled)
if ($signature.Length -lt 4 -or [Text.Encoding]::ASCII.GetString($signature, 0, 4) -ne 'ITSF') {
    throw "The compiler did not write a valid CHM signature: $compiled"
}

# Read the container with the Windows help viewer before publishing it.
$extracted = Join-Path $workPath 'verified'
New-Item -ItemType Directory -Path $extracted | Out-Null
$reader = Start-Process -FilePath (Join-Path $env:WINDIR 'hh.exe') -WorkingDirectory $workPath -ArgumentList '-decompile verified manual.chm' -WindowStyle Hidden -PassThru
if (!$reader.WaitForExit(12000)) { throw "Windows HTML Help did not finish decompiling $compiled" }
foreach ($name in @('contents.hhc') + @($topics) + $searchFiles + $pictures) {
    $source = Join-Path $workPath $name
    $unpacked = Join-Path $extracted $name
    if (!(Test-Path -LiteralPath $unpacked) -or
        (Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $unpacked).Hash) {
        throw "CHM verification failed on $name"
    }
}
"Verified $($topics.Count) CHM topics, $($pictures.Count) images and the table of contents."
"Verified the embedded bilingual full-text search files."
[IO.File]::Copy($compiled, $output, $false)
Get-FileHash -LiteralPath $output -Algorithm SHA256
