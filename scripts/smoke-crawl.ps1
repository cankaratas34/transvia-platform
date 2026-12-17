<#
.SYNOPSIS
    Çalışan KuryeOps'u her rolle gezer ve beklenen durum kodlarını doğrular.
.DESCRIPTION
    1. Rotaları controller eylemlerinden çıkarır: `dotnet run --project KuryeOps.Web -- crawl-plan <dosya>` (Development).
    2. Her rol için giriş yapar (Admin, Dispatcher, MerchantStaff, Courier ve mod rolleri: deniz, hava, demiryolu, kargo şube,
       kargocu) ve girişsiz gezer; yalnızca GET istekleri atar.
    3. 500 ve zaman aşımını yakalar, sonucu docs/QA_RAPORU.md içindeki "Tarama sonucu" bölümüne yazar.
    Parolalar user-secrets'tan okunur ve ekrana basılmaz. Uygulama ayrı pencerede çalışıyor olmalı (run-demo.ps1).
.EXAMPLE
    .\scripts\smoke-crawl.ps1
    .\scripts\smoke-crawl.ps1 -BaseUrl http://localhost:5005 -TimeoutSeconds 15
#>
param(
    [string]$BaseUrl = "http://localhost:5005",
    [int]$TimeoutSeconds = 10,
    [string]$Report = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Report) { $Report = Join-Path $root "docs\QA_RAPORU.md" }
Add-Type -AssemblyName System.Net.Http

# --- Plan ---
$planFile = Join-Path ([System.IO.Path]::GetTempPath()) "kuryeops-crawl-plan.json"
& dotnet run --project (Join-Path $root "KuryeOps.Web") --launch-profile http --no-build -- crawl-plan $planFile | Select-Object -Last 1
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $planFile)) { throw "Tarama planı üretilemedi (önce dotnet build)." }
$plan = Get-Content $planFile -Raw -Encoding UTF8 | ConvertFrom-Json

# --- Parolalar (yalnızca bellekte) ---
$secrets = @{}
& dotnet user-secrets list --project (Join-Path $root "KuryeOps.Web") | ForEach-Object {
    if ($_ -match '^(.+?) = (.*)$') { $secrets[$matches[1]] = $matches[2] }
}
$users = [ordered]@{
    "Admin"         = @{ Email = $(if ($secrets["SeedAdmin:Email"]) { $secrets["SeedAdmin:Email"] } else { "admin@kuryeops.local" }); Password = $secrets["SeedAdmin:Password"] }
    "Dispatcher"    = @{ Email = "kargo@kuryeops.local";  Password = $secrets["SeedDemo:Password"] }
    "MerchantStaff" = @{ Email = "magaza@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
    "Courier"       = @{ Email = "kurye1@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
    "SeaOperator"   = @{ Email = "deniz@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
    "AirOperator"   = @{ Email = "hava@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
    "RailOperator"  = @{ Email = "demiryolu@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
    "CargoOperator" = @{ Email = "sube@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
    "CargoCourier"  = @{ Email = "kargocu1@kuryeops.local"; Password = $secrets["SeedDemo:Password"] }
}

function New-Client {
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.CookieContainer = New-Object System.Net.CookieContainer
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds($TimeoutSeconds)
    $client.BaseAddress = [Uri]($BaseUrl.TrimEnd('/') + '/')
    return $client
}

function Connect-Role($client, $user) {
    $page = $client.GetStringAsync("Account/Login").GetAwaiter().GetResult()
    if ($page -notmatch 'name="__RequestVerificationToken" type="hidden" value="([^"]+)"') { throw "Giriş formu okunamadı." }
    $form = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,string]]'
    $form.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,string]' 'Email', $user.Email))
    $form.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,string]' 'Password', $user.Password))
    $form.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,string]' '__RequestVerificationToken', $matches[1]))
    $res = $client.PostAsync("Account/Login", (New-Object System.Net.Http.FormUrlEncodedContent -ArgumentList (,$form))).GetAwaiter().GetResult()
    return ([int]$res.StatusCode -eq 302 -and "$($res.Headers.Location)" -notmatch 'Login')
}

function Get-Outcome($client, $path) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        $res = $client.GetAsync($path).GetAwaiter().GetResult()
        $code = [int]$res.StatusCode
        $loc = "$($res.Headers.Location)"
        $res.Dispose()
        $kind = "$code"
        if ($code -eq 302 -and $loc -match 'Account/Login') { $kind = "login" }
        elseif ($code -eq 302 -and $loc -match 'AccessDenied') { $kind = "denied" }
        return @{ Kind = $kind; Code = $code; Ms = $sw.ElapsedMilliseconds }
    } catch {
        return @{ Kind = "zaman aşımı/bağlantı"; Code = 0; Ms = $sw.ElapsedMilliseconds }
    }
}

