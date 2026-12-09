# KuryeOps teslimat platformu tasarımı (onaylandı: 2026-12-09)

## Amaç ve neden
KuryeOps, mağazalara API ile bağlanan bir teslimat/lojistik platformudur (B2B). Ders projesinin canlı demosunda hoca şunu görecek: taslak mağaza sitesinden verilen sipariş API ile KuryeOps'a düşer, depoda hazırlanır, otomatik kuryeye atanır, kurye teslim eder; müşteri giriş yapmadan takip linkinden her adımı canlı izler. Amazon tarzı uçtan uca süreç takibi hedeflenir.

## Hedefler
- Mağaza sitesi (ayrı proje) yalnızca API anahtarı ile sipariş gönderir ve durum değişikliklerini webhook ile geri alır.
- Firma tarafı girişli: Admin, Dispatcher (kargo yetkilisi), MerchantStaff (mağaza yetkilisi), Courier.
- Müşterinin hesabı ve girişi yoktur. Tahmin edilemez token'lı takip linki (/t/{token}) vardır.
- Durum akışı veri ile tanımlıdır (sektör profiline bağlı geçiş tablosu); gemi/tren/uçak sonra yeni şablonla eklenir.
- Bildirimler (mail/SMS) simüle edilir, ekranda görünür.

## Hedef dışı
Gerçek SMS/mail, gerçek çok kiracılı izolasyon (raporda "ileride"), tren/gemi/uçak ekranları, ödeme/sepet/katalog (mağaza sitesinin işi).

## Kısıtlar
.NET 10, EF Core 10 Database-First, ayrı Identity context, ViewModel kullanımı, Türkçe arayüz, tek laptopta çalışma, sırlar repoda yok.

## Yaklaşımlar
- A (seçildi): API, mevcut web projesinde /api/v1 altında. Tek proje, laptopta kolay demo. Ödünleşim: ayrı ölçeklenmez (demo için önemsiz).
- B: ayrı API projesi. Daha temiz sınır ama iki servis ayağa kaldırma yükü.
- Mağaza sitesi ayrı küçük proje (KuryeOps.DemoStore), yalnızca API'yi çağırır.

## Kararlar
Aşamalar: Created → Preparing → Packed → Assigned → PickedUp → OnTheWay → Delivered; yan dallar Failed → Returned, Cancelled. Paketlendi olunca otomatik kurye atama. Her geçiş DeliveryEvents'e yazılır, bildirim ve webhook üretir. Webhook HMAC-SHA256 imzalı. API anahtarı hash'li saklanır, bir kez gösterilir.

## Builder'a bırakılanlar
Ekranların görsel ayrıntıları (mevcut koyu cam dili kullan), mevcut şemadaki kolon adlarına uyum.
