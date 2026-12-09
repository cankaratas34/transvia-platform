<#
.SYNOPSIS
    Moda Kitabevi demo mağazasını KuryeOps'a tek komutla bağlar.
.DESCRIPTION
    KuryeOps.Web'in Development komutunu çalıştırır: mağaza için yeni API anahtarı ve
    http://localhost:5100/webhooks/kuryeops webhook adresi üretir, ham anahtarı ve imza sırrını yalnızca
    KuryeOps.DemoStore'un user-secrets'ına yazar (ekrana basmaz). Tekrar çalıştırılırsa öncekini iptal eder.
    KuryeOps'un açık olması gerekmez (aynı veritabanını kullanır).
#>
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    dotnet run --project KuryeOps.Web --launch-profile http -- provision-demo-store
    if ($LASTEXITCODE -ne 0) { throw "Kurulum başarısız (çıkış kodu $LASTEXITCODE)." }
}
finally { Pop-Location }
