# KuryeOps gece 2: kalite turu, güvenlik, API belgeleri, canlı güncelleme ve demo simülatörü

> **Claude Code için:** Kullanıcı (Can) uyurken **gözetimsiz** çalışacaksın. Soru sorma, makul kararı kendin ver ve `docs/GECE_RAPORU_2.md`'ye yaz. Önce CLAUDE.md, docs/GECE_RAPORU.md, docs/DEMO_AKISI.md ve docs/TABLO_KULLANIMI.md dosyalarını oku. İşler **önem sırasına göre** dizildi; kullanım sınırın bitince durabilirsin. Alt ajan kullanma, kendin incele.

**Hedef:** Mevcut uygulamayı sağlamlaştırmak (hata, yetki, güvenlik), B2B SaaS hikâyesini güçlendirmek (API belgeleri, mağaza self-servis) ve canlı demoyu daha etkileyici yapmak (anlık güncelleme, olay simülatörü).

**Mimari:** Mevcut KuryeOps.Web, KuryeOps.DemoStore ve KuryeOps.Tests üzerine eklenir. Yeni gerçek zamanlı kanal SignalR; yoklama yedekte kalır. API belgesi .NET'in OpenAPI üretimi ile yapılır.

**Teknoloji:** .NET 10, EF Core 10, SignalR, OpenAPI, xUnit.

**Spec:** docs/superpowers/specs/2026-12-09-teslimat-platformu-tasarim.md

## Çalışma kuralları (güvenlik ağı)
- `main`'den `gece-2` dalı aç, **tüm işi bu dalda commit'le. `main`'e birleştirme YOK**; Can sabah kendi bakıp birleştirecek. Dal temizken `dotnet build` (0 uyarı) ve `dotnet test` yeşil kalmalı.
- Şema değişikliğinden önce LocalDB yedeği: `sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK = N'%USERPROFILE%\KuryeOpsBackups\pre-gece2.bak' WITH INIT"`. Şema yalnızca yeni, tekrar çalıştırılabilir `scripts_v4_*.sql` ile; DROP, TRUNCATE, veri silme yok.
- `git push`, `git reset --hard`, `git clean`, dal silme, repo dışına yazma yok. Sırlar repoya girmez.
- Kullanıcının verilerine dokunma: "deneme1" API anahtarı, KO-30419 ve KO-30757 siparişleri.
- `/api/v1` sözleşmesi geriye dönük uyumlu kalır.
- Aynı sorunla 2 denemeden sonra takılırsan görevi atla, `GECE_RAPORU_2.md` → "Takıldıklarım"a yaz. Derlenmeyen halde commit bırakma.
- Her görev sonunda build, test, commit ve rapora 3-5 satır. Raporu **ilk görevde oluştur**.
- Türkçe arayüz ve mesajlar. Entity bind etme. Mevcut koyu cam tasarım ve `tokens.css` kullanılır, sabit renk yazma.
- Tarayıcı aracın varsa 1440 px ve 390 px'te gez ve ekran görüntüsü al (`docs/ekranlar/`), yoksa HTTP istekleriyle doğrula. Yapamadığını "doğrulanamadı" diye yaz, doğrulanmış gibi gösterme.

## Gözden geçirme odağı
1. Hiçbir controller eylemi açık yetkilendirme olmadan kalmaz; yeni korumasız eylem testi kırar.
2. Mağaza personeli başka mağazanın webhook geçmişini, kullanımını veya anahtarını göremez (404).
3. SignalR bağlantısı kurulamazsa sayfalar eskisi gibi yoklamayla çalışır; takip grubu yalnızca kendi token'ına abone olabilir.
4. Olay simülatörü yalnızca Development ve Admin içindir; Production'da uç noktaları yoktur (404).
5. Kurye arızasında yeniden atama aday bulamazsa siparişler kaybolmaz, olay açılır ve dispatcher görür.

---

## Aşama 1: Kalite turu (en önemli)

### Görev 1: Rapor dosyası, dal, tarama betiği
- [ ] `gece-2` dalı, LocalDB yedeği, `docs/GECE_RAPORU_2.md`.
- [ ] `scripts/smoke-crawl.ps1`: çalışan uygulamaya her rolle (Admin, Dispatcher, MerchantStaff, Courier, anonim) giriş yapıp bilinen tüm rotaları (controller eylemlerinden otomatik çıkar) gezer, **beklenen** durum kodunu (200/302/403/404) doğrular, 500 ve zaman aşımı yakalar, sonuç tablosunu `docs/QA_RAPORU.md`'ye yazar.

