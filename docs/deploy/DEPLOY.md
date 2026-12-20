# Transvia: Azure Container Apps'e dağıtım

Bu belge dağıtımı adım adım anlatır. Hiçbir adım bu depodaki betiklerle otomatik yapılmadı: Azure ve GitHub'a kimlik bilgisiyle bağlanan her şeyi Can elle yapar. Sunum yerel demoyla da yapılabilir; bu belge onu bozmaz.

Yer tutucular: `<OWNER>` GitHub kullanıcı ya da kuruluş adı (küçük harf), `<SQL_PASSWORD>` Azure SQL yöneticisinin parolası, `<DOMAIN>` Container Apps ortamının varsayılan alan adı.

## 1. Kim ne yapacak

| Kim | İş |
|---|---|
| Metin | Abonelikte `Microsoft.App` sağlayıcısını kaydetmek (`Microsoft.OperationalInsights` yoksa onu da). Başka işi yok. |
| Can | Bu belgedeki diğer her şey: imajları göndermek, SQL'i kurmak, tohumlamak, üç uygulamayı oluşturmak. |

Sağlayıcı kaydı için Metin: `az provider register --namespace Microsoft.App` ve `az provider register --namespace Microsoft.OperationalInsights`. Durum: `az provider show --namespace Microsoft.App --query registrationState`.

Mevcut kaynaklar (kaynak grubu `rg-can-ai-lab`, etiket ExpiryDate 2026-12-23, yani canlı bağlantı geçici, tüm kaynaklar Germany West Central):
Azure SQL sunucusu `transvia-sql-can.database.windows.net`, veritabanı `transvia` (ücretsiz sunucusuz teklif), Container Apps ortamı `transvia-env`. Ortam yoksa:

```powershell
az containerapp env create --name transvia-env --resource-group rg-can-ai-lab --location germanywestcentral
```

## 2. İmajları GHCR'ye göndermek

Üç imaj: `transvia-web`, `transvia-sicak-sepet`, `transvia-moda-kitabevi`. Etiketler `:<git-kısa-sha>` ve `:latest`. İmajlarda sır yok (bağlantı dizesi, parola ve anahtarlar çalışma anında ortam değişkeniyle gelir).

**Yol A, GitHub Actions.** Depoyu GitHub'a gönderdikten sonra Actions sekmesinde "Docker imajları" iş akışını elle çalıştır (ya da `v1` gibi bir etiket at). Önce testler çalışır, yeşilse üç imaj `ghcr.io/<OWNER>/...` altına gider (`GITHUB_TOKEN`, ek ayar gerekmez).

**Yol B, yerel (Actions çalışmazsa).** Can kendi makinesinde:

```powershell
$sha = git rev-parse --short HEAD
$owner = "<OWNER>"
docker login ghcr.io -u $owner     # parola olarak read:packages + write:packages yetkili kişisel erişim anahtarı
foreach ($p in @(@("transvia-web","KuryeOps.Web"), @("transvia-sicak-sepet","KuryeOps.SicakSepet"), @("transvia-moda-kitabevi","KuryeOps.DemoStore"))) {
  docker build -f "$($p[1])/Dockerfile" --build-arg APP_VERSION=$sha -t "ghcr.io/$owner/$($p[0]):$sha" -t "ghcr.io/$owner/$($p[0]):latest" .
  docker push "ghcr.io/$owner/$($p[0]):$sha"
  docker push "ghcr.io/$owner/$($p[0]):latest"
}
```

**Paketleri herkese açık yapmak (önerilen).** GitHub > profil > Packages > her paket > Package settings > Change visibility > Public. İmajlarda sır olmadığı için sakıncası yok ve Container Apps'e çekme anahtarı vermek gerekmez.

**Özel kalacaksa:** `read:packages` yetkili bir erişim anahtarı üret, uygulamayı şu bayraklarla oluştur: `--registry-server ghcr.io --registry-username <OWNER> --registry-password $env:GHCR_PAT`.

## 3. SQL şemasını Azure SQL'e kurmak

`all.sql` repoda tutulmaz; üret:

