# Sunum hazırlığı

`docs/tur3/sunum-hazirlik.ps1`, demo veritabanını tek komutla temiz ve taze duruma getirir. Bu belge sunum sabahı izlenecek adımları ve betiğin ne yaptığını anlatır.

## Sunum sabahı

Sunumdan **10–15 dakika önce** başlayın. Bütün iş 1 dakikadan kısa sürer.

1. Transvia ve Sıcak Sepet pencerelerini kapatın. Betik, açık bir uygulama görürse durur.
2. Depo kökünde bir PowerShell penceresi açın:
   ```powershell
   cd C:\Users\Can\Desktop\KuryeOps-toplu
   ```
3. Önce yalnızca planı görün. Bu adım hiçbir şeyi değiştirmez:
   ```powershell
   powershell -ExecutionPolicy Bypass -File docs\tur3\sunum-hazirlik.ps1
   ```
4. Planı onaylıyorsanız çalıştırın:
   ```powershell
   powershell -ExecutionPolicy Bypass -File docs\tur3\sunum-hazirlik.ps1 -Evet
   ```
5. Çıktının sonunda şunları görmelisiniz:
   - `kurye vitrini: 8 sipariş taze`
   - `korunan kayıtlar yerinde`
   - `vitrin: 6 sipariş, durumlar doğru`
   - `gecikmesiz görünme sınırı: HH:MM`
   - en altta `Hazır`

   `HATA` görürseniz aşağıdaki "Bir şey ters giderse" bölümüne bakın.
6. İki ayrı pencerede uygulamaları başlatın:
   ```powershell
   dotnet run --project KuryeOps.Web --launch-profile http
   dotnet run --project KuryeOps.SicakSepet --launch-profile http
   ```
   Adresler: Transvia http://localhost:5005, Sıcak Sepet http://localhost:5200.
7. Hızlı kontrol:
   - **Panel:** `sinan.polat@sicak-sepet.example` ile girin, `/Yemek` → "Hazırlanan ve yoldaki" sekmesine bakın. YM-70004 "Yolda" görünmeli. Hiçbir satırda "Gecikti" olmamalı.
   - **Site:** `elif.akin@sicak-sepet.example` ile girin. 10 Anadolu restoranı görünmeli. Siparişlerim'in başında YM-70001..70003 olmalı.

   Şifre her zamanki demo şifresidir: `Seed:DemoPassword` ya da `seed-passwords.local.txt`.

### Sunum gecikirse

Betikten sonra sınır saati geçecekse yalnızca yemek vitrininin saatlerini yeniden kurun. Bu adım veritabanını geri yüklemez, yedek almaz ve 20 saniye sürer. Transvia'yı önce kapatın:

```powershell
powershell -ExecutionPolicy Bypass -File docs\tur3\sunum-hazirlik.ps1 -YalnizcaVitrin -Evet
```

Tampon varsayılan 45 dakikadır. Daha uzun bir sunum için örneğin `-TamponDakika 90` ekleyin.

## Betik ne yapar

