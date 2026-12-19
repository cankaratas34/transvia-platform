# Güvenlik

Bu belge KuryeOps'un yetki modelini, HTTP sertleştirmesini ve gece 2 (10 Aralık 2026) güvenlik incelemesinin bulgularını özetler.

## 1. Kimlik doğrulama

| Kanal | Yöntem | Not |
|---|---|---|
| Panel (Admin, Dispatcher, MerchantStaff, Courier) | ASP.NET Core Identity, çerez | Parola: rakam + büyük + küçük + özel karakter, en az 8. 5 hatalı denemede 5 dk kilit. 30 dk kayan oturum. |
| Mağaza API'si (`/api/v1`) | `X-Api-Key` başlığı | Veritabanında yalnızca SHA-256 özeti. Ham anahtar bir kez gösterilir. Başka mağazanın siparişi 404. |
| Müşteri takip bağlantısı (`/t/{token}`) | 256 bit rastgele token | Giriş gerektirmez; telefon ve adres göstermez; bozuk, bilinmeyen ve iptal edilmiş sevkiyat token'ı aynı 404. IP + token başına dakikada 60 istek (veri ucu). Sipariş değilse aynı adres deniz/hava/demiryolu sevkiyatını gösterir (§3b). |
| Webhook (KuryeOps → mağaza) | HMAC-SHA256 imza | Mağaza imzayı doğrular, aynı `eventId`'yi ikinci kez işlemez. |

## 2. Yetki matrisi

Kural: her controller eylemi ya `[Authorize(Roles = ...)]` (veya API anahtarı şeması) ya da izin listesindeki `[AllowAnonymous]` taşır. `KuryeOps.Tests/AuthorizationMatrixTests.cs` bunu yansıma ile denetler; yeni bir korumasız eylem eklenirse test kırılır. Aşağıdaki tablo da aynı testte koddaki özniteliklerle karşılaştırılır; tablo ile kod ayrışırsa test kırılır.

İzin listeleri:
- Girişsiz: giriş sayfası, erişim reddi, hata sayfaları, müşteri takip sayfası (görünüm, veri), API belgesi (`/docs/api`, `/openapi/v1.json`; paket fiyatları dışında veri yok).
- Rol belirtmeden her girişli kullanıcı: yalnızca çıkış.

Tablo öznitelik düzeyindedir. Bunun üstüne eylem içinde ek kapsam vardır:
- MerchantStaff yalnızca kendi mağazasının siparişlerini, ürünlerini, bildirimlerini görür; başkasınınki 404.
- Yönetim ekranlarında hangi ekranın açık olduğu rol ve mağazaya göre `AdminRegistry` ile ayrıca denetlenir (Dispatcher ve MerchantStaff yalnızca kendilerine açık ekranları görür, diğerleri 403).
- Kurye yalnızca kendisine atanmış teslimatı görür; başkasınınki 404.

✓ = girebilir, ✗ = giremez (girişsiz: giriş sayfasına yönlenir ya da API'de 401; girişli: erişim reddi ya da API'de 403), anahtar = yalnızca `X-Api-Key` ile.

