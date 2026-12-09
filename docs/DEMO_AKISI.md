# KuryeOps demo akışı (hoca sunumu)

Uçtan uca senaryo: mağaza sitesi siparişi API ile gönderir → depoda hazırlanır → sistem kuryeyi otomatik atar →
kurye teslim eder; müşteri giriş yapmadan takip linkinden her adımı canlı izler, mağazaya imzalı webhook gider.
Bu akış 9 Aralık 2026'da baştan sona denendi; aşağıdaki çıktılar o denemeden.

## 0. Hazırlık (bir kez)

```powershell
# Parolalar repoda yok; user-secrets'ta durur. Görmek için:
cd KuryeOps.Web
dotnet user-secrets list        # SeedAdmin:Password (admin) ve SeedDemo:Password (magaza@, kargo@)

# Yoksa ayarlayın (rakam + büyük + küçük harf + özel karakter, en az 8):
dotnet user-secrets set "SeedAdmin:Password" "<parola>"
dotnet user-secrets set "SeedDemo:Password" "<parola>"
```

Veritabanı: `scripts.sql`, ardından `scripts_v2_api.sql` (ikisi de LocalDB'de `KuryeOpsDb`'ye, `sqlcmd -I -f 65001` ile).

## 1. Uygulamayı başlat

```powershell
dotnet run --project KuryeOps.Web --launch-profile http     # http://localhost:5005
```

Development ortamında açılışta örnek veri "şimdi"ye göre yenilenir (yoldaki, riskli, gecikmiş siparişler ve son 6 günün
geçmişi) ve kurye simülasyonu başlar (`appsettings.Development.json` → `Demo`). Sunum sırasında Admin olarak
Canlı harita'daki **Örnek veriyi yenile** düğmesi aynı işi yapar.

| Kullanıcı | Rol | Açılış |
|---|---|---|
| admin@kuryeops.local | Admin | Canlı harita; ek olarak Entegrasyon sekmesi |
| kargo@kuryeops.local | Dispatcher (kargo firması operasyonu) | Canlı harita, Siparişler |
| magaza@kuryeops.local | MerchantStaff, Moda Kitabevi'ne bağlı | Siparişler (yalnızca kendi mağazası) |

## 2. Mağazayı bağla (Admin → Entegrasyon)

1. **Yeni API anahtarı**: mağaza "Moda Kitabevi", ad "Demo mağaza sunucusu" → **Anahtar üret**.
   Anahtar (`ko_live_…`) yalnızca bu ekranda bir kez görünür; veritabanında SHA-256 özeti durur. Kopyalayın.
2. İsteğe bağlı **Yeni webhook adresi**: mağazanın durum bildirimlerini alacağı adres. Sır boş bırakılırsa üretilir ve bir kez gösterilir.
   Her istekte `X-KuryeOps-Signature: sha256=<HMAC>` başlığı gelir; adres çökükse 5 sn, 30 sn, 2 dk sonra yeniden denenir.

## 3. Mağaza sitesinden sipariş (API)

```powershell
.\scripts\demo-order.ps1 -ApiKey ko_live_... -Open
```

```
Sipariş:        KO-30346
Müşteri:        Deniz Yılmaz · Caferağa Mah., Moda Cd. No: 12, Kadıköy
Durum:          Created
Söz verilen:    2026-12-09T16:12:14
Idempotency-Key demo-e2e-1
Takip linki:    http://localhost:5005/t/b38a7a8c…
```

