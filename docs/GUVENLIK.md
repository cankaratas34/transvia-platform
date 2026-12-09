# Güvenlik

Bu belge KuryeOps'un yetki modelini, HTTP sertleştirmesini ve gece 2 (10 Aralık 2026) güvenlik incelemesinin bulgularını özetler.

## 1. Kimlik doğrulama

| Kanal | Yöntem | Not |
|---|---|---|
| Panel (Admin, Dispatcher, MerchantStaff, Courier) | ASP.NET Core Identity, çerez | Parola: rakam + büyük + küçük + özel karakter, en az 8. 5 hatalı denemede 5 dk kilit. 30 dk kayan oturum. |
| Mağaza API'si (`/api/v1`) | `X-Api-Key` başlığı | Veritabanında yalnızca SHA-256 özeti. Ham anahtar bir kez gösterilir. Başka mağazanın siparişi 404. |
| Müşteri takip bağlantısı (`/t/{token}`) | 256 bit rastgele token | Giriş gerektirmez; telefon ve adres göstermez; bozuk ve bilinmeyen token aynı 404. IP + token başına dakikada 60 istek. |
| Webhook (KuryeOps → mağaza) | HMAC-SHA256 imza | Mağaza imzayı doğrular, aynı `eventId`'yi ikinci kez işlemez. |

## 2. Yetki matrisi

Kural: her controller eylemi ya `[Authorize(Roles = ...)]` (veya API anahtarı şeması) ya da izin listesindeki `[AllowAnonymous]` taşır. `KuryeOps.Tests/AuthorizationMatrixTests.cs` bunu yansıma ile denetler; yeni bir korumasız eylem eklenirse test kırılır. Aşağıdaki tablo da aynı testte koddaki özniteliklerle karşılaştırılır; tablo ile kod ayrışırsa test kırılır.

İzin listeleri:
- Girişsiz: giriş sayfası, erişim reddi, hata sayfaları, müşteri takip sayfası (görünüm, veri, puan).
- Rol belirtmeden her girişli kullanıcı: yalnızca çıkış.

Tablo öznitelik düzeyindedir. Bunun üstüne eylem içinde ek kapsam vardır:
- MerchantStaff yalnızca kendi mağazasının siparişlerini, ürünlerini, bildirimlerini görür; başkasınınki 404.
- Yönetim ekranlarında hangi ekranın açık olduğu rol ve mağazaya göre `AdminRegistry` ile ayrıca denetlenir (Dispatcher ve MerchantStaff yalnızca kendilerine açık ekranları görür, diğerleri 403).
- Kurye yalnızca kendisine atanmış teslimatı görür; başkasınınki 404.

✓ = girebilir, ✗ = giremez (girişsiz: giriş sayfasına yönlenir ya da API'de 401; girişli: erişim reddi ya da API'de 403), anahtar = yalnızca `X-Api-Key` ile.

<!-- yetki-matrisi -->
| Uç nokta | Girişsiz | Admin | Dispatcher | MerchantStaff | Courier |
|---|---|---|---|---|---|
| `GET /Account/Login` | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /Account/Logout` | ✗ | ✓ | ✓ | ✓ | ✓ |
| `GET /Dashboard/Index` | ✗ | ✓ | ✓ | ✗ | ✗ |
| `GET /api/dashboard/overview` | ✗ | ✓ | ✓ | ✗ | ✗ |
| `GET /api/sla/open-count` | ✗ | ✓ | ✓ | ✗ | ✗ |
| `GET /Orders/Index` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `GET /Orders/Details/{id}` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `POST /Orders/Advance/{id}` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `POST /Orders/Assign/{id}` | ✗ | ✓ | ✓ | ✗ | ✗ |
| `GET /Notifications/Index` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `GET /Raporlar` | ✗ | ✓ | ✓ | ✗ | ✗ |
| `GET /Yonetim` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `POST /Yonetim/{key}/{id}/sil` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `GET /Yonetim/kurye-belgeleri/{id:int}/dosya` | ✗ | ✓ | ✓ | ✗ | ✗ |
| `GET /ApiKeys/Index` | ✗ | ✓ | ✗ | ✗ | ✗ |
| `GET /Firmalar` | ✗ | ✓ | ✗ | ✗ | ✗ |
| `POST /asistan/sor` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `POST /Sector/Select` | ✗ | ✓ | ✓ | ✓ | ✗ |
| `POST /Demo/Refresh` | ✗ | ✓ | ✗ | ✗ | ✗ |
| `GET /Courier` | ✗ | ✓ | ✗ | ✗ | ✓ |
| `POST /Courier/Delivery/{id:int}/Advance` | ✗ | ✓ | ✗ | ✗ | ✓ |
| `POST /api/courier/location` | ✗ | ✗ | ✗ | ✗ | ✓ |
| `GET /t/{token}` | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /t/{token}/puan` | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /api/v1/orders` | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/orders/{orderNo}` | anahtar | anahtar | anahtar | anahtar | anahtar |
<!-- /yetki-matrisi -->

Tüm eylemlerin tam listesi ve rol başına beklenen HTTP sonucu `scripts/smoke-crawl.ps1` ile gerçek uygulamada doğrulanır (`docs/QA_RAPORU.md`).

## 3. CSRF

- Panel formlarındaki her POST `[ValidateAntiForgeryToken]` taşır (`All_Post_Actions_Have_Antiforgery_Except_Api`).
- `/api/v1` çerez kullanmaz (API anahtarı), CSRF uygulanamaz; `[IgnoreAntiforgeryToken]`.
- Çerezle çalışan tek API (`POST /api/courier/location`) yalnızca `application/json` kabul eder: tarayıcı formu bu türü gönderemez, başka kökenden JSON isteği CORS ön kontrolüne takılır (CORS açık değil).

## 4. Bulgular (gece 2)

| # | Bulgu | Önem | Durum |
|---|---|---|---|
| 1 | `POST /Sector/Select` hiçbir yetki özniteliği taşımıyordu: girişsiz biri sektör çerezini değiştirebiliyordu (yalnızca görünüm; veri sızıntısı yok). | Düşük | Kapatıldı: Admin, Dispatcher, MerchantStaff, Customer. |
| 2 | Yönetim ekranları (`/Yonetim/...`) ve kurye belgesi indirme rol belirtmeden `[Authorize]` taşıyordu; rol denetimi yalnızca eylemin içindeydi. Bir eylemde denetim unutulsa kurye de girebilirdi. | Orta (savunma derinliği) | Kapatıldı: yönetim Admin/Dispatcher/MerchantStaff, belge Admin/Dispatcher; eylem içi denetim de duruyor. |
| 3 | `/api` altında gövde sınırı Kestrel varsayılanı 30 MB'tı; 2 MB gövde okunup doğrulanıyordu. | Düşük | Kapatıldı: 1 MB, Türkçe 413. |