$roles = @("anon") + @($users.Keys)
$rows = New-Object System.Collections.Generic.List[object]
$failures = 0; $errors500 = 0; $timeouts = 0; $slow = 0

foreach ($role in $roles) {
    $client = New-Client
    if ($role -ne "anon") {
        $u = $users[$role]
        if (-not $u.Password) { Write-Warning "$role için parola yok (user-secrets); atlandı."; continue }
        if (-not (Connect-Role $client $u)) { Write-Warning "$role girişi başarısız; atlandı."; continue }
    }
    foreach ($t in $plan) {
        $expected = "$($t.expect.$role)"
        $o = Get-Outcome $client $t.path
        $ok = ($expected -split '\|') -contains $o.Kind
        if ($o.Code -ge 500) { $errors500++ }
        if ($o.Code -eq 0) { $timeouts++ }
        if ($o.Ms -gt 2000) { $slow++ }
        if (-not $ok) { $failures++ }
        $rows.Add([pscustomobject]@{ Role = $role; Path = $t.path; Expected = $expected; Actual = $o.Kind; Ms = $o.Ms; Ok = $ok })
    }
    $client.Dispose()
    Write-Host ("{0,-14} {1} istek" -f $role, $plan.Count)
}

# --- Rapor ---
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("## Tarama sonucu ($(Get-Date -Format 'yyyy-MM-dd HH:mm'))")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("Betik: ``scripts/smoke-crawl.ps1``. $($plan.Count) adres × $($roles.Count) rol = $($rows.Count) GET isteği. Beklenmeyen: **$failures**, 5xx: **$errors500**, zaman aşımı: **$timeouts**, 2 sn üstü: **$slow**.")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("Beklenen değerler: ``login`` = giriş sayfasına yönlendirme, ``denied`` = erişim reddi sayfasına yönlendirme, ``200|404`` = örnek kayıt o role ait olmayabilir.")
[void]$sb.AppendLine("")
$bad = $rows | Where-Object { -not $_.Ok }
if ($bad) {
    [void]$sb.AppendLine("### Beklenmeyen sonuçlar")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("| Rol | Adres | Beklenen | Gelen | ms |")
    [void]$sb.AppendLine("|---|---|---|---|---|")
    foreach ($r in $bad) { [void]$sb.AppendLine("| $($r.Role) | ``/$($r.Path)`` | $($r.Expected -replace '\|', ' / ') | $($r.Actual) | $($r.Ms) |") }
    [void]$sb.AppendLine("")
}
[void]$sb.AppendLine("### Rol başına özet")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("| Rol | İstek | Uygun | En yavaş (ms) | En yavaş adres |")
[void]$sb.AppendLine("|---|---|---|---|---|")
foreach ($g in ($rows | Group-Object Role)) {
    $max = $g.Group | Sort-Object Ms -Descending | Select-Object -First 1
    [void]$sb.AppendLine("| $($g.Name) | $($g.Count) | $(($g.Group | Where-Object Ok).Count) | $($max.Ms) | ``/$($max.Path)`` |")
}
$section = $sb.ToString()

$marker = "<!-- tarama-başlangıç -->"
$endMarker = "<!-- tarama-bitiş -->"
if (Test-Path $Report) { $text = Get-Content $Report -Raw -Encoding UTF8 } else { $text = "# QA raporu`n`n$marker`n$endMarker`n" }
if ($text -notmatch [regex]::Escape($marker)) { $text += "`n$marker`n$endMarker`n" }
$pattern = [regex]::Escape($marker) + '(?s).*?' + [regex]::Escape($endMarker)
$text = [regex]::Replace($text, $pattern, { param($m) "$marker`n$section$endMarker" })
[System.IO.File]::WriteAllText($Report, $text, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ""
Write-Host "Beklenmeyen: $failures, 5xx: $errors500, zaman aşımı: $timeouts. Rapor: $Report"
if ($failures -gt 0 -or $errors500 -gt 0 -or $timeouts -gt 0) { exit 1 }
