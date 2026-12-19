# KuryeOps – Proje özeti (YÖBİ3210 İleri Web Uygulamaları)

## Durum
- Ders: YÖBİ3210, Şahin hoca, .NET. Teslim: 5 Aralık 2026 + 20 gün. Proje öğrencinin bilgisayarında çalıştırılıp sunulur; yükleme/yayın zorunlu değil.
- Hoca "otomasyon" ve Grafana benzeri izleme fikrini reddetti. Seçilen konu: kurye ve teslimat operasyon sistemi. Hocanın onayı kesin değil, varsayıldı.
- Hoca en az 30 SQL tablosu istiyor. Identity tablolarının sayılıp sayılmadığı belirsiz, o yüzden alan şeması tek başına 30+ olmalı.
- Arayüzde hocanın Purple Admin şablonunu kullanmak zorunlu değil, özgün tasarım serbest.
- Açık sorular: .NET 10 mu (LTS, Kasım 2028'e kadar) .NET 8 mi (hoca; desteği 10 Kasım 2026'da bitti)? Hocanın SDK / Visual Studio sürümü kontrol edilecek.

## İş fikri (hocaya sunum çerçevesi)
Tek ürün, sektöre göre uyarlanan B2B yazılım: kurye, e-ticaret kargo, yemek kuryesi, tır, gemi. Admin panelinde "Sektör profili" seçilince renk, ikon, terimler (kurye/sürücü/gemi, sipariş/kargo/sevkiyat) ve harita katmanı değişir.
Kapsam kararı: gerçek SaaS (çok kiracılı izolasyon) yapılmayacak. Raporda "ileride yapılacak" olarak belirtilecek. Tek veritabanı, `TenantId` yok ya da sadece profil seçimi.

