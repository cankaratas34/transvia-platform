# API, durum makinesi ve takip linki Uygulama Planı

> **Claude Code için:** Bu planı görev görev uygula, adımlar `- [ ]` ile işaretlenir. Önce CLAUDE.md, docs/GOREV2.md ve tasarım dosyasını oku. Bu plan, daha önce verilen docs/GOREV3.md'nin yerine geçer (onun 1. ve 2. bölümü Görev 2 ve 3'e taşındı; müşteri portalı, sepet, ödeme ve eski test bölümü iptal). Soru sorma, makul kararı kendin ver ve sonda belirt.

**Hedef:** Dışarıdaki bir mağaza sitesinden API ile gelen siparişi alıp depoda hazırlama, otomatik kurye atama, teslimat ve müşteriye giriş gerektirmeyen canlı takip linki sunmak.

**Mimari:** Mevcut KuryeOps.Web projesine /api/v1 (API anahtarı ile), /t/{token} (herkese açık takip) ve firma paneli eklenir. Durum geçişleri tek bir IOrderStateMachine üzerinden, geçiş kuralları veritabanındaki tablodan gelir. Bildirim ve webhook önce tabloya yazılır, bir BackgroundService gönderir.

**Teknoloji:** .NET 10, EF Core 10 (Database-First), SQL Server LocalDB, xUnit (EF InMemory), Leaflet + OSRM (mevcut).

**Spec:** docs/superpowers/specs/2026-12-09-teslimat-platformu-tasarim.md

## Genel kısıtlar
- Entity'yi ASLA doğrudan bind etme, ViewModel kullan. Tüm kullanıcı metni ve doğrulama mesajı Türkçe.
- Her görev sonunda `dotnet build` hatasız ve uyarısız, `dotnet test` yeşil.
- Sırlar (parola, API anahtarı, webhook sırrı) repoya girmez; demo değerleri user-secrets veya çalışma anında üretilir.
- Mevcut yapıya uy: iki DbContext (KuryeOpsDbContext, ApplicationIdentityDbContext), cookie `KuryeOps.Auth`, Roles.cs, ITermService, Esri karoları, IRouteService/ITrafficService.
- Önce mevcut şemadaki gerçek kolon adlarına bak (Orders, Deliveries, DeliveryEvents, Notifications, OrderStatuses, Customers); aşağıdaki isimler kavramdır, farklıysa mevcut isme uy.
- Scaffold çıktısını elle değiştirme; özelleştirme gerekiyorsa `partial class` kullan.