| Adım | İş |
|---|---|
| Ön kontrol | `sqlcmd` ve `dotnet` var mı, gerekli dosyalar yerinde mi, uygulamalar kapalı mı, demo şifresi tanımlı mı (değeri okunmaz) |
| `-Evet` yoksa | Planı yazar, çıkış kodu 2 ile durur. Veritabanına dokunmaz. |
| 1. Yedek | `backups\sunum-oncesi-KuryeOpsDb-<yyyyMMdd-HHmmss>.bak` (COPY_ONLY) |
| 2. Geri yükleme | Taban yedek `backups\pre-seed.bak` → `KuryeOpsDb` (aynı dosya yolları) |
| 3. Şema | `scripts_v7_toplu`, `v8_alici_telefon`, `v9_tur3`, `v10_yemek`, bu sırayla. Hepsi tekrar çalıştırılabilir. |
| 4. Seed | `seed-demo`, `seed-yemek`, `provision-sicak-sepet` (sitenin user-secrets'ına yeni API anahtarı yazar) |
| 5. Vitrin | `vitrin-tazele --tampon 45` |
| 6. Doğrulama | 6 yemek vitrini beklenen durumda; açık olanların sözüne en az tampon kadar süre var; 8 kurye vitrini son 3 saatte oluşmuş ve teslim edilmemiş; `deneme1` ile KO-30419 ve KO-30757 öncekiyle aynı sayıda var |

Parametreler:

| Parametre | Varsayılan | Ne işe yarar |
|---|---|---|
| `-Evet` | yok | Olmadan hiçbir şey değişmez |
| `-Veritabani` | `KuryeOpsDb` | Hedef veritabanı. Deneme için başka bir ad verilebilir, ör. `KuryeOpsDb_deneme`. |
| `-Taban` | `backups\pre-seed.bak` | Geri dönülecek yedek |
| `-TamponDakika` | 45 | Açık vitrin siparişinin sözüne en az kalan süre |
| `-YalnizcaVitrin` | yok | Yalnızca 5. ve 6. adımlar |
| `-SiteyiAtla` | yok | `provision-sicak-sepet` çalışmaz, sitenin user-secrets'ı değişmez |

## Neden böyle

- **Taban `pre-seed.bak` (18 Aralık 22:29).** Seed'ler yalnızca ekler: vitrin siparişi tabanda zaten varsa saati tazelenmez. `pre-v9` yedeğinde KO-69001..69008 18 Aralık saatleriyle ve çoğu teslim edilmiş halde duruyordu. Bu yüzden ilk demo seed'inden önceki yedek kullanılır. O yedekte v8 ve v9 yok, bu yüzden betik v7'den v10'a kadar dört betiği de sırayla uygular. Zaten uygulanmış olanlar atlanır.
- **Vitrin saatleri seed'in çalıştığı ana göre kurulur.** Hesap şöyle:
  - `verildi = şimdi − minutesAgo`
  - `söz = verildi + 2 + hazırlık + yol`

  Seed dosyasında YM-70004'ün sözü yüklendiği anda, YM-70003'ünkü 3 dakika sonra doluyordu. Bu yüzden `seed-yemek` ve `vitrin-tazele`, açık vitrin siparişinin sözünü en az "şimdi + tampon" yapar. Teslim edilmiş vitrin siparişleri formülde kalır.
- **`vitrin-tazele` bağlı kurye siparişinin oluşturma ve söz saatini de taşır.** Eski saatlerle açılmış, tazminat bağlanmamış SLA olaylarını siler. Durumlara dokunmaz.
- **YM-70004 "Yolda" kalır.** Simülasyon, yemek vitrinini bağlı siparişin `ExternalRef` alanıyla (YM numarası) dondurur. Dondurma listesi uygulama açılırken `docs/seed/yemek-seed.json`'dan okunur.
- **Korunan kayıtların içeriği okunmaz.** `deneme1`, KO-30419 ve KO-30757 için yalnızca kayıt sayısı karşılaştırılır.

## Bilmeniz gerekenler

- **Geri yükleme, 18 Aralık akşamından sonra elle eklenen her şeyi siler.** Deneme sırasında ana veritabanında seed'den gelmeyen şu kayıtlar görüldü:
  - Gönderici "deneme" olan iki sevkiyat: 235-8819 6183 (hava) ve BKG-26-10434 (deniz).
  - Gönderici "adsa" olan bir sevkiyat: BT-6167 (demiryolu).
  - Bir ürün: SKU `asdfa`, adı "adada" (19 Aralık 16:01).
  - Uygulamanın çalışırken yazdığı konumlar, bildirimler ve sağlık örnekleri.

  Hepsi 1. adımdaki tarihli yedekte kalır.
- **YM-70002 uygulama açıldıktan sonra 30 saniye içinde "Kurye atandı"ya geçer.** Boşta bir Anadolu kuryesi olduğu için bu, motorun doğru davranışıdır. KO-69006 da aynı şekilde "Paketlendi"den "Kurye atandı"ya geçer.
- **Kurye vitrininin (KO-69xxx) en dar söz payı 18 dakikadır (KO-69003).** `-YalnizcaVitrin` bu siparişleri tazelemez. Sunum betikten 15 dakikadan fazla sonra başlayacaksa betiği `-YalnizcaVitrin` olmadan yeniden çalıştırın.
- **Bir sipariş kendiliğinden ilerlerse vitrin bozulmuş demektir.** Örneğin YM-70004 teslim edilmişse ya da biri canlı sırada iptal etmişse, `-YalnizcaVitrin` bunu düzeltmez; betiği `-YalnizcaVitrin` olmadan çalıştırın. Betik bu durumu doğrulamada yakalar.
- **Sıcak Sepet'in API anahtarı her tam çalıştırmada yenilenir.** Site açıksa yeniden başlatın.

## Bir şey ters giderse

Betik hata verirse ekrana önceki duruma dönüş komutunu yazar. Elle dönmek için `<dosya>` yerine çıktıdaki yedeğin yolunu koyun:

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "ALTER DATABASE [KuryeOpsDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [KuryeOpsDb] FROM DISK = N'<dosya>' WITH REPLACE; ALTER DATABASE [KuryeOpsDb] SET MULTI_USER"
```

| İleti | Yapılacak |
|---|---|
| `Transvia ya da Sıcak Sepet açık` | Pencereleri kapatın. Gerekirse `taskkill /F /IM KuryeOps.Web.exe`. |
| `Demo şifresi tanımlı değil` | `dotnet user-secrets set "Seed:DemoPassword" "..." --project KuryeOps.Web` |
| `Dosya yok: ...yemek-seed.json` | Teslim paketindeki `docs\seed\yemek-seed.json` dosyasını yerine koyun. Depoda yoktur. |
| `Kurye vitrininin ... eski ya da teslim edilmiş` | Taban yedekte seed var. `-Taban backups\pre-seed.bak` verin. |

## Deneme sonucu (19 Aralık 2026)

Betik ana veritabanına dokunmadan, `KuryeOpsDb_deneme` adlı bir kopyada denendi. Deneme bitince kopya ve kopyanın yedekleri silindi. Ana veritabanının sayıları denemeden önce ve sonra aynıydı.

1. `-Evet` olmadan: plan yazıldı, çıkış kodu 2, veritabanı oluşmadı.
2. Kopya yokken `-Evet`: yedek atlandı, geri yükleme, dört şema betiği ve üç komut çalıştı, doğrulama geçti. Süre 31 sn. O sırada taban `pre-v9` idi; KO vitrininin eski kaldığı bu denemede görüldü ve taban `pre-seed` yapıldı.
3. Kopya varken `-Evet` (taban `pre-seed`):
   - Tarihli yedek alındı.
   - 5714 + 1560 satır eklendi.
   - Kurye vitrini taze çıktı; en erken sözüne 18 dk vardı.
   - Yemek vitrininin 4 açık siparişinin sözü 45 dk sonraydı.
   - Süre 39 sn.
4. `-YalnizcaVitrin -TamponDakika 60`: yalnızca saatler kuruldu. Süre 17 sn.
5. Transvia kopyaya bağlanıp 100 saniye çalıştırıldı:
   - YM-70004 "Yolda" kaldı.
   - Panelde hiçbir satırda "Gecikti" görünmedi.
   - YM-70002 "Kurye atandı"ya geçti.
