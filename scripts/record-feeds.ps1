<#
.SYNOPSIS
  Canlı konum akışından kayıt alır (data/replay/<mod>.json). Sunumda internet ya da anahtar yoksa Feeds:<Mod>=Replay ile oynatılır.
.EXAMPLE
  ./scripts/record-feeds.ps1 -Mode air -Minutes 10
  ./scripts/record-feeds.ps1 -Mode sea          # AISStream anahtarı user-secrets'ta olmalı (docs/KANAL_KURULUMU.md)
#>
param(
    [Parameter(Mandatory)][ValidateSet('sea', 'air', 'rail')][string]$Mode,
    [ValidateRange(1, 60)][int]$Minutes = 10
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project (Join-Path $root 'KuryeOps.Web') --launch-profile http -- record-feeds $Mode $Minutes
if ($LASTEXITCODE -ne 0) { throw "Kayıt alınamadı (çıkış kodu $LASTEXITCODE)." }
$file = Join-Path $root "KuryeOps.Web/data/replay/$Mode.json"
Write-Host "Hazır: $file"
Write-Host "Oynatmak için: dotnet user-secrets set `"Feeds:$((Get-Culture).TextInfo.ToTitleCase($Mode))`" `"Replay`" --project KuryeOps.Web"