### Görev 2: Gezme ve düzeltme
- [ ] Uygulamayı çalıştır (`run-demo.ps1`), tarama betiğini çalıştır, ardından tarayıcı aracı varsa her ekranı elle gez: kırık link, çalışmayan düğme, yanlış yönlendirme, konsol hatası, taşan yazı, boş durum eksikleri, 390 px sorunları. Düzeltmeleri küçük commit'lerle yap; büyük sorunları QA_RAPORU'na "açık" olarak yaz.
- [ ] Kritik akışlar için hata durumlarını dene: API'ye bozuk JSON, çok büyük gövde (1 MB üstü 413), olmayan sipariş, aynı anda iki geçiş, webhook adresi kapalı, OSRM'e ulaşılamıyor, harita karoları yüklenmiyor (kullanıcıya Türkçe, anlaşılır geri bildirim; sayfa çökmesin). Düzelt, her düzeltme için test ekle.

### Görev 3: Yetki matrisi testi (TDD)
**Dosyalar:** `KuryeOps.Tests/AuthorizationMatrixTests.cs`, `docs/GUVENLIK.md`.
- [ ] Testler: `All_Controller_Actions_Have_Explicit_Authorization` (yansıma ile her eylemin `[Authorize(Roles=...)]` veya izinli listedeki `[AllowAnonymous]` taşıdığını doğrula; liste: giriş, takip, API anahtarlı uçlar, webhook alıcı); `All_Post_Actions_Have_Antiforgery_Except_Api`; `Role_Endpoint_Matrix_Matches_Documentation` (küçük bir rol × uç nokta tablosu).
- [ ] Çıkan açıkları kapat. `docs/GUVENLIK.md`'ye yetki matrisini ve bulguları yaz.

