#requires -Version 7.2
[CmdletBinding()]
param([string]$SourceRoot = (Split-Path (Split-Path $PSScriptRoot)), [string]$OutputCsv)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $SourceRoot).Path

# PowerShell 自带 Roslyn。只读语法树，不加载客户端和服务端程序。
if (!('UiAudit.VisibleEnglish' -as [type])) {
    $refs = @((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'), (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'),
        'System.Linq', 'System.Text.RegularExpressions', 'System.Collections', 'System.Collections.Immutable', 'System.IO.FileSystem')
    Add-Type -Path (Join-Path $PSScriptRoot 'VisibleEnglish.cs') -ReferencedAssemblies $refs -CompilerOptions '/nowarn:1701'
}

$allow = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($term in Import-Csv -LiteralPath (Join-Path $PSScriptRoot 'Glossary.zh-CN.tsv') -Delimiter ([char]9)) {
    if ($term.Action -eq 'keep') { [void]$allow.Add($term.English) }
}

function Select-EnglishText([string]$Side, [string]$Kind, [string]$File, [int]$Line, [string]$Key, [string]$Content) {
    $plain = $Content -replace '\{\d+(?:,-?\d+)?(?:[^{}]*)\}', '' -replace '\{…\}', ''
    $plain = $plain -replace '(?i)\bhttps?://\S+|[\w.-]+@[\w.-]+\.[a-z]+|(?<![a-z])F(?:[1-9]|1\d|2[0-4])\b',''
    # 指令名保留原拼写。界面中与指令同现的说明仍然检查。
    $plain = $plain -replace '(?<![\w.])[@/][A-Za-z_]\w*',''
    $words = @([regex]::Matches($plain, '[A-Za-z]{2,}').Value | Where-Object { $_ -and !$allow.Contains($_) } | Sort-Object -Unique)
    if (!$words.Count) { return }
    [pscustomobject]@{
        端 = $Side
        来源 = $Kind
        文件 = $File.Replace('\','/')
        行号 = $Line
        键或显示位置 = $Key
        英文片段 = $words -join ' '
        原文 = $Content.Replace([string][char]13,'').Replace([string][char]10,'\n')
    }
}

function Read-UiSource {
    $maps = @{}
    foreach ($entry in @(@('客户端','Client'),@('服务端','Server.MirForms'))) {
        $side, $folder = $entry
        $file = "$folder/Localization/Chinese.json"
        $path = Join-Path $root $file
        $map = Get-Content -Raw -LiteralPath $path -Encoding UTF8 | ConvertFrom-Json -AsHashtable
        $maps[$side] = $map
        $lineNumbers = @{}
        $number = 0
        foreach ($line in [IO.File]::ReadLines($path)) {
            $number++
            foreach ($match in [regex]::Matches($line, '(?<!\\)"([^"\\]+)"\s*:')) {
                $lineNumbers[$match.Groups[1].Value] = $number
            }
        }
        foreach ($group in 'Text','Enum') {
            foreach ($item in $map[$group].GetEnumerator()) {
                Select-EnglishText $side '中文资源' $file $lineNumbers[$item.Key] "$group.$($item.Key)" $item.Value
            }
        }
    }
    foreach ($hit in [UiAudit.VisibleEnglish]::Read((Join-Path $root 'Shared/Language.cs'), $true)) {
        $side = if ($hit.Source -eq 'ClientTextKeys') { '客户端' } else { '服务端' }
        if (!$maps[$side].Text.Contains($hit.Key)) {
            Select-EnglishText $side '缺少中文键的默认值' 'Shared/Language.cs' $hit.Line $hit.Key $hit.Text
        }
    }
    $language = Get-Content -LiteralPath (Join-Path $root 'Shared/Language.cs') -Raw -Encoding UTF8
    $enumBlock = [regex]::Match($language, '(?s)\blocalizationEnumTypes\s*=\s*\[(.*?)\];')
    if ($enumBlock.Success) {
        $enumTypes = [string[]]@([regex]::Matches($enumBlock.Groups[1].Value, 'typeof\((\w+)\)') |
            ForEach-Object { $_.Groups[1].Value })
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'Shared') -Recurse -File -Filter '*.cs') {
            if ($file.FullName -match '[/\\](?:bin|obj|Build)[/\\]') { continue }
            $relative = [IO.Path]::GetRelativePath($root, $file.FullName)
            foreach ($hit in [UiAudit.VisibleEnglish]::EnumDefaults($file.FullName, $enumTypes)) {
                if (!$maps['客户端'].Enum.Contains($hit.Key)) {
                    Select-EnglishText '客户端' '缺少中文枚举' $relative $hit.Line $hit.Key $hit.Text
                }
            }
        }
    }
    foreach ($folder in 'Client','Server') {
        $side = if ($folder -eq 'Client') { '客户端' } else { '服务端' }
        $files = Get-ChildItem -LiteralPath (Join-Path $root $folder) -Recurse -File -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch '[/\\](?:bin|obj|Build)[/\\]' -and $_.Name -notmatch '\.g\.cs$' }
        foreach ($file in $files) {
            $relative = [IO.Path]::GetRelativePath($root, $file.FullName)
            # Reporting 只写审计日志，message 局部变量不经过客户端消息通道。
            if ($relative.Replace('\','/') -eq 'Server/MirObjects/Player/Reporting.cs') { continue }
            foreach ($hit in [UiAudit.VisibleEnglish]::Read($file.FullName, $false)) {
                Select-EnglishText $side '显示代码' $relative $hit.Line $hit.Key $hit.Text
            }
        }
    }
}

$rows = @(Read-UiSource | Sort-Object 文件, 行号, 键或显示位置, 原文)
if ($OutputCsv) {
    $rows | Export-Csv -LiteralPath $OutputCsv -Encoding utf8BOM -NoClobber
} else {
    $rows
}
