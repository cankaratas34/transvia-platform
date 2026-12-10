<#
.SYNOPSIS
    Deniz / hava / demiryolu demo sevkiyatı açar, ilk kilometre taşlarını firma adına işaretler ve müşteri takip linkini yazdırır.

.DESCRIPTION
    Mağaza API'sinin aynısını kullanır: POST /api/v1/shipments, ardından POST /api/v1/shipments/{ref}/milestones.
    API anahtarı repoya yazılmaz: -ApiKey parametresi ya da KURYEOPS_API_KEY ortam değişkeni. Anahtarın paketi modu
    kapsamalıdır (Growth: deniz + hava, Scale: üçü). Otomatik taşlar (liman / havalimanı / sınır çiti) simülasyonla kendiliğinden gelir.

.EXAMPLE
    .\scripts\demo-shipment.ps1 -Mode sea -ApiKey ko_scale_xxxxxxxx -Open

.EXAMPLE
    $env:KURYEOPS_API_KEY = "ko_scale_..."; .\scripts\demo-shipment.ps1 -Mode rail -Steps 3 -DelaySeconds 4
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet("sea", "air", "rail")][string]$Mode,
    [string]$ApiKey = $env:KURYEOPS_API_KEY,
    [string]$BaseUrl = "http://localhost:5005",
    # Firma adına sırayla işaretlenecek elle taş sayısı (0 = yalnızca aç).
    [ValidateRange(0, 6)][int]$Steps = 0,
    [ValidateRange(0, 60)][int]$DelaySeconds = 3,
    [switch]$Open
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($ApiKey)) {
    throw "API anahtarı gerekli: -ApiKey ko_scale_... ya da KURYEOPS_API_KEY. Anahtar panelde Yönetim > Platform > Entegrasyon (ya da Firmalar) sayfasında üretilir."
}
$base = $BaseUrl.TrimEnd('/')
$stamp = Get-Date -Format "HHmmss"

$requests = @{
    sea  = @{
        mode = "sea"; origin = "TRAMB"; destination = "NLRTM"; via = @("GRPIR", "ESVLC")
        shipper = "Moda Kitabevi A.Ş."; consignee = "Rotterdam Boekhandel B.V."; cargo = "Kitap ve kırtasiye, paletli"
        pieces = 22; weightKg = 14200; freeDays = 7; transportRef = "IMO9811000"
        equipment = @{ kind = "Container40HC"; number = "TCNU " + (Get-Random -Minimum 1000000 -Maximum 9999999) }
        documentNumber = "KO-" + (Get-Random -Minimum 1000 -Maximum 9999) + "-" + $stamp.Substring(2)
        externalRef = "DEMO-SEA-$stamp"
    }
    air  = @{
        mode = "air"; origin = "IST"; destination = "FRA"
        shipper = "Moda Kitabevi A.Ş."; consignee = "Frankfurt Buchmesse Lager GmbH"; cargo = "Fuar kitapları"
        pieces = 12; weightKg = 184; freeDays = 0; transportRef = "TK6652"
        equipment = @{ kind = "ULD"; number = "AKE " + (Get-Random -Minimum 10000 -Maximum 99999) + " AK" }
        plannedDeparture = (Get-Date).ToUniversalTime().AddHours(2).ToString("o")
        externalRef = "DEMO-AIR-$stamp"
    }
    rail = @{
        mode = "rail"; origin = "TRMRS"; destination = "AZBAK"; via = @("GEAHK")
        shipper = "Moda Kitabevi A.Ş."; consignee = "Bakü Kitap Dağıtım"; cargo = "Kitap, kağıt ve kırtasiye"
        pieces = 2; weightKg = 48000; freeDays = 2; transportRef = "BT-5521"
        wagons = @("33 80 4572 " + (Get-Random -Minimum 100 -Maximum 999) + "-1", "33 80 4572 " + (Get-Random -Minimum 100 -Maximum 999) + "-2")
        externalRef = "DEMO-RAIL-$stamp"
    }
}
# Firmanın elle işaretlediği taşlar (sırayla); otomatik olanlar (PC1, ARR, BRD...) konumdan gelir.
$manual = @{
    sea  = @("BKG", "EMP", "GTI", "LOD", "DEP", "DIS")
    air  = @("FWB", "RCS", "MAN", "DEP", "RCF", "NFD")
    rail = @("CNT", "WGN", "DEP", "RCN", "CUS", "DLV")
}

function Send-Json([string]$Path, $Body) {
    # Windows PowerShell 5.1 gövdeyi UTF-8 göndermez; Türkçe karakterler için bayt olarak gönderilir.
    $bytes = [System.Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 6))
    $headers = @{ "X-Api-Key" = $ApiKey; "Idempotency-Key" = [guid]::NewGuid().ToString() }
    try {
        return Invoke-RestMethod -Method Post -Uri "$base$Path" -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bytes
    }
    catch {
        $resp = $_.Exception.Response
        if ($resp) { throw "HTTP $([int]$resp.StatusCode) $Path $($_.ErrorDetails.Message)" }
        throw
    }
}

$s = Send-Json "/api/v1/shipments" $requests[$Mode]
Write-Host ""
Write-Host "Sevkiyat açıldı: $($s.reference) ($($s.statusLabel))" -ForegroundColor Green
Write-Host "  Güzergâh : $(($s.stops | ForEach-Object { $_.name }) -join ' -> ')"
Write-Host "  Takip    : $($s.trackingUrl)"

for ($i = 0; $i -lt $Steps; $i++) {
    $code = $manual[$Mode][$i]
    if ($i -gt 0 -and $DelaySeconds -gt 0) { Start-Sleep -Seconds $DelaySeconds }
    try {
        $r = Send-Json "/api/v1/shipments/$([uri]::EscapeDataString($s.reference))/milestones" @{ code = $code; note = "demo" }
        $name = ($r.milestones | Where-Object { $_.code -eq $code } | Select-Object -First 1).name
        Write-Host ("  [x] {0,-4} {1}" -f $code, $name)
    }
    catch {
        # 409: zaten işaretli ya da sıra atlandı (ör. otomatik taş henüz gelmedi). Betik burada durur.
        Write-Warning "$code işaretlenemedi: $($_.Exception.Message)"
        break
    }
}

if ($Open) { Start-Process $s.trackingUrl }