<!-- yetki-matrisi -->
| Uç nokta | Girişsiz | Admin | Dispatcher | MerchantStaff | Courier | SeaOperator | AirOperator | RailOperator | CargoOperator | CargoCourier | RestaurantStaff |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `GET /Account/Login` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /Account/Logout` | ✗ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /Dashboard/Index` | ✗ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /api/dashboard/overview` | ✗ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /api/sla/open-count` | ✗ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Orders/Index` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Orders/Details/{id}` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Orders/Advance/{id}` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Orders/Assign/{id}` | ✗ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Notifications` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Notifications/okundu` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Panel` | ✗ | ✓ | ✓ | ✓ | ✗ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |
| `GET /Orders/Yeni` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Orders/Yeni` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /YenidenPlanlama` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /YenidenPlanlama/{id:int}/onayla` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /YenidenPlanlama/{id:int}/reddet` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Raporlar` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Raporlar/csv/{code}` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Raporlar/zip` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Yonetim` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Yonetim/{key}/{id}/sil` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Yonetim/kurye-belgeleri/{id:int}/dosya` | ✗ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /ApiKeys/Index` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Entegrasyonum` | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /DemoKontrol` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /DemoKontrol/seed-yukle` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /DemoVerisi` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Entegrasyonum/gonderim/{id:long}/yeniden` | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /docs/api` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /Firmalar` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Firmalar/yeni` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Firmalar/yeni` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /asistan/sor` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Demo/Refresh` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Courier` | ✗ | ✓ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Courier/Delivery/{id:int}/Advance` | ✗ | ✓ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /api/courier/location` | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /t/{token}` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /api/v1/orders` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/orders/{orderNo}` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /Deniz` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /yuk/{mode}/{reference}/tas` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `POST /yuk/{mode}/{reference}/geri-al` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `POST /yuk/rail/{reference}/durak` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `POST /api/v1/shipments` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /Hava` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ |
| `GET /Demiryolu` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ |
| `GET /Deniz/Yeni` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Deniz/Yeni` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /yuk/{mode}/liste` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `GET /yuk/{mode}/{reference}/panel` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `GET /yuk/{mode}/{reference}/veri` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `GET /yuk/air/ucak/{trackId}` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ |
| `GET /yuk/sea/limanlar` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /yuk/sea/liman/{code}` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /yuk/air/havalimani/{code}` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ |
| `GET /yuk/{mode}/tasitlar` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `POST /yuk/{mode}/{reference}/tasit` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `POST /yuk/{mode}/tasit/yeni` | ✗ | ✓ | ✗ | ✓ | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |
| `GET /t/{token}/data` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /api/v1/shipments/{reference}` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `POST /api/v1/shipments/{reference}/milestones` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/shipments/{reference}/position` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /Kargo` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ |
| `POST /Kargo/Yeni` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ |
| `POST /Kargo/{id:int}/durum` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ |
| `GET /Kargo/araclar` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ |
| `GET /Kargo/araclar/{id:int}` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ |
| `GET /Kargo/harita` | ✗ | ✓ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✓ | ✓ | ✗ |
| `GET /Kargo/Kargocu` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ |
| `GET /Kargo/Kargocu/kargo/{id:int}` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ |
| `POST /Kargo/Kargocu/kargo/{id:int}/durum` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ | ✗ |
| `GET /` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /dil/{lang}` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /t` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /Teklif` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /Teklif/Tesekkurler` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /Hesap` | ✗ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /Hesap/uyelik` | ✗ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /Hesap/sifre` | ✗ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /Hesap/firma` | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Teklifler` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Teklifler/{id:int}/durum` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Durum` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /Durum.json` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /Durum/Duyurular` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Durum/Duyurular` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `POST /Durum/Duyurular/{id:int}` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /Yemek` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `POST /Yemek/{no}/kabul` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `POST /Yemek/{no}/kurye-adina` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `POST /Yemek/{no}/reddet` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `GET /Yemek/csv` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `GET /Yemek/Yeni` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `POST /Yemek/Yeni` | ✗ | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ |
| `POST /DemoKontrol/seed-yemek` | ✗ | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ | ✗ |
| `GET /api/v1/food/districts` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/food/restaurants` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/food/restaurants/{code}` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/food/customers/{email}` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `POST /api/v1/food/orders` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/food/orders/{trackingNo}` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
| `GET /api/v1/food/orders` | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar | anahtar |
<!-- /yetki-matrisi -->

