# Performans ölçümleri (Gece 2 / G9)

> **Önemli:** Bu sayılar bir dizüstü bilgisayarda, LocalDB (SQL Server Express) üzerinde, uygulama `Development` ortamında
> ve tek bir istemciden ölçüldü. Üretim ortamını temsil etmez; amaç darboğaz aramak ve değişikliklerin etkisini karşılaştırmaktır.
> Veri küçüktür (33 ile ~526 sipariş arası). Sayılar 10 Aralık 2026 gecesi alındı.

## Ortam

| | |
|---|---|
| Makine | AMD Ryzen 7 5800H, 8 çekirdek / 16 iş parçacığı, 15,4 GB RAM, Windows 11 |
| Veritabanı | LocalDB 17.0.4025.3 (SQL Server Express, 64 bit), aynı makinede |
| Uygulama | .NET SDK 10.0.401, `dotnet run --launch-profile http`, Development (canlı kurye simülasyonu, SLA izleyici, webhook gönderici açık) |
| İstemci | Aynı makineden; sayfa ölçümü Playwright `request` (oturumlu), yük testi `scripts/load-test.ps1` (PowerShell 5.1, HttpClient) |

## Araçlar

- **Yavaş sorgu günlüğü** (`Infrastructure/DbDiagnostics.cs`): EF Core komut yakalayıcısı. `Performance:SlowQueryMs` (varsayılan 200) üstündeki her komut `Yavaş sorgu: … ms` uyarısı olarak SQL metniyle (parametre değerleri olmadan) günlüğe yazılır.
- **İstek başına sorgu sayısı:** aynı yakalayıcı istek başına komut sayısını ve toplam veritabanı süresini tutar. Development'ta yanıtta `X-Db-Queries` ve `X-Db-Ms` başlıkları var; N+1 bu sayının listedeki satır sayısıyla büyümesinden anlaşılır.
- **Yük testi:** `scripts/load-test.ps1 -Count N -RatePerMinute R`. Siparişleri API'den `LOAD-<zaman>-<sıra>` ExternalRef ile gönderir, 429'da `Retry-After` kadar bekleyip yeniden dener, p50/p95/p99 ve hata oranını yazar. Temizlik: `scripts/load-test-cleanup.sql` (yalnızca aynı önekli siparişler ve onlara bağlı satırlar; kullanım sayacı geri alınır).
- **Sağlık:** `GET /health`. Veritabanı ve OSRM denetler. Development'ta ayrıntılı JSON, diğer ortamlarda yalnızca `Healthy` / `Degraded` / `Unhealthy`. OSRM kapalıysa `Degraded` (200) döner, çünkü uygulama düz çizgi yedeğiyle çalışır. Veritabanı kapalıysa 503.

## 1. Sayfa ve API süreleri

Her adres 1 ısınma ve 10 ölçüm. Medyan uçtan uca süre (ms), istek başına sorgu sayısı ve veritabanında geçen medyan süre (ms).

| Adres | Önce (33 sipariş) | Yüklü, indeks öncesi (~526) | Yüklü, indeks sonrası (~526) | Sorgu sayısı |
|---|---|---|---|---|
| `/api/dashboard/overview` | 11,4 (db 4,1) | 10,1 (db 4,8) | 8,5 (db 3,9) | 6 |
| `/api/dashboard/timeline` | 4,7 (db 0,7) | 5,1 (db 0,9) | 6,1 (db 2,0) | 1 |
| `/Orders` | 8,2 (db 1,1) | 15,8 (db 2,1) | 8,6 (db 1,7) | 1 |
| `/Raporlar` | 9,0 (db 1,6) | 12,2 (db 5,4) | 12,1 (db 6,4) | 2 |
| `/Notifications` | 7,8 (db 0,5) | 5,9 (db 1,4) | 6,1 (db 1,4) | 1 |
| `/Yonetim/olaylar` | 7,8 (db 0,7) | 5,0 (db 0,6) | 5,8 (db 0,8) | 2 |
| `/api/sla/open-count` | 3,4 (db 0,3) | 2,5 (db 0,2) | 3,0 (db 0,3) | 1 |
| `/t/{token}/data` | 6,5 (db 1,3) | 3,8 (db 0,8) | 4,6 (db 1,0) | 3-4 |
| `/t/{token}/data?route=true` | 6,2 (db 1,2) | 3,7 (db 0,8) | 3,9 (db 0,8) | 3-4 |

**Okuma:**
- Hiçbir istekte yavaş sorgu (200 ms üstü) yok; günlükte 0 uyarı.
- **N+1 yok:** sorgu sayısı veri 16 kat büyüyünce de sabit kaldı (sipariş listesi 200 satırı tek sorguda getiriyor).
- Bu ölçekte farklar 1-7 ms ve gürültü düzeyinde (aynı adresin en yüksek değeri bazen medyanın 2-4 katı). İndeksin etkisi asıl aşağıdaki mantıksal okuma sayılarında görülüyor.

## 2. İndeksler (`scripts_v4_indexes.sql`)

Tahmin yerine SQL Server'ın plan önbelleğinden (`sys.dm_exec_query_stats`) en çok mantıksal okuma yapan sorgular seçildi. "Eksik indeks" DMV'si LocalDB'de boş döndü. Değişiklikten önce yedek alındı: `%USERPROFILE%\KuryeOpsBackups\pre-g9-indexes.bak`. Betik iki kez çalıştırıldı (tekrar çalıştırılabilir). Ardından scaffold yapıldı; DbContext farkı yalnızca 3 `HasIndex` satırı.

