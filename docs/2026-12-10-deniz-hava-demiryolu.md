# Deniz, Hava ve Demiryolu Taşımacılığı Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (no subagents) to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** KuryeOps'a deniz (konteyner), hava (AWB) ve demiryolu (CIM/SMGS) yük taşımacılığı eklemek: her mod kendi ekranı, gerçek dünya haritası, harita üzerinde canlı veya simüle hareket, kilometre taşlarını ağırlıklı olarak firmanın işaretlemesi, API anahtarı ve yapay zeka asistanı desteği ile.

**Architecture:** Mevcut kurye çekirdeği (API key auth, webhook/bildirim outbox, plan/kota, SignalR, takip linki, AI asistanı) aynen yeniden kullanılır. Yanına genel bir `Shipment` modeli gelir: sevkiyat, ayaklar, ekipman, belgeler, veri-güdümlü kilometre taşı şablonları ve konum anlık görüntüleri. Konum akışı `IPositionFeed` arkasındadır (Simulated / Replay / Live); canlı kaynak anahtarı yoksa sistem simülasyona düşer ve ekranda "SİMÜLASYON" rozeti gösterir. İstemci Leaflet + canvas varlık katmanıdır.

**Tech Stack:** ASP.NET Core MVC (.NET 10), EF Core Database-First, SQL Server LocalDB, SignalR, Leaflet, xUnit + EF InMemory, Playwright (varsa, ekran görüntüsü için).