`POST /Yemek/{no}/kurye-adina` ("Kurye adına" adımı): öznitelik düzeyinde `/Yemek` ile aynıdır; eylem ayrıca sunucuda yalnızca Admin, Dispatcher ve platform yöneticisini (`company_manager` claim'li firma kullanıcısı) kabul eder. Restoran personeli ve firmanın diğer kullanıcıları 404 alır, düğme de çizilmez. Her adım AuditLogs'a "kurye adına" notu, kullanıcı ve kurye adıyla yazılır.

Tüm eylemlerin tam listesi ve rol başına beklenen HTTP sonucu `scripts/smoke-crawl.ps1` ile gerçek uygulamada doğrulanır (`docs/QA_RAPORU.md`).

## 2b. Mod izolasyonu (Transvia)

Kural: Admin tüm taşıma modlarını görür; diğer her rol yalnızca kendi modunu. Tek kaynak `Services/Modes/ModeRoles`:

| Rol | Mod | Açılış sayfası |
|---|---|---|
| Admin | hepsi | `/Dashboard` |
| Dispatcher, Courier | Kurye | `/Dashboard`, `/Courier` |
| CargoOperator, CargoCourier | Kargo | `/Kargo`, `/Kargo/Kargocu` |
| SeaOperator / AirOperator / RailOperator | Deniz / Hava / Demiryolu | `/Deniz`, `/Hava`, `/Demiryolu` |
| MerchantStaff | firmanın paketindeki modlar (Kurye her pakette; Kargo, Deniz, Hava Growth'tan; Demiryolu Scale) | `/Orders` |

- Ekranlar `[Authorize(Policy = "Mode:{mod}")]` taşır (`ModePolicy`); `RouteCatalog` politikayı rol listesine çevirdiği için yukarıdaki matris bunu da sınar. Mod parametreli uç noktalar (`/yuk/{mode}/...`) eylem içinde `IModeAccess` ile denetlenir: modu kapsamayan rol 403 alır. TUR3 madde 8: firma kullanıcısı (MerchantStaff) kendi firmasının sevkiyatında taş işaretler, son adımı geri alır, taşıta bağlar ve demiryolu durak zamanlarını düzenler; başka firmanın sevkiyatı kapsam sorgusunda bulunmaz (404). Her adım AuditLogs'a yazılır.
- Firmaya bağlı kullanıcıda (merchant_id claim'i) modlar ayrıca paketle kesişir; paket dışı modda ekran 403 + yükseltme mesajı (`mode_not_in_plan`), API'de `403 mode_not_in_plan`.
- Menü (`_NavLinks`, mod kabuğu) yalnızca izinli modları çizer. Kilometre taşını yalnızca Admin ve modun operatörü işaretler.
- Kargocu yalnızca bağlı olduğu bölgelerin (`CargoCourierZones`) kargolarını listede ve haritada görür; başka bölgenin kargosu id ile istendiğinde 404 (varlığı sızdırılmaz). Kargocu yalnızca "Dağıtıma çıktı", "Teslim edildi", "Teslim edilemedi" durumlarını işler.
- Yapay zeka asistanı mod operatörlerine açılmaz (araçları modlar arasıdır); Dispatcher'ın yük araçları hata döner.
- Testler: `ModeIsolationTests` (rol × mod tablosu, gerçek isteklerle ekran/veri), `CargoPageTests`, `CargoServiceTests`.

## 3. CSRF

- Panel formlarındaki her POST `[ValidateAntiForgeryToken]` taşır (`All_Post_Actions_Have_Antiforgery_Except_Api`).
- `/api/v1` çerez kullanmaz (API anahtarı), CSRF uygulanamaz; `[IgnoreAntiforgeryToken]`.
- Çerezle çalışan tek API (`POST /api/courier/location`) yalnızca `application/json` kabul eder: tarayıcı formu bu türü gönderemez, başka kökenden JSON isteği CORS ön kontrolüne takılır (CORS açık değil).

## 2a. Yalnızca geliştirme ortamındaki uç noktalar

`/DemoKontrol/*` (olay simülatörü) ve `POST /Demo/Refresh` `[DevelopmentOnly]` ile işaretli. İstisna: `POST /DemoKontrol/seed-yukle` ve `GET /DemoVerisi` (`DemoSeedController`, "Demo verisini yükle") `[DemoSeedEnabled]` ile işaretli: Development'ta her zaman, başka ortamda yalnızca `Demo:EnableSeedButton=true` iken açık (varsayılan kapalı; kapalıyken herkes 404). Açıkken de yalnızca Admin. Development dışında `DevelopmentOnlyConvention` bu denetleyicilerin eylemlerini uç nokta tablosundan çıkarır: istek yetkilendirmeye bile ulaşmaz, anonim de Admin de **404** alır (401/302 dönseydi uç noktanın varlığı sızardı). Filtre ikinci kattır. Development'ta yalnızca Admin (anonim 401, diğer roller 403); testler `IncidentSimulatorTests.Endpoints_*`.

## 3a. Canlı güncelleme (SignalR)

Hub'lar denetleyici değildir; yetki matrisi testinin dışında kalırlar, kendi testleri `RealtimeTests`'tedir.

| Hub | Kim bağlanır | Ne alır |
|---|---|---|
| `/hubs/ops` | Admin (`ops` + tüm `mode:{mod}` grupları), Dispatcher (`ops`); Sea/Air/RailOperator yalnızca kendi `mode:{mod}` grubu; MerchantStaff yalnızca `merchant:{oturumdaki merchant_id}` grubu. Anonim 401; mağazasız personel ve kurye bağlantısı kapatılır; kargo rollerine 403. | `orderChanged` (sipariş no + durum), `courierMoved` ve `slaChanged` yalnızca `ops`'a; `shipmentChanged` (mod + referans) yalnızca o modun grubuna ve firmanın grubuna |
| `/hubs/track?token=…` | Girişsiz; token biçimi ve varlığı bağlanırken doğrulanır, bilinmeyen ya da bozuk token'da bağlantı kapatılır. | Yalnızca kendi token grubunun `trackingChanged` / `courierMoved` dürtüsü |

- İstemcinin çağırabileceği hub yöntemi yoktur: grup üyeliği sunucuda, oturumdan ya da bağlanırken verilen token'dan belirlenir; bağlantı sonradan başka gruba abone olamaz.
- Olay gövdesi veri taşımaz (telefon, adres, konum yok); sayfa veriyi zaten yetkisi denetlenen uç noktadan (`/t/{token}/data`, panel API'si) yeniden çeker.
- Takip grubunun adı token'ın SHA-256 özetidir; token sunucu belleğinde grup adı olarak dolaşmaz.
- Hub hatası durum değişikliğini bozmaz (`RealtimePublisher` hatayı günlüğe yazıp yutar); bağlantı yoksa sayfalar 5 sn yoklamaya döner.

## 3b. Yük taşımacılığı (deniz, hava, demiryolu)

- **Takip linki (sevkiyat):** görünüme ve `/t/{token}/data`'ya yalnızca `ShipmentTrackingView` gider (beyaz liste). Bu kayıtta referans, taşıt adı, liman / havalimanı / istasyon adları, rota, ilerleme ve taşların adı ile saati var. Firma, gönderici ve alıcı, yük tanımı, konteyner / HBL / AWB / senet numaraları, ücret ve demuraj, iç not, taş notu, taşı kimin işaretlediği ve dış referans yok. `ShipmentTrackingTests.Page_never_contains_charges_internal_notes_or_other_shipments` bunu sınar. Sayfa `noindex` ve `no-referrer`; işaretleme düğmesi ve panel bağlantısı yoktur.
- **Kapsam:** mağaza personeli yalnızca kendi firmasının sevkiyatlarını görür. Başka firmanın referansı panelde de API'de de 404 döner (varlığı sızdırılmaz). Kilometre taşını yalnızca Admin ve o modun operatörü (SeaOperator / AirOperator / RailOperator) işaretler (panel). API'de bunun için `milestones:write` kapsamı gerekir; aynı taş ikinci kez işaretlenir ya da sıra atlanırsa 409 döner.
- **Paket:** paketin kapsamadığı mod API'de `403 mode_not_in_plan` döner. Panelde menüde görünmez, adresi elle yazılırsa yükseltme ekranı 403 ile açılır.
- **Canlı akış anahtarları** (`Feeds:AisStream:ApiKey`, `Feeds:OpenSky:ClientId/ClientSecret`) yalnızca user-secrets'ta ya da Docker `.env`'de durur. Bağlantıyı sunucu kurar, anahtar tarayıcıya hiç gitmez. Dış kaynaklara yalnızca izleme kutusu ve proje adı (`Digitraffic-User`) gönderilir, kullanıcı ya da müşteri verisi gönderilmez. `/hubs/feed` yalnızca Admin, MerchantStaff ve yük modu operatörleri içindir. Her kullanıcı yalnızca izinli moduna (rol ∩ firma paketi) abone olabilir, mesajlar yalnızca görünür kutudaki taşıtları taşır.
- **Asistan araçları** (`list_shipments`, `get_shipment`, `delayed_shipments`, `demurrage_risk`, `draft_customer_update`) salt okunurdur ve çağıranın firmasıyla sınırlıdır. Modele iç not ve takip token'ı gitmez. Müşteri metni yalnızca taslaktır, gönderilmez. Araçlar ek paket kapısının arkasındadır.

## 4. HTTP başlıkları ve çerezler

`Infrastructure/SecurityHeaders.cs`, her yanıta (HTML, API, hata sayfaları) ekler. Test: `SecurityHeadersTests`.

| Başlık | Değer | Neden |
|---|---|---|
| `X-Content-Type-Options` | `nosniff` | Tarayıcı içerik türünü tahmin etmez (yüklenen belgeler). |
| `Referrer-Policy` | `strict-origin-when-cross-origin` | Takip bağlantısındaki token başka sitelere gönderilmez. |
| `X-Frame-Options` | `DENY` (takip sayfası dahil) | Tıklama kaçırma (clickjacking) engeli. CSP'de de `frame-ancestors 'none'`. |
| `Permissions-Policy` | `geolocation=()`, kurye sayfalarında `geolocation=(self)`; kamera, mikrofon, ödeme, USB kapalı | Konum izni yalnızca kurye ekranında istenebilir. |
| `Content-Security-Policy-Report-Only` | `default-src 'self'`; Leaflet için unpkg, yazı tipi için Google Fonts, karo sunucusu yapılandırmadan (`Map:Tiles`) | Rapor kipinde: sayfa kırılmaz, ihlal tarayıcıda raporlanır. |
| `Strict-Transport-Security` | Development dışında (`UseHsts`) | |

Çerezler (`CookiePolicy`): hepsi `HttpOnly` ve `SameSite=Lax`; Production'da `Secure` (yalnızca HTTPS). Development'ta HTTP üzerinden çalışabilsin diye `Secure` istekle aynı.

**CSP ihlal taraması (10 Aralık).** Tarayıcıda `securitypolicyviolation` olayı dinlenerek 4 rolün 175 sayfası (1440 ve 390 px) ile giriş, takip, erişim reddi ve 404 sayfaları gezildi: **ihlal 0**. Dinleyicinin çalıştığı, izinsiz bir alan adından resim yüklenerek doğrulandı. Sonraki adım: `'unsafe-inline'` betikleri (3 görünümde sayfa verisi) nonce'a taşıyıp CSP'yi zorlayıcı kipe almak.

## 5. Bağımlılıklar ve sırlar

- `dotnet list package --vulnerable --include-transitive` (10 Aralık): üç projede de bilinen açığı olan paket yok.
- `--deprecated`: yalnızca `xunit` 2.9.3 ("Legacy", alternatif `xunit.v3`). Güvenlik açığı değil, yalnızca test projesinde; geçiş ileriye bırakıldı.
- Sır taraması: 42 commit'in tamamında (`git log --all -p`) ve çalışma dizininde ham API anahtarı (`ko_live_`, `ko_growth_`, `ko_starter_`, `ko_scale_`), webhook sırrı (`whsec_`), Anthropic anahtarı, özel anahtar, parola içeren bağlantı dizesi aranadı: **bulgu yok**. Sırlar user-secrets'ta.
- Günlükler: müşteri telefonu, adresi, API anahtarı ya da token yazılmıyor. EF Core SQL günlüğünde parametre değerleri gizli (`EnableSensitiveDataLogging` kapalı). Yalnızca tohum demo hesaplarının e-postası açılışta yazılıyor (sistem hesapları).
- Bildirimler ekranı (simüle e-posta/SMS gönderim günlüğü) bir süre maskeliydi. Tur 3 (19 Aralık) kararı: firma kullanıcısı kendi müşterisinin telefonunu ve e-postasını panelde açık görür (sipariş detayı, bildirimler); kapsam `PanelScope` ile firmaya sınırlı, başka firmanın kaydı görünmez (`ContactVisibilityTests`). Herkese açık takip sayfası telefon ve e-posta hiç taşımaz. `PersonalDataMask` günlük ve ileride herkese açık yüzeyler için duruyor.

## 6. Bulgular (gece 2)

| # | Bulgu | Önem | Durum |
|---|---|---|---|
| 1 | `POST /Sector/Select` hiçbir yetki özniteliği taşımıyordu: girişsiz biri sektör çerezini değiştirebiliyordu (yalnızca görünüm; veri sızıntısı yok). | Düşük | Kapatıldı: Admin, Dispatcher, MerchantStaff, Customer. |
| 2 | Yönetim ekranları (`/Yonetim/...`) ve kurye belgesi indirme rol belirtmeden `[Authorize]` taşıyordu; rol denetimi yalnızca eylemin içindeydi. Bir eylemde denetim unutulsa kurye de girebilirdi. | Orta (savunma derinliği) | Kapatıldı: yönetim Admin/Dispatcher/MerchantStaff, belge Admin/Dispatcher; eylem içi denetim de duruyor. |
| 3 | `/api` altında gövde sınırı Kestrel varsayılanı 30 MB'tı; 2 MB gövde okunup doğrulanıyordu. | Düşük | Kapatıldı: 1 MB, Türkçe 413. |
| 4 | Güvenlik başlıkları yoktu (yalnızca belge indirmede `nosniff`). Takip sayfası başka bir sitede çerçeve içine alınabilirdi. | Orta | Kapatıldı: §4. |
| 5 | Çerez politikası yalnızca oturum çerezinde HttpOnly'ydi; Production'da `Secure` zorlanmıyordu. | Düşük | Kapatıldı: §4. |
| 6 | Bildirimler ekranında alıcının telefon ve e-postası açık. | Düşük (yetkili personel görüyordu) | Tur 3'te bilerek açıldı: firma yalnızca kendi müşterisini görür. |
| 7 | CSP zorlayıcı değil (rapor kipi, `'unsafe-inline'`). | Bilgi | Açık: nonce'a geçiş ileriye. |
| 8 | Leaflet unpkg CDN'den yükleniyor (internet gerektirir, SRI ile). | Bilgi | Açık: yerel kopya ileriye. |
