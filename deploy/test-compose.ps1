<#
  Yerel uctan uca dogrulama: SQL Server + uc uygulama imaji (docker-compose.yml).
  Adimlar: compose'u temizle -> SQL Server -> bos veritabani + all.sql -> imajlari derle -> seed-demo, seed-yemek,
  provision-sicak-sepet, provision-moda-kitabevi (imajin icinden) -> uygulamalari ac -> kontroller -> kapat.
  Parolalar .env.local'dan gelir (yoksa rastgele uretilir, gitignore'da). Hicbir deger ekrana yazilmaz.
  Kullanim:  powershell -ExecutionPolicy Bypass -File deploy/test-compose.ps1 [-Birak]   (-Birak: bitince kapatma)
#>
param([switch]$Birak)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $root
$envFile = Join-Path $root '.env.local'
$secretsEnv = Join-Path $PSScriptRoot 'compose-secrets.local.env'
$secretsTxt = Join-Path $PSScriptRoot 'azure-secrets.local.txt'
$results = New-Object System.Collections.Generic.List[object]
function Check($name, [scriptblock]$body) {
    try { $r = & $body; $ok = [bool]$r; $note = '' } catch { $ok = $false; $note = $_.Exception.Message }
    $results.Add([pscustomobject]@{ Ad = $name; Gecti = $ok; Not = $note })
    Write-Host ("{0,-6} {1} {2}" -f ($(if ($ok) { 'GECTI' } else { 'KALDI' })), $name, $note)
}
function New-Pass { $c = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'; $s = -join (1..16 | ForEach-Object { $c[(Get-Random -Maximum $c.Length)] }); "$s-1aA" }
function Compose { $ErrorActionPreference = 'Continue'; & docker compose --env-file $envFile --env-file $secretsEnv @args 2>&1 | ForEach-Object { "$_" }; if ($LASTEXITCODE -ne 0) { throw "docker compose $($args -join ' ') basarisiz ($LASTEXITCODE)" } }

docker version --format '{{.Server.Version}}' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Docker calismiyor. Docker Desktop acik mi?' }
if (-not (Test-Path $envFile)) {
    @("SA_PASSWORD=$(New-Pass)", "SEED_ADMIN_PASSWORD=$(New-Pass)", "SEED_DEMO_PASSWORD=$(New-Pass)") | Set-Content $envFile -Encoding ascii
    Write-Host '.env.local rastgele degerlerle uretildi (gitignore).'
}
if (-not (Test-Path $secretsEnv)) { '' | Set-Content $secretsEnv -Encoding ascii }
$vars = @{}; Get-Content $envFile | Where-Object { $_ -match '^[A-Z_]+=' } | ForEach-Object { $k, $v = $_ -split '=', 2; $vars[$k] = $v }
$env:APP_VERSION = (git rev-parse --short HEAD)

Write-Host '== SQL paketi'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'sql\build-sql.ps1') | Select-Object -First 1
if (Test-Path $secretsTxt) { Remove-Item $secretsTxt -Force }
'' | Set-Content $secretsEnv -Encoding ascii

Write-Host '== Temiz baslangic ve SQL Server'
Compose down -v --remove-orphans 2>&1 | Out-Null
Compose up -d --wait sqlserver
$sqlcmd = '/opt/mssql-tools18/bin/sqlcmd'
Compose exec -T sqlserver bash -c "$sqlcmd -S localhost -U sa -P `"`$MSSQL_SA_PASSWORD`" -C -b -Q 'CREATE DATABASE KuryeOpsDb'"
Compose exec -T sqlserver bash -c "$sqlcmd -S localhost -U sa -P `"`$MSSQL_SA_PASSWORD`" -C -b -I -f 65001 -d KuryeOpsDb -i /sql/all.sql" | Select-Object -Last 3
Write-Host '== Imajlar'
Compose build
Write-Host '== Tohumlama (imajin icinden, uzak SQL baglantisiyla)'
$run = @('run', '--rm', '--no-deps', '-e', 'Commands__AllowOutsideDevelopment=true', '-v', "$($PSScriptRoot):/out")
Compose @run web seed-demo
Compose @run web seed-yemek
Compose @run web provision-sicak-sepet --dagitim --transvia-url http://web:8080 --cikti /out/azure-secrets.local.txt
Compose @run web provision-moda-kitabevi --webhook-url http://modakitabevi:8080/webhooks/kuryeops --transvia-url http://web:8080 --cikti /out/azure-secrets.local.txt
Compose @run web vitrin-tazele --tampon 45

