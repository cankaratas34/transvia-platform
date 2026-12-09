# Kurye ekranı, taslak mağaza sitesi ve düzeltmeler Uygulama Planı

> **Claude Code için:** Bu planı görev görev uygula, adımlar `- [ ]` ile işaretlenir. Önce CLAUDE.md, docs/2026-12-09-api-ve-durum-makinesi.md ve docs/2026-12-09-teslimat-platformu-tasarim.md dosyalarını oku. Soru sorma, makul kararı kendin ver ve sonda belirt. Bu plan önceki planın devamıdır (3C, 3D ve raporda ertelenen küçük sorunlar).

**Hedef:** Kurye telefonda tek dokunuşla teslimat ilerletebilsin, ayrı bir taslak mağaza sitesi gerçek API ile sipariş gönderip webhook ile durum alsın ve bilinen küçük sorunlar kapansın; böylece hocaya iki pencereli canlı demo yapılabilsin.

**Mimari:** KuryeOps.Web'e `/Courier` (Courier rolü, mobil öncelikli) eklenir; durum değişiklikleri mevcut `IOrderStateMachine` üzerinden gider. Yeni ayrı proje `KuryeOps.DemoStore` (ASP.NET Core MVC, port 5100) yalnızca HTTP ile KuryeOps API'sini çağırır ve imzalı webhook alır; veritabanı yoktur, bellekte tutar.

**Teknoloji:** .NET 10, Leaflet + OSRM (mevcut), ASP.NET Core RateLimiter, xUnit + EF InMemory.

**Spec:** docs/superpowers/specs/2026-12-09-teslimat-platformu-tasarim.md

## Genel kısıtlar
- Entity'yi bind etme, ViewModel kullan. Tüm kullanıcı metni ve doğrulama mesajı Türkçe.
- Her görev sonunda `dotnet build` hatasız ve uyarısız, `dotnet test` yeşil, commit at.
- Sırlar repoya girmez (user-secrets). DemoStore'da `KuryeOps:BaseUrl`, `KuryeOps:ApiKey`, `KuryeOps:WebhookSecret` user-secrets'tan okunur.
- Durum geçişleri her yerde `IOrderStateMachine` ile; doğrudan Orders.StatusId yazma.
- Mevcut koyu cam tasarım dili ve ITermService terimleri KuryeOps.Web'de korunur. DemoStore bilerek **farklı** görünür (açık renk, sade, sıradan e-ticaret), böylece hocaya iki ayrı sistem gösterilir.

## Gözden geçirme odağı
1. Kurye başka kuryenin teslimatını açamaz, ilerletemez (404, varlığı sızdırmaz).
2. Konum gönderimi: geçersiz enlem/boylam 400, giriş yoksa 401; simülasyon, gerçek konum gönderen kuryeyi ezmez.
3. Webhook alıcıda eksik/yanlış imza 401 ve kaydedilmez; eski `occurredAt`'li olay mevcut durumu geri almaz.
4. KuryeOps kapalıyken mağazada sipariş: Türkçe hata gösterilir, sepet kaybolmaz.
5. API anahtarı iptal edilmişse mağaza net bir mesaj gösterir, çökmez.

---

### Görev 1: Düzeltmeler (raporda ertelenenler)

**Dosyalar:** Değiştir `Services/Demo/*`, `Services/Tracking/TrackingService.cs`, `Program.cs`, `Views/Shared/_Layout.cshtml`, ilgili testler.

