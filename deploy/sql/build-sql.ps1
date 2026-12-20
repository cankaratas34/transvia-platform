<#
  Şema betiklerini tek dosyada birleştirir: deploy/sql/all.sql (repoda tutulmaz, .gitignore'da).
  Sıra docker/db-init.sh içindeki döngüyle aynıdır (DockerInitTests bu sırayı sınar).
  scripts.sql'deki "Create Database / Use" bolumu çıkarılır: Azure SQL'de veritabanı portaldan kurulur ve
  bağlantı zaten o veritabanına yapılır. Birleşik dosya BOŞ bir veritabanı içindir, tekrar çalıştırılamaz
  (scripts.sql tekrar çalıştırılabilir değil). Identity tabloları (auth şeması) bu dosyada yok:
  Transvia ilk açılışta migration ile kurar.
#>
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$dbInit = Get-Content (Join-Path $root 'docker\db-init.sh') -Raw -Encoding UTF8
$loop = ($dbInit -split "`n" | Where-Object { $_.TrimStart().StartsWith('for f in ') } | Select-Object -First 1).Trim()
$files = @('scripts.sql') + (($loop -replace '^for f in ', '' -split ';')[0] -split '\s+' | Where-Object { $_ })

$utf8 = New-Object System.Text.UTF8Encoding($false)
$sb = New-Object System.Text.StringBuilder
foreach ($f in $files) {
    $path = Join-Path $root $f
    if (-not (Test-Path $path)) { throw "$f bulunamadi" }
    $text = [System.IO.File]::ReadAllText($path, $utf8)
    if ($f -eq 'scripts.sql') {
        $pattern = '(?ims)^\s*If\s+DB_ID\(.KuryeOpsDb.\)\s+Is\s+Null\s*Create\s+Database\s+KuryeOpsDb;\s*Go\s*Use\s+KuryeOpsDb;\s*Go\s*'
        if ($text -notmatch $pattern) { throw 'scripts.sql icinde Create Database / Use bolumu bulunamadi' }
        $text = [regex]::Replace($text, $pattern, '')
    }
    [void]$sb.AppendLine("-- ===== $f =====")
    [void]$sb.AppendLine($text)
    [void]$sb.AppendLine('GO')
}
$out = Join-Path $PSScriptRoot 'all.sql'
[System.IO.File]::WriteAllText($out, $sb.ToString(), $utf8)
Write-Host "Yazildi: $out ($($files.Count) dosya, $([math]::Round((Get-Item $out).Length/1KB)) KB)"
Write-Host ($files -join ', ')