# -c: tr-TR kulturunde [A-Z] 'I' harfini kacirabiliyor.
# azure-secrets.local.txt -> compose degiskenleri (BOLUM:ANAHTAR=deger -> BOLUM_ANAHTAR=deger)
Get-Content $secretsTxt | Where-Object { $_ -cmatch '^[A-Z]+:' } | ForEach-Object { ($_ -creplace '^([A-Z]+):', '$1_') } | Set-Content $secretsEnv -Encoding ascii
Write-Host '== Uygulamalar'
Compose up -d web sicaksepet modakitabevi
# Imajlarda curl yok, bu yuzden hazir olmayi disaridan bekleriz (Transvia ilk acilista migration ve tohumlama yapar).
$deadline = (Get-Date).AddMinutes(4)
foreach ($port in 5005, 5200, 5100) {
    while ($true) {
        try { if ((Invoke-WebRequest "http://localhost:$port/healthz/ready" -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200) { break } } catch { }
        if ((Get-Date) -gt $deadline) { Write-Host "Port $port 4 dakikada hazir olmadi."; break }
        Start-Sleep -Seconds 3
    }
}

function Get-Page($url, $session) { Invoke-WebRequest -Uri $url -WebSession $session -UseBasicParsing -TimeoutSec 60 }
function Get-Token($html) { ([regex]::Match($html, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"')).Groups[1].Value }
$ver = $env:APP_VERSION
foreach ($p in @(@('Transvia', 5005), @('Sicak Sepet', 5200), @('Moda Kitabevi', 5100))) {
    Check "$($p[0]) /healthz 200 ve surum $ver" { $r = Invoke-WebRequest "http://localhost:$($p[1])/healthz" -UseBasicParsing; $r.StatusCode -eq 200 -and $r.Content -match $ver }
    Check "$($p[0]) /healthz/ready 200" { (Invoke-WebRequest "http://localhost:$($p[1])/healthz/ready" -UseBasicParsing).StatusCode -eq 200 }
}
Check 'Transvia giris sayfasi' { (Invoke-WebRequest 'http://localhost:5005/Account/Login' -UseBasicParsing).Content -match '(?i)password' }

$trackNo = (& docker compose --env-file $envFile --env-file $secretsEnv exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $vars['SA_PASSWORD'] -C -d KuryeOpsDb -h -1 -W -Q "SET NOCOUNT ON; SELECT TOP 1 TrackingNo FROM FoodOrders ORDER BY FoodOrderId" | Select-Object -First 1).Trim()
Check "Takip numarasi herkese acik sayfada cozuluyor ($trackNo)" { (Invoke-WebRequest "http://localhost:5005/t?no=$trackNo" -UseBasicParsing -MaximumRedirection 5).StatusCode -eq 200 }

# Sicak Sepet: Elif ile siparis
$ss = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$elifEmail = 'elif.akin@sicak-sepet.example'
$orderNo = $null
Check 'Sicak Sepet: Elif giris yapiyor' {
    $l = Get-Page 'http://localhost:5200/giris' $ss
    $r = Invoke-WebRequest 'http://localhost:5200/giris' -Method Post -WebSession $ss -UseBasicParsing -Body @{ Email = $elifEmail; Password = $vars['SEED_DEMO_PASSWORD']; __RequestVerificationToken = (Get-Token $l.Content) }
    $r.StatusCode -eq 200 -and $r.Content -match '/restoran/'
}
Check 'Sicak Sepet: yemek siparisi kuruluyor' {
    $landing = Get-Page 'http://localhost:5200/' $ss
    $codes = [regex]::Matches($landing.Content, '/restoran/([A-Za-z0-9_\-]+)') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
    $placed = $null
    foreach ($code in $codes) {
        $menu = Get-Page "http://localhost:5200/restoran/$code" $ss
        $item = [regex]::Match($menu.Content, 'name="item" value="(\d+)"').Groups[1].Value
        if (-not $item) { continue }
        Invoke-WebRequest 'http://localhost:5200/sepet/ekle' -Method Post -WebSession $ss -UseBasicParsing -Body @{ code = $code; item = $item; qty = 20; __RequestVerificationToken = (Get-Token $menu.Content) } | Out-Null
        $cart = Get-Page 'http://localhost:5200/sepet' $ss
        $r = try { Invoke-WebRequest 'http://localhost:5200/sepet/siparis' -Method Post -WebSession $ss -UseBasicParsing -Body @{ __RequestVerificationToken = (Get-Token $cart.Content) } } catch { $null }
        if ($r -and $r.BaseResponse.ResponseUri.AbsolutePath -match '/siparis/(YM-[A-Za-z0-9\-]+)') { $placed = $Matches[1]; break }
    }
    $script:orderNo = $placed
    [bool]$placed
}
Check "Sicak Sepet: siparis Transvia'da gorunuyor ($orderNo)" { $orderNo -and (Invoke-WebRequest "http://localhost:5005/t?no=$orderNo" -UseBasicParsing -MaximumRedirection 5).StatusCode -eq 200 }

# Moda Kitabevi: siparis -> Transvia'da gonderi
$ms = New-Object Microsoft.PowerShell.Commands.WebRequestSession
Check 'Moda Kitabevi ana sayfasi' { (Get-Page 'http://localhost:5100/' $ms).StatusCode -eq 200 }
Check "Moda Kitabevi: siparis Transvia'da gonderi olusturuyor" {
    $shop = Get-Page 'http://localhost:5100/' $ms
    $sku = [regex]::Match($shop.Content, 'name="sku" value="([^"]+)"').Groups[1].Value
    Invoke-WebRequest 'http://localhost:5100/sepete-ekle' -Method Post -WebSession $ms -UseBasicParsing -Body @{ sku = $sku; __RequestVerificationToken = (Get-Token $shop.Content) } | Out-Null
    $co = Get-Page 'http://localhost:5100/odeme' $ms
    $district = [regex]::Match($co.Content, '<option value="([^"]+)"').Groups[1].Value
    $body = @{ 'Input.Name' = 'Test Alici'; 'Input.Phone' = '+90 532 000 00 00'; 'Input.District' = $district; 'Input.Address' = 'Deneme Sokak No 1'; 'Input.ServiceLevel' = 'standard'; __RequestVerificationToken = (Get-Token $co.Content) }
    $r = Invoke-WebRequest 'http://localhost:5100/odeme' -Method Post -WebSession $ms -UseBasicParsing -Body $body -MaximumRedirection 5
    $r.BaseResponse.ResponseUri.AbsolutePath -match '/siparis/([^/]+)/alindi' -and (Get-Page 'http://localhost:5100/siparislerim' $ms).Content -match $Matches[1]
}

Write-Host ''
$fail = @($results | Where-Object { -not $_.Gecti }).Count
Write-Host "Sonuc: $($results.Count - $fail) gecti, $fail kaldi."
if (-not $Birak) { Compose down -v --remove-orphans 2>&1 | Out-Null; Write-Host 'Compose kapatildi.' }
if ($fail -gt 0) { exit 1 }
