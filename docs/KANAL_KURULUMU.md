# Canlı konum kanallarının kurulumu

Varsayılan olarak deniz, hava ve demiryolu ekranları **simülasyonla** çalışır ve rozet `SİMÜLASYON ×N` yazar. Bu belge, gerçek
gemi (AIS), uçak (ADS-B) ve tren konumlarını açmak için gereken ücretsiz hesapları ve ayarları anlatır. Anahtarlar **yalnızca**
`user-secrets` (ya da Docker'da `.env`) içinde tutulur; repoya hiçbir değer yazılmaz.

Bir kaynak çalışmazsa (anahtar yok, 429 kota, ağ kesintisi) ekran boş kalmaz: o mod simülasyona döner, rozet `SİMÜLASYON` olur,
rozetin üzerine gelince neden görünür. Canlı kaynak 2 dakika sonra (429'da sunucunun istediği süre sonra) yeniden denenir.

| Mod | Kaynak | Hesap | Rozet | Lisans / not |
|---|---|---|---|---|
| Deniz | AISStream.io (WebSocket) | Ücretsiz, anahtar şart | `CANLI · AIS` | Beta, garantisiz; bağlantı yalnızca sunucudan |
| Hava | OpenSky Network (REST) | İsteğe bağlı (anonim de çalışır, kota düşük) | `CANLI · ADS-B` | Araştırma / ticari olmayan kullanım (ders projesi uygun) |
| Demiryolu | Digitraffic (Finlandiya) | Gerekmez | `CANLI · Digitraffic` | CC BY 4.0, ekranda atıf; Türkiye trenleri her zaman simülasyon |

## 1. Deniz: AISStream

1. https://aisstream.io adresinde GitHub hesabıyla giriş yapın, **API Keys** sayfasında anahtar oluşturun.
2. Anahtarı kaydedin ve deniz modunu canlıya alın:

```powershell
dotnet user-secrets set "Feeds:AisStream:ApiKey" "<anahtarınız>" --project KuryeOps.Web
dotnet user-secrets set "Feeds:Sea" "Live" --project KuryeOps.Web
```

(`<anahtarınız>` yerine kendi anahtarınızı yazın; belge ve repo değer içermez.)

- Varsayılan izleme kutusu Doğu Akdeniz + Ege + Marmara'dır (`Feeds:AisStream:Boxes`, `[güney, batı, kuzey, doğu]`).
- Yalnızca `PositionReport` iletileri alınır. Bağlantı koparsa 1-2-4-8 sn arayla yeniden bağlanılır; art arda 4 başarısızlıkta simülasyona dönülür.

## 2. Hava: OpenSky Network

Anonim kullanımda ek ayar gerekmez:

```powershell
dotnet user-secrets set "Feeds:Air" "Live" --project KuryeOps.Web
```

Daha yüksek kota için https://opensky-network.org adresinde hesap açın, **Account → API Client** bölümünden bir istemci oluşturun:

```powershell
dotnet user-secrets set "Feeds:OpenSky:ClientId" "<istemci-kimliği>" --project KuryeOps.Web
dotnet user-secrets set "Feeds:OpenSky:ClientSecret" "<istemci-sırrı>" --project KuryeOps.Web
```

- İstekler arası süre `Feeds:OpenSky:IntervalSeconds` (varsayılan 60, en az 15). Günlük kredi sınırlıdır ve geniş kutu daha çok kredi harcar; anonim kotada aralığı uzun tutun.
- 429 yanıtında `X-Rate-Limit-Retry-After-Seconds` / `Retry-After` süresi kadar beklenir, o sürede rozet `SİMÜLASYON` gösterir.

## 3. Demiryolu: Digitraffic (Finlandiya)

Hesap gerekmez. İsteklerde `Digitraffic-User: KuryeOps-Okul-Projesi` kimliği gönderilir.

```powershell
dotnet user-secrets set "Feeds:Rail" "Live" --project KuryeOps.Web
```

Bu yalnızca "gerçek tren nasıl görünür" gösterimidir. Türkiye–Kafkasya hattındaki sevkiyat trenleri simülasyon olarak kalır ve sevkiyat takip sayfasının rozeti `SİMÜLASYON` yazar.

## 4. Sunum için kayıt (internet / anahtar yoksa)

```powershell
./scripts/record-feeds.ps1 -Mode air -Minutes 10      # data/replay/air.json
dotnet user-secrets set "Feeds:Air" "Replay" --project KuryeOps.Web
```

Kayıttan oynatmada rozet `KAYIT · ADS-B` yazar. Sevkiyatlarımızın taşıtları yine simülasyondur.

## 5. Docker

`.env` içinde `FEEDS_SEA/AIR/RAIL`, `AISSTREAM_API_KEY`, `OPENSKY_CLIENT_ID`, `OPENSKY_CLIENT_SECRET` (örnek: `.env.example`, değerler boş).

## Geri almak

```powershell
dotnet user-secrets remove "Feeds:Sea" --project KuryeOps.Web    # tekrar simülasyon
```
