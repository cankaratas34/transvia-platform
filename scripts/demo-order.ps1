<#
.SYNOPSIS
    KuryeOps mağaza API'sine örnek bir sipariş gönderir ve müşteri takip linkini yazdırır.

.DESCRIPTION
    Taslak mağaza sitesinin yapacağı isteğin aynısıdır: POST /api/v1/orders, X-Api-Key ve Idempotency-Key başlıklarıyla.
    API anahtarı panelden (Yönetim > Platform > Entegrasyon ya da Firmalar) üretilir; repoya yazılmaz. Parametre ya da KURYEOPS_API_KEY ortam değişkeniyle verilir.

.EXAMPLE
    .\scripts\demo-order.ps1 -ApiKey ko_growth_xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx

.EXAMPLE
    $env:KURYEOPS_API_KEY = "ko_growth_..."; .\scripts\demo-order.ps1 -ServiceLevel standard -Open
#>
[CmdletBinding()]
param(
    [string]$ApiKey = $env:KURYEOPS_API_KEY,
    [string]$BaseUrl = "http://localhost:5005",
    [ValidateSet("express", "standard", "scheduled")]
    [string]$ServiceLevel = "express",
    # Aynı anahtarla ikinci çağrı yeni sipariş açmaz, ilkini döndürür (Duplicate = True).
    [string]$IdempotencyKey = [guid]::NewGuid().ToString(),
    # Takip sayfasını tarayıcıda aç.
    [switch]$Open
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($ApiKey)) {
    throw "API anahtarı gerekli: -ApiKey ko_growth_... ya da KURYEOPS_API_KEY ortam değişkeni. Anahtar panelde Yönetim > Platform > Entegrasyon sayfasında üretilir."
}

# Kadıköy ve Beşiktaş çevresinden rastgele bir müşteri ve adres
$customers = @(
    @{ name = "Deniz Yılmaz";  phone = "0533 410 11 01"; email = "deniz@ornek.com"; address = "Caferağa Mah., Moda Cd. No: 12, Kadıköy";       lat = 40.98620; lng = 29.02700 },
    @{ name = "Ece Karaca";    phone = "0533 410 11 02"; email = "ece@ornek.com";   address = "Osmanağa Mah., Söğütlüçeşme Cd. No: 40, Kadıköy"; lat = 40.99060; lng = 29.03050 },
    @{ name = "Mert Aydın";    phone = "0533 410 11 03"; email = "mert@ornek.com";  address = "Sinanpaşa Mah., Ihlamurdere Cd. No: 8, Beşiktaş";  lat = 41.04480; lng = 29.00480 },
    @{ name = "Selin Öztürk";  phone = "0533 410 11 04"; email = $null;             address = "Fenerbahçe Mah., Fener Kalamış Cd. No: 55, Kadıköy"; lat = 40.97470; lng = 29.03760 }
)
$c = Get-Random -InputObject $customers
$items = @(
    @{ sku = "KTP-001"; name = "Roman (ciltli)"; quantity = 1 },
    @{ sku = "KTP-014"; name = "Defter seti";    quantity = (Get-Random -Minimum 1 -Maximum 4) }
)

$body = @{
    externalRef  = "SHOP-" + (Get-Date -Format "HHmmss")
    customer     = @{ name = $c.name; phone = $c.phone; email = $c.email }
    dropoff      = @{ address = $c.address; lat = $c.lat; lng = $c.lng }
    items        = $items
    weightKg     = 1.2
    serviceLevel = $ServiceLevel
} | ConvertTo-Json -Depth 5

# Windows PowerShell 5.1 metni varsayılan olarak UTF-8 göndermez; Türkçe karakterler bozulmasın diye bayt olarak gönderilir.
$bytes = [System.Text.Encoding]::UTF8.GetBytes($body)
$headers = @{ "X-Api-Key" = $ApiKey; "Idempotency-Key" = $IdempotencyKey }

try {
    $result = Invoke-RestMethod -Method Post -Uri ($BaseUrl.TrimEnd('/') + "/api/v1/orders") `
        -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bytes
}
catch {
    $response = $_.Exception.Response
    if ($null -ne $response) {
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream(), [System.Text.Encoding]::UTF8)
        Write-Host ("HTTP " + [int]$response.StatusCode + ": " + $reader.ReadToEnd()) -ForegroundColor Red
        exit 1
    }
    throw
}

Write-Host ""
Write-Host ("Sipariş:        " + $result.orderNo + $(if ($result.duplicate) { "  (aynı Idempotency-Key: mevcut sipariş döndü)" } else { "" }))
Write-Host ("Müşteri:        " + $c.name + " · " + $c.address)
Write-Host ("Durum:          " + $result.status)
Write-Host ("Söz verilen:    " + $result.promisedAt)
Write-Host ("Idempotency-Key " + $IdempotencyKey)
Write-Host ("Takip linki:    " + $result.trackingUrl) -ForegroundColor Green
Write-Host ""
if ($Open) { Start-Process $result.trackingUrl }