## Gözden geçirme odağı
1. Aynı `Idempotency-Key` ile ikinci POST yeni sipariş açmaz, ilk siparişi aynen döner.
2. Geçersiz geçiş veya yetkisiz rol: durum değişmez, olay yazılmaz, Türkçe hata (API'de 409).
3. Uygun kurye yok: sipariş Packed'te kalır, panelde "Atama bekliyor" görünür, servis 30 sn'de bir yeniden dener.
4. Başka mağazanın siparişi veya bozuk takip token'ı: aynı 404 (varlığı sızdırma).
5. Webhook adresi kapalı: durum değişimini engellemez, yeniden denenir. İki kişi aynı anda aynı geçişi yaparsa biri kazanır, diğeri 409 alır.

---

### Görev 1: Git ve test projesi

**Dosyalar:** Oluştur `.gitignore`, `KuryeOps.Tests/KuryeOps.Tests.csproj` (xUnit, Microsoft.EntityFrameworkCore.InMemory, referans KuryeOps.Web), çözüme ekle.

- [ ] `git init`, `.gitignore` (bin, obj, .vs, *.user, appsettings.*.local.json), ilk commit. `git status` ve `git diff --cached` ile parola/bağlantı sırrı olmadığını doğrula.
- [ ] `KuryeOps.Tests/SmokeTests.cs` içinde `Smoke_Test_Runs()` (Assert.True(true)); `dotnet test` PASS.
- [ ] Ortak yardımcı: `KuryeOps.Tests/TestDb.cs` → `static KuryeOpsDbContext Create()` (InMemory, benzersiz veritabanı adı) ve `static void SeedStatuses(KuryeOpsDbContext)`.
- [ ] Commit: "chore: git ve test projesi".

### Görev 2: Veritabanı değişikliği (scripts_v2_api.sql)

**Dosyalar:** Oluştur `scripts_v2_api.sql` (tekrar çalıştırılabilir: IF NOT EXISTS), yeniden scaffold (`Scaffold-DbContext ... -Force --no-onconfiguring`), `Constants/Roles.cs`.

**Üretir:** Tablolar `ApiKeys(Id, MerchantId, Name, KeyPrefix, KeyHash, IsActive, CreatedAt, LastUsedAt)`, `WebhookEndpoints(Id, MerchantId, Url, Secret, IsActive)`, `WebhookDeliveries(Id, EndpointId, OrderId, EventType, Payload, Success, Attempts, NextAttemptAt, LastStatusCode, CreatedAt)`, `OrderStatusTransitions(Id, SectorProfileId, FromStatusId, ToStatusId, AllowedRole)`. Orders'a `TrackingToken` (benzersiz indeks, 24+ karakter), `ExternalRef`, `IdempotencyKey` (merchant + anahtar için benzersiz), `RowVersion`. Roles.cs'e `MerchantStaff`.

- [ ] OrderStatuses'a eksikleri ekle (kod: `Preparing`, `Packed`, `Returned`; mevcut `Created, Assigned, PickedUp, OnTheWay, Delivered, Failed, Cancelled` kalır, Türkçe adları: Alındı, Depoda hazırlanıyor, Paketlendi, Kuryeye atandı, Kurye teslim aldı, Yolda, Teslim edildi, Teslim edilemedi, İptal, İade).
- [ ] Geçiş seed'i (her sektör profili için): Created→Preparing, Preparing→Packed (MerchantStaff, Dispatcher, Admin); Packed→Assigned (System, Dispatcher, Admin); Assigned→PickedUp, PickedUp→OnTheWay, OnTheWay→Delivered, OnTheWay→Failed (Courier, Dispatcher, Admin); Failed→Returned (Dispatcher, Admin); Created/Preparing/Packed→Cancelled (MerchantStaff, Dispatcher, Admin).
- [ ] Mevcut siparişlere TrackingToken üret (SQL: `CRYPT_GEN_RANDOM`, hex).
- [ ] Betiği LocalDB'de çalıştır, scaffold et, build ve test geçsin. Commit.

### Görev 3: Canlı demo verisi ve hareket

**Dosyalar:** Oluştur `Services/Demo/DemoDataService.cs`, `Services/Demo/CourierSimulationService.cs` (BackgroundService), `scripts_seed_refresh.sql`.

Eski GOREV3 bölüm 1 aynen geçerli, özet:
- [ ] `DemoDataService.RefreshAsync(CancellationToken)`: sipariş zamanlarını "şimdiye göre" yeniden hesapla (biri riskli, biri gecikmiş, biri normal, biri yeni), kuryeleri varış adreslerinden 3-8 km uzağa yerleştir, geçmişte zamanında/geç karışık teslimler ekle (zamanında oranı %100 görünmesin). Yalnızca Development; açılışta ve Admin "Örnek veriyi yenile" düğmesiyle çalışır.
- [ ] `CourierSimulationService`: aktif (PickedUp/OnTheWay) teslimlerdeki kuryeyi OSRM rotası boyunca 5 sn'de bir ilerlet, `CourierLocations`'a yaz; hedefe varınca **`IOrderStateMachine.TransitionAsync(..., "Delivered", "System", ...)`** çağır (Görev 4 bitince bağla; o zamana kadar doğrudan yazma). Ayar: `Demo:LiveSimulation`.
- [ ] Panel marker'ları 5 sn'de bir polling ile güncellensin, rota çizgisi kısalsın. Commit.

### Görev 4: Durum makinesi (TDD)

**Dosyalar:** Oluştur `Services/Orders/IOrderStateMachine.cs`, `OrderStateMachine.cs`, Test `KuryeOps.Tests/OrderStateMachineTests.cs`.

**Üretir:**
```csharp
public sealed record TransitionResult(bool Ok, string? Error, string? NewStatusCode);
public interface IOrderStateMachine {
  Task<TransitionResult> TransitionAsync(int orderId, string toStatusCode, string actorRole, string? actorUserId, string? note, CancellationToken ct = default);
  Task<IReadOnlyList<string>> AllowedNextAsync(int orderId, string actorRole, CancellationToken ct = default);
}
```
- [ ] Testler (önce yaz, başarısız görsün): `Courier_Cannot_Prepare_Order` (Ok=false, hata "Bu işlem için yetkiniz yok.", olay sayısı değişmez); `MerchantStaff_Can_Move_Created_To_Preparing`; `Cannot_Go_Delivered_To_Preparing` (Ok=false); `Transition_Writes_DeliveryEvent_With_Actor_And_Note`; `Concurrent_Same_Transition_Only_One_Wins` (ikinci çağrı Ok=false).
- [ ] Uygula: geçişi `OrderStatusTransitions` tablosundan doğrula (siparişin sektör profili + rol), tek işlemde Orders.StatusId'yi `WHERE StatusId = from` / RowVersion ile güncelle, `DeliveryEvents` yaz (teslimat satırı yoksa Created anında oluştur), sonra `INotificationService.EnqueueStatusAsync` ve `IWebhookDispatcher.EnqueueAsync` çağır (Görev 7'ye kadar boş uygulama olsun). `Packed` olunca `ICourierAssignmentService.AssignAsync`, kurye bulunursa sistem rolüyle `Assigned`'a geç.
- [ ] Testler PASS, commit.