- [ ] Test (önce): `Demo_Eta_Is_Divided_By_SpeedFactor` (LiveSimulation açık, `Demo:SpeedFactor`=8 iken ekrandaki ETA gerçek ETA/8; kapalıyken değişmez). Uygula: takip sayfası ve panel ETA'sı bu katsayıyı uygular.
- [ ] Test: `Startup_Refresh_Does_Not_Create_Notifications_Or_Webhooks` ; `Refresh_Is_Idempotent_Same_Status_No_Events`. Uygula: `DemoDataService` açılışta durumları doğrudan ayarlar, olay/bildirim/webhook üretmez (özellikle KO-20417'nin her açılışta Yolda'ya geçmesi biter).
- [ ] `/t/{token}/data` için hız sınırı: IP + token başına dakikada 60, aşınca 429 (Türkçe mesaj). Test: `Tracking_Data_Is_Rate_Limited`.
- [ ] `/api/*` yollarında gövdesiz hatalar (404, 405, 415) `application/problem+json` döner (Türkçe başlık). Test: `Api_405_Returns_Problem_Json`.
- [ ] Müşteri portalı kalıntıları: üst menüden "Müşteri portalı" sekmesini ve müşteri kaydı (Register) akışını kaldır; "Gemi ekranı" sekmesi yalnızca sektör profili gemi iken görünsün. Sipariş eşleştirmesinde e-posta ile portal hesabı (Customers.UserId dolu) eşleşmesi kaldırılır; yalnızca telefon + e-posta (UserId boş olanlar).
- [ ] Commit: "fix: demo tutarlılığı, hız sınırı, menü temizliği".

### Görev 2: Kurye ekranı (3C)

**Dosyalar:** Oluştur `Controllers/CourierController.cs`, `Services/Courier/ICourierWorkService.cs`, `CourierWorkService.cs`, `Views/Courier/Index.cshtml`, `Views/Courier/Delivery.cshtml`, `Views/Shared/_CourierLayout.cshtml`, `wwwroot/js/courier.js`, Test `CourierWorkTests.cs`; değiştir demo kullanıcı seed'i.

**Üretir:**
```csharp
public interface ICourierWorkService {
  Task<IReadOnlyList<CourierDeliveryVm>> ListMineAsync(string userId, CancellationToken ct = default);
  Task<CourierDeliveryDetailVm?> GetMineAsync(string userId, int deliveryId, CancellationToken ct = default);
  Task<TransitionResult> AdvanceAsync(string userId, int deliveryId, string toStatusCode, string? failureReasonCode, string? note, CancellationToken ct = default);
  Task<bool> ReportLocationAsync(string userId, double lat, double lng, CancellationToken ct = default);
}
```
- [ ] Testler (önce): `ListMine_Returns_Only_Own_Deliveries` ; `GetMine_Other_Couriers_Delivery_Returns_Null` ; `Advance_Uses_StateMachine_With_Courier_Role` ; `Advance_Failed_Requires_FailureReason` ; `ReportLocation_Rejects_Out_Of_Range` ; `ReportLocation_Marks_Courier_As_Real_Device`.
- [ ] Uygula: kurye `Couriers.UserId` ile bulunur. Liste: bana atanmış aktif teslimatlar, durum rozeti, adrese uzaklık/ETA. Detay: harita (Leaflet + rota), müşteri adı (kısaltılmış, telefon yok), tek dokunuşla **büyük düğme** (izin verilen sonraki aşama; "Teslim aldım", "Yola çıktım", "Teslim ettim"), "Teslim edilemedi" için FailureReasons açılır listesi + not. Kurye ekranı kendi mobil düzenini kullanır (alt gezinme, 44 px üstü dokunma alanları), üst sekmeli düzen kullanılmaz.
- [ ] Konum: `POST /api/courier/location` (cookie kimlik doğrulama, Courier rolü), tarayıcı geolocation ile 10 sn'de bir; "Konumumu paylaş" anahtarı. Gerçek konum son 30 sn'de geldiyse `CourierSimulationService` o kuryeyi ilerletmez.
- [ ] Demo kurye kullanıcıları (SeedDemo:Password): `kurye1@kuryeops.local` → Emre Kaya, `kurye2@kuryeops.local` → Seda Tunç; `Couriers.UserId` ile bağlanır. Giriş sonrası /Courier'e yönlendirme (RoleRoutes).
- [ ] Elle doğrula: kurye1 ile giriş, atanmış siparişi ilerlet, Dispatcher panelinde ve takip sayfasında değişimi gör. Commit.