```powershell
powershell -ExecutionPolicy Bypass -File deploy/sql/build-sql.ps1
```

Betik `scripts.sql` ve `scripts_v*.sql` dosyalarını `docker/db-init.sh` sırasıyla birleştirir. LocalDB'ye özel tek bölüm `scripts.sql` başındaki `Create Database / Use` idi; Azure SQL'de veritabanı portaldan kurulduğu için o bölüm çıkarılır. Başka uyumsuz ifade bulunmadı (yerelde SQL Server 2022 üzerinde çalıştı; Azure SQL üzerinde bu pakette denenmedi).

1. Kendi IP'ni güvenlik duvarına ekle: portal > `transvia-sql-can` > Networking > Add your client IPv4 address. ("Azure hizmetlerine izin ver" açık.)
2. Parolayı ortam değişkeninden ver, komut satırına yazma:

```powershell
$env:SQLCMDPASSWORD = Read-Host "SQL parolasi"     # ekranda görünür kalmasın istersen -AsSecureString kullan
sqlcmd -S transvia-sql-can.database.windows.net -d transvia -U transvia_admin -I -f 65001 -b -i deploy/sql/all.sql
Remove-Item Env:SQLCMDPASSWORD
```

Dosya **boş** veritabanı içindir, ikinci kez çalıştırılamaz (`scripts.sql` tekrar çalıştırılabilir değil). Identity tabloları (`auth` şeması) bu dosyada yok; Transvia ilk açılışta migration ile kurar. Veritabanı uyuyorsa ilk bağlantı bir dakikaya kadar sürebilir: komut zaman aşımına düşerse yeniden dene.

## 4. Tohumlama (kısa tut: ücretsiz saniye harcar)

Komutlar imajın içinden, Azure SQL'e karşı yerelde çalışır. Önce adresleri belirle (uygulamalar henüz yok, ama alan adı belli):

```powershell
$domain = az containerapp env show -n transvia-env -g rg-can-ai-lab --query properties.defaultDomain -o tsv
$web  = "https://transvia-web.$domain"
$moda = "https://transvia-moda-kitabevi.$domain"
```

Parolaları ortam değişkenine koy (yalnızca bu oturumda), sonra sırayla:

```powershell
$env:SQL_CONN = "Server=tcp:transvia-sql-can.database.windows.net,1433;Database=transvia;User ID=transvia_admin;Password=<SQL_PASSWORD>;Encrypt=True;TrustServerCertificate=False;Connection Timeout=90"
$env:ADMIN_PW = "<yönetici parolası>"     # Identity kurallarına uymalı: 8+ karakter, büyük, küçük, rakam, özel karakter
$env:DEMO_PW  = "<demo kullanıcı parolası>"
$img = "ghcr.io/<OWNER>/transvia-web:latest"
$run = @("run","--rm","-e","ConnectionStrings__KuryeOpsDb=$env:SQL_CONN","-e","SeedAdmin__Password=$env:ADMIN_PW","-e","SeedDemo__Password=$env:DEMO_PW","-e","Seed__DemoPassword=$env:DEMO_PW","-e","Commands__AllowOutsideDevelopment=true","-v","${PWD}/deploy:/out")

docker @run $img seed-demo
docker @run $img seed-yemek
docker @run $img provision-sicak-sepet --dagitim --transvia-url $web --cikti /out/azure-secrets.local.txt
docker @run $img provision-moda-kitabevi --webhook-url "$moda/webhooks/kuryeops" --transvia-url $web --cikti /out/azure-secrets.local.txt
docker @run $img vitrin-tazele --tampon 45
```

