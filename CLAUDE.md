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
Roller: Admin, Dispatcher, Courier, Customer.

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

## Veritabanı (37 tablo + 6 yeni)
- Filo: VehicleTypes, Vehicles, Couriers, CourierZones, Shifts, CourierShifts
- Müşteri: Customers, CustomerAddresses, Zones
- Sipariş: SlaPolicies, OrderStatuses, Orders, Deliveries, DeliveryEvents, FailureReasons
- Olay: IncidentTypes, Incidents, Compensations, Ratings, Notifications
- Ek: Merchants, Hubs, PackageTypes, OrderItems, PaymentMethods, Payments, Invoices, PricingRules, Coupons, CourierLocations, RoutePlans, RouteStops, VehicleMaintenance, FuelLogs, CourierDocuments, ReturnRequests, AuditLogs
- Yeni (müşteri portalı, tema, trafik): Products, ProductCategories, Carts, CartItems, SectorProfiles, TrafficSnapshots
Tam CRUD ekranı sadece ~10-12 çekirdek varlıkta. Sabit listeler için ortak "lookup" ekranı. Sistemin yazdığı tablolar salt okunur.

## Tasarım yönü
- Koyu zemin, tam ekran harita, buzlu cam paneller, alt zaman çizelgesi, ince ağırlıklı büyük rakamlar (font: Outfit). Vurgu rengi sektöre göre: kurye turuncu `#ff7a1a`, kargo mavi `#3b9cff`, gemi turkuaz `#19d3c5`.
- Sayfa geçişinde harita bulanıklaşır, ince yükleme çizgisi çıkar.
- Uygulama tarafında: Bootstrap 5 + özel CSS değişkenleri, Chart.js, Leaflet + OpenStreetMap (koyu katman).
- Hazır prototipler (sadece görsel referans, örnek veri):
  - Canlı harita: https://claude.ai/artifact/4hLJuPyfTiVeLigcbY7jEW
  - İlk taslak (beğenilmedi, yapay zeka kokuyor): https://claude.ai/artifact/HzPGne299geosWN6RoFv5M
- Referanslar: cam panelli filo/olay haritası ve gemi komuta ekranı. Birebir kopyalanmaz, sadece yön alınır.

## Sıradaki işler
1. Müşteri portalı ekran tasarımı (ürün, sepet, sipariş, takip).
2. Kurye mobil ve sipariş detayı ekranlarını yeni yöne taşıma.
3. ER diyagramı ve `scripts.sql` (DB-first: adlandırılmış kısıtlar, CHECK, indeks, seed).
4. Proje iskeleti, Identity + roller, CRUD, motor, panolar.
5. İsteğe bağlı: Docker, CI, Azure.