### Görev 5: Otomatik kurye atama (TDD)

**Dosyalar:** Oluştur `Services/Orders/ICourierAssignmentService.cs`, `CourierAssignmentService.cs`, `Services/Orders/UnassignedRetryService.cs` (BackgroundService, 30 sn), Test `CourierAssignmentTests.cs`.

**Üretir:** `Task<int?> AssignAsync(int orderId, CancellationToken ct = default)` (CourierId veya null).
- [ ] Testler: `Picks_Courier_Covering_Zone_On_Shift` ; `Skips_Courier_Over_Capacity` ; `Prefers_Lowest_Load_Then_Nearest` ; `Returns_Null_When_No_Candidate`.
- [ ] Uygula: aday = aktif, siparişin bölgesini kapsayan (CourierZones), şu an vardiyada (CourierShifts), kapasitesi dolmamış kurye; sıralama düşük yük (vw_CourierLoad), sonra son konuma yakınlık. Atanınca Deliveries.CourierId yazılır. Aday yoksa null; `UnassignedRetryService` Packed'te kalan siparişleri 30 sn'de bir dener.
- [ ] PASS, commit.

### Görev 6: API anahtarı ve kimlik doğrulama (TDD)

**Dosyalar:** Oluştur `Services/Api/IApiKeyService.cs`, `ApiKeyService.cs`, `Api/ApiKeyAuthenticationHandler.cs`, Test `ApiKeyServiceTests.cs`.

**Üretir:**
```csharp
public interface IApiKeyService {
  Task<(int Id, string RawKey)> CreateAsync(int merchantId, string name, CancellationToken ct = default);
  Task<int?> ValidateAsync(string rawKey, CancellationToken ct = default); // merchantId
}
```
- [ ] Testler: `Create_Returns_Key_With_ko_Prefix_And_Stores_Only_Hash` ; `Validate_Returns_MerchantId_For_Valid_Key` ; `Validate_Returns_Null_For_Inactive_Or_Unknown_Key`.
- [ ] Uygula: anahtar biçimi `ko_live_` + 32 rastgele karakter, SHA-256 hash saklanır, `KeyPrefix` ilk 12 karakter (arama için), `LastUsedAt` güncellenir. Kimlik doğrulama şeması "ApiKey": `X-Api-Key` başlığı, claim `merchant_id`. Hatalı/eksik anahtar 401 (ProblemDetails, Türkçe).
- [ ] PASS, commit.

### Görev 7: Sipariş alma API'si (TDD)