### Görev 3: Taslak mağaza sitesi (3D, `KuryeOps.DemoStore`)

**Dosyalar:** Oluştur `KuryeOps.DemoStore/` (MVC proje, çözüme ekle), `Services/IKuryeOpsClient.cs`, `KuryeOpsClient.cs`, `Services/WebhookVerifier.cs`, `Services/StoreOrderBook.cs` (bellekte `ConcurrentDictionary`), Controllers (`Shop`, `Cart`, `Checkout`, `Orders`, `Webhooks`), Views, `scripts/run-demo.ps1`, Test `KuryeOps.Tests/DemoStoreTests.cs`.

**Üretir:**
```csharp
public sealed record ClientResult(bool Ok, string? OrderNo, string? TrackingUrl, string? Error);
public interface IKuryeOpsClient {
  Task<ClientResult> CreateOrderAsync(StoreOrder order, string idempotencyKey, CancellationToken ct = default);
}
public static class WebhookVerifier { public static bool Verify(string secret, string body, string? signatureHeader); }
```
- [ ] Testler (önce): `Verify_Accepts_Valid_Signature` ; `Verify_Rejects_Missing_Or_Wrong_Signature` ; `Client_Maps_Order_To_ApiRequest_With_ApiKey_Header` (sahte HttpMessageHandler ile `X-Api-Key` ve `Idempotency-Key` başlıkları, JSON alanları API sözleşmesiyle aynı) ; `Client_Returns_Turkish_Error_When_Unreachable` ; `Client_Returns_Clear_Error_On_401`.
- [ ] Site (Moda Kitabevi, 8 örnek kitap/ürün, açık renk, sade): ürün listesi, sepet (oturumda), ödeme formu (ad, telefon, e-posta, adres, ilçe listesinden koordinat), "Siparişi ver" → API. Başarıda "Siparişiniz alındı" + takip linki. Hata durumunda sepet korunur, Türkçe mesaj.
- [ ] "Siparişlerim" sayfası: bu oturumun siparişleri ve güncel durumu; `POST /webhooks/kuryeops` alıcısı imzayı doğrular, geçersizse 401 ve kaydetmez, `occurredAt` eski olan olayı yok sayar, durumu `StoreOrderBook`'a yazar. Sayfa 5 sn'de bir kendini yeniler.
- [ ] `scripts/run-demo.ps1`: iki projeyi ayrı pencerelerde başlatır (KuryeOps 5005, DemoStore 5100), webhook adresinin (`http://localhost:5100/webhooks/kuryeops`) `/ApiKeys` ekranından nasıl ekleneceğini ekrana yazar.
- [ ] PASS, elle doğrula (mağazadan sipariş ver → panelde düş → aşamaları ilerlet → mağazada durum değişsin). Commit.

### Görev 4: Uçtan uca prova ve belgeler

**Dosyalar:** Güncelle `docs/DEMO_AKISI.md`, `CLAUDE.md`, Test `KuryeOps.Tests/EndToEndTests.cs` (mağaza istemcisi → API → durum makinesi → webhook).

- [ ] Uçtan uca testi genişlet: mağaza sipariş verir, aşamalar ilerler, webhook mağazaya ulaşır ve durum eşleşir.
- [ ] `docs/DEMO_AKISI.md`: iki pencereli canlı demo senaryosu (hangi kullanıcıyla neyi göster, hangi sırayla), hocaya söylenecek 5 cümlelik anlatı.
- [ ] CLAUDE.md "Sıradaki işler"i güncelle: paket/abonelik sistemi ve yapay zeka ek paketi (Plans, Subscriptions, MerchantAddOns, UsageCounters, "Firmalar" ekranı), 3E ek testler (TrafficService, SLA servisi), ER diyagramı, isteğe bağlı Docker/CI/Azure.
- [ ] `dotnet build` ve `dotnet test` tam yeşil, son commit.

## Bitirince
Kısa özet ver: yapılanlar, senin verdiğin kararlar, çalışmayan veya eksik kalanlar, sıradaki iş. Soru sorma.
