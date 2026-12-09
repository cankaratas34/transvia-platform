<#
.SYNOPSIS
    KuryeOps (5005) ve Moda Kitabevi taslak mağazasını (5100) ayrı pencerelerde başlatır.
.NOTES
    Mağazanın API anahtarı ve webhook sırrı user-secrets'ta durur (repoda yok):
      dotnet user-secrets --project KuryeOps.DemoStore set "KuryeOps:ApiKey" "ko_growth_..."
      dotnet user-secrets --project KuryeOps.DemoStore set "KuryeOps:WebhookSecret" "whsec_..."
#>
$root = Split-Path -Parent $PSScriptRoot
Start-Process powershell -ArgumentList '-NoExit', '-Command', "Set-Location '$root'; dotnet run --project KuryeOps.Web --launch-profile http"
Start-Process powershell -ArgumentList '-NoExit', '-Command', "Set-Location '$root'; dotnet run --project KuryeOps.DemoStore --launch-profile http"

Write-Host ""
Write-Host "KuryeOps:      http://localhost:5005   (admin@kuryeops.local)"
Write-Host "Moda Kitabevi: http://localhost:5100"
Write-Host ""
Write-Host "Ilk kurulum (bir kez): .\scripts\setup-demo-store.ps1  (anahtar + webhook uretir, magazanin user-secrets'ina yazar)"
Write-Host "Elle yapmak isterseniz:"
Write-Host " 1. KuryeOps > Yonetim > Platform > Entegrasyon (/ApiKeys): 'Moda Kitabevi' icin API anahtari uretin."
Write-Host " 2. Ayni ekranda webhook adresi ekleyin: http://localhost:5100/webhooks/kuryeops (sir bos birakilirsa uretilir)."
Write-Host " 3. Anahtari ve sirri magazaya verin, sonra magaza penceresini yeniden baslatin:"
Write-Host '      dotnet user-secrets --project KuryeOps.DemoStore set "KuryeOps:ApiKey" "ko_growth_..."'
Write-Host '      dotnet user-secrets --project KuryeOps.DemoStore set "KuryeOps:WebhookSecret" "whsec_..."'
