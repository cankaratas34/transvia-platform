# Tablo kullanım haritası

Her alan tablosunu hangi ekranın, servisin ya da API uç noktasının yazdığı ve okuduğu. Kaynak koddaki `db.<Tablo>` erişimleri ve yönetim kaynakları taranarak çıkarıldı, sonra elle doğrulandı (9 Aralık 2026). Identity tabloları (`auth` şeması) ayrıca: AspNetUsers, AspNetRoles, AspNetUserRoles, AspNetUserClaims (mağaza personelinin `merchant_id`'si) vb.

**Özet (17 Aralık 2026):** 71 alan tablosunun 67'si tam kullanımda, 2'si kısmen (Payments: yalnızca okunur örnek veri; ShipmentCharges: demuraj anlık hesaplanır), 2'si kullanılmıyor (Carts, CartItems). Gece maratonunda (9 Aralık 2026) Plans, Subscriptions, MerchantAddOns, UsageCounters; deniz-hava-demiryolu planında (10 Aralık 2026, `scripts_v5_freight.sql`) 11 yük tablosu; portal-kargo planında (17 Aralık 2026, `scripts_v6_portal_cargo.sql`) 6 kargo, 1 teklif ve 2 servis durumu tablosu eklendi.

| Grup | Tablo | Yazan | Okuyan / ekran | Durum |
|---|---|---|---|---|
| Filo | VehicleTypes | Yönetim › Araç tipleri | Araç formu, ETA hız katsayısı (TrafficService), rota planı hızı | Kullanılıyor |
| Filo | Vehicles | Yönetim › Araçlar | Kurye formu, kurye ekranı (araç tipi), takip sayfası | Kullanılıyor |
| Filo | Couriers | Yönetim › Kuryeler, IdentitySeeder (UserId bağı) | Otomatik atama, panel, kurye ekranı, simülasyon, rota planı | Kullanılıyor |
| Filo | CourierZones | Yönetim › Kuryeler (bölge seçimi) | Otomatik atama (bölge uygunluğu) | Kullanılıyor |
| Filo | Shifts | Yönetim › Vardiyalar | Kurye formu (bugünkü vardiya) | Kullanılıyor |
| Filo | CourierShifts | Yönetim › Kuryeler (bugünkü vardiya), demo verisi | Otomatik atama (vardiyada mı) | Kullanılıyor |
| Filo | VehicleMaintenance | Yönetim › Bakım kayıtları | Liste/ayrıntı | Kullanılıyor |
| Filo | FuelLogs | Yönetim › Yakıt kayıtları | Liste/ayrıntı | Kullanılıyor |
| Filo | CourierDocuments | Yönetim › Kurye belgeleri (dosya yükleme) | Güvenli indirme (`/Yonetim/kurye-belgeleri/{id}/dosya`) | Kullanılıyor |
| Müşteri | Customers | API `POST /api/v1/orders` (bul ya da oluştur) | Yönetim › Müşteriler (sipariş geçmişi), panel | Kullanılıyor |
| Müşteri | CustomerAddresses | API sipariş girişi | Takip haritası (varış noktası), ETA, rota planı | Kullanılıyor |
| Müşteri | Zones | Yönetim › Bölgeler | API (bölge eşleme), atama, tarife, trafik yedek katsayısı | Kullanılıyor |
| Sipariş | SlaPolicies | Yönetim › SLA politikaları | API (`slaCode`), söz verilen zaman, panel SLA rozeti | Kullanılıyor |
| Sipariş | OrderStatuses | Seed (sabit) | Durum makinesi, panel, takip | Kullanılıyor (sabit liste) |
| Sipariş | Orders | API, durum makinesi | Panel, takip, kurye ekranı, bildirim, webhook | Kullanılıyor |
| Sipariş | OrderItems | API (`items` dizisi; SKU ürünle eşlenir) | Sipariş ayrıntısı “Ürünler” kartı | Kullanılıyor |
| Sipariş | Deliveries | Atama, durum makinesi | Panel, kurye ekranı, takip, simülasyon, rota | Kullanılıyor |
| Sipariş | DeliveryEvents | Durum makinesi (her geçiş) | Sipariş zaman çizelgesi, takip “Hareketler”, panel | Kullanılıyor (salt sistem yazar) |
| Sipariş | FailureReasons | Yönetim › Teslim edilemedi nedenleri | Kurye ekranı “Teslim edilemedi”, iade talebi nedeni | Kullanılıyor |
| Sipariş | OrderStatusTransitions | Seed (`scripts_v2_api.sql`) | Durum makinesi kuralları (sektör + rol) | Kullanılıyor (sabit kural tablosu) |
| Olay | IncidentTypes | Yönetim › Olay tipleri (SLA kodları korumalı) | Olay formu, SLA izleme (`SLA_RISK`, `SLA_LATE`) | Kullanılıyor |
| Olay | Incidents | Yönetim › Olaylar, sipariş ayrıntısında “Olay bildir” | Tazminat formu | Kullanılıyor |
| Olay | Compensations | Yönetim › Tazminatlar | Liste/ayrıntı | Kullanılıyor |
| Olay | Ratings | Yalnızca demo seed (geçmiş teslimatlar) | Hiçbir ekran okumuyor (puan özelliği 20 Aralık 2026'da kaldırıldı) | Ölü tablo |
| Olay | Notifications | NotificationService (simüle e-posta/SMS) | `/Notifications` ekranı | Kullanılıyor (salt sistem yazar) |
| Olay | ReturnRequests | Durum makinesi (Returned’da otomatik) | Yönetim › İade talepleri (onay/ret) | Kullanılıyor |
| Ek | Merchants | Yönetim › Mağazalar | API anahtarı sahibi, ürünler, panel süzgeci | Kullanılıyor |
| Ek | Hubs | Yönetim › Merkezler | Kurye formu, harita, rota planı başlangıcı | Kullanılıyor |
| Ek | PackageTypes | Yönetim › Paket tipleri | API (`packageType`) | Kullanılıyor |
| Ek | PaymentMethods | Yönetim › Ödeme yöntemleri | Ödemeler listesi | Kullanılıyor |
| Ek | Payments | `scripts.sql` örnek verisi | Yönetim › Ödemeler (salt okunur) | Kısmen: gerçek ödeme akışı yok (mağaza tahsil eder) |
| Ek | Invoices | BillingService (Firmalar › "Ay faturasını oluştur", USD abonelik faturası); sipariş faturaları `scripts.sql` örnek verisi | Yönetim › Faturalar (salt okunur), Firmalar | Kullanılıyor (sipariş faturası üretimi yok) |
| Ek | PricingRules | Yönetim › Tarifeler | API teslimat ücreti hesabı | Kullanılıyor |
| Ek | Coupons | Yönetim › Kuponlar | API `couponCode` (UsedCount artar) | Kullanılıyor |
| Ek | CourierLocations | Kurye ekranı konum paylaşımı, simülasyon | Canlı harita, takip, atama (en yakın), rota | Kullanılıyor |
| Ek | RoutePlans | RoutePlanner (kurye ekranı açılınca) | Kurye ekranı, Yönetim › Kurye ayrıntısı | Kullanılıyor |
| Ek | RouteStops | RoutePlanner | Kurye ekranı “Önerilen durak sırası” | Kullanılıyor |
| Ek | AuditLogs | AuditService (yönetim ekranları, Firmalar paket/ek paket değişikliği, asistan soruları), demo seed | Yönetim › Denetim kayıtları | Kullanılıyor (salt sistem yazar) |
| Yeni | Products | Yönetim › Ürünler (mağaza personeli kendi mağazası) | API sipariş kalemleri (SKU eşleme) | Kullanılıyor |
| Yeni | ProductCategories | Yönetim › Ürün kategorileri | Ürün formu | Kullanılıyor |
| Yeni | Carts | — | — | **Kullanılmıyor.** Sepet DemoStore (mağaza sitesi) tarafında bellekte tutulur. Müşteri portalı kaldırılınca boşa çıktı; ileride mağaza sepeti senkronizasyonu / terk edilen sepet raporu için ayrıldı. |
| Yeni | CartItems | — | — | **Kullanılmıyor.** Carts ile aynı gerekçe. |
| Yeni | SectorProfiles | Yönetim › Sektör profilleri | Üst çubuk, renk/terimler (ITermService), durum kuralları | Kullanılıyor |
| Yeni | TrafficSnapshots | Seed (saatlik katsayılar) | TrafficService (ETA), harita yol renkleri | Kullanılıyor |
| API | ApiKeys | `/ApiKeys` (Admin), `provision-demo-store` komutu | API kimlik doğrulama (SHA-256 özeti) | Kullanılıyor |
| API | WebhookEndpoints | `/ApiKeys` (Admin) | WebhookDispatcher | Kullanılıyor |
| API | WebhookDeliveries | WebhookDispatcher / WebhookSenderService | `/ApiKeys` teslim geçmişi | Kullanılıyor (salt sistem yazar) |
| Paket | Plans | `scripts_v3_plans.sql` seed | PlanService (özellik kapısı, kota, hız sınırı), Firmalar karşılaştırma tablosu | Kullanılıyor |
| Paket | Subscriptions | Firmalar › paket değiştir (CompanyService) | PlanService, BillingService, Firmalar | Kullanılıyor (mağaza başına tek aktif) |
| Paket | MerchantAddOns | Firmalar › yapay zeka anahtarı (kim/ne zaman) | FeatureGate (`ai_assistant`), asistan çekmecesi, BillingService | Kullanılıyor |
| Paket | UsageCounters | QuotaService (sipariş, API çağrısı, asistan sorusu) | Firmalar kota çubuğu, BillingService (fazla kullanım), API `X-KuryeOps-Quota` başlığı | Kullanılıyor (salt sistem yazar) |
| Yük | Locations | `scripts_v5_freight.sql` seed (liman UN/LOCODE, havalimanı IATA, istasyon, sınır kapısı + çit yarıçapı) | Booking formları, rota (FreightRoutes), otomatik taş çiti (MilestoneAutoEvaluator), API kod doğrulama | Kullanılıyor (sabit liste) |
| Yük | Carriers | `scripts_v5_freight.sql` seed | Sevkiyat çekmecesi (taşıyıcı), API yanıtı, asistan `get_shipment` | Kullanılıyor (sabit liste) |
| Yük | TransportUnits | Seed; `POST /yuk/{mod}/{ref}/tasit` (gerçek AIS/ADS-B taşıta bağlama: ExternalTrackId) | FeedHost (simülasyon/canlı eşitleme), çekmece, uçak kartı, takip sayfası başlığı | Kullanılıyor |
| Yük | Shipments | ShipmentService: panel booking (`/Deniz/Yeni`, `/Hava/Yeni`, `/Demiryolu/Yeni`), `POST /api/v1/shipments`; durum/sıra MilestoneEngine ile | /Deniz, /Hava, /Demiryolu, `/t/{token}`, `GET /api/v1/shipments/{ref}`, asistan araçları, FeedHost | Kullanılıyor |
| Yük | ShipmentLegs | ShipmentService (ara liman / sınır kapısı bacakları, planlanan kalkış) | Rota ve duraklar, hat şeması, gecikme kuralı (asistan) | Kullanılıyor |
| Yük | ShipmentEquipment | ShipmentService (konteyner, ULD, vagon) | Çekmece, vagon tablosu, demuraj riski (asistan), API | Kullanılıyor |
| Yük | ShipmentDocuments | ShipmentService (HBL / AWB / CIM; yeniden konsinyede SMGS senedi, eskisi `SupersededAt`) | Vagon tablosu, rejim notu, API | Kullanılıyor |
| Yük | MilestoneTemplates | `scripts_v5_freight.sql` seed (mod başına sıra, elle/otomatik, çit kuralı) | MilestoneEngine (sıra atlama yok), ekran düğmeleri, webhook adı | Kullanılıyor (sabit kural tablosu) |
| Yük | ShipmentMilestones | ShipmentService.RecordMilestoneAsync: panel “işaretle”, `POST /api/v1/shipments/{ref}/milestones`, MilestoneAutoEvaluator (Auto) | Tüm yük ekranları, takip sayfası, `shipment.milestone` webhook'u, asistan | Kullanılıyor |
| Yük | PositionSnapshots | FeedHost (dakikada bir, bizim taşıtlarımızın son konumu; Live/Sim) | DbPositionLookup (önbellek boşken son konum) | Kullanılıyor (salt sistem yazar) |
| Yük | ShipmentCharges | — (uygulama yazmıyor) | — | **Kısmen**: demuraj DemurrageCalculator ile anlık hesaplanır (çekmece, API, asistan); tablo tahakkuk kaydı için şemada hazır |
| Kargo | CargoHubs | `scripts_v6_portal_cargo.sql` seed (şube, aktarma merkezi, depo) | /Kargo haritası, kargo formu (çıkış şubesi), kargocu ekranı | Kullanılıyor (sabit liste) |
| Kargo | DistributionZones | Seed (mahalle bazlı dağıtım bölgeleri) | Otomatik bölge ataması (CargoService), /Kargo bölge katmanı | Kullanılıyor (sabit liste) |
| Kargo | DistributionZoneAreas | Seed (ilçe + mahalle → bölge, tekil) | CargoService: adresten bölge bulma | Kullanılıyor (sabit liste) |
| Kargo | CargoCourierZones | `scripts/demo-cargo.sql` (kargocu kullanıcı ↔ bölge) | Kargocu kapsamı: yalnızca kendi bölgesinin kargoları (başka bölge 404) | Kullanılıyor |
| Kargo | CargoShipments | CargoService: `/Kargo` yeni kargo, durum düğmeleri, kargocu ekranı | /Kargo, /Kargo/Kargocu, `/t/{token}`, `/t?no=KG-…` | Kullanılıyor |
| Kargo | CargoEvents | CargoService (her durum geçişi) | Kargo ayrıntısı, takip sayfası süreç çizelgesi | Kullanılıyor (salt sistem yazar) |
| Site | QuoteRequests | `POST /Teklif` (açılış sitesi, CSRF + bal küpü + hız sınırı) | /Teklifler (Admin; durum: Yeni / İletişime geçildi / Kapandı) | Kullanılıyor |
| Durum | ServiceHealthSamples | ServiceHealthSampler (60 sn, 6 hizmet; 90 günden eskisi silinir) | /Durum, /Durum.json (erişilebilirlik, gün çubukları, 24 saat grafiği) | Kullanılıyor (salt sistem yazar) |
| Durum | ServiceIncidents | ServiceStatusRecorder (kesintide otomatik aç/kapat), /Durum/Duyurular (Admin) | /Durum güncel ve geçmiş olaylar | Kullanılıyor |

## Görünümler (view)

| Görünüm | Kullanım |
|---|---|
| vw_DailyDeliveryStats | DashboardService (harita alt şeridi) |
| vw_CourierLoad | DashboardService (kurye yük paneli) |
| vw_OrderSummary | **Kullanılmıyor** (raporlar LINQ ile hesaplanır; görünüm SQL tarafında ad-hoc sorgu için duruyor) |

## Notlar

- “Salt sistem yazar” tablolarda yönetim ekranı yalnızca okur; elle düzenleme izlenebilirliği bozardı.
- Payments ve Invoices için ödeme sağlayıcı entegrasyonu ve e-fatura kapsam dışı (raporda “ileride”). Ekranlar salt okunur listeler ve ayrıntıdır.
- Carts/CartItems şemada kaldı: tablo silmek (DROP) gece planında yasak; dürüstçe kullanılmıyor olarak işaretlendi.