## Aşama 2: Güvenlik sertleştirme
### Görev 4
- [ ] Güvenlik başlıkları ara katmanı: `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `X-Frame-Options: DENY` (takip sayfası dahil), `Permissions-Policy` (geolocation yalnızca kurye sayfaları için self), `Content-Security-Policy-Report-Only` (Leaflet karoları, OSRM, inline kodlar çalışacak şekilde; ihlalleri rapora yaz, kırma). Production'da HSTS ve `Secure` çerez; çerezler HttpOnly, SameSite. Test: `Security_Headers_Present_On_Html_And_Api`.
- [ ] `dotnet list package --vulnerable --include-transitive` ve `--deprecated`; bulunanları en küçük güvenli sürüme yükselt, testlerin yeşil kaldığını doğrula, bulguları GUVENLIK.md'ye yaz.
- [ ] Sır taraması: `git log -p` ve çalışma dizininde yaygın örüntüler (api anahtarı, parola, bağlantı dizesi, `ko_live_`/`ko_growth_` ham değerler); bulgu varsa rapora yaz (geçmişi yeniden yazma). Günlüklerde kişisel veri (telefon, tam adres, anahtar) sızıyor mu kontrol et ve maskele.
- [ ] Commit.

## Aşama 3: B2B SaaS hikâyesi
### Görev 5: API belgeleri
**Dosyalar:** `Api/V1/*` açıklamaları, `Views/Docs/Api.cshtml`, `Controllers/DocsController.cs`.
- [ ] .NET'in OpenAPI üretimi ile `/openapi/v1.json` yayınla (yalnızca `/api/v1`), `X-Api-Key` güvenlik şeması, Türkçe özet/açıklama, örnek istek/yanıt, hata kodları (400, 401, 404, 409, 413, 429) ve Türkçe ProblemDetails örnekleri. İnteraktif arayüz için .NET 10 ile sorunsuz derlenen Swagger UI ya da hafif bir alternatif seç (vendored statik dosyalar tercih), `/docs/api` altında herkese açık.
- [ ] Aynı sayfada **webhook sözleşmesi**: olay gövdesi (`eventId`, `orderNo`, `status`, `occurredAt`…), imza başlığı, **imza doğrulama kod örnekleri** (C#, Node.js, PowerShell), yeniden deneme politikası, idempotency anahtarı. Paketler tablosu (Starter/Growth/Scale) ve kota/hız sınırı bilgisi.
- [ ] Test: `OpenApi_Document_Lists_Orders_Endpoints_And_ApiKey_Scheme`. Commit.

### Görev 6: Mağaza self-servis ekranı (MerchantStaff)
**Dosyalar:** `Controllers/MyIntegrationController.cs`, `Services/Merchant/IMerchantPortalService.cs`, Views, Test `MerchantPortalTests.cs`.
- [ ] "Entegrasyonum" sayfası (yalnızca kendi mağazası): paket ve bu ayki kullanım çubuğu, API anahtarı listesi (ham anahtar yok, yalnızca ön ek ve son kullanım; yeni anahtar üretimi bir kez gösterilir), webhook adresleri (plan izin veriyorsa ekle), **webhook teslimat geçmişi** (olay, durum kodu, deneme sayısı, hata), her satırda **"Yeniden gönder"**, sayfada **"Test olayı gönder"** (`order.test` olayı, imzalı).
- [ ] Testler: `Merchant_Sees_Only_Own_Deliveries` ; `Resend_Creates_New_Attempt_With_Same_EventId` ; `Test_Event_Is_Signed` ; `Starter_Cannot_Add_Webhook`. Commit.

## Aşama 4: Demo etkisi
### Görev 7: SignalR ile canlı güncelleme
- [ ] `/hubs/ops` (Admin, Dispatcher, MerchantStaff: kendi mağazasına göre filtrelenmiş) ve `/hubs/track` (anonim; yalnızca token grubuna abone olunur, istemci başka token isteyemez). Durum makinesi, kurye konumu ve SLA olayları hub'a itilir. İstemci kitaplığını `wwwroot/lib`'e yerel kopyala (internet gerektirmesin). Bağlantı kurulamazsa mevcut 5 sn yoklama devreye girer. Panel, takip sayfası ve DemoStore "Siparişlerim"i **değişmeden** çalışmaya devam eder.
- [ ] Testler: `Track_Group_Is_Bound_To_Token` ; `Ops_Hub_Filters_By_Merchant` ; `Status_Change_Publishes_To_Hub` (sahte hub bağlamı). Commit.

### Görev 8: Demo olay simülatörü (yalnızca Development + Admin)
**Dosyalar:** `Controllers/DemoControlController.cs`, `Services/Demo/IIncidentSimulator.cs`, `IncidentSimulator.cs`, Views, Test `IncidentSimulatorTests.cs`.
- [ ] `/DemoKontrol` sayfası, büyük düğmeler: **"Trafik sıkışıklığı"** (bölge seç, çarpan 1,8, 10 dk geçerli: ETA uzar, SLA riske girer, asistan/kural açıklaması bunu söyler; süre dolunca eski haline döner), **"Kurye arızası"** (kurye seç: çevrimdışı olur, aktif teslimatları `ICourierAssignmentService` ile yeniden atanır, `DeliveryEvents`'e "Kurye değişti" olayı, müşteriye bildirim ve takip sayfasında yeni kurye adı; aday yoksa siparişler Packed'te kalır ve olay açılır), **"Simülasyon hızı"** (1x, 4x, 8x), **"Demoyu sıfırla"** (`DemoDataService.RefreshAsync`, olay üretmeden).
- [ ] Production'da bu uç noktalar 404. Testler: `Congestion_Raises_Eta_Then_Expires` ; `Breakdown_Reassigns_Active_Deliveries` ; `Breakdown_With_No_Candidate_Opens_Incident_And_Keeps_Orders` ; `Endpoints_Are_404_In_Production`. Commit.

## Aşama 5: Performans ve işletim
### Görev 9
- [ ] Yavaş sorgu günlüğü (200 ms üstü uyarı); panel, raporlar, sipariş listesi için N+1 ve eksik indeks incele, `scripts_v4_indexes.sql` ile (yedek sonrası) ekle, önce/sonra süreleri ölç.
- [ ] `scripts/load-test.ps1`: parametreli sayıda siparişi API'den oran sınırına uyarak gönderir, p50/p95/hata oranı raporlar. 200 siparişle çalıştır. `docs/PERFORMANS.md`: sonuçları **dürüstçe** yaz (dizüstü bilgisayar, LocalDB, üretim değil). Sonrasında demo verisini temizle (kullanıcının kayıtlarına dokunma).
- [ ] `/health` uç noktası (veritabanı, OSRM erişimi; sır içermez), Development'ta ayrıntılı, diğerlerinde yalnızca durum. Test. Commit.

### Görev 10: Docker ve CI (isteğe bağlı, doğrulanamayanı belirt)
- [ ] `Dockerfile` (Web ve DemoStore, çok aşamalı), `docker-compose.yml` (SQL Server konteyneri + iki uygulama, sırlar `.env` ile; `.env.example` ekle, `.env` gitignore'da), `.github/workflows/ci.yml` (restore, build, test; test sonuçlarını yükle). Docker bu makinede yoksa derlenip çalıştırılamadığını rapora açıkça yaz.

## Aşama 6: Kapanış
### Görev 11
- [ ] `docs/DEMO_AKISI.md`'yi güncelle (olay simülatörü ve SignalR ile gösterilecek yeni akış), `docs/SUNUM_NOTLARI.md`'ye yeni soru-cevaplar ekle (Swagger, SignalR, güvenlik başlıkları, yetki matrisi), CLAUDE.md'yi güncelle, ER diyagramını yenile (`generate-er`).
- [ ] `GECE_RAPORU_2.md` sonuna **"Can için elle kontrol listesi"** yaz (ne açılacak, hangi kullanıcıyla, neye bakılacak, `gece-2` dalını `main`'e nasıl birleştirecek: `git switch main` ve `git merge --ff-only gece-2`). Birleştirmeyi **sen yapma.** Son commit.

## Bitirince
Kısa özet ver (yapılanlar, kararlar, takılanlar). Soru sorma.
