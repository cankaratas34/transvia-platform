# Görev 2: Giriş akışı, ortak tasarım ve canlı harita paneli

Önce CLAUDE.md'yi oku. docs/harita_prototip.html görsel referanstır (koyu harita zemini, buzlu cam paneller, sektör profiline göre vurgu rengi, saat kaydırıcısı ile trafik). Birebir kopyalama, MVC view'larına uyarla.

## 1. Ortak düzen
- Views/Shared/_Layout.cshtml: Bootstrap 5 + wwwroot/css/site.css içinde CSS değişkenleri (--a vurgu rengi, --bg, --ink, --glass, --line). Font: Outfit (Google Fonts).
- Sektör profili seçici (Kurye, E-ticaret kargo, Gemi): SectorProfiles tablosundan okunsun. Seçim çerezde saklansın, vurgu rengi ve terimler (kurye/sürücü/gemi, sipariş/kargo/sevkiyat) buna göre değişsin. Terimler için bir ITermService yaz, view'larda sabit metin kullanma.
- Sayfa geçişinde yükleme animasyonu: tam ekran bulanık katman, altta ince akan çizgi (prototipteki #veil). Link tıklanınca açılsın, sayfa yüklenince kapansın. prefers-reduced-motion'a saygı duy.

## 2. Hesap
- AccountController: Login, Logout, AccessDenied, Register (sadece Customer rolü). ViewModel kullan, entity'yi doğrudan bind etme. ModelState hataları Türkçe olsun.
- Giriş sonrası rol yönlendirmesi: Admin ve Dispatcher -> /Dashboard, Courier -> /Courier, Customer -> /Portal.
- Giriş sayfası da aynı koyu cam tasarımda olsun.

## 3. Operasyon paneli (/Dashboard)
- Gerçek harita (prototipteki SVG çizim sadece görsel referanstır): tam ekran Leaflet, CARTO dark_all karoları, İstanbul merkezli. Anahtar veya kart gerektiren servis kullanma. Kurye rotaları OSRM public API ile gerçek yol geometrisi olarak çizilsin; OSRM yanıt vermezse düz çizgiye düş ve sayfa bozulmasın. Marker'lar CourierLocations ve Deliveries'ten, varış noktaları CustomerAddresses'ten gelsin. Harita CDN'den yüklenen Leaflet ile çalışsın.
- Sol cam panel: aktif teslimatlar (vw_CourierLoad ve Deliveries'ten). Sağ cam panel: seçili teslimat, tahmini varış, SLA durumu. Alt: saat kaydırıcısı. Paneller haritanın üstünde yarı saydam yüzer.
- Tahmini varış = Zones/TrafficSnapshots'tan saatlik TrafficFactor ile hesaplanır. Bu hesabı bir ITrafficService içinde yap (ileride gerçek API'ye bağlanabilsin).
- Veri JSON endpoint'lerinden gelsin (/api/dashboard/...), sayfa Razor ile gelsin.
- Sadece Admin ve Dispatcher erişsin ([Authorize(Roles = ...)]).

## Kurallar
- Gizli bilgileri koda ve repoya yazma.
- Her adımdan sonra dotnet build çalıştır, hata varsa düzelt, uyarıları temizle.
- Bitirince kısa bir özet ver: ne yapıldı, hangi kararları sen verdin, sonraki iş ne.