| Sorgu | Sorun | Eklenen indeks | Ort. mantıksal okuma (önce → sonra) | Ort. SQL süresi |
|---|---|---|---|---|
| Panel zaman çizelgesi: bugünkü teslimat olayları | `DeliveryEvents.CreatedAt` indekssiz, tam tarama | `IX_DeliveryEvents_CreatedAt (CreatedAt) INCLUDE (DeliveryId, NewStatus)` | 2.144 → 23'ün altı (ilk 4'ten çıktı) | 1,36 ms → < 0,2 ms |
| Sipariş listesi: her sipariş için en son teslimat | `IX_Deliveries_OrderId` yalnızca OrderId: her satırda anahtar araması | `IX_Deliveries_Order_Latest (OrderId, DeliveryId DESC) INCLUDE (CourierId, Status, …)` | 2.739 → 2.061 | 9,01 ms → 2,79 ms |
| Kurye yükü (aktif teslimat sayısı) | `CourierId` ve `Status` ayrı indekslerde | `IX_Deliveries_Courier_Status (CourierId, Status)` | ölçülmedi (sorgu bu ölçekte ilk 8'e girmiyor; atama ve panel her turda saydığı için eklendi) | |
| Raporlar: dönemdeki siparişler + son teslimat | Küçük tablolara satır başına arama (~10 okuma/sipariş) | **eklenmedi** | 5.374 → 5.373 | ~7 ms |

Raporlar sorgusu bilerek bırakıldı: kalan okumalar küçük sabit tablolara (bölge, politika, durum, kurye) satır başına aramalardan geliyor. Geniş bir kapsayan indeks bu ölçekte yazma maliyetine değmez. Sipariş sayısı on binleri geçince `Orders (CreatedAt) INCLUDE (...)` yeniden ölçülmeli.

## 3. Yük testi (API ile sipariş alma)

`POST /api/v1/orders`, Moda Kitabevi (Growth paketi: dakikada 120 istek), tek istemci, sıralı istekler. Her sipariş tam iş akışından geçer: doğrulama, müşteri/adres eşleme, sipariş + teslimat + olay kaydı, kota sayacı, bildirim ve webhook kuyruğu.

| Koşu | Sipariş | Hedef hız | Sonuç | p50 | p95 | p99 | En yüksek | Hata oranı | 429 |
|---|---|---|---|---|---|---|---|---|---|
| 1 (plandaki koşu) | 200 | 100/dk (sınırın altında) | 200 × 201 | 19,5 ms | 23,1 ms | 41,5 ms | 335,7 ms* | %0 | 0 |
| 2 (sınırı aşan, betik hatalı) | 150 | 300/dk | 143 × 201, 7 × 429 | 11 ms | 14,1 ms | 22 ms | 28,6 ms | %4,67 | 24 |
| 3 (sınırı aşan, betik düzeltildi) | 150 | 300/dk | 150 × 201 | 11,3 ms | 14,6 ms | 22 ms | 41 ms | %0 | 1 (60 sn beklendi) |

\* İlk istek (ısınma: bağlantı havuzu, JIT). Koşu 1'in toplam süresi kaydedilmedi; JSON çıktısı o koşuda betik hatası yüzünden yazılamadı. Gecikme değerleri ekran çıktısından alındı.

**Okuma:**
- Sipariş alma tek istemcide p95 ≈ 15-25 ms; darboğaz uygulama değil, paketin dakikalık sınırı. Sınır doğru çalışıyor: 121. istek 429 + Türkçe ProblemDetails + `Retry-After: 60`.
- Koşu 2 bir **betik hatasını** gösterdi, sunucu hatasını değil. PowerShell 5.1 `Retry-After`'ı okuyamadığı için 60 yerine 1 sn bekledi ve 7 sipariş 3 denemeden sonra vazgeçti. Düzeltildikten sonra koşu 3'te hata %0.
- Bilinçli olarak ölçülmeyenler: eşzamanlı çok istemci, ağ gecikmesi, gerçek SQL Server, uzun süreli (soak) test. Webhook hedefi (DemoStore) kapalıydı; her sipariş için bir "bağlantı reddedildi" gönderimi kuyruğa girip yeniden denendi. Bu arka plan işi sipariş alma süresine dahil değil.

## 4. Temizlik

Yük testinin 493 siparişi (200 + 143 + 150) ve onlara bağlı teslimat, olay, bildirim ve webhook satırları `scripts/load-test-cleanup.sql` ile silindi. Test müşterisi de silindi ve kullanım sayacı geri alındı. G7'deki tek deneme siparişi KO-31190 da aynı şekilde temizlendi. Kullanıcının kayıtları (KO-30419, KO-30757, `deneme1` anahtarı) öncesi ve sonrası karşılaştırıldı: değişmedi. Sipariş sayısı yük testinden önceki 33'ten (KO-31190 dahil) 32'ye döndü.

## 5. Tekrar üretmek

```powershell
# 1) Uygulama
dotnet run --project KuryeOps.Web --launch-profile http
# 2) Yük testi (anahtar ekrana yazılmaz)
$env:KURYEOPS_API_KEY = "<mağaza API anahtarı>"
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/load-test.ps1 -Count 200 -RatePerMinute 100 -OutJson yuk.json
# 3) Temizlik (önek betiğin ilk satırında yazar)
sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -v Prefix="LOAD-20261210005319" -i scripts/load-test-cleanup.sql
# 4) Sağlık
curl http://localhost:5005/health
```
