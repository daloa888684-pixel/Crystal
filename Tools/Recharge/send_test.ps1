# Crystal 通用充值接口 —— PowerShell 测试脚本（Windows 自带，不用装 Python）
# 用法：
#   powershell -ExecutionPolicy Bypass -File send_test.ps1 -Secret 你的密钥 -Account test1 -Amount 6 -Order T0001
param(
    [string]$Url = "http://127.0.0.1:5680/recharge",
    [Parameter(Mandatory = $true)][string]$Secret,
    [string]$Account = "",
    [string]$Character = "",
    [Parameter(Mandatory = $true)][string]$Amount,
    [string]$Order = "",
    [string]$Note = "",
    [long]$Timestamp = 0
)

if ($Order -eq "") { $Order = "TEST" + [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() }
if ($Timestamp -eq 0) { $Timestamp = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }

$fields = [ordered]@{}
$all = @{ order_id = $Order; amount = $Amount; timestamp = "$Timestamp"; account = $Account; character = $Character; note = $Note }
foreach ($k in ($all.Keys | Sort-Object -CaseSensitive)) { if ($all[$k] -ne "") { $fields[$k] = $all[$k] } }

# 签名：键名按 ASCII 升序，k=v 用 & 连接（值原文），HMAC-SHA256，小写十六进制
$keys = [string[]]$fields.Keys
[Array]::Sort($keys, [StringComparer]::Ordinal)
$canonical = ($keys | ForEach-Object { "$_=$($fields[$_])" }) -join "&"
$hmac = New-Object System.Security.Cryptography.HMACSHA256
$hmac.Key = [Text.Encoding]::UTF8.GetBytes($Secret)
$sign = -join ($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($canonical)) | ForEach-Object { $_.ToString("x2") })

$pairs = @()
foreach ($k in $keys) { $pairs += [Uri]::EscapeDataString($k) + "=" + [Uri]::EscapeDataString($fields[$k]) }
$pairs += "sign=$sign"
$body = $pairs -join "&"

Write-Host "签名串：$canonical"
Write-Host "发送：$body"
try {
    $resp = Invoke-WebRequest -Uri $Url -Method Post -Body ([Text.Encoding]::UTF8.GetBytes($body)) `
        -ContentType "application/x-www-form-urlencoded; charset=utf-8" -UseBasicParsing
    Write-Host "HTTP $($resp.StatusCode)"
    Write-Host ([Text.Encoding]::UTF8.GetString($resp.RawContentStream.ToArray()))
} catch {
    $r = $_.Exception.Response
    if ($r -ne $null) {
        $reader = New-Object IO.StreamReader($r.GetResponseStream(), [Text.Encoding]::UTF8)
        Write-Host "HTTP $([int]$r.StatusCode)"
        Write-Host $reader.ReadToEnd()
    } else { Write-Host "连不上服务器：$($_.Exception.Message)" }
}
