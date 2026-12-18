# Transvia demo seed

Bu klasördeki `demo-seed.json`, uygulamayı doldurmak için hazırlanmış örnek veridir. Şifre, API anahtarı ya da gerçek e-posta içermez, commit edilebilir.

## Nereye koyulur
Repo kökündeki `docs/seed/` klasörüne (`C:\Users\Can\Desktop\KuryeOps\docs\seed\`).

## Ne zaman yüklenir
Toplu düzeltme promptundan **sonra**. Hub sözleşmeleri, firma araçları ve teslimat yeniden planlama o promptla gelecek tablolara yazılır. Önce yüklenirse o bölümler atlanır ve raporlanır.

## İçindekiler
- 5 yeni firma (Starter 2, Growth 2, Scale 1) ve 2 mevcut firma için ek kurye geçmişi (21 gün, yaklaşık 1.300 sipariş, rapor grafikleri dolsun diye)
- 10 yeni hub, firma-hub sözleşmeleri, 13 firma aracı (her firma sadece kendini görür)
- 6 yeni kurye, 6 platform kullanıcısı (dispatcher ve mod operatörleri), her firmada yönetici ve personel
- Bugünün 8 vitrin siparişi (KO-69001 ile KO-69008), 4 teslimat yeniden planlama talebi
- 25 kargo, 3 deniz, 2 hava, 2 demiryolu sevkiyatı (kontrol haneleri geçerli, Mersin-Bakü rotası Malatya ve Erzurum üzerinden)
- 8 teklif talebi, 6 bildirim, Durum sayfası için 24 saatlik örnek

## Demo için firma hesapları
Şifre `Seed:DemoPassword` ayarından gelir. Bu dosyada yoktur.

| Firma | Paket | Yönetici e-postası |
|---|---|---|
| Lale Çiçekçilik | Starter | `selma.yavuz@lale-cicekcilik.example` |
| Lezzet Durağı | Starter | `tolga.erdem@lezzet-duragi.example` |
| Çınar Mobilya Dağıtım | Growth | `gul.karaca@cinar-mobilya.example` |
| Mavi Tekstil İhracat | Growth | `baris.tekin@mavi-tekstil.example` |
| Kuzey Yıldızı Elektronik | Scale | `derya.celik@kuzey-yildizi.example` |

## 5 dakikalık demo akışı
1. **Admin:** Raporlar (son 14 gün, mod seçimi), Teklifler ekranı (8 talep).
2. **Lale Çiçekçilik (Starter):** Kargo ya da demiryolu dene, paket kısıtı hatasını göster.
3. **Çınar Mobilya (Growth):** Kargo ekranında kendi 5 aracı ve 6 hub'ı. Kuzey Yıldızı'nın araçları görünmez. Deniz: BKG-26-51002.
4. **Kuzey Yıldızı (Scale):** Hava AWB'sinde Manifestoyu onayla, demiryolu Mersin-Bakü, deniz Rotterdam varış.
5. **Herkese açık:** Takip sayfasında KO-69003 ile Teslimatı yeniden planla, Durum sayfasında 24 saatlik grafik.

## Claude Code promptu
```
docs/seed/demo-seed.json ve docs/seed/SEED-OKU-BENI.md dosyalarını oku. Bu dosyadaki demo verisini sisteme yükleyen bir yükleyici yaz (C#, projenin mevcut yapısına uygun; varsa Admin > Demo kontrol içindeki "Örnek veriyi yenile" akışına bağlanabilir olsun).

Kurallar:
- Önce testleri yaz (TDD). Mevcut tüm testler yeşil kalsın.
- Yalnızca ekleme yap: var olan satırı güncelleme ya da silme. Eşleme anahtarları: firma slug/ad, kullanıcı e-posta, hub kodu, araç plakası, sipariş no, sevkiyat referansı. İki kez çalışınca sayılar değişmesin.
- Şifre dosyada yok. Kullanıcı şifreleri Seed:DemoPassword (user-secrets) ayarından, uygulamanın kendi hash yöntemiyle oluşsun. Ayar yoksa rastgele şifre üret ve sadece git'e girmeyen yerel bir dosyaya yaz (.gitignore'a ekle); konsola ve loga yazma.
- Tablo ya da sütun henüz yoksa o bölümü atla ve sonda rapor et. Şema değişikliği gerekirse yalnızca ekleyici olsun ve önce sqlcmd ile yedek al.
- Tarihler "bugüne göre fark" olarak yazılı. İstanbul saatine göre hesapla, gelecekte tarih oluşmasın.
- Toplu kurye siparişlerini orderProfiles'a göre deterministik üret (rngSeed ile).
- deneme1 API anahtarına, KO-30419 ve KO-30757 siparişlerine hiçbir şekilde dokunma. Testler bunu doğrulasın.
- checks bölümünü teste çevir: paket kuralları (firmanın paketinde olmayan modda veri yok) ve hub/araç izolasyonu (bir firma başkasının araç ve hub'ını göremez).
- Sonunda docs/GECE_RAPORU_SEED.md yaz: kaç satır eklendi, hangi bölümler atlandı, demo için giriş e-postaları.
- push, reset --hard, clean, main'e merge yok. git add . kullanma. Alt ajan kullanma.
```
