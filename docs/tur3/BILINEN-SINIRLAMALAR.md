# Bilinen sınırlamalar (yemek kuryesi ve Sıcak Sepet)

Dönem raporuna kopyalanacak kısa liste. Her madde 20 Aralık 2026'da kodda kontrol edildi.

## Ürün kapsamı

- Kurye yakınlık kontrolü yok. Kurye "Siparişi aldım" ve "Teslim ettim" düğmelerini restorana ya da müşteriye uzaklığından bağımsız olarak kullanabilir (`CourierWorkService.AdvanceAsync` mesafeye bakmaz).
- Teslimat doğrulaması yok. Teslimde kod, imza ya da fotoğraf istenmez.
- Ödeme yok. Sıcak Sepet sepeti tutar gösterir, tahsilat yapmaz. Yemek siparişi ödeme kaydı üretmez.
- Menü yönetim ekranı yok. Restoranlar ve menüler `docs/seed/yemek-seed.json` dosyasından yüklenir, panelde yalnızca okunur.
- Mesafe düz çizgi. Kurye konumu ve tahmini süre haversine mesafesi ve sabit hızla (`Yemek:CourierSpeedKmh`, varsayılan 25 km/sa) hesaplanır. Gerçek harita API'si, yol ağı ve trafik yemek hesabına girmez.
- İlk girişte zorunlu şifre değişimi yok. Kullanıcı şifresini `/Hesap` sayfasından isterse değiştirir.
- Kargo formunda satır içi araç ekleme yok. Kargo kaydında araç yalnızca listeden seçilir; araçlar `/Kargo/araclar` ekranından eklenir. Satır içi ekleme yalnızca yük (deniz, hava, demiryolu) formunda var.
- Eski panel metinlerinin bir kısmı yalnızca Türkçe. Örnek: kurye ekranının alt menüsü ("Teslimatlarım"), "Teslim edilemedi" paneli, "Hareketler" başlığı. Bu düzeltmede eklenen metinlerin hepsi TR ve EN.
- Puan ve yorum özelliği kaldırıldı. `Ratings` tablosu veritabanında duruyor ve kodda okunmuyor (ölü tablo). Demo seed'i bu tabloya hâlâ satır yazıyor.

## Bu düzeltmede bilerek bırakılanlar

- Operasyon haritasındaki (`/Panel` sipariş paneli) tahmini süre, yemek siparişinde de trafik katsayılı genel hesabı kullanıyor (`DashboardService`). Yemek hesabı takip sayfası, kurye ekranı, Yemek ekranı ve Sıcak Sepet'te kullanılıyor.
- Hazırlık süresi seçicisi 5-90 dakika gösterir. Sunucu doğrulaması 5-120 dakikayı kabul eder (API ile gelen değerler için).
- Dispatcher Yemek ekranında tüm restoranları görür. Ayrı bir restoran kapsamı yok.
- Geçmiş yemek siparişlerinin (seed geçmişi) "söz verilen" saatleri eski formülle kalır. Yeni formül yeni siparişlerde ve vitrin siparişlerinde geçerli.
- Veritabanındaki eski hareket notları ("Depoda hazırlanıyor", "Paketlendi") taşınmadı. Takip sayfası ve kurye ekranı yemek siparişinde bu notları yemek diliyle gösterir; ham not veritabanında olduğu gibi kalır.
- `/Teklif` formu aynı antiforgery yapısını kullanıyor. Sayfa açıkken başka sekmede giriş ya da çıkış yapılırsa 400 verebilir; bu düzeltmede yalnızca yeniden planlama formları ele alındı.
- `docs/seed/yemek-seed.json` depoda yok. Temiz bir klonda yemek seed testlerinin bir kısmı atlanır.

## Değerlendirilip listeden çıkarılan aday

- "Webhook kuyruğu bellekte": yanlış. Gönderimler `WebhookDeliveries` tablosuna yazılır, `WebhookSenderService` bu tablodan okur. Uygulama yeniden başlayınca bekleyen gönderimler kaybolmaz.

## Genel

- Gerçek çok kiracılı izolasyon yok. Tek veritabanı.
- Docker imajları bu makinede doğrulanmadı.
- Kurye canlılık bilgisi (`ICourierPresence`) bellekte tutulur. Tek sunucu için tasarlandı.
