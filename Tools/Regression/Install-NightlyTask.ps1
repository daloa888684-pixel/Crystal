param([switch]$Start)

$ErrorActionPreference = 'Stop'
$name = '雄哥引擎夜间自动测试'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$source = (Resolve-Path -LiteralPath 'D:\雄哥引擎\work\源码').Path
if ($root -ne $source) { throw '请从实际长期使用的项目源码目录安装夜间计划' }
$hostExecutable = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$script = Join-Path $PSScriptRoot 'Nightly.ps1'
$output = 'D:\雄哥引擎\work\自动测试'
$arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{0}" -OutputDirectory "{1}"' -f $script,$output
$action = New-ScheduledTaskAction -Execute $hostExecutable -Argument $arguments -WorkingDirectory $root
$triggers = @(
    (New-ScheduledTaskTrigger -Daily -At ([datetime]::Today.AddHours(2))),
    (New-ScheduledTaskTrigger -AtStartup)
)
$settings = New-ScheduledTaskSettingsSet -WakeToRun -StartWhenAvailable -MultipleInstances IgnoreNew -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 10) -ExecutionTimeLimit (New-TimeSpan -Hours 3)
$identity = New-ScheduledTaskPrincipal -UserId 'NT AUTHORITY\LOCAL SERVICE' -LogonType ServiceAccount -RunLevel Limited
Register-ScheduledTask -TaskName $name -Action $action -Trigger $triggers -Settings $settings -Principal $identity -Force
Enable-ScheduledTask -TaskName $name | Out-Null
if ($Start) { Start-ScheduledTask -TaskName $name }
