# QA raporu

Tarama: uygulama çalışırken `.\scripts\smoke-crawl.ps1`. Rotalar controller eylemlerinden yansıma ile çıkar (`crawl-plan` komutu, `Infrastructure/RouteCatalog.cs`); yeni bir eylem eklenince betik onu kendiliğinden gezer. Yalnızca GET atar, veri değiştirmez. Aşağıdaki bölüm her çalıştırmada yeniden yazılır.

<!-- tarama-başlangıç -->
## Tarama sonucu (2026-12-17 16:21)

Betik: `scripts/smoke-crawl.ps1`. 177 adres × 10 rol = 1770 GET isteği. Beklenmeyen: **0**, 5xx: **0**, zaman aşımı: **0**, 2 sn üstü: **0**.

Beklenen değerler: `login` = giriş sayfasına yönlendirme, `denied` = erişim reddi sayfasına yönlendirme, `200|404` = örnek kayıt o role ait olmayabilir.

### Rol başına özet

| Rol | İstek | Uygun | En yavaş (ms) | En yavaş adres |
|---|---|---|---|---|
| anon | 177 | 177 | 151 | `/` |
| Admin | 177 | 177 | 345 | `/Demiryolu` |
| Dispatcher | 177 | 177 | 11 | `/api/dashboard/overview` |
| MerchantStaff | 177 | 177 | 194 | `/yuk/air/havalimani/ADB` |
| Courier | 177 | 177 | 43 | `/Courier` |
| SeaOperator | 177 | 177 | 7 | `/Durum` |
| AirOperator | 177 | 177 | 6 | `/Hava` |
| RailOperator | 177 | 177 | 7 | `/Demiryolu` |
| CargoOperator | 177 | 177 | 9 | `/Kargo` |
| CargoCourier | 177 | 177 | 27 | `/Kargo/Kargocu` |
<!-- tarama-bitiş -->

## Elle gezme ve hata durumları

**Tarayıcı ile gezme (Playwright + Chrome, 10 Aralık 00:00 civarı).** Her rol, taramada 200 beklenen tüm HTML sayfalarını 1440 ve 390 px'te açtı: Admin 124, Dispatcher 39, MerchantStaff 9, Courier 3, girişsiz 1 sayfa. Her sayfada JS hatası, konsol hatası, yatay taşma (sayfa dışına çıkan kutu) ve etiketsiz düğme arandı; sayfalardaki 541 yerel bağlantı ayrıca istendi.
- JS hatası 0, yatay taşma 0, etiketsiz düğme 0, kırık bağlantı 0.
- 44 konsol kaydının hepsi sayfanın kendi 404'ü: örnek kayıt (id 1) yok ya da salt okunur ekranın "yeni" formu kapalı. Beklenen davranış.

**Hata durumları (gerçek uygulamada curl ile).**

| Durum | Sonuç | Değişiklik |
|---|---|---|
| Bozuk JSON, yanlış tip (dizi) | 400, Türkçe ProblemDetails, alan adıyla | Yok (zaten doğruydu) |
| İçerik türü yok | 415 "Desteklenmeyen içerik türü" | Yok |
| 2 MB gövde (Content-Length ve chunked) | Önce 400 (gövde okunuyordu, Kestrel sınırı 30 MB). **Şimdi 413** "İstek gövdesi çok büyük / en fazla 1 MB" | `UseKuryeOpsApiBodyLimit`, test `Api_Body_Over_1MB_Gets_Turkish_413` |
| Olmayan sipariş (GET, iptal) | 404 "Sipariş bulunamadı" | Yok |
| Aynı anda iki geçiş | 409, biri kazanır | Yok (`Concurrent_Same_Transition_Only_One_Wins` zaten vardı) |
| Webhook adresi kapalı | Bağlantı hatası denemesi kaydedilir, 5 sn/30 sn/2 dk yeniden denenir, durum değişikliği beklemez | Yok (`Failed_Delivery_Is_Retried_With_Backoff_And_Does_Not_Throw`) |
| OSRM'e ulaşılamıyor / 503 / bozuk yanıt / zaman aşımı | Düz çizgi, panelde "OSRM yanıt vermedi" notu, takipte kesikli çizgi | `RouteService`'in testi yoktu: `RouteServiceTests` (6 test; mutasyonla kırmızıya döndüğü görüldü) |
| Harita karoları yüklenmiyor | Önce: siyah harita, hiçbir açıklama yok. **Şimdi** Türkçe uyarı: panelde alt durum satırında, takip ve kurye sayfalarında haritanın üstünde; karo gelince kaybolur | `map-tiles.js`; ekran: `docs/ekranlar/hata-karo-yok-*.png` |