`-Open` takip sayfasını tarayıcıda açar; bu sekmeyi ikinci ekranda açık tutun (5 sn'de bir kendini günceller).

Gösterilebilecek kenar durumlar:
- Aynı `-IdempotencyKey` ile tekrar çalıştırın → yeni sipariş açılmaz: `KO-30346 (aynı Idempotency-Key: mevcut sipariş döndü)`.
- `-ApiKey ko_live_yanlis` → `HTTP 401: {"title":"Kimlik doğrulanamadı", "detail":"API anahtarı geçersiz veya devre dışı."}`.
- Takip linkinde bir harfi değiştirin → "Takip bağlantısı bulunamadı" (404; var olmayan ile başkasınınki ayırt edilmez).

## 4. Depo (magaza@kuryeops.local → Siparişler)

| Adım | Kim | Takip sayfası |
|---|---|---|
| Sipariş API ile geldi | API | Alındı · "Tahmini teslim 16:12" |
| **Depoda hazırlanıyor** düğmesi | magaza@ | Hazırlanıyor |
| **Paketlendi** düğmesi | magaza@ | Paketlendi → aynı saniyede **Kuryeye atandı**, kurye "Emre K." |

Paketlendi'ye geçince sistem kuryeyi otomatik atar (bölge, vardiya, kapasite, yük, uzaklık). Uygun kurye yoksa sipariş
"Paketlendi" kalır, listede **Atama bekliyor** rozeti çıkar ve 30 sn'de bir yeniden denenir.

Mağaza kullanıcısı yalnızca kendi siparişlerini görür; başka mağazanın sipariş adresini elle yazarsa 404 alır.
Entegrasyon sayfası ve kurye atama ona kapalıdır.

## 5. Teslimat (kargo@kuryeops.local → Siparişler)

| Adım | Kim | Takip sayfası |
|---|---|---|
| **Kurye teslim aldı** düğmesi | kargo@ | Yolda adımı, büyük "10 dk içinde kapında", haritada kurye ve rota |
| Kurye yola çıkar | simülasyon | Yolda; kurye işareti 5 sn'de bir ilerler, rota çizgisi kısalır |
| Kurye adrese varır | simülasyon (durum makinesi, kurye rolüyle) | **Teslim edildi** |

Simülasyon kuryeyi OSRM rotası boyunca 8 kat hızlı ilerletir (`Demo:SpeedMultiplier`); denemede Yolda → Teslim 70 sn sürdü.
Dispatcher kurye değiştirebilir (Kuryeye atandı aşamasında, "Kuryeyi değiştir"), değişiklik çizelgeye notla yazılır.

Geçersiz ya da eskimiş işlem: iki sekmede aynı siparişi açıp birinde ilerletin, diğerinde eski düğmeye basın →
"… durumundaki sipariş … durumuna geçirilemez." uyarısı; durum değişmez, olay yazılmaz (JSON istemcide 409).

## 6. Sonuçları göster

**Siparişler → KO-30346 → Süreç çizelgesi** (yapan ve not ile):

```
15:42:14  Alındı               API                    Mağaza API'si ile alındı
15:42:32  Depoda hazırlanıyor  magaza@kuryeops.local
15:42:33  Paketlendi           magaza@kuryeops.local
15:42:34  Kuryeye atandı       System                 Otomatik atama
15:42:36  Kurye teslim aldı    kargo@kuryeops.local
15:42:37  Yolda                Simülasyon             Yola çıktı (simülasyon)
15:43:47  Teslim edildi        Simülasyon             Teslim edildi (simülasyon)
```

**Bildirimler**: müşteriye giden e-posta ve SMS'ler (gönderim simüle; "Simüle" durumu). Denemede 4 aşamada 8 mesaj:
Siparişiniz alındı, Kurye siparişinizi teslim aldı, Siparişiniz yolda, Siparişiniz teslim edildi. Metinlerde takip linki ve tahmini saat var.

**Webhook**: `WebhookDeliveries` tablosunda 7 gönderim, 7'si ilk denemede başarılı; mağaza tarafında 7 imzanın 7'si doğrulandı
(Created, Preparing, Packed, Assigned, PickedUp, OnTheWay, Delivered).

## Sorun giderme

- Harita boşsa: internet bağlantısı (karolar Esri'den, Leaflet unpkg'den gelir). Rota OSRM'ye ulaşamazsa düz kesikli çizgiye düşer.
- Giriş olmuyorsa: `dotnet user-secrets list` ile parolaları kontrol edin; demo kullanıcıları ancak `SeedDemo:Password` tanımlıyken oluşur.
- Saatler tutmuyorsa: Admin → Canlı harita → **Örnek veriyi yenile**.
