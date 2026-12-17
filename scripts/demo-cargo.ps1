<#
.SYNOPSIS
    Kargo modülü demo verisi: kargocu ↔ bölge bağları ve 12 örnek kargo (KG-900001 ... KG-900012).

.DESCRIPTION
    Önce veritabanını yedekler (backups/pre-demo-cargo.bak), sonra scripts/demo-cargo.sql'i çalıştırır.
    Ağ (2 şube, 1 aktarma merkezi, 1 depo, 3 bölge) scripts_v6_portal_cargo.sql ile gelir. Kargocu hesapları
    (kargocu1@ / kargocu2@kuryeops.local) SeedDemo:Password tanımlıyken uygulama ilk açıldığında oluşur.
    Tekrar çalıştırılabilir; mevcut siparişlere ve API anahtarlarına dokunmaz.

.EXAMPLE
    .\scripts\demo-cargo.ps1
#>
[CmdletBinding()]
param(
    [string]$Server = "(localdb)\MSSQLLocalDB",
    [string]$Database = "KuryeOpsDb",
    [switch]$NoBackup
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $NoBackup) {
    $backupDir = Join-Path $root "backups"
    New-Item -ItemType Directory -Force $backupDir | Out-Null
    $bak = Join-Path $backupDir "pre-demo-cargo.bak"
    & sqlcmd -S $Server -b -Q "BACKUP DATABASE [$Database] TO DISK='$bak' WITH INIT, COPY_ONLY"
    if ($LASTEXITCODE -ne 0) { throw "Yedek alınamadı." }
    Write-Host "Yedek: $bak"
}
& sqlcmd -S $Server -d $Database -I -f 65001 -b -i (Join-Path $PSScriptRoot "demo-cargo.sql")
if ($LASTEXITCODE -ne 0) { throw "demo-cargo.sql başarısız." }
Write-Host "Kargo demosu hazır: /Kargo (sube@kuryeops.local) ve /Kargo/Kargocu (kargocu1@ / kargocu2@kuryeops.local)."