**Dosyalar:** Oluştur `Api/V1/OrdersController.cs`, `Services/Orders/IOrderIntakeService.cs`, `OrderIntakeService.cs`, `Api/V1/Dtos.cs`, Test `OrderIntakeTests.cs`.

**Üretir:**
```csharp
public sealed record IntakeResult(string OrderNo, string TrackingUrl, string Status, DateTime PromisedAt, bool Duplicate);
public interface IOrderIntakeService {
  Task<IntakeResult> CreateAsync(int merchantId, CreateOrderRequest req, string? idempotencyKey, CancellationToken ct = default);
}
```
`CreateOrderRequest`: `ExternalRef`, `Customer{Name, Phone, Email}`, `Dropoff{Address, Lat, Lng, ZoneId?}`, `Items[{Sku, Name, Quantity}]`, `WeightKg`, `ServiceLevel` (`express|standard|scheduled`). Uç noktalar: `POST /api/v1/orders` (201), `GET /api/v1/orders/{orderNo}`, `POST /api/v1/orders/{orderNo}/cancel`; tümü ApiKey ile, mağaza kapsamında.
- [ ] Testler: `Creates_Order_With_Tracking_Token_And_Created_Status` ; `Same_IdempotencyKey_Returns_Same_Order_Duplicate_True` ; `Reuses_Customer_By_Phone_Without_UserId` ; `Other_Merchant_Cannot_Read_Order` (null/404) ; `Rejects_Missing_Items` (doğrulama hatası, Türkçe).
- [ ] Uygula: Customers satırı telefona göre bul/oluştur (UserId boş), bölgeyi koordinattan (ZoneId yoksa en yakın bölge) belirle, PromisedAt = şimdi + SlaPolicies.TargetMinutes, sipariş no "KO-" + sıra, 24+ karakter rastgele TrackingToken, `TrackingUrl` = `{BaseUrl}/t/{token}`. Sipariş yazılınca durum makinesi akışı için `Created` olayı yaz. Doğrulama hataları ProblemDetails.
- [ ] Elle doğrula (`curl -H "X-Api-Key: ..." -d @ornek.json http://localhost:PORT/api/v1/orders` → 201, aynı Idempotency-Key ile tekrar → aynı orderNo). Commit.

### Görev 8: Bildirimler ve webhook (TDD)

**Dosyalar:** Oluştur `Services/Notifications/INotificationService.cs`, `NotificationService.cs`, `Services/Webhooks/IWebhookDispatcher.cs`, `WebhookDispatcher.cs`, `WebhookSenderService.cs` (BackgroundService), Test `WebhookTests.cs`.

**Üretir:** `Task EnqueueStatusAsync(int orderId, string statusCode, CancellationToken ct)`; `Task EnqueueAsync(int orderId, string eventType, CancellationToken ct)`; yardımcı `static string Sign(string secret, string body)` → `"sha256=" + hex(HMACSHA256)`.
- [ ] Testler: `Sign_Is_Deterministic_HMAC_SHA256` ; `Enqueue_Creates_Delivery_Per_Active_Endpoint` ; `Failed_Delivery_Is_Retried_With_Backoff_And_Does_Not_Throw` (5 sn, 30 sn, 2 dk; 3 deneme sonra pes et).
- [ ] Bildirim: Created, PickedUp, OnTheWay, Delivered, Failed için hem e-posta hem SMS satırı `Notifications`'a yazılır (durum "Simüle"), metinde takip linki ve ETA. Gerçek gönderim yok.
- [ ] Webhook gövdesi: `{ "event": "order.status_changed", "orderNo", "externalRef", "status", "statusLabel", "occurredAt", "trackingUrl" }`, başlık `X-KuryeOps-Signature`. Gönderim `WebhookSenderService` içinde, HTTP 5 sn zaman aşımı.
- [ ] PASS, commit.

### Görev 9: Takip sayfası (/t/{token})

**Dosyalar:** Oluştur `Controllers/TrackingController.cs`, `Services/Tracking/ITrackingService.cs`, `TrackingService.cs`, `Views/Tracking/Index.cshtml`, Test `TrackingServiceTests.cs`.