## Dört yüz
1. Operasyon haritası (Admin/Dispatcher): canlı konumlar, trafik renkli yollar, SLA riski.
2. Sipariş detayı: süreç çizelgesi, trafiğe göre tahmini teslim, kurye değiştirme.
3. Müşteri portalı: ürün kataloğu, sepet, sipariş verme, siparişlerim, haritalı takip.
4. Kurye mobil ekranı: rota, tek dokunuşla durum değiştirme.
Roller: Admin, Dispatcher, Courier, Customer, MerchantStaff (mağaza personeli, `merchant_id` claim'iyle tek mağazaya bağlı). `System` Identity rolü değil; otomatik geçişlerin aktörü.

## Motor ("otomasyon değil" kısmı)
- Teslimat durum makinesi: Created → Assigned → PickedUp → OnTheWay → Delivered / Failed / Cancelled. Her geçiş `DeliveryEvents` tablosuna yazılır.
- Otomatik kurye atama: bölge, vardiya, kapasite, mevcut yük.
- SLA izleme `BackgroundService`.
- Raporlar SQL view'lardan.
- Trafik: gerçek API yerine `TrafficSnapshots` + saatlik katsayı ile simülasyon. Tahmini teslim = mesafe / hız × trafik katsayısı. Servis arayüzü gerçek API'ye (TomTom/HERE) hazır tasarlanır.
- xUnit testleri.

## Teknoloji yığını (derse uygun)
ASP.NET Core MVC, SQL Server, EF Core Database-First (SQL script → Scaffold-DbContext), ASP.NET Core Identity (ayrı `ApplicationIdentityDbContext`, EF migration), `IBaseService<T>`/`BaseService<T>` + varlık servisleri, ViewModel, Constants klasörü, seed edilmiş admin.
Örnek proje kalıbı (Program.cs): iki DbContext, `AddIdentity<ApplicationUser, IdentityRole>`, parola: rakam+büyük+küçük+özel karakter, uzunluk 8; kilit 5 deneme/5 dk; çerez adı, 30 dk sliding.
Hocanın örneğindeki hata: `Create(Parcel parcel)` entity'yi doğrudan bind ediyor (overposting). Biz ViewModel kullanacağız.
Gizli bilgiler repoda tutulmaz. İsteğe bağlı: Docker (multi-stage + SQL Server 2022 compose), GitHub Actions CI, Azure (sadece ek puan).
Not: Identity (code-first) ile alan şeması (DB-first) iki ayrı DbContext'te; pipeline ikisini de yönetmeli.

## Veritabanı (71 tablo + 8 yemek: 37 + 6 + 4 API + 4 paket + 11 yük + 9 portal/kargo; Identity ayrı `auth` şemasında 8 tablo)
- Filo: VehicleTypes, Vehicles, Couriers, CourierZones, Shifts, CourierShifts
- Müşteri: Customers, CustomerAddresses, Zones
- Sipariş: SlaPolicies, OrderStatuses, Orders, Deliveries, DeliveryEvents, FailureReasons
- Olay: IncidentTypes, Incidents, Compensations, Ratings, Notifications
- Ek: Merchants, Hubs, PackageTypes, OrderItems, PaymentMethods, Payments, Invoices, PricingRules, Coupons, CourierLocations, RoutePlans, RouteStops, VehicleMaintenance, FuelLogs, CourierDocuments, ReturnRequests, AuditLogs
- Yeni (müşteri portalı, tema, trafik): Products, ProductCategories, Carts, CartItems, SectorProfiles, TrafficSnapshots
- API ve durum makinesi (`scripts_v2_api.sql`, tekrar çalıştırılabilir): ApiKeys, WebhookEndpoints, WebhookDeliveries, OrderStatusTransitions. Orders'a TrackingToken, ExternalRef, IdempotencyKey, RowVersion; Deliveries.CourierId boş olabilir; Merchants.SectorProfileId; Notifications'a Channel/Recipient/DeliveryStatus.
- Paket ve abonelik (`scripts_v3_plans.sql`): Plans, Subscriptions (mağaza başına tek "Active", filtreli tekil indeks; scaffold bire-bir sandığı için `Merchant.Custom.cs` + `Custom.cs` ile bire-çok), MerchantAddOns, UsageCounters. Invoices'a MerchantId, PeriodStart, Currency; OrderId boş olabilir.
- Yük (`scripts_v5_freight.sql`, tekrar çalıştırılabilir): Locations, Carriers, TransportUnits, Shipments, ShipmentLegs, ShipmentEquipment, ShipmentDocuments, MilestoneTemplates, ShipmentMilestones (sevkiyat+şablon tekil), PositionSnapshots, ShipmentCharges (şemada; demuraj anlık hesaplanır).
Tam CRUD ekranı sadece ~10-12 çekirdek varlıkta. Sabit listeler için ortak "lookup" ekranı. Sistemin yazdığı tablolar salt okunur.

## Tasarım yönü
- Koyu zemin, tam ekran harita, buzlu cam paneller, alt zaman çizelgesi, ince ağırlıklı büyük rakamlar (font: Outfit). Vurgu rengi sektöre göre: kurye turuncu `#ff7a1a`, kargo mavi `#3b9cff`, gemi turkuaz `#19d3c5`.
- Sayfa geçişinde harita bulanıklaşır, ince yükleme çizgisi çıkar.
- Uygulama tarafında: Bootstrap 5 + özel CSS değişkenleri, Chart.js, Leaflet + OpenStreetMap (koyu katman).
- Hazır prototipler (sadece görsel referans, örnek veri):
  - Canlı harita: https://claude.ai/artifact/4hLJuPyfTiVeLigcbY7jEW
  - İlk taslak (beğenilmedi, yapay zeka kokuyor): https://claude.ai/artifact/HzPGne299geosWN6RoFv5M
- Referanslar: cam panelli filo/olay haritası ve gemi komuta ekranı. Birebir kopyalanmaz, sadece yön alınır.

## Uygulanan mimari (9 Aralık 2026, plan: docs/2026-12-09-api-ve-durum-makinesi.md)
- Dış mağaza API'si: `POST /api/v1/orders` (201, aynı `Idempotency-Key` → 200 + duplicate), `GET /api/v1/orders/{no}`, `POST /api/v1/orders/{no}/cancel`. Kimlik `X-Api-Key` (ApiKey şeması, yalnızca SHA-256 özeti saklanır). Hatalar Türkçe ProblemDetails; başka mağazanın siparişi = 404.
- Durum makinesi `IOrderStateMachine`: Created → Preparing → Packed → Assigned → PickedUp → OnTheWay → Delivered / Failed → Returned; Cancelled (Created/Preparing/Packed'ten). Kurallar `OrderStatusTransitions`'ta (sektör profili + rol). Her geçiş DeliveryEvents'e; OrderStatusId eşzamanlılık belirteci (aynı anda aynı geçiş: biri kazanır, diğeri 409).
- Packed → otomatik kurye atama (`CourierAssignmentService`); kurye yoksa `UnassignedRetryService` 30 sn'de bir dener.
- Yan etkiler durum değişikliğini bekletmez: `NotificationService` (simüle e-posta/SMS satırları), `WebhookDispatcher` kuyruğu + `WebhookSenderService` (HMAC-SHA256 imza, 5 sn zaman aşımı, 5 sn/30 sn/2 dk yeniden deneme).
- Takip: `/t/{token}` giriş gerektirmez, noindex, telefon/adres yok, 5 sn yoklama; bozuk ve bilinmeyen token aynı 404.
- Panel: `/Orders` (aşama düğmeleri, elle atama/kurye değiştirme), `/ApiKeys` (Admin: anahtar ve webhook; ham değer bir kez gösterilir), `/Notifications`.
- Demo (yalnız Development): açılışta ve Admin düğmesiyle `DemoDataService` örnek veriyi "şimdi"ye göre yeniler; `CourierSimulationService` kuryeyi OSRM rotasında ilerletir, varınca durum makinesiyle teslim eder.

## Kurye ekranı ve taslak mağaza (9 Aralık 2026, plan: docs/2026-12-09-kurye-ekrani-ve-magaza-sitesi.md)
- `/Courier` (Courier rolü, kendi mobil düzeni `_CourierLayout`): bana atanmış teslimatlar, rota, tek dokunuşla aşama, Teslim edilemedi (FailureReasons). Kurye `Couriers.UserId` ile bulunur; başkasının teslimatı 404.
- `POST /api/courier/location` (çerez, JSON): gerçek konum son 30 sn'de geldiyse simülasyon o kuryeyi sürmez (`ICourierPresence`, bellekte).
- `KuryeOps.DemoStore` (port 5100, veritabanı yok): Moda Kitabevi; API'yi `KuryeOpsClient` ile çağırır, `/webhooks/kuryeops` imzayı doğrular, eski olayı yok sayar. `scripts/run-demo.ps1` iki projeyi başlatır.
- Ortak HTTP parçaları `Infrastructure/HttpPipeline`: takip verisine IP+token başına dakikada 60 istek (429), `/api` altında gövdesiz hatalar Türkçe problem+json.
- Müşteri portalı menüden ve kayıt akışı koddan kaldırıldı; "Gemi ekranı" sekmesi yalnızca gemi profilinde.

## Gece maratonu (9-10 Aralık 2026, plan: docs/2026-12-09-gece-maratonu.md, rapor: docs/GECE_RAPORU.md)
- Yönetim: `/Yonetim/{key}` ortak CRUD çerçevesi (`AdminResource<TEntity,TForm>`), 28 ekran, silme koruması Türkçe, her işlem AuditLogs'a. Tablo-ekran haritası `docs/TABLO_KULLANIMI.md`; ER `docs/ER_DIYAGRAMI.md` (`dotnet run --project KuryeOps.Web -- generate-er`).
- SLA: `SlaEvaluator` tek kaynak; `SlaMonitorService` (30 sn) sipariş+seviye başına tek olay açar, kapanınca kapatır; üst menüde rozet.
- Raporlar `/Raporlar` (Admin/Dispatcher), CSV indirme.
- Paketler: Starter/Growth/Scale (`FeatureGate`, `QuotaService`, `BillingService`, `PlanLimitFilter` ile dakikalık 429). Kota aşımı siparişi reddetmez. Anahtar önekleri `ko_starter_/ko_growth_/ko_scale_` (eski `ko_live_` geçerli). Admin `/Firmalar` (Yönetim → Platform).
- Yapay zeka asistanı (`Services/Ai`): `AnthropicLlmClient` (ham HTTP, `Ai:ApiKey` yalnızca user-secrets, model `Ai:Model` = claude-haiku-5-5), salt okunur 5 araç, en fazla 4 tur, kural tabanlı yedek, günlük sınır `Ai:DailyLimitPerMerchant`. Mağaza personeline ek paketle; Admin/Dispatcher'a her zaman.
- Tasarım değişkenleri `wwwroot/css/tokens.css` (sektör rengi `--accent`); sayfalarda sabit renk/yazı boyutu/yarıçap yok.
- Belgeler: `docs/RAPOR_TASLAGI.md`, `docs/SUNUM_NOTLARI.md`.

## Gece 2: kalite ve özellikler (10 Aralık 2026, plan: docs/2026-12-09-gece-2-kalite-ve-ozellikler.md, rapor: docs/GECE_RAPORU_2.md, dal `gece-2`)
- QA: `scripts/smoke-crawl.ps1` her rolle tüm adresleri gezer → `docs/QA_RAPORU.md`. `/api` gövdesi 1 MB.
- Güvenlik: `docs/GUVENLIK.md` rol × uç nokta matrisi (`<!-- yetki-matrisi -->`). `AuthorizationMatrixTests` matrisi koda karşı sınar; yeni eylem açık yetki ister. Güvenlik başlıkları + CSP, `PersonalDataMask`.
- API belgesi `/docs/api` (OpenAPI + yerel Swagger UI, yalnızca `/api/v1`).
- `/Entegrasyonum` (MerchantStaff): kendi anahtarı, webhook'u, gönderim geçmişi, yeniden gönder, test olayı (`MerchantPortalService`, `scripts_v4_webhooks.sql`).
- SignalR (`Services/Realtime`): `/hubs/ops` (ops grubu, `merchant:{id}`), `/hubs/track?token=` (grup = token özeti). Mesaj yalnızca dürtü; sayfa veriyi yetkili uç noktadan çeker. Bağlantı yoksa 5 sn yoklama.
- `/DemoKontrol` (Admin, yalnızca Development; Production'da `DevelopmentOnlyConvention` ile 404): trafik sıkışıklığı (`TrafficCongestions`, 1,8×, 10 dk), kurye arızası (`IncidentSimulator`: tek işlemde yeniden atama; aday yoksa Packed'e döner + BREAKDOWN olayı), hız 1/4/8, sıfırla.
- Performans (`docs/PERFORMANS.md`): yavaş sorgu günlüğü (`Performance:SlowQueryMs`), Development'ta `X-Db-Queries`/`X-Db-Ms`, `scripts_v4_indexes.sql`, `scripts/load-test.ps1` + `load-test-cleanup.sql`, `/health`.
- Docker/CI (`docs/DOCKER.md`): Dockerfile ×2, `docker-compose.yml` + `docker/db-init.sh`, `.env.example`, `.github/workflows/ci.yml`. Docker bu makinede yok; imajlar doğrulanmadı.

## Deniz, hava, demiryolu (10 Aralık 2026, plan: docs/2026-12-10-deniz-hava-demiryolu.md, rapor: docs/GECE_RAPORU_3.md, dal `deniz-hava-demiryolu`)
- Ekranlar `/Deniz`, `/Hava`, `/Demiryolu` (tek `FreightController`, kendi kabuğu `_ModeShell`; mod teması `[data-mode]`, `--m-*` değişkenleri). Çekmece/veri uçları `/yuk/{mod}/...`. Mobilde alt çekmece (`bottom-sheet.js`).
- Motor: `MilestoneCatalog` + `MilestoneEngine` + `ShipmentService` (sıra atlanmaz, tekrar 409; RowVersion). Otomatik taşlar `MilestoneAutoService` (çit). Paket: Starter kurye, Growth + deniz/hava, Scale + demiryolu (`mode_not_in_plan` 403).
- API `api/v1/shipments` (+ `/milestones`, `/position`; kapsamlar `ApiScopes`). Takip `/t/{token}` sevkiyatı da gösterir (`ShipmentTrackingView`: ücret/firma/yük/not yok).
- Konum: `Services/Feeds` (`FeedHost`, `FeedSupervisor` geri düşüş, `SimulatedWorld`, `/hubs/feed`). `Feeds:Sea|Air|Rail` = Simulated | Replay | Live; canlı: AISStream, OpenSky, Digitraffic (`docs/KANAL_KURULUMU.md`). Rozet her zaman dürüst.
- Asistan araçları `Services/Ai/FreightTools.cs` (salt okunur, firma kapsamlı). Demo: `scripts/demo-shipment.ps1`, `scripts/record-feeds.ps1`, `scripts/screenshots.mjs`; anlatı `docs/DEMO_AKISI.md` bölüm 7.

## Portal, rol izolasyonu, kargo, Transvia (17 Aralık 2026, plan: docs/superpowers/plans/2026-12-17-portal-rol-kargo.md, rapor: docs/GECE_RAPORU_4.md, dal `portal-kargo`)
- Arayüzdeki marka **Transvia** (`Constants/Brand.cs`); kod/namespace/`X-KuryeOps-*` başlıkları değişmedi.
- Mod rolleri: SeaOperator, AirOperator, RailOperator, CargoOperator, CargoCourier (`ModeAccess`, politika `Mode:<kod>`). Dispatcher yalnızca kurye modu; MerchantStaff paketindeki modlar.
- Kargo (`scripts_v6_portal_cargo.sql`): CargoHubs, DistributionZones, DistributionZoneAreas, CargoCourierZones, CargoShipments, CargoEvents; `/Kargo`, `/Kargo/Kargocu` (yalnızca kendi bölgesi).
- Açılış sitesi `/` (TR/EN, metinler `Resources/Site/site.{tr,en}.json` ← `docs/site-icerik.md`), `/t?no=`, `/Teklif` → QuoteRequests (Admin `/Teklifler`), `/Hesap`.
- Servis durumu `/Durum` + `/Durum.json` (ServiceHealthSamples, ServiceIncidents; `Status:*` ayarları), Admin `/Durum/Duyurular`.
- Demo kullanıcıları ek: deniz@, hava@, demiryolu@, sube@, kargocu1@kuryeops.local (SeedDemo:Password).

## Toplu düzeltme ve demo seed (18 Aralık 2026, plan: docs/superpowers/plans/2026-12-18-toplu-duzeltme.md, rapor: docs/GECE_RAPORU_6.md, dal `toplu-duzeltme`)
- Şema `scripts_v7_toplu.sql` (yalnızca ekleyici): Merchants.Slug, CargoHubs.City, MerchantCargoHubs, CargoVehicles, CargoShipments.DestinationHubId/CargoVehicleId, QuoteRequests.PlanCode, DeliveryRescheduleRequests. Bu betik olmadan uygulama açılmaz.
- Site: dört ayrı sayfa ve beş hizmet sayfası (`SitePagesController`, `Resources/Site/pages.{tr,en}.json`), teklif formunda paket, `/yeniden-planla` (sipariş no + telefonun son 4 hanesi; panel `/YenidenPlanlama`).
- Panel: paket hatası `PlanDenial` (firma, paket, gereken paket, yapılacak iş), rapor tarih kuralları `ReportRules` + mod raporları `ModeReportService`, kargo şube sözleşmesi ve araçlar `CargoVisibility` (`/Kargo/araclar`), bildirim kutusu `/Notifications`.
- Seed: `docs/seed/demo-seed.json` → `Services/Demo/Seed` (`DemoSeedLoader`, yalnız ekleme, tekrar çalıştırılabilir). `dotnet run --project KuryeOps.Web -- seed-demo` ya da `/DemoKontrol` → Demo verisini yükle. Şifre `Seed:DemoPassword`, yoksa `seed-passwords.local.txt` (gitignore). Ayrıntı `docs/GECE_RAPORU_SEED.md`.
- Korunan kayıtlar: `deneme1` API anahtarı, KO-30419, KO-30757; hiçbir test, betik ya da seed değiştirmez.

## Bağımsız inceleme düzeltmeleri (18-19 Aralık 2026, rapor: docs/GECE_RAPORU_7.md, dal `toplu-duzeltme`)
- Saat: sipariş alanı tabloları İstanbul yerel saati, "şimdi" yalnızca `TrTime.Now(clock)`; yük/kargo/yeniden planlama tabloları UTC (`TrTime.Short` ile gösterilir). Makine saatini okuyan çağrı yok.
- Yeniden planlama kararı koşullu UPDATE (`WHERE Status='Pending'`), kapanmış sipariş (Delivered/Cancelled/Returned) ve süresi geçmiş pencere onaylanmaz; telefon doğrulaması `Orders.RecipientPhone`, yoksa müşteri kartı.
- `Demo:EnableSeedButton` (varsayılan kapalı) canlıda "Demo verisini yükle"yi Admin'e açar. Dar ekran tabloları `.tbl.stack` ile karta döner.

## TUR3 düzeltmeleri (19 Aralık 2026, kaynak: docs/tur3/TUR3-DUZELTME.md, rapor: docs/GECE_RAPORU_8.md, dal `toplu-duzeltme`)
- Panel ana sayfası `/Panel` (giriş ve logo buraya), sektör seçicisi kaldırıldı (profil her zaman courier). Yeni panel metinleri `Resources/Panel/panel.{tr,en}.json` + `IPanelText`.
- Raporlar `ReportEngine` + `ReportCatalog` (k1-k5, g1-g4, d1-d4, h1-h4, r1-r4, kayit-*), `/Raporlar/csv/{kod}`, `/Raporlar/zip`.
- Hava durumu `Services/Weather` (Open-Meteo, `Weather:BaseUrl`, 30 dk önbellek). Herkese açık adres `App:PublicBaseUrl`.
- Firma kullanıcısı kendi yük/kargo kaydını ilerletir, son adımı geri alır (başka firma 404). `/Orders/Yeni` kurye formu, `/Firmalar/yeni` (Admin, geçici şifre bir kez).
- `scripts_v9_tur3.sql`: TransportUnits.MerchantId/IsHired; formda satır içi taşıt ekleme (`POST /yuk/{mode}/tasit/yeni`).

## Yemek kuryesi ve Sıcak Sepet (19 Aralık 2026, kaynak: docs/tur3/YEMEK-KURYESI.md, rapor: docs/GECE_RAPORU_9.md, dal `yemek-kuryesi`)
- Şema `scripts_v10_yemek.sql`: Merchants.FoodModuleEnabled + FoodDistricts, FoodNeighborhoods, Restaurants, MenuItems, FoodCustomers, FoodCouriers, FoodOrders, FoodOrderItems. Seed `docs/seed/yemek-seed.json` (depoda yok) → `seed-yemek` komutu.
- `Services/Food`: `FoodOrderService` (kabul/ret/atama, en yakın boş kurye aynı yakadan, haversine), `FoodOrderSync` gözlemcisi kurye durumlarını FoodOrders'a taşır, `FoodAssignmentRetryService` 30 sn. Rol RestaurantStaff (`restaurant_id` claim), erişim `IFoodAccess`.
- Panel `/Yemek` (gelen/hazır/geçmiş, CSV, `/Yemek/Yeni`), API `/api/v1/food`. Simülasyon yemek kuryesini restorandan sürer; YM-7000x vitrini `ExternalRef` ile dondurulur.
- Sunum hazırlığı: `docs/tur3/sunum-hazirlik.ps1 -Evet` (yedek → `pre-seed.bak`'tan dönüş → v7..v10 → seed-demo, seed-yemek, provision-sicak-sepet → `vitrin-tazele`; anlatım `docs/tur3/SUNUM-HAZIRLIK.md`). `vitrin-tazele [--tampon dk]` açık yemek vitrininin sözünü en az şimdi+tampon yapar.
- `KuryeOps.SicakSepet` (port 5200): müşteri sitesi, demo girişi, yaka filtresi, sepet, 6 adımlı takip. Bağlantı `provision-sicak-sepet` (sitenin user-secrets'ına yazar).

## Çalıştırma
- `dotnet run --project KuryeOps.Web --launch-profile http` → http://localhost:5005. `dotnet test` (xUnit + EF InMemory + TestHost, 965 test; `TZ=UTC dotnet test` ile de yeşil kalmalı).
- Sırlar user-secrets'ta: KuryeOps.Web'de `SeedAdmin:Password`, `SeedDemo:Password`, isteğe bağlı `Ai:ApiKey`, `Feeds:AisStream:ApiKey`, `Feeds:OpenSky:ClientId`/`ClientSecret` (magaza@, kargo@, kurye1@, kurye2@kuryeops.local); KuryeOps.DemoStore'da `KuryeOps:ApiKey`, `KuryeOps:WebhookSecret`. Repoda parola/anahtar yok.
- Veritabanı: LocalDB `KuryeOpsDb`; sırayla `scripts.sql`, `scripts_v2_api.sql`, `scripts_v3_admin.sql`, `scripts_v3_plans.sql`, `scripts_v4_webhooks.sql`, `scripts_v4_indexes.sql`, `scripts_v5_freight.sql`, `scripts_v6_portal_cargo.sql`, `scripts_v7_toplu.sql`, `scripts_v8_alici_telefon.sql`, `scripts_v9_tur3.sql`, `scripts_v10_yemek.sql`; `sqlcmd -I -f 65001` ile. v7, v8, v9 ve v10 çalıştırılmadan uygulama açılmaz (Merchants.Slug, Orders.RecipientPhone vb. sütunlar sorgulanır). Docker'da aynı sıra `docker/db-init.sh` (`DockerInitTests` sınar). Şema değişince scaffold (`--schema dbo --no-onconfiguring --force`), elle değişiklik `KuryeOpsDbContext.Custom.cs` partial'ında.
- Sıcak Sepet: `dotnet run --project KuryeOps.Web -- seed-yemek`, `-- provision-sicak-sepet`, sonra `dotnet run --project KuryeOps.SicakSepet --launch-profile http` → http://localhost:5200.
- Demo adımları: `docs/DEMO_AKISI.md` (iki pencereli senaryo); `scripts/run-demo.ps1`; tek sipariş: `scripts/demo-order.ps1 -ApiKey ko_live_...`.

## Sıradaki işler
1. Can'ın kontrolü: `docs/GECE_RAPORU_9.md` "Yarın elle bakılacaklar"; sunum sabahı `docs/tur3/SUNUM-HAZIRLIK.md`, `docs/GECE_RAPORU_8.md` "Yarın elle bakılacaklar", `docs/GECE_RAPORU_6.md` "Elle bakılacaklar" (390 px tablo, vitrin siparişlerinin simülasyonla ilerlemesi, seed şifresi). `toplu-duzeltme` dalını kontrol edip `portal-kargo`'ya, sonra `main`'e `--ff-only` birleştirmek.
2. Rapor ve sunum: `RAPOR_TASLAGI.md` içindeki [Can doldurur] yerleri, pazar kaynaklarının özeti.
3. İsteğe bağlı: Docker'ı kurulu bir makinede `docker compose up --build` ile doğrulamak; CI'ı GitHub'da koşturmak; Azure.
4. İleride: kurye ekranına bildirim kutusu, gerçek çok kiracılılık, `priority_assignment` bayrağını atamaya bağlamak, Carts/CartItems için karar, padding/margin değerlerini `--sp-*` ölçeğine taşımak.
