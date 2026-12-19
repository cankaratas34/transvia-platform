<#
.SYNOPSIS
    Sunumdan önce demo veritabanını temiz ve taze duruma getirir.

.DESCRIPTION
    Sırası:
      1. Ön kontroller (araçlar, dosyalar, açık uygulama, seed şifresinin varlığı).
      2. Hedef veritabanının tarihli yedeği: backups\sunum-oncesi-<veritabanı>-<tarih>.bak
      3. Taban yedekten geri dönüş (varsayılan backups\pre-seed.bak: ilk demo seed'inden önceki durum).
         seed'ler yalnızca ekler; vitrin siparişleri tabanda zaten varsa saatleri tazelenmez. Bu yüzden taban seed'siz olmalı.
      4. scripts_v7..v10 sırayla. Hepsi tekrar çalıştırılabilir; tabanda uygulanmış olan değişiklik atlanır.
      5. seed-demo, seed-yemek, provision-sicak-sepet.
      6. vitrin-tazele: yemek vitrininin (YM-70001..70006) saatleri "şimdi"ye göre kurulur,
         açık siparişlerin söz saati en az TamponDakika sonrası olur.
      7. Doğrulama: vitrin durumları, söz saatleri, KO vitrini, korunan kayıtların varlığı.

    Veritabanının üstüne yazdığı için -Evet olmadan hiçbir şey değiştirmez.
    Şifre ya da API anahtarı ekrana yazılmaz.

.EXAMPLE
    .\docs\tur3\sunum-hazirlik.ps1 -Evet
    .\docs\tur3\sunum-hazirlik.ps1 -YalnizcaVitrin -Evet
    .\docs\tur3\sunum-hazirlik.ps1 -Veritabani KuryeOpsDb_deneme -Evet
#>
[CmdletBinding()]
param(
    [switch]$Evet,
    [string]$Veritabani = 'KuryeOpsDb',
    [string]$Sunucu = '(localdb)\MSSQLLocalDB',
    [string]$Taban = '',
    [int]$TamponDakika = 45,
    [switch]$YalnizcaVitrin,
    [switch]$SiteyiAtla
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$Kok = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Web = Join-Path $Kok 'KuryeOps.Web'
if ($Taban -eq '') { $Taban = Join-Path $Kok 'backups\pre-seed.bak' }
$Betikler = @('scripts_v7_toplu.sql', 'scripts_v8_alici_telefon.sql', 'scripts_v9_tur3.sql', 'scripts_v10_yemek.sql') | ForEach-Object { Join-Path $Kok $_ }
$DemoSeed = Join-Path $Kok 'docs\seed\demo-seed.json'
$YemekSeed = Join-Path $Kok 'docs\seed\yemek-seed.json'
$Beklenen = [ordered]@{
    'YM-70001' = 'Received'; 'YM-70002' = 'Preparing'; 'YM-70003' = 'CourierAssigned'
    'YM-70004' = 'OnTheWay'; 'YM-70005' = 'Delivered'; 'YM-70006' = 'Delivered'
}

function Write-Adim([string]$Metin) { Write-Host ''; Write-Host "== $Metin" -ForegroundColor Cyan }
function Write-Iyi([string]$Metin) { Write-Host "   tamam: $Metin" -ForegroundColor Green }
function Stop-Hata([string]$Metin) { Write-Host ''; Write-Host "HATA: $Metin" -ForegroundColor Red; exit 1 }

function Invoke-Sql([string]$Db, [string]$Sorgu) {
    $cikti = & sqlcmd -S $Sunucu -d $Db -I -b -f 65001 -h -1 -W -s '|' -Q ("SET NOCOUNT ON; " + $Sorgu)
    if ($LASTEXITCODE -ne 0) { throw "SQL çalışmadı ($Db): $($cikti -join ' ')" }
    # Tek satırlık sonuç da dizi kalsın (PowerShell tek öğeyi açar).
    return ,@($cikti | Where-Object { $_ -and $_.Trim() -ne '' })
}

function Invoke-Komut([string]$Komut, [string[]]$Ek = @()) {
    & dotnet run --project $Web --launch-profile http --no-build -- $Komut @Ek
    if ($LASTEXITCODE -ne 0) { throw "'$Komut' başarısız oldu (çıkış kodu $LASTEXITCODE)." }
}

function Test-DbVar([string]$Db) {
    $r = Invoke-Sql 'master' "SELECT CASE WHEN DB_ID(N'$Db') IS NULL THEN 0 ELSE 1 END"
    return ($r[0].Trim() -eq '1')
}

# Korunan kayıtlar: içerikleri okunmaz, yalnızca var olup olmadıkları sayılır.
function Get-Korunan([string]$Db) {
    $r = Invoke-Sql $Db "SELECT (SELECT COUNT(*) FROM dbo.ApiKeys WHERE Name = N'deneme1'), (SELECT COUNT(*) FROM dbo.Orders WHERE OrderNo IN (N'KO-30419', N'KO-30757'))"
    return $r[0].Trim()
}

# ---------------------------------------------------------------- 0. ön kontroller
Write-Adim "Ön kontroller ($Veritabani, $Sunucu)"
if ($Veritabani -notmatch '^[A-Za-z0-9_]+$') { Stop-Hata "Veritabanı adı yalnızca harf, rakam ve alt çizgi içerebilir: $Veritabani" }
foreach ($arac in @('sqlcmd', 'dotnet')) {
    if (-not (Get-Command $arac -ErrorAction SilentlyContinue)) { Stop-Hata "$arac bulunamadı. Kurulu olduğundan ve PATH'te olduğundan emin olun." }
}
$gerekli = @($YemekSeed)
if (-not $YalnizcaVitrin) { $gerekli += @($Taban, $DemoSeed) + $Betikler }
foreach ($dosya in $gerekli) { if (-not (Test-Path $dosya)) { Stop-Hata "Dosya yok: $dosya" } }

$acik = Get-Process -Name 'KuryeOps.Web', 'KuryeOps.SicakSepet' -ErrorAction SilentlyContinue
if ($acik) { Stop-Hata "Transvia ya da Sıcak Sepet açık ($(($acik | Select-Object -ExpandProperty ProcessName -Unique) -join ', ')). Pencerelerini kapatıp tekrar çalıştırın." }

# Seed şifresi: Transvia user-secrets'ta Seed:DemoPassword ya da depo kökünde seed-passwords.local.txt. Değer okunmaz.
$secretsId = ([xml](Get-Content (Join-Path $Web 'KuryeOps.Web.csproj') -Raw)).Project.PropertyGroup.UserSecretsId | Where-Object { $_ } | Select-Object -First 1
$secretsDosya = Join-Path $env:APPDATA "Microsoft\UserSecrets\$secretsId\secrets.json"
$sifreVar = (Test-Path (Join-Path $Kok 'seed-passwords.local.txt')) -or ((Test-Path $secretsDosya) -and ((Get-Content $secretsDosya -Raw) -match '"Seed:DemoPassword"'))
if (-not $sifreVar -and -not $YalnizcaVitrin) { Stop-Hata "Demo şifresi tanımlı değil. Transvia'da: dotnet user-secrets set `"Seed:DemoPassword`" `"...`" --project KuryeOps.Web" }
Write-Iyi 'araçlar, dosyalar ve şifre kaynağı yerinde; uygulamalar kapalı'

$dbVar = Test-DbVar $Veritabani
if ($YalnizcaVitrin -and -not $dbVar) { Stop-Hata "$Veritabani yok. Önce -YalnizcaVitrin olmadan çalıştırın." }

if (-not $Evet) {
    Write-Host ''
    if ($YalnizcaVitrin) {
        Write-Host "Yapılacak: $Veritabani içindeki yemek vitrininin saatleri şimdiye göre kurulacak (tampon $TamponDakika dk)."
    } else {
        Write-Host "Yapılacak:"
        if ($dbVar) { Write-Host "  1. $Veritabani yedeklenecek: backups\sunum-oncesi-$Veritabani-<tarih>.bak" }
        else { Write-Host "  1. $Veritabani henüz yok; yedek alınmayacak." }
        Write-Host "  2. $Veritabani SİLİNİP şu yedekten geri yüklenecek: $Taban"
        Write-Host "  3. scripts_v7_toplu, v8_alici_telefon, v9_tur3, v10_yemek (sırayla)"
        Write-Host "  4. seed-demo, seed-yemek$(if (-not $SiteyiAtla) { ', provision-sicak-sepet' })"
        Write-Host "  5. vitrin-tazele (tampon $TamponDakika dk) ve doğrulama"
    }
    Write-Host ''
    Write-Host 'Veritabanının üstüne yazar. Çalıştırmak için -Evet ekleyin.' -ForegroundColor Yellow
    exit 2
}

$eskiBaglanti = $env:ConnectionStrings__KuryeOpsDb
$env:ConnectionStrings__KuryeOpsDb = "Server=$Sunucu;Database=$Veritabani;Trusted_Connection=True;TrustServerCertificate=True"
$yedek = $null
$basla = Get-Date
try {
    Write-Adim 'Transvia derleniyor'
    & dotnet build $Web -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız oldu.' }
    Write-Iyi 'derlendi'

    $korunanOnce = $null
    if (-not $YalnizcaVitrin) {
        # ------------------------------------------------------------ 1. tarihli yedek
        if ($dbVar) {
            Write-Adim 'Mevcut durumun yedeği'
            $korunanOnce = Get-Korunan $Veritabani
            New-Item -ItemType Directory -Force (Join-Path $Kok 'backups') | Out-Null
            $yedek = Join-Path $Kok ("backups\sunum-oncesi-$Veritabani-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.bak')
            Invoke-Sql 'master' "BACKUP DATABASE [$Veritabani] TO DISK = N'$yedek' WITH COPY_ONLY, INIT" | Out-Null
            Write-Iyi $yedek
        } else {
            Write-Adim "Yedek atlandı: $Veritabani henüz yok"
        }

        # ------------------------------------------------------------ 2. taban yedekten dönüş
        Write-Adim "Geri yükleme: $(Split-Path $Taban -Leaf) -> $Veritabani"
        $tabanTam = (Resolve-Path $Taban).Path
        $liste = Invoke-Sql 'master' "RESTORE FILELISTONLY FROM DISK = N'$tabanTam'"
        if ($dbVar) {
            $hedefler = Invoke-Sql 'master' "SELECT type_desc COLLATE DATABASE_DEFAULT + '|' + physical_name COLLATE DATABASE_DEFAULT FROM sys.master_files WHERE database_id = DB_ID(N'$Veritabani') ORDER BY file_id"
        } else {
            $klasor = (Invoke-Sql 'master' "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))")[0].Trim()
            $hedefler = @("ROWS|$(Join-Path $klasor "$Veritabani.mdf")", "LOG|$(Join-Path $klasor "${Veritabani}_log.ldf")")
        }
        $veri = @($hedefler | Where-Object { $_ -like 'ROWS|*' } | ForEach-Object { $_.Split('|')[1] })
        $gunluk = @($hedefler | Where-Object { $_ -like 'LOG|*' } | ForEach-Object { $_.Split('|')[1] })
        $tasima = @(); $d = 0; $l = 0
        foreach ($satir in $liste) {
            $p = $satir.Split('|'); $mantiksal = $p[0]; $tur = $p[2]
            if ($tur -eq 'L') {
                $yol = if ($l -lt $gunluk.Count) { $gunluk[$l] } else { $gunluk[0] -replace '\.ldf$', "_$l.ldf" }; $l++
            } else {
                $yol = if ($d -lt $veri.Count) { $veri[$d] } else { $veri[0] -replace '\.mdf$', "_$d.ndf" }; $d++
            }
            $tasima += "MOVE N'$mantiksal' TO N'$yol'"
        }
        $tek = if ($dbVar) { "ALTER DATABASE [$Veritabani] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " } else { '' }
        try {
            Invoke-Sql 'master' ($tek + "RESTORE DATABASE [$Veritabani] FROM DISK = N'$tabanTam' WITH REPLACE, RECOVERY, " + ($tasima -join ', ')) | Out-Null
        } finally {
            if (Test-DbVar $Veritabani) { Invoke-Sql 'master' "ALTER DATABASE [$Veritabani] SET MULTI_USER" | Out-Null }
        }
        Write-Iyi 'geri yüklendi'

        # ------------------------------------------------------------ 3. şema
        Write-Adim 'Şema betikleri'
        foreach ($betik in $Betikler) {
            $cikti = & sqlcmd -S $Sunucu -d $Veritabani -I -b -f 65001 -i $betik
            if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $betik -Leaf) çalışmadı: $($cikti -join ' ')" }
            Write-Iyi (Split-Path $betik -Leaf)
        }

        # ------------------------------------------------------------ 4. seed ve site bağlantısı
        Write-Adim 'seed-demo'
        Invoke-Komut 'seed-demo'
        Write-Adim 'seed-yemek'
        Invoke-Komut 'seed-yemek'
        if (-not $SiteyiAtla) {
            Write-Adim 'provision-sicak-sepet'
            Invoke-Komut 'provision-sicak-sepet'
        }
    }

    # ---------------------------------------------------------------- 5. vitrin
    Write-Adim "vitrin-tazele (tampon $TamponDakika dk)"
    Invoke-Komut 'vitrin-tazele' @('--tampon', "$TamponDakika")

    # ---------------------------------------------------------------- 6. doğrulama
    Write-Adim 'Doğrulama'
    $simdi = "CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'Turkey Standard Time' AS datetime2(0))"
    $vitrin = Invoke-Sql $Veritabani "SELECT TrackingNo + '|' + Status + '|' + ISNULL(CAST(DATEDIFF(minute, $simdi, PromisedAt) AS varchar(10)), '') FROM dbo.FoodOrders WHERE TrackingNo IN ('$(($Beklenen.Keys) -join "','")') ORDER BY TrackingNo"
    $sorunlar = @()
    $bulunan = @{}
    foreach ($satir in $vitrin) {
        $p = $satir.Split('|'); $bulunan[$p[0]] = $true
        if ($YalnizcaVitrin) {
            if ($p[1] -eq 'Cancelled' -or ($p[0] -eq 'YM-70004' -and $p[1] -ne 'OnTheWay')) { $sorunlar += "$($p[0]) durumu $($p[1]); vitrin bozulmuş, betiği -YalnizcaVitrin olmadan çalıştırın." }
        } elseif ($Beklenen[$p[0]] -ne $p[1]) {
            $sorunlar += "$($p[0]) durumu $($p[1]), beklenen $($Beklenen[$p[0]])."
        }
        if ($p[1] -ne 'Delivered' -and $p[1] -ne 'Cancelled' -and [int]$p[2] -lt ($TamponDakika - 2)) { $sorunlar += "$($p[0]) sözüne $($p[2]) dk var; en az $TamponDakika olmalıydı." }
    }
    foreach ($no in $Beklenen.Keys) { if (-not $bulunan.ContainsKey($no)) { $sorunlar += "$no bulunamadı." } }

    if (-not $YalnizcaVitrin) {
        $koNo = @((Get-Content $DemoSeed -Raw -Encoding UTF8 | ConvertFrom-Json).showcaseOrders | ForEach-Object { $_.number } | Where-Object { $_ })
        if ($koNo.Count -gt 0) {
            # Taze = son 3 saatte oluşturulmuş ve henüz teslim edilmemiş (seed'de hiçbiri teslim edilmiş değil).
            $ko = (Invoke-Sql $Veritabani ("SELECT CAST(COUNT(*) AS varchar(10)) + '|' + CAST(SUM(CASE WHEN o.CreatedAt >= DATEADD(hour, -3, $simdi) AND s.Code <> 'Delivered' THEN 1 ELSE 0 END) AS varchar(10)) + '|' + ISNULL(CAST(MIN(DATEDIFF(minute, $simdi, o.PromisedAt)) AS varchar(10)), '') " +
                "FROM dbo.Orders o JOIN dbo.OrderStatuses s ON s.OrderStatusId = o.OrderStatusId WHERE o.OrderNo IN (N'$($koNo -join "',N'")')"))[0].Split('|')
            if ([int]$ko[0] -ne $koNo.Count) { $sorunlar += "Kurye vitrini eksik: $($ko[0])/$($koNo.Count) sipariş." }
            elseif ([int]$ko[1] -ne $koNo.Count) { $sorunlar += "Kurye vitrininin $($koNo.Count - [int]$ko[1]) siparişi eski ya da teslim edilmiş. Taban yedek seed'li olabilir; -Taban ile seed'siz bir yedek verin." }
            else { Write-Iyi "kurye vitrini: $($ko[0]) sipariş taze, en erken sözüne $($ko[2]) dk var" }
        }
        $korunanSonra = Get-Korunan $Veritabani
        if ($korunanOnce -ne $null -and $korunanOnce -ne $korunanSonra) {
            $sorunlar += "Korunan kayıtların sayısı değişti (önce $korunanOnce, sonra $korunanSonra; biçim: deneme1|KO-30419+KO-30757)."
        } else {
            Write-Iyi "korunan kayıtlar yerinde (deneme1 ve iki sipariş: $korunanSonra)"
        }
    }

    if ($sorunlar.Count -gt 0) {
        foreach ($s in $sorunlar) { Write-Host "   sorun: $s" -ForegroundColor Red }
        if ($yedek) {
            Write-Host ''
            Write-Host 'Önceki duruma dönmek için:' -ForegroundColor Yellow
            Write-Host "   sqlcmd -S `"$Sunucu`" -Q `"ALTER DATABASE [$Veritabani] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [$Veritabani] FROM DISK = N'$yedek' WITH REPLACE; ALTER DATABASE [$Veritabani] SET MULTI_USER`""
        }
        Stop-Hata 'Doğrulama geçmedi.'
    }
    $acikDk = @($vitrin | ForEach-Object { $p = $_.Split('|'); if ($p[1] -ne 'Delivered' -and $p[1] -ne 'Cancelled') { [int]$p[2] } })
    $sonSaat = (Get-Date).AddMinutes(($acikDk | Measure-Object -Minimum).Minimum).ToString('HH:mm')
    Write-Iyi "vitrin: $($vitrin.Count) sipariş, durumlar doğru"
    Write-Iyi "açık vitrin siparişlerinin gecikmesiz görünme sınırı: $sonSaat"

    Write-Host ''
    Write-Host "Hazır ($([int]((Get-Date) - $basla).TotalSeconds) sn)." -ForegroundColor Green
    if ($yedek) { Write-Host "Önceki durumun yedeği: $yedek" }
    if ($Veritabani -eq 'KuryeOpsDb') {
        Write-Host 'Şimdi iki pencerede başlatın:'
        Write-Host '   dotnet run --project KuryeOps.Web --launch-profile http          (http://localhost:5005)'
        Write-Host '   dotnet run --project KuryeOps.SicakSepet --launch-profile http   (http://localhost:5200)'
    }
}
catch {
    Write-Host "   sorun: $($_.Exception.Message)" -ForegroundColor Red
    if ($yedek) {
        Write-Host ''
        Write-Host 'Önceki duruma dönmek için:' -ForegroundColor Yellow
        Write-Host "   sqlcmd -S `"$Sunucu`" -Q `"ALTER DATABASE [$Veritabani] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [$Veritabani] FROM DISK = N'$yedek' WITH REPLACE; ALTER DATABASE [$Veritabani] SET MULTI_USER`""
    }
    Stop-Hata 'Hazırlık yarıda kaldı.'
}
finally {
    $env:ConnectionStrings__KuryeOpsDb = $eskiBaglanti
}
