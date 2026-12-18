<#
.SYNOPSIS
  KuryeOps sipariş API'sine yük testi: N siparişi oran sınırına uyarak gönderir, p50/p95/p99 ve hata oranını raporlar.

.DESCRIPTION
  Her sipariş benzersiz Idempotency-Key ve "<Prefix>-<sıra>" ExternalRef ile gider; tek bir test müşterisi kullanılır
  ("Yük Testi", 0599 000 00 00). 429 gelirse Retry-After kadar beklenip en fazla 3 kez yeniden denenir (ayrıca sayılır).
  Anahtar ekrana yazılmaz. Temizlik: scripts/load-test-cleanup.sql (aynı Prefix ile).

.EXAMPLE
  $env:TRANSVIA_API_KEY = "<anahtar>"   # ya da -ApiKey
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/load-test.ps1 -Count 200 -RatePerMinute 100
#>
param(
    [string]$BaseUrl = "http://localhost:5005",
    [string]$ApiKey = $env:TRANSVIA_API_KEY,
    [int]$Count = 200,
    [int]$RatePerMinute = 100,
    [string]$Prefix = ("LOAD-" + (Get-Date -Format "yyyyMMddHHmmss")),
    [string]$OutJson = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($ApiKey)) { throw "API anahtarı yok: -ApiKey verin ya da TRANSVIA_API_KEY ortam değişkenini ayarlayın." }
if ($Count -lt 1 -or $RatePerMinute -lt 1) { throw "Count ve RatePerMinute 1 veya büyük olmalı." }

Add-Type -AssemblyName System.Net.Http
$client = New-Object System.Net.Http.HttpClient
$client.Timeout = [TimeSpan]::FromSeconds(30)
$client.DefaultRequestHeaders.Add("X-Api-Key", $ApiKey)
$interval = 60000.0 / $RatePerMinute   # ms: istekler arası en kısa süre

$latencies = New-Object System.Collections.Generic.List[double]
$statuses = @{}
$throttled = 0
$failed = 0
$errors = New-Object System.Collections.Generic.List[string]
$total = [System.Diagnostics.Stopwatch]::StartNew()

Write-Host "Yük testi: $Count sipariş, en fazla $RatePerMinute/dk, önek $Prefix, hedef $BaseUrl"

for ($i = 1; $i -le $Count; $i++) {
    $slot = [System.Diagnostics.Stopwatch]::StartNew()
    $body = @{
        externalRef = "$Prefix-$i"
        customer = @{ name = "Yük Testi"; phone = "05990000000" }
        dropoff = @{ address = "Yük testi adresi, Moda Cd. No: 1, Kadıköy"; lat = 40.9874; lng = 29.0256 }
        items = @(@{ sku = "LT-1"; name = "Test ürünü"; quantity = 1 })
        weightKg = 0.5
        serviceLevel = "standard"
    } | ConvertTo-Json -Depth 5 -Compress

    $attempt = 0
    while ($true) {
        $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Post, "$BaseUrl/api/v1/orders")
        $request.Headers.Add("Idempotency-Key", "$Prefix-$i")
        $request.Content = New-Object System.Net.Http.StringContent($body, [System.Text.Encoding]::UTF8, "application/json")
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            $response = $client.SendAsync($request).GetAwaiter().GetResult()
            $sw.Stop()
            $code = [int]$response.StatusCode
            if ($code -eq 429 -and $attempt -lt 3) {
                $throttled++
                $attempt++
                # PowerShell 5.1 Nullable<TimeSpan>'ı doğrudan TimeSpan olarak verir (.Value yok).
                $wait = 60
                $delta = if ($response.Headers.RetryAfter) { $response.Headers.RetryAfter.Delta } else { $null }
                if ($delta) { $wait = [int]([TimeSpan]$delta).TotalSeconds }
                Write-Host ("  429: {0} sn bekleniyor (sipariş {1}, deneme {2})" -f $wait, $i, $attempt)
                Start-Sleep -Seconds ([Math]::Max(1, $wait))
                continue
            }
            $latencies.Add($sw.Elapsed.TotalMilliseconds)
            $statuses["$code"] = 1 + [int]$statuses["$code"]
            if ($code -ge 400) {
                $failed++
                if ($errors.Count -lt 5) { $errors.Add("$code " + $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()) }
            }
        }
        catch {
            $sw.Stop()
            $failed++
            $statuses["bağlantı"] = 1 + [int]$statuses["bağlantı"]
            if ($errors.Count -lt 5) { $errors.Add($_.Exception.Message) }
        }
        break
    }
    if ($i % 25 -eq 0) { Write-Host ("  {0}/{1} gönderildi ({2:0} sn)" -f $i, $Count, $total.Elapsed.TotalSeconds) }
    $rest = $interval - $slot.Elapsed.TotalMilliseconds
    if ($rest -gt 0 -and $i -lt $Count) { Start-Sleep -Milliseconds ([int]$rest) }
}
$total.Stop()

function Get-Percentile([double[]]$sorted, [double]$p) {
    if ($sorted.Length -eq 0) { return 0 }
    $index = [Math]::Ceiling($p / 100.0 * $sorted.Length) - 1
    return $sorted[[Math]::Max(0, [Math]::Min($sorted.Length - 1, $index))]
}
$sorted = [double[]]($latencies | Sort-Object)
$summary = [ordered]@{
    prefix = $Prefix
    count = $Count
    ratePerMinute = $RatePerMinute
    durationSeconds = [Math]::Round($total.Elapsed.TotalSeconds, 1)
    throughputPerMinute = [Math]::Round($Count / $total.Elapsed.TotalMinutes, 1)
    p50Ms = [Math]::Round((Get-Percentile $sorted 50), 1)
    p95Ms = [Math]::Round((Get-Percentile $sorted 95), 1)
    p99Ms = [Math]::Round((Get-Percentile $sorted 99), 1)
    maxMs = [Math]::Round(($sorted | Measure-Object -Maximum).Maximum, 1)
    errorRatePercent = [Math]::Round(100.0 * $failed / $Count, 2)
    throttled429 = $throttled
    statuses = $statuses
    sampleErrors = $errors
}

Write-Host ""
Write-Host ("Süre {0} sn, {1} sipariş/dk" -f $summary.durationSeconds, $summary.throughputPerMinute)
Write-Host ("Gecikme  p50 {0} ms · p95 {1} ms · p99 {2} ms · en yüksek {3} ms" -f $summary.p50Ms, $summary.p95Ms, $summary.p99Ms, $summary.maxMs)
Write-Host ("Hata oranı %{0} · 429 (yeniden denendi) {1}" -f $summary.errorRatePercent, $throttled)
Write-Host ("Durum kodları: " + (($statuses.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ", "))
foreach ($e in $errors) { Write-Host "  örnek hata: $e" }
if ($OutJson) { $summary | ConvertTo-Json -Depth 4 | Out-File -FilePath $OutJson -Encoding utf8 }
$client.Dispose()
if ($failed -gt 0) { exit 1 }