**Gezerken bulunan ve düzeltilenler**
- Personel (Admin/Dispatcher) bir takip bağlantısını açınca personel menüsü, sektör seçici ve asistan müşteri sayfasının üstüne biniyordu (dünkü raporda açık olarak yazılmıştı). Takip sayfası artık her zaman müşteri düzeninde açılıyor (`ViewData["CustomerView"]`).
- Gece yarısına yakın saatlerde panelin zaman çizelgesindeki ilk etiket çizelgenin sol kenarından taşıyordu; etiketler artık kenardan yarım etiket genişliği içeride tutuluyor.

## Açık konular

- 390 px panelde alt durum satırı (trafik/rota kaynağı, karo uyarısı) kaydırılan panelin altında kalıyor; masaüstünde görünür. Küçük, ertelendi.
- Görünüm (Razor) düzeyinde otomatik test altyapısı yok; düzen düzeltmeleri ekran görüntüsüyle doğrulandı.

<!-- tarama-baÅŸlangÄ±Ã§ -->
## Tarama sonucu (2026-12-17 16:20)

Betik: `scripts/smoke-crawl.ps1`. 177 adres Ã— 10 rol = 1770 GET isteÄŸi. Beklenmeyen: **12**, 5xx: **0**, zaman aÅŸÄ±mÄ±: **0**, 2 sn Ã¼stÃ¼: **0**.

Beklenen deÄŸerler: `login` = giriÅŸ sayfasÄ±na yÃ¶nlendirme, `denied` = eriÅŸim reddi sayfasÄ±na yÃ¶nlendirme, `200|404` = Ã¶rnek kayÄ±t o role ait olmayabilir.

### Beklenmeyen sonuÃ§lar

| Rol | Adres | Beklenen | Gelen | ms |
|---|---|---|---|---|
| Admin | `/yuk/air/havalimani/{code}` | 200 | 404 | 28 |
| Admin | `/yuk/sea/liman/{code}` | 200 | 404 | 19 |
| SeaOperator | `/yuk/sea/liman/{code}` | 200 | 404 | 3 |
| AirOperator | `/yuk/air/havalimani/{code}` | 200 | 404 | 3 |
| AirOperator | `/yuk/sea/liste` | 200 | 403 | 1 |
| AirOperator | `/yuk/sea/tasitlar` | 200 | 403 | 1 |
| AirOperator | `/yuk/sea/BKG-24-08817/panel` | 200 / 404 | 403 | 1 |
| AirOperator | `/yuk/sea/BKG-24-08817/veri` | 200 / 404 | 403 | 0 |
| RailOperator | `/yuk/sea/liste` | 200 | 403 | 1 |
| RailOperator | `/yuk/sea/tasitlar` | 200 | 403 | 0 |
| RailOperator | `/yuk/sea/BKG-24-08817/panel` | 200 / 404 | 403 | 0 |
| RailOperator | `/yuk/sea/BKG-24-08817/veri` | 200 / 404 | 403 | 0 |

### Rol baÅŸÄ±na Ã¶zet

| Rol | Ä°stek | Uygun | En yavaÅŸ (ms) | En yavaÅŸ adres |
|---|---|---|---|---|
| anon | 177 | 177 | 187 | `/t/b74bf8acdbab2c6868ca584cb7256a4b510b5986fc507d0471712c2d342906d4` |
| Admin | 177 | 175 | 448 | `/Demiryolu` |
| Dispatcher | 177 | 177 | 25 | `/Yonetim/olaylar/yeni` |
| MerchantStaff | 177 | 177 | 172 | `/Deniz` |
| Courier | 177 | 177 | 44 | `/Courier` |
| SeaOperator | 177 | 176 | 7 | `/Durum` |
| AirOperator | 177 | 172 | 7 | `/Hava` |
| RailOperator | 177 | 173 | 7 | `/Demiryolu` |
| CargoOperator | 177 | 177 | 10 | `/Kargo` |
| CargoCourier | 177 | 177 | 28 | `/Kargo/harita` |
<!-- tarama-bitiÅŸ -->