- Komutlar `Commands__AllowOutsideDevelopment=true` olmadan çalışmaz (üretimde varsayılan kapalı).
- Her komut önce Identity migration'ını uygular ve yöneticiyi oluşturur; ilk komut biraz uzun sürer.
- Çıktıdaki anahtarlar ve sırlar ekrana yazılmaz; `deploy/azure-secrets.local.txt` dosyasına gider (gitignore'da, repoya girmez). Satır biçimi `BÖLÜM:ANAHTAR=değer`; bölümler `SICAKSEPET` ve `MODA`. Anahtarın adı ortam değişkeni adıyla aynıdır (`Transvia__ApiKey`, `KuryeOps__ApiKey` ...).
- Anahtarlar bu komutlara özeldir: yerel user-secrets anahtarlarını, `deneme1` anahtarını ve `KO-30419`, `KO-30757` siparişlerini etkilemez.
- `vitrin-tazele` yemek vitrininin saatlerini "şimdi"ye göre kurar; sunum sabahı tekrar çalıştır.

## 5. Üç Container App

Sırları (`secretref`) Container Apps'te sır olarak sakla, düz değişkenleri doğrudan ver. `deploy/azure-secrets.local.txt` içindeki değerleri komuta elle yapıştırma, ortam değişkenine oku:

```powershell
function V($key) { ((Get-Content deploy/azure-secrets.local.txt | Where-Object { $_ -like "$key=*" }) -split "=",2)[1] }
```

| Uygulama | İmaj | Port | Giriş | CPU / bellek | Kopya |
|---|---|---|---|---|---|
| `transvia-web` | `ghcr.io/<OWNER>/transvia-web:latest` | 8080 | dış | 0,5 / 1 Gi | en az 0, en çok 1 |
| `transvia-sicak-sepet` | `ghcr.io/<OWNER>/transvia-sicak-sepet:latest` | 8080 | dış | 0,25 / 0,5 Gi | en az 0, en çok 1 |
| `transvia-moda-kitabevi` | `ghcr.io/<OWNER>/transvia-moda-kitabevi:latest` | 8080 | dış | 0,25 / 0,5 Gi | en az 0, en çok 1 |

Her imaj tek rol, tek kopya. Webhook kuyruğu bellekte olduğu için `--max-replicas 1`'den fazlasına çıkarma ve işçiyi ayrı çalıştırma.

| Değişken | Uygulama | Tür | Değer |
|---|---|---|---|
| `ConnectionStrings__KuryeOpsDb` | web | sır (`sql-conn`) | `$env:SQL_CONN` |
| `SeedAdmin__Password` | web | sır (`admin-pw`) | `$env:ADMIN_PW` |
| `SeedDemo__Password` | web | sır (`demo-pw`) | `$env:DEMO_PW` |
| `Seed__DemoPassword` | web | sır (`demo-pw`) | aynı sır |
| `App__PublicBaseUrl` | web | düz | `$web` |
| `Weather__BaseUrl` | web | düz | `https://api.open-meteo.com/v1/forecast` |
| `Demo__EnableSeedButton` | web | düz | `false` |
| `Transvia__BaseUrl` | sıcak sepet | düz | `$web/` |
| `Transvia__ApiKey` | sıcak sepet | sır (`transvia-key`) | `V "SICAKSEPET:Transvia__ApiKey"` |
| `Transvia__PublicBaseUrl` | sıcak sepet | düz | `$web` |
| `Seed__DemoPassword` | sıcak sepet | sır (`demo-pw`) | `V "SICAKSEPET:Seed__DemoPassword"` |
| `KuryeOps__BaseUrl` | moda | düz | `$web/` |
| `KuryeOps__ApiKey` | moda | sır (`kuryeops-key`) | `V "MODA:KuryeOps__ApiKey"` |
| `KuryeOps__WebhookSecret` | moda | sır (`webhook-secret`) | `V "MODA:KuryeOps__WebhookSecret"` |

Yapay zeka asistanı için Azure AI Foundry (isteğe bağlı, hepsi `transvia-web` üzerinde; anahtar sır olarak):

| Değişken | Tür | Değer |
|---|---|---|
| `Ai__Provider` | düz | `AzureOpenAI` (varsayılan `Anthropic`) |
| `Ai__Endpoint` | düz | `https://foundry-can-ai-lab.services.ai.azure.com/openai/v1/chat/completions` (api-version yok) |
| `Ai__Model` | düz | dağıtım adı (ör. `gpt-4.1-mini`); istek gövdesindeki `model` alanına her zaman yazılır |
| `Ai__ApiKey` | sır (`ai-key`) | Foundry anahtarı (`api-key` başlığıyla gider) |

Anahtar ya da adres yoksa asistan kural tabanlı yanıtla çalışır; çağrı başarısız olursa da aynı geri dönüş devreye girer. Yerelde aynı ayarlar user-secrets ile verilir.

Canlı trafik için TomTom (isteğe bağlı, `transvia-web`; ücretsiz kota günde 2500 istek):

| Değişken | Tür | Değer |
|---|---|---|
| `Traffic__Provider` | düz | `TomTom` (varsayılan `Simulated`) |
| `Traffic__TomTom__ApiKey` | sır (`tomtom-key`) | TomTom anahtarı |

Anahtar yoksa, istek hata verirse ya da zaman aşımına uğrarsa saatlik simülasyon çalışır; uygulama bu yüzden hata vermez.

`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, `ASPNETCORE_ENVIRONMENT=Production` ve `ASPNETCORE_HTTP_PORTS=8080` imajda hazır (TLS giriş katmanında sonlanır, çerezler `Secure` olur). Ortamda yapay zeka asistanı ya da canlı konum akışı anahtarı yoksa uygulama kural tabanlı ve simüle yedekle çalışır.

Oluşturma (web için; diğer ikisi aynı kalıpla, tablodaki değişkenlerle):

```powershell
az containerapp create --name transvia-web --resource-group rg-can-ai-lab --environment transvia-env `
  --image ghcr.io/<OWNER>/transvia-web:latest --target-port 8080 --ingress external `
  --cpu 0.5 --memory 1Gi --min-replicas 0 --max-replicas 1 `
  --secrets "sql-conn=$env:SQL_CONN" "admin-pw=$env:ADMIN_PW" "demo-pw=$env:DEMO_PW" `
  --env-vars "ConnectionStrings__KuryeOpsDb=secretref:sql-conn" "SeedAdmin__Password=secretref:admin-pw" `
             "SeedDemo__Password=secretref:demo-pw" "Seed__DemoPassword=secretref:demo-pw" `
             "App__PublicBaseUrl=$web" "Weather__BaseUrl=https://api.open-meteo.com/v1/forecast" "Demo__EnableSeedButton=false"
```

Sıcak Sepet ve Moda için `--cpu 0.25 --memory 0.5Gi` ve ilgili tablo satırları. Not: `az` komut satırına yazılan sırlar kabuk geçmişine girebilir; `Clear-History` ya da portaldan sır ekleme (Container App > Secrets) tercih edilebilir.

## 6. İlk adresleri doğrulamak ve gerekirse güncellemek

Adresleri 4. adımda alan adından önceden hesapladığımız için çoğunlukla güncelleme gerekmez. Doğrula:

```powershell
az containerapp show -n transvia-web -g rg-can-ai-lab --query properties.configuration.ingress.fqdn -o tsv
```

Çıkan adres `$web` ile uyuşmuyorsa:

```powershell
az containerapp update -n transvia-web -g rg-can-ai-lab --set-env-vars "App__PublicBaseUrl=https://<gerçek-adres>"
az containerapp update -n transvia-sicak-sepet -g rg-can-ai-lab --set-env-vars "Transvia__BaseUrl=https://<gerçek-adres>/" "Transvia__PublicBaseUrl=https://<gerçek-adres>"
az containerapp update -n transvia-moda-kitabevi -g rg-can-ai-lab --set-env-vars "KuryeOps__BaseUrl=https://<gerçek-adres>/"
```

Moda'nın webhook adresi Transvia'da kayıtlıdır. Adres değiştiyse yeni adresle `provision-moda-kitabevi --webhook-url https://<moda-adresi>/webhooks/kuryeops` komutunu 4. adımdaki gibi yeniden çalıştır (yeni anahtar ve sır üretir; eskisini iptal eder) ve Moda'nın iki sırrını güncelle. Panelden de yapılabilir: Admin ile giriş > `/ApiKeys` (webhook adresi ve sırrı).

## 7. Sağlık kontrolü ve günlükler

- `https://<uygulama>/healthz`: süreç ayakta mı, veritabanına dokunmaz. Yanıt `{"status":"ok","version":"<git sha>"}`. Dağıtımdan sonra `version`, hangi imajın çalıştığını gösterir.
- `https://<uygulama>/healthz/ready`: Transvia'da veritabanını, Sıcak Sepet ve Moda'da Transvia'yı dener; 503 dönerse bağlantı yok.
- Günlük akışı: `az containerapp logs show -n transvia-web -g rg-can-ai-lab --follow`. Günlüklerde sır yok.

## 8. Maliyet ve ısıtma

Ücretsiz veritabanı ayda 100.000 vCore saniyesi verir, dolunca duraklar. Web uygulaması çalıştıkça arka plan hizmetleri veritabanını uyandırır ve saniye harcar. Bu yüzden:

- Varsayılan en az kopya **0** (kullanılmayan uygulama kapanır, veritabanı da uyur).
- Yalnızca test ve sunum sırasında **1**:
  ```powershell
  az containerapp update -n transvia-web -g rg-can-ai-lab --min-replicas 1      # sunum sabahı
  az containerapp update -n transvia-web -g rg-can-ai-lab --min-replicas 0      # sunumdan sonra
  ```
- Kalan saniye: portal > veritabanı `transvia` > Overview (ücretsiz teklif bandı, "free amount remaining").
- **Isıtma, sunumdan en az 15 dakika önce:** Önce `--min-replicas 1`; sonra `/healthz/ready` adresini 200 dönene kadar aç (uyuyan veritabanı ilk bağlantıda bir dakikaya kadar geç yanıt verebilir); sonra Transvia girişini, Sıcak Sepet ana sayfasını ve Moda Kitabevi ana sayfasını bir kez aç.

Kaynak grubunun etiketi 2026-12-23'te bitiyor: sunumdan sonra kaynaklar silinebilir.

## 9. Geri alma

```powershell
az containerapp revision list -n transvia-web -g rg-can-ai-lab -o table
az containerapp revision activate -n transvia-web -g rg-can-ai-lab --revision <önceki-revizyon-adı>
```

Birden çok revizyon aynı anda etkin kalabilir; tek kopya kuralı bozulmasın diye yeni revizyon sağlıklıysa eskisini kapat: `az containerapp revision deactivate ...`. Alternatif: `az containerapp update --image ghcr.io/<OWNER>/transvia-web:<eski-sha>`.

## 10. Elle kontrol listesi (8 madde)

1. Üç imaj GHCR'de görünüyor ve herkese açık (ya da çekme anahtarı tanımlı).
2. `all.sql` Azure SQL'e hatasız uygulandı; `seed-demo`, `seed-yemek`, iki `provision-*` komutu hatasız bitti.
3. Üç uygulamada `/healthz` 200 ve `version` beklenen git sha.
4. Üç uygulamada `/healthz/ready` 200.
5. Transvia giriş sayfası açılıyor, yönetici girişi çalışıyor (HTTPS'te çerez kalıyor).
6. Bir takip numarası (`/t?no=YM-10001`) giriş yapmadan çözülüyor.
7. Sıcak Sepet'te demo müşteriyle sipariş verilebiliyor; Moda Kitabevi'nde sipariş Transvia'da gönderi oluşturuyor.
8. Moda'nın webhook'u Transvia'dan geliyor: `/ApiKeys` ya da `/Entegrasyonum` gönderim geçmişinde başarılı satır var.

**Sunum sabahı:** `--min-replicas 1` (web, ve isteniyorsa diğer ikisi) > `vitrin-tazele --tampon 45` > ısıtma adımı > yukarıdaki 3, 4, 6 ve 7. maddeleri tekrar > sunumdan sonra `--min-replicas 0`. Yerel demo yedeği hazır dursun (`docs/tur3/SUNUM-HAZIRLIK.md`).

## 11. Bilinen sınırlar

Ayrıntı `docs/GECE_RAPORU_10.md` "Bilinen sınırlamalar" bölümünde: Production'da canlı kurye simülasyonu ve örnek veri yenileme kapalı, veri koruma anahtarları kapsayıcıda kalıcı değil, webhook kuyruğu bellekte, soğuk açılış.
