# QA raporu

Tarama: uygulama çalışırken `.\scripts\smoke-crawl.ps1`. Rotalar controller eylemlerinden yansıma ile çıkar (`crawl-plan` komutu, `Infrastructure/RouteCatalog.cs`); yeni bir eylem eklenince betik onu kendiliğinden gezer. Yalnızca GET atar, veri değiştirmez. Aşağıdaki bölüm her çalıştırmada yeniden yazılır.

<!-- tarama-başlangıç -->
## Tarama sonucu (2026-12-09 23:52)

Betik: `scripts/smoke-crawl.ps1`. 144 adres × 5 rol = 720 GET isteği. Beklenmeyen: **0**, 5xx: **0**, zaman aşımı: **0**, 2 sn üstü: **0**.

Beklenen değerler: `login` = giriş sayfasına yönlendirme, `denied` = erişim reddi sayfasına yönlendirme, `200|404` = örnek kayıt o role ait olmayabilir.

### Rol başına özet

| Rol | İstek | Uygun | En yavaş (ms) | En yavaş adres |
|---|---|---|---|---|
| anon | 144 | 144 | 129 | `/t/b74bf8acdbab2c6868ca584cb7256a4b510b5986fc507d0471712c2d342906d4` |
| Admin | 144 | 144 | 118 | `/api/dashboard/overview` |
| Dispatcher | 144 | 144 | 39 | `/Yonetim/olay-tipleri/1` |
| MerchantStaff | 144 | 144 | 23 | `/Yonetim/urunler` |
| Courier | 144 | 144 | 142 | `/Courier` |
<!-- tarama-bitiş -->

## Elle gezme ve hata durumları

## Açık konular