**Spec:** `docs/superpowers/specs/2026-12-09-teslimat-platformu-tasarim.md` (genel mimari) ve bu dosyadaki "Tasarım kararları" bölümü. Görsel/davranış referansı: `docs/prototip/index.html` (zip'ten açılmış prototip, aşağıya bak).

## Okunacak ilk şeyler

1. `CLAUDE.md`, `docs/ER_DIYAGRAMI.md`, `docs/TABLO_KULLANIMI.md`, `docs/GUVENLIK.md`, `docs/DEMO_AKISI.md`.
2. `docs/prototip/` (Can `prototip-harita.zip` dosyasını `docs/prototip/` içine açacak; yoksa Task 0'da `docs/prototip/EKSIK.md` yazıp prototipsiz ilerle, aşağıdaki "Görsel dil" bölümü yeterli). Prototip tek sayfalık HTML'dir: yerleşim, tema renkleri, varlık çizimi ve kilometre taşı mantığı oradadır. **Gerçek uygulamada Leaflet + karo harita kullanılır; prototipteki vektör harita yalnızca çevrimdışı yedek içindir.**
3. Mevcut sınıf adlarını koddan öğren (`IOrderStateMachine`, `IFeatureGate`, `ILlmClient`, `IApiKeyService` benzeri). Bu plandaki adlar önerilerdir; koddaki mevcut isimlendirme ve desen önceliklidir.

## Global Constraints

- Arayüz ve doğrulama mesajları Türkçe. Kod tanımlayıcıları İngilizce.
- Veri erişimi: Database-First. Şema değişikliği yalnızca yeni `scripts_v<N>_freight.sql` (N = mevcut en yüksek `scripts_v*.sql` numarası + 1), idempotent (`IF NOT EXISTS`). Scaffold: `--schema dbo --no-onconfiguring --force`, özelleştirmeler `KuryeOpsDbContext.Custom.cs` içinde.
- Entity'ler asla view'a bind edilmez, ViewModel kullanılır.
- Zamanlar DB'de UTC, ekranda Europe/Istanbul.
- Sırlar yalnızca user-secrets: `Feeds:AisStream:ApiKey`, `Feeds:OpenSky:ClientId`, `Feeds:OpenSky:ClientSecret`, `Ai:ApiKey`. Repoya anahtar yazılmaz; `.env.example` yalnızca boş anahtar adlarını içerir.
- Mevcut kullanıcı verisi (deneme1 API key, KO-30419, KO-30757) silinmez, değiştirilmez.
- Çalışma kuralları: ayrı branch (aşağıda), `git push/reset/clean/merge main` YASAK, subagent YOK, soru YOK (en makul yorumla devam et, raporda yaz), her task sonunda commit, her task sonunda `docs/GECE_RAPORU_3.md` güncellenir (ne yapıldı, ne yapılamadı, neden), şema scriptinden önce `sqlcmd` ile `KuryeOpsDb` yedeği (`BACKUP DATABASE ... TO DISK`) alınır.
- Dış servis çağrıları hiçbir testte gerçek ağa çıkmaz (fake HTTP handler / fake WebSocket).

## Tasarım kararları (Can onayladı veya Claude'un kararı olarak işaretli)

- **Can onayladı:** üç mod ayrı ana ekran, mevcut şablon ana hatları korunur (sol/üst gezinme, sevkiyat paneli); yarı saydan cam tasarım; gerçek dünya haritası; hava modu Flightradar gibi; kilometre taşlarını çoğunlukla firma işaretler; AI ajanı ve API key bu modlarda da olacak; AI harici API'ye bağlanır (kendimiz model yazmıyoruz).
- **Can onayladı:** "gerçek gemiye/uçağa/trene bağla": kargo simüle, ama canlı akıştan seçilen gerçek bir taşıtın konumunu izleyebilir.
- **Claude kararı:** paket yetkileri: Starter yalnızca Kurye; Growth Kurye + Deniz + Hava; Scale tüm modlar. (Planlar tablosundaki mevcut yapıya uyacak şekilde ekle; `IFeatureGate` ile kontrol.)
- **Claude kararı:** işaretleme yetkisi: `Dispatcher` ve `Admin` kilometre taşı işaretler; `MerchantStaff` kendi sevkiyatlarını görür ve booking oluşturur; müşteri takip linkinde yalnızca okur.
- **Claude kararı:** her sevkiyat kotada 1 sipariş sayılır (`UsageCounters`).
- **Dürüstlük kuralı:** canlı veri yoksa ekranda ve takip sayfasında "SİMÜLASYON" rozeti; canlıysa "CANLI · AIS" / "CANLI · ADS-B". Türkiye demiryolu için açık gerçek zamanlı konum API'si yok: istasyon olayları simüle ve öyle etiketlenir.

## Görsel dil (prototipten)

Tema anahtarı `data-mode="sea|air|rail"`; hepsi `tokens.css` içinde. Cam panel: `background: rgba(R,G,B,.55); backdrop-filter: blur(16px) saturate(150%); border: 1px solid rgba(255,255,255,.16); border-radius: 14px`.

| Mod | Vurgu / ikincil | Yazı tipi | Düzen |
|---|---|---|---|
| Deniz (Sefer Köprüsü) | `#35D0BA` / `#F2B84B` | Barlow, Barlow Condensed | Sağda sevkiyat çekmecesi, altta liman-liman çizelge, serbest gün sayacı |
| Hava (Uçuş Tahtası) | `#FFB000` / `#7FD6FF` | B612, B612 Mono | Solda uçuş kartı, sağda kargo uçuşları listesi, üstte arama, Flightradar tarzı uçak simgeleri |
| Demiryolu (Hat Şeması) | `#FF5A6E` / `#5AA9FF` | Overpass | Üstte CIM|SMGS hat şeması şeridi, altta vagon tablosu, sağda taşıma senedi + kilometre taşları |

Harita: koyu altlık (mevcut Esri World Dark Gray), deniz modunda OpenSeaMap `seamark` katmanı, demiryolu modunda OpenRailwayMap `standard` katmanı, uygun atıf (attribution) metinleri.

## Review Focus

1. Kilometre taşı sırası bozuk veya çift gönderilirse (aynı taş iki kez, sırayı atlayarak, iki sekmeden aynı anda): çift kayıt oluşmamalı, atlama reddedilmeli, ikinci istek 409 dönmeli.
2. Pakette olmayan mod için API/ekran isteği: 403 `mode_not_in_plan`, ekranda yükseltme mesajı, menüde gizli.
3. AIS/OpenSky anahtarı yok, 429 veya ağ kesik: uygulama çökmemeli, simülasyona/yeniden oynatmaya düşmeli, rozet doğru olmalı.
4. Karo harita yüklenemezse (internet yok): çevrimdışı vektör altlık devreye girmeli, demo bozulmamalı.
5. Mobilde (390×844) harita ekranın en az %45'inde görünür kalmalı; paneller alttan açılan çekmece olmalı (prototipte paneller tüm ekranı kaplıyordu, bu hata düzeltilecek).
6. Takip linki başka sevkiyatı, iç notları, fiyat/ücret bilgisini veya diğer firma verisini sızdırmamalı; tahmin edilemez token.
7. 180° boylamı geçen rota, kutup yakını enlem, `lat/lon` sınır dışı değerler.
8. Yüzlerce hareketli varlıkta tarayıcı donmamalı (konum yayını kısıtlı: görünür alan + saniyede en çok 1 güncelleme/varlık).

---

### Task 0: Branch, taban çizgisi, yedek

**Files:**
- Create: `docs/GECE_RAPORU_3.md`
- Create/Modify: `docs/prototip/` (Can'ın zip'i varsa açık halde)

- [ ] **Step 1:** `git status` temiz mi bak. `git branch --contains gece-2` ile `gece-2` main'e merge edilmiş mi kontrol et. Merge edilmemişse yeni branch'i `gece-2`'den, edilmişse `main`'den aç: `git switch -c deniz-hava-demiryolu <base>`. Main'e hiçbir şey merge etme.
- [ ] **Step 2:** `dotnet build` ve `dotnet test` çalıştır; sonuç (test sayısı) raporun başına yaz. Başarısız test varsa raporda not et, yeni işe başlamadan önce yalnızca önceden var olan hatayı düzelt.
- [ ] **Step 3:** `sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK='<repo>\backups\pre-freight.bak'"` ile yedek al (`backups/` `.gitignore`'da olsun).
- [ ] **Step 4:** Commit: `chore: freight branch baseline`.

### Task 1: Şema, scaffold, tohum veri

**Files:**
- Create: `scripts_v<N>_freight.sql`
- Modify: `KuryeOps.Web/Data/*` (scaffold çıktısı), `KuryeOpsDbContext.Custom.cs`
- Test: `KuryeOps.Tests/Freight/SeedTests.cs`

**Interfaces:**
- Produces (tablolar, hepsi `dbo`): `Locations(Id, Kind[Port|Airport|Station|Border], Code, Name, Country, Lat, Lon, GeofenceKm)`, `Carriers(Id, Mode, Name, Code)`, `TransportUnits(Id, Mode, Kind[Vessel|Flight|Train], Ref, Name, ExternalTrackId, CarrierId, IsSimulated)`, `Shipments(Id, MerchantId, Mode, ReferenceNo, TrackingToken, OriginLocationId, DestinationLocationId, CarrierId, TransportUnitId NULL, CargoDescription, Pieces, WeightKg, FreeDays, CurrentMilestoneSeq, Status, CreatedAt, RowVersion)`, `ShipmentLegs(Id, ShipmentId, Seq, FromLocationId, ToLocationId, TransportUnitId, PlannedDeparture, PlannedArrival, ActualDeparture, ActualArrival)`, `ShipmentEquipment(Id, ShipmentId, Kind[Container40HC|Container20|ULD|Wagon|Platform], Number, SealNo, WeightKg)`, `ShipmentDocuments(Id, ShipmentId, Kind[BL|HBL|AWB|HAWB|CIM|SMGS|Invoice], Number, IssuedAt)`, `MilestoneTemplates(Id, Mode, Seq, Code, NameTr, Source[Manual|Auto], AutoRule[None|PortCall|Departure|Arrival|BorderReached])`, `ShipmentMilestones(Id, ShipmentId, TemplateId, Status[Planned|Actual|Skipped], PlannedAt, ActualAt, Source[Manual|Auto|Api], RecordedByUserId NULL, Note, LocationId NULL)` benzersiz `(ShipmentId, TemplateId)`, `PositionSnapshots(Id, TransportUnitId, Lat, Lon, SpeedKmh, Heading, AltitudeFt NULL, RecordedAt, Source[Live|Sim])`, `ShipmentCharges(Id, ShipmentId, Kind[Demurrage|Detention|Handling], Amount, Currency, AccruedAt)`.
- Mevcut tablolara: `ApiKeys.Scopes NVARCHAR(200) NULL` (yoksa ekle), `Plans`/plan özellikleri: üç mod yetkisi.

- [ ] **Step 1:** Failing test `SeedTests.TemplatesExistForEveryMode`: üç mod için `MilestoneTemplates` dolu; deniz 11, hava 8, demiryolu 8 satır; her satırda `Seq` 1'den ardışık.
- [ ] **Step 2:** Scripti yaz. Şablon seed'i prototipteki `S.sea.ms`, `S.air.ms`, `S.rail.ms` listelerinin birebir karşılığıdır (hava kodları FWB, RCS, MAN, DEP, ARR, RCF, NFD, DLV; otomatik olanlar deniz: Pire/Valencia/Rotterdam varış → `PortCall`/`Arrival`; hava: ARR → `Arrival`; demiryolu: sınıra ulaştı → `BorderReached`, Bakü varış → `Arrival`). Lokasyon seed'i: İstanbul/Ambarlı, Pire, Valencia, Rotterdam, Mersin, İzmir limanları; IST, SAW, ESB, ADB, FRA, LHR, CDG, AMS, DXB havalimanları; Mersin, Konya, Ankara, Sivas, Kars, Ahılkelek (sınır), Tiflis, Bakü istasyonları (koordinatlar prototipteki dizilerden). Üç mod için birer demo sevkiyat (deniz BKG-24-08817, hava 235-4417 8821, demiryolu BT-5521) "Moda Kitabevi" mağazasına bağlı.
- [ ] **Step 3:** Yedekten sonra scripti çalıştır, iki kez çalıştırıp idempotent olduğunu doğrula, scaffold et, test geçsin.
- [ ] **Step 4:** Commit: `feat: freight schema and seed`.

### Task 2: Sevkiyat servisi ve kilometre taşı motoru

**Files:**
- Create: `KuryeOps.Web/Services/Freight/IShipmentService.cs`, `ShipmentService.cs`, `MilestoneEngine.cs`, `DemurrageCalculator.cs`, `GeofenceEvaluator.cs`
- Test: `KuryeOps.Tests/Freight/MilestoneEngineTests.cs`, `DemurrageTests.cs`, `GeofenceTests.cs`

**Interfaces:**
- Produces: `Task<Shipment> IShipmentService.CreateAsync(CreateShipmentRequest r, int merchantId)`; `Task<MilestoneResult> IShipmentService.RecordMilestoneAsync(int shipmentId, string code, MilestoneSource source, string? userId, string? note, DateTime? atUtc)` (`MilestoneResult` = `Recorded | AlreadyRecorded | OutOfOrder | NotAllowed`); `decimal DemurrageCalculator.Accrued(DateTime dischargedAtUtc, int freeDays, string equipmentKind, DateTime nowUtc)`; `bool GeofenceEvaluator.Inside(PositionSnapshot p, Location l)`.

- [ ] **Step 1:** Testler: `Records_next_milestone_in_sequence`, `Rejects_out_of_order`, `Second_identical_call_returns_AlreadyRecorded_without_duplicate_row` (Review Focus 1), `Merchant_staff_cannot_record`, `Recording_departure_marks_leg_ActualDeparture`, `Demurrage_zero_within_free_days_then_daily_rate` (demo oranı: 20 ft $45, 40 ft $75 günlük), `Geofence_port_15km_airport_8km_border_10km`.
- [ ] **Step 2:** Uygula. `RecordMilestoneAsync` tek transaction'da: sıra kontrolü, `(ShipmentId, TemplateId)` benzersizliği, `CurrentMilestoneSeq` güncelleme (RowVersion ile eşzamanlılık), webhook ve bildirim outbox'a yazma (mevcut outbox servisini kullan, olay adı `shipment.milestone.recorded`), kota sayacı yalnızca `CreateAsync`'te.
- [ ] **Step 3:** Testler geçsin, commit: `feat: shipment service and milestone engine`.

### Task 3: API v1 sevkiyatlar, API anahtarı kapsamları, paket yetkisi

**Files:**
- Create: `KuryeOps.Web/Controllers/Api/ShipmentsApiController.cs`, `Dtos/Freight/*.cs`
- Modify: API key doğrulama (kapsam kontrolü), `IFeatureGate` (mod yetkisi), Swagger açıklamaları
- Test: `KuryeOps.Tests/Api/ShipmentsApiTests.cs`

**Interfaces:**
- Produces uç noktalar (mevcut `/api/v1/orders` ile aynı kimlik doğrulama ve hız sınırı): `POST /api/v1/shipments`, `GET /api/v1/shipments/{ref}`, `GET /api/v1/shipments/{ref}/position`, `POST /api/v1/shipments/{ref}/milestones` gövde `{ "code": "DEP", "occurredAt": "...", "note": "..." }`. Kapsamlar: `shipments:read`, `shipments:write`, `milestones:write` (mevcut anahtarlar için varsayılan: orders kapsamı neyse onu bozma; yeni anahtarlar yeni kapsamlarla üretilir). Hata kodları: 401, 403 `mode_not_in_plan`, 403 `scope_missing`, 404, 409 `milestone_conflict`, 422 doğrulama.
- Consumes: Task 2 `IShipmentService`.

- [ ] **Step 1:** Testler: `Create_returns_201_with_tracking_url`, `Growth_key_can_create_sea_but_Starter_key_gets_403_mode_not_in_plan` (Review Focus 2), `Milestone_post_twice_second_is_409`, `Missing_scope_gets_403`, `Other_merchants_shipment_gets_404`.
- [ ] **Step 2:** Uygula; OpenAPI örnekleri (deniz/hava/demiryolu için birer curl) `/docs/api` sayfasına ekle; webhook gövdesine `mode`, `reference`, `milestone.code`, `trackingUrl` ekle, HMAC imzası aynı.
- [ ] **Step 3:** Mağaza panelinde API anahtarı üretme ekranına kapsam seçimi ekle; `/Entegrasyonum` sayfasına yeni uç noktaların örnek istekleri ve "hangi pakette hangi mod" tablosu.
- [ ] **Step 4:** Testler geçsin, commit: `feat: shipments api, key scopes, mode entitlements`.

### Task 4: Konum akışı soyutlaması, simülasyon, SignalR

**Files:**
- Create: `Services/Feeds/IPositionFeed.cs`, `SimulatedFeed.cs`, `ReplayFeed.cs`, `PositionCache.cs`, `FeedHub.cs`, `FeedHost.cs` (BackgroundService), `MilestoneAutoService.cs`
- Test: `KuryeOps.Tests/Feeds/*`

**Interfaces:**
- Produces: `interface IPositionFeed { string Name {get;} FeedKind Kind {get;} /* Live|Sim */ IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter f, CancellationToken ct); }`; `record PositionUpdate(string TrackId, TransportMode Mode, double Lat, double Lon, double SpeedKmh, double Heading, int? AltitudeFt, string? Label, DateTime AtUtc)`; `IPositionCache.Latest(TransportMode, BoundingBox)`, `IPositionCache.Get(trackId)`; `FeedHub` metotları `Subscribe(mode, bbox)` ve istemciye `positions(updates[])` (en çok saniyede 1 toplu gönderim, yalnızca abone olunan kutu, Review Focus 8). `MilestoneAutoService` her 5 sn: aktif sevkiyatlar için bağlı `TransportUnit`'in son konumunu `GeofenceEvaluator` ile değerlendirip otomatik kilometre taşlarını `Source=Auto` ile yazar.
- `SimulatedFeed`: prototipteki simülasyonun sunucu karşılığı (deniz hatları ve uçak büyük daire rotaları ve tren hatları; hız çarpanları deniz 1800×, hava 120×, demiryolu 900×; `Demo:SpeedFactor` ile ölçeklenir). Kargo taşıtları yalnızca ilgili "hareket" kilometre taşı işaretlendikten sonra hareket eder; demiryolunda sınırda "Gümrük serbest" işaretlenene kadar bekler (prototipteki `moving()` mantığı).

- [ ] **Step 1:** Testler: `Vessel_stays_in_port_until_departure_milestone`, `Rail_halts_at_border_until_customs_released`, `Auto_service_marks_PortCall_when_inside_geofence`, `Cache_returns_only_requested_bbox`, `Hub_throttles_to_one_batch_per_second` (sanal saat).
- [ ] **Step 2:** Uygula. Konfigürasyon `Feeds:Sea|Air|Rail` = `Simulated|Replay|Live`; varsayılan `Simulated`. `ReplayFeed`, `data/replay/*.json` dosyalarını (Task 11'de kaydedilecek) döngüsel oynatır; dosya yoksa `SimulatedFeed`'e düşer.
- [ ] **Step 3:** Testler geçsin, commit: `feat: position feeds, simulation, signalr hub, auto milestones`.

### Task 5: Mod kabuğu, temalar, harita motoru

**Files:**
- Create: `Views/Freight/_ModeShell.cshtml`, `wwwroot/css/modes.css` (+ `tokens.css` genişletme), `wwwroot/js/map/entity-layer.js`, `wwwroot/js/map/basemaps.js`, `wwwroot/js/map/offline-basemap.js`, `wwwroot/data/land.json`, `countries.json` (prototip zip'inden)
- Test: `KuryeOps.Tests/Web/FreightShellTests.cs`

**Interfaces:**
- Produces: `window.KoMap.create(elId, { mode, onSelect })` → `{ setEntities(list), select(id), flyTo(view), setShipmentRoute(path, progress) }`; varlık katmanı Leaflet `L.Layer` alt sınıfı, tek `<canvas>`, prototipteki `tri()` / `PLANE` Path2D çizimi, dönüş = hareket yönü, `devicePixelRatio` ölçekleme, ekran dışı varlıkları atlama.
- `basemaps.js`: karo hatası sayacı 8'i aşarsa `offline-basemap.js` (prototipteki land/countries vektör altlığı, Leaflet GeoJSON) devreye girer (Review Focus 4). OpenSeaMap ve OpenRailwayMap atıfları harita köşesinde.

- [ ] **Step 1:** Test: `Shell_renders_mode_theme_attribute_and_nav_for_entitled_modes_only`.
- [ ] **Step 2:** Uygula; üst gezinme `Deniz | Hava | Demiryolu` (yetkisi olmayan mod gizli), cam panel sınıfları, mod temaları `data-mode`. Mevcut kurye ekranlarına dokunma.
- [ ] **Step 3:** Commit: `feat: freight mode shell, themes, map engine`.

### Task 6: Deniz ekranı (Sefer Köprüsü)

**Files:**
- Create: `Controllers/SeaController.cs`, `Views/Sea/Index.cshtml`, `New.cshtml`, `wwwroot/js/sea.js`
- Test: `KuryeOps.Tests/Web/SeaPageTests.cs`

- [ ] **Step 1:** Testler: `Dispatcher_sees_milestone_buttons_MerchantStaff_does_not`, `Mark_departure_button_posts_and_returns_updated_state`, `New_booking_validates_required_fields_in_turkish`.
- [ ] **Step 2:** `/Deniz`: solda "Sevkiyatlarım" listesi (mobilde çekmece), sağ çekmecede seçili sevkiyat: booking no, HBL, konteyner no, serbest gün sayacı (`DemurrageCalculator`), kalan mesafe, kilometre taşı listesi (otomatik olanlarda "AIS" etiketi), birincil buton sıradaki manuel taş; altta liman-liman çizelge. `/Deniz/Yeni`: booking formu (gönderici, alıcı, yükleme/boşaltma limanı, konteyner tipi, ağırlık, HBL). "Gerçek gemiye bağla": canlı/simüle gemi listesinden seçim → `TransportUnit.ExternalTrackId`.
- [ ] **Step 3:** Commit: `feat: sea freight screen`.

### Task 7: Hava ekranı (Uçuş Tahtası, Flightradar tarzı)

**Files:**
- Create: `Controllers/AirController.cs`, `Views/Air/Index.cshtml`, `New.cshtml`, `wwwroot/js/air.js`
- Test: `KuryeOps.Tests/Web/AirPageTests.cs`

- [ ] **Step 1:** Testler: `Selecting_plane_returns_card_data_with_altitude_speed_progress`, `Our_flight_shows_awb_milestones_FWB_to_DLV`, `Dispatcher_can_post_DEP`.
- [ ] **Step 2:** `/Hava`: uçak simgeleri (sarı, seçili beyaz + halka), seçili uçuşun planlı rotası kesikli, kat edilen kısım düz; uçağa tıklayınca solda uçuş kartı (irtifa: kalkış/iniş aşamalarında rampa, seyirde 36.000 ft; hız; ilerleme çubuğu); sağda "Kargo uçuşları" AWB listesi; üstte arama (uçuş no, AWB, havalimanı kodu; sunucu tarafı basit arama). Havalimanı etiketleri yakınlaştırmaya göre görünür.
- [ ] **Step 3:** Commit: `feat: air freight screen`.

### Task 8: Demiryolu ekranı (Hat Şeması)

**Files:**
- Create: `Controllers/RailController.cs`, `Views/Rail/Index.cshtml`, `New.cshtml`, `wwwroot/js/rail.js`
- Test: `KuryeOps.Tests/Web/RailPageTests.cs`

- [ ] **Step 1:** Testler: `Reconsignment_changes_document_kind_from_CIM_to_SMGS`, `Customs_release_before_reconsignment_is_rejected`, `Wagon_table_lists_one_consignment_note_per_wagon`.
- [ ] **Step 2:** `/Demiryolu`: üstte hat şeması şeridi (CIM ve SMGS rejim bantları, istasyon düğümleri, sınır düğümü kare, tren ilerlemesi), haritada OpenRailwayMap katmanı ve rota, vagon tablosu (her vagon için ayrı senet), taşıma senedi kartı. "Yeniden konsinye" işaretlenince `ShipmentDocuments` kayıtları CIM→SMGS olarak yenilenir (`Kind` değişir, eski kayıt tarihçede kalır).
- [ ] **Step 3:** Commit: `feat: rail freight screen`.

### Task 9: Mobil çekmece ve duyarlı yerleşim

**Files:**
- Modify: `wwwroot/css/modes.css`, `sea.js`, `air.js`, `rail.js`
- Create: `wwwroot/js/bottom-sheet.js`
- Test: Playwright varsa `tests-e2e/mobile-layout.spec.*`, yoksa `KuryeOps.Tests/Web/MobileMarkupTests.cs` (işaretleme kontrolü)

**Sorun (Can ekran görüntüsüyle bildirdi):** 390 px genişlikte paneller ekranın tamamını kaplıyor, harita görünmüyor, hat şeması istasyon etiketleri üst üste biniyor.

- [ ] **Step 1:** Kabul ölçütleri (test veya ekran görüntüsü ile doğrula): 390×844'te harita yüksekliğinin ≥ %45'i her zaman görünür; sevkiyat paneli alttan açılan çekmece (3 durum: kapalı = başlık + birincil buton ≈ 96 px, yarım = %45, tam = %85; sürükle ve dokun); üst gezinme sıkışık (yalnızca mod adları, KuryeOps yazısı gizli); "Simülasyon ×N" rozeti çekmece başlığına taşınır; sağ üst çip, yakınlaştırma düğmeleri ve gelişmiş tablolar mobilde ikincil sekmeye alınır.
- [ ] **Step 2:** Hat şeması mobilde yatay kaydırılabilir tek satır; yalnızca geçerli, sonraki ve sınır istasyonunun etiketi görünür (etiket çakışması yok).
- [ ] **Step 3:** 390×844 ve 1440×900'de üç mod için ekran görüntüsü al, `docs/ekranlar/` altına kaydet, raporda hangilerinin eksik kaldığını yaz.
- [ ] **Step 4:** Commit: `feat: mobile bottom sheet and responsive freight screens`.

### Task 10: Müşteri takip sayfası (`/t/{token}`) sevkiyat desteği

**Files:**
- Modify: mevcut takip controller/view; Create: `Views/Tracking/_ShipmentTracking.cshtml`
- Test: `KuryeOps.Tests/Web/ShipmentTrackingTests.cs`

- [ ] **Step 1:** Testler: `Token_resolves_shipment_and_shows_milestones`, `Page_never_contains_charges_internal_notes_or_other_shipments` (Review Focus 6), `Unknown_token_gets_404_with_generic_message`.
- [ ] **Step 2:** Giriş gerektirmez; mod temalı cam görünüm, harita üzerinde taşıt ve rota, kilometre taşı çizelgesi, "SİMÜLASYON/CANLI" rozeti, mobilde tam ekran harita + alt çekmece. Sayfada demuraj ve ücret görünmez.
- [ ] **Step 3:** Commit: `feat: customer tracking page for freight shipments`.

### Task 11: Canlı akışlar (AIS, ADS-B, Finlandiya treni) ve kayıt

**Files:**
- Create: `Services/Feeds/AisStreamFeed.cs`, `OpenSkyFeed.cs`, `DigitrafficTrainFeed.cs`, `FeedRecorder.cs`, `scripts/record-feeds.ps1`
- Test: `KuryeOps.Tests/Feeds/LiveFeedParsingTests.cs`

**Interfaces:**
- `AisStreamFeed`: `wss://stream.aisstream.io/v0/stream` bağlantısı yalnızca sunucuda (tarayıcıdan bağlanma desteklenmiyor); abonelik mesajı API anahtarı + sınırlayıcı kutu (varsayılan Doğu Akdeniz + Marmara + Ege) + `FilterMessageTypes: ["PositionReport"]`; kopmada üstel geri çekilme.
- `OpenSkyFeed`: `GET https://opensky-network.org/api/states/all?lamin&lomin&lamax&lomax` en az 15 sn aralıkla; OAuth2 client-credentials varsa kullan, yoksa anonim; 429'da `Retry-After`'a uy; alan eşlemesi `[0]=icao24, [1]=callsign, [5]=lon, [6]=lat, [7]=baroAlt(m), [8]=onGround, [9]=velocity(m/s), [10]=trueTrack`.
- `DigitrafficTrainFeed`: `https://rata.digitraffic.fi/api/v1/train-locations/latest/` (CC BY 4.0, istekte `Digitraffic-User: KuryeOps-Okul-Projesi`), yalnızca "gerçek tren" demosu için, ekranda atıf.
- `FeedRecorder`: canlı akıştan 10 dakikalık kayıt alıp `data/replay/<mod>.json` yazar (Replay modu için).

- [ ] **Step 1:** Testler: `Parses_aisstream_position_report_sample`, `Parses_opensky_state_vector_sample`, `OpenSky_429_backs_off_and_marks_feed_degraded`, `Missing_api_key_falls_back_to_simulated_and_badge_says_SIMULASYON` (Review Focus 3). Örnek JSON'lar test klasöründe sabit dosya.
- [ ] **Step 2:** Uygula. Lisans notları: OpenSky araştırma/ticari olmayan kullanım içindir (ders projesi uygun, raporda belirt); AISStream beta ve garantisiz (raporda belirt). Gerçek ağa çıkan hiçbir test yok.
- [ ] **Step 3:** `docs/KANAL_KURULUMU.md`: Can'ın ücretsiz hesap açma adımları ve `dotnet user-secrets set "Feeds:AisStream:ApiKey" "..." --project KuryeOps.Web` komutları (anahtar değerleri boş bırakılır).
- [ ] **Step 4:** Commit: `feat: live feeds (ais, opensky, digitraffic) with fallback and recorder`.

### Task 12: Yapay zeka asistanı: yeni araçlar

**Files:**
- Modify: AI asistan araç kayıt sınıfı ve kural-tabanlı yedek; Create: `Services/Ai/FreightTools.cs`
- Test: `KuryeOps.Tests/Ai/FreightToolsTests.cs`

**Kural (değişmez):** AI kendi modelimiz değildir; mevcut `ILlmClient` / `AnthropicLlmClient` üzerinden harici API'ye gider. Yeni araçlar **salt okunur**, kilometre taşı yazamaz. Tüm araçlar mevcut AI eklenti yetkisi (`IFeatureGate`) arkasında; eklenti kapalı firmada araçlar ve ekrandaki asistan gizli.

**Interfaces:** `list_shipments(mode?, status?)`, `get_shipment(reference)`, `delayed_shipments()`, `demurrage_risk(daysAhead)` (serbest günü ≤ 2 kalan veya aşılmış ekipmanlar), `draft_customer_update(reference)` (yalnızca taslak metin döner, göndermez). Araç çıktıları yalnızca çağıran firmanın verisini içerir.

- [ ] **Step 1:** Testler (sahte `ILlmClient`): `Tool_calls_are_scoped_to_callers_merchant`, `Tools_hidden_when_ai_addon_off`, `Rule_based_fallback_answers_delayed_and_demurrage_questions_without_llm`, `Draft_does_not_send_anything`.
- [ ] **Step 2:** Uygula; her mod ekranına mevcut asistan penceresi (yarı saydan panel, mobilde çekmece sekmesi) eklenir. Örnek soru önerileri: "Bu hafta gecikmeli deniz sevkiyatları?", "Hangi konteynerlerde demuraj riski var?", "BT-5521 için müşteriye bilgilendirme taslağı yaz".
- [ ] **Step 3:** Commit: `feat: ai assistant freight tools`.

### Task 13: Demo betikleri, dokümanlar, rapor

**Files:**
- Create: `scripts/demo-shipment.ps1`, `docs/ekranlar/*`; Modify: `docs/ER_DIYAGRAMI.md`, `docs/TABLO_KULLANIMI.md`, `docs/DEMO_AKISI.md`, `docs/SUNUM_NOTLARI.md`, `docs/RAPOR_TASLAGI.md`, `docs/GUVENLIK.md`, `CLAUDE.md`

- [ ] **Step 1:** `scripts/demo-shipment.ps1 -Mode sea|air|rail`: API anahtarıyla `POST /api/v1/shipments` ve ardından `milestones` çağrıları; parametre ile anahtar okunur, betikte sabit anahtar yok.
- [ ] **Step 2:** Dokümanlar: tablo sayısını güncelle (yaklaşık 63), her yeni tablonun nerede kullanıldığını `TABLO_KULLANIMI.md`'ye yaz, `DEMO_AKISI.md`'ye üç modlu demo senaryosu (kurye akışından sonra "ve şimdi büyük lojistik": deniz → hava → demiryolu, firma kilometre taşlarını işaretler, müşteri linkinden izler), `SUNUM_NOTLARI.md`'ye 5 cümlelik hoca özeti güncellemesi, `GUVENLIK.md`'ye takip linki ve kapsam notları, `RAPOR_TASLAGI.md`'ye araştırma bölümü (DCSA Track & Trace, IATA Cargo-IMP/Cargo iQ FSU kodları, CIM/SMGS senedi, AIS/ADS-B kaynakları, lisans notları) ve kaynak listesi.
- [ ] **Step 3:** Commit: `docs: freight modes demo, tables, report`.

### Task 14: Son doğrulama

- [ ] **Step 1:** `dotnet build`, tüm testler, yetkilendirme matrisi testlerine yeni uç noktaları ve ekranları ekle (Dispatcher/Admin/MerchantStaff/Courier/anonim), mevcut `scripts/smoke-crawl.ps1`'i üç yeni sayfayı kapsayacak şekilde genişlet ve çalıştır.
- [ ] **Step 2:** `docs/GECE_RAPORU_3.md` içinde: tamamlanan task'lar, yapılamayanlar, Can'ın elle yapacakları (hesap anahtarları, 3 mod için 10 adımlık elle test listesi, mobil kontrol, `gece-2`/bu branch'in merge sırası), bilinen riskler.
- [ ] **Step 3:** Son commit. Push etme, main'e merge etme.
