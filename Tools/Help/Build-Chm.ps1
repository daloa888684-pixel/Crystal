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
$postings = @{}
$topicByFile = @{}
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
    }
    $name = 'topic-{0:000}.htm' -f $index
    $text = [Net.WebUtility]::HtmlDecode([regex]::Replace($body, '<[^>]+>', ' '))
    $text = [regex]::Replace($text, '\s+', ' ').Trim()
    $searchTopics.Add([ordered]@{ title = $searchTitle; file = $name; text = $text })
    $terms = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($match in [regex]::Matches($text.ToLowerInvariant(), '[a-z0-9_]|[\u3400-\u9fff]')) {
        if (!$terms.Add($match.Value)) { continue }
        if (!$postings.ContainsKey($match.Value)) {
            $postings[$match.Value] = [Collections.Generic.List[int]]::new()
        }
        $postings[$match.Value].Add($index)
    }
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

$pictures = @(
    $images = Join-Path $documentationPath 'images'
    if (Test-Path -LiteralPath $images -PathType Container) {
        foreach ($picture in Get-ChildItem -LiteralPath $images -Filter 'script-ui-*.png' -File) {
            if ($picture.Name -notmatch '^script-ui-[a-z0-9-]+\.png$' -or
                ($picture.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Invalid manual image name: $($picture.Name)"
            }
            $relative = 'images/' + $picture.Name
            $staged = Join-Path $workPath $relative
            [void][IO.Directory]::CreateDirectory((Split-Path -Parent $staged))
            [IO.File]::Copy($picture.FullName, $staged)
            $relative
        }
    }
)
$searchFiles = @('search.htm', 'search.js', 'search-index.js')
[IO.File]::Copy((Join-Path $PSScriptRoot 'FullTextSearch.htm'), (Join-Path $workPath 'search.htm'))
[IO.File]::Copy((Join-Path $PSScriptRoot 'Search.js'), (Join-Path $workPath 'search.js'))
$data = [ordered]@{ topics = $searchTopics; postings = $postings } | ConvertTo-Json -Depth 5 -Compress -EscapeHandling EscapeNonAscii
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
Full-text search=No
Language=0x804 Chinese (PRC)
Title=雄哥引擎帮助文档

[FILES]
$((@($topics) + $searchFiles + $pictures) -join [Environment]::NewLine)
"@
[IO.File]::WriteAllText((Join-Path $workPath 'contents.hhc'), $toc, $projectEncoding)
[IO.File]::WriteAllText((Join-Path $workPath 'manual.hhp'), $project, $projectEncoding)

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
$process = Start-Process @launch
$compiled = Join-Path $workPath 'manual.chm'
$diagnostics = Get-Content -LiteralPath $launch.RedirectStandardOutput -Raw
$errors = [regex]::Matches($diagnostics ?? '', '(?m)^HHC\d+:\s*Error:[^\r\n]*')
$missingIndexer = $process.ExitCode -eq 0 -and $errors.Count -eq 1 -and $errors[0].Value.StartsWith('HHC6003:')
if (!(Test-Path -LiteralPath $compiled) -or
    (!$missingIndexer -and ($process.ExitCode -ne 1 -or $errors.Count))) {
    throw "HTML Help Workshop failed (exit $($process.ExitCode)). Check $workPath."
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
if ($missingIndexer) {
    Write-Warning 'HTML Help reported HHC6003. The native indexer is unavailable. The embedded full-text search page and data passed file verification.'
}
"Verified $($topics.Count) CHM topics and the table of contents."
"Verified the embedded bilingual full-text search files."
[IO.File]::Copy($compiled, $output, $false)
Get-FileHash -LiteralPath $output -Algorithm SHA256