**Üretir:** `Task<TrackingViewModel?> GetAsync(string token, CancellationToken ct)`; JSON `GET /t/{token}/data` (5 sn polling).
- [ ] Testler: `Unknown_Token_Returns_Null` ; `Does_Not_Expose_Customer_Phone_Or_Courier_Phone` ; `Timeline_Lists_Events_In_Order`.
- [ ] Sayfa: giriş yok, `[AllowAnonymous]`, `X-Robots-Tag: noindex`. Amazon tarzı ilerleme çubuğu (Alındı → Hazırlanıyor → Paketlendi → Yolda → Teslim), altında olay çizelgesi; kurye yolda iken haritada konum ve rota, büyük "12 dk içinde kapında" ETA (ITrafficService); kurye adı ve araç tipi, telefon yok. Aynı koyu cam tasarım, sektör profilinin vurgu rengi. Geçersiz token: 404, aynı sayfa.
- [ ] Commit.

### Görev 10: Firma paneli (roller, aşama düğmeleri, anahtar yönetimi)

**Dosyalar:** Değiştir/oluştur `Controllers/OrdersController.cs`, `Views/Orders/*`, `Controllers/ApiKeysController.cs`, `Views/ApiKeys/*`, `Controllers/NotificationsController.cs`, `Views/Notifications/Index.cshtml`, rol/yönlendirme (`MerchantStaff` → /Orders), demo kullanıcı seed'i.

- [ ] `/Orders`: liste (MerchantStaff yalnızca kendi mağazası; Dispatcher/Admin hepsi), durum rozetleri, "Atama bekliyor" rozeti. Detay: olay çizelgesi, takip linki kopyalama, `AllowedNextAsync` sonucuna göre aşama düğmeleri (Hazırlanıyor, Paketlendi, ...), Dispatcher için elle kurye atama. Düğmeler `IOrderStateMachine`'i çağırır; 409'da Türkçe uyarı.
- [ ] `/ApiKeys` (Admin): mağaza seç, anahtar üret, **ham anahtarı yalnızca bir kez göster**, devre dışı bırak; webhook adresi ve sırrı tanımla.
- [ ] `/Notifications`: son giden mail/SMS listesi (demo sırasında "müşteriye giden mesaj" gösterimi).
- [ ] Demo kullanıcıları (user-secrets'taki parolayla): `magaza@kuryeops.local` (MerchantStaff, bir mağazaya bağlı claim `merchant_id`), `kargo@kuryeops.local` (Dispatcher). Kurye ekranı sonraki görev; şimdilik kurye geçişlerini Dispatcher yapar.
- [ ] Commit.

### Görev 11: Uçtan uca doğrulama ve belgeleme

**Dosyalar:** Oluştur `docs/DEMO_AKISI.md`, `scripts/demo-order.ps1`; güncelle `CLAUDE.md`.

- [ ] `scripts/demo-order.ps1`: API anahtarını parametre al, `Invoke-RestMethod` ile örnek sipariş gönder, `trackingUrl` yazdır.
- [ ] Elle uçtan uca dene: sipariş gönder → /Orders'ta Alındı → Hazırlanıyor → Paketlendi → otomatik atandı → (Dispatcher) teslim aldı, yolda, teslim edildi; /t/{token} her adımda güncellendi, /Notifications'ta mesajlar, webhook gönderimi `WebhookDeliveries`'te başarılı. Sonuçları `docs/DEMO_AKISI.md`'ye adım adım yaz (hoca demosu için).
- [ ] CLAUDE.md'ye yeni mimariyi (API, durum makinesi, takip, roller, 47 tablo) ve çalıştırma notlarını ekle.
- [ ] `dotnet build` ve `dotnet test` tam yeşil; son commit.

## Bitirince
Kısa özet ver: yapılanlar, senin verdiğin kararlar, çalışmayan veya eksik kalanlar, sıradaki iş (3C kurye ekranı, 3D KuryeOps.DemoStore mağaza sitesi, 3E ek testler: TrafficService ve SLA).
