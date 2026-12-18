# Transvia toplu düzeltme ve geliştirme

Bu bir üniversite ders projesi (İleri Web Tasarım, YÖBİ3210). Sunumdan sonra silinecek. Uydurma firma, kişi ve hikâye serbest, gerçek marka adı, logo ya da kişi yok.

Çalışma dalı: `portal-kargo` üzerinden `toplu-duzeltme`. `deniz-hava-demiryolu` ve `main` dalına dokunma. Ayrı worktree kullan: `../KuryeOps-toplu`.

## Değişmez kurallar

- `deneme1` API anahtarına, KO-30419 ve KO-30757 siparişlerine dokunma. Hiçbir test, betik ya da seed bunları değiştirmesin.
- push, `reset --hard`, `clean`, main'e merge yok. `git add .` kullanma, dosyaları tek tek ekle. `KuryeOps giris bilgileri.txt` commit edilmesin (`.gitignore`'a ekle). `docs/transvia-varliklar/` commit edilmesin.
- Alt ajan kullanma.
- Şema değişikliği yalnızca ekleyici olsun (yeni tablo, yeni nullable sütun). Önce `sqlcmd` ile yedek al. Tüm şema değişikliği tek betikte: `scripts-v7` (mevcut v5/v6 düzenine uy), sonra Database-First scaffold. Uygulama bu betiği çalıştırmadan açılmıyorsa bunu raporda yaz.
- Mevcut 639 test yeşil kalsın. Her görev yeni test eklesin. Her görev sonunda testleri çalıştır, kırmızıysa sonraki göreve geçme.
- Ürün adı Transvia. Kod isim alanlarına (KuryeOps.Web vb.) dokunma, yalnızca kullanıcıya görünen metinler.
- Gizli bilgi kodda olmasın. Yeni gizli ayar gerekirse user-secrets.
- Bir yerde karar gerekirse en makul seçeneği yap, soru sorma, `docs/GECE_RAPORU_6.md` içinde "Kararlarım" başlığına yaz.
- Kullanıcıya görünen metinlerde Türkçe karakter ve doğru yazım. Her yeni metin TR ve EN olsun (mevcut `/dil` düzenine uy).

## Bu pakette olmayanlar (sonra yapılacak, dokunma)

Gerçek trafik verisi (TomTom), canlı gemi verisi (AIS), Docker, GitHub Actions, Azure. Şimdilik simülasyon kalsın.

## Sıra

0. Şema: `scripts-v7` (A10 ve B7'nin tablo ihtiyaçları, aşağıda).
1. Faz A (herkese açık site).
2. Faz B (panel).
3. Faz C (seed yükleyici).
4. `docs/GECE_RAPORU_6.md`: ne yapıldı, ne yapılamadı, kararlar, test sayısı, elle bakılacak yerler.

---

## Faz A: Herkese açık site

### A1. Ortak yavaş kaydırma
Tek bir yardımcı yaz (`slowScrollTo(hedef, süreMs≈1100, easing=easeInOutCubic)`). Sabit üst barın yüksekliğini hesaba kat, hedef başlığa odak ver. `prefers-reduced-motion` açıksa anında git. Şu yerlerde kullan: A7, A8, A9, A6'daki sayfa içi linkler. Başka yerde doğrudan `scrollIntoView` ya da `#hash` zıplaması kalmasın, tara.

### A2. Destek: SSS açılışı
Sorular şu an çok hızlı açılıyor. Yavaş kayarak açılsın (yükseklik geçişi, yaklaşık 450 ms, `grid-template-rows 0fr → 1fr` ya da eşdeğeri), ok ikonu dönsün, `prefers-reduced-motion` saygı görsün, klavyeyle (Enter/Space) çalışsın, `aria-expanded` doğru olsun.

### A3. Çalışma saatleri kartı
"7/24" yerine teklif ve kurumsal işler için **09.00 – 18.00** yazsın (başlık "Teklif ve kurumsal görüşmeler"). Haftanın her gününü tek tek yazma. **7/24 destek** ifadesi (destek kanalı ve Scale paket satırı) olduğu gibi kalsın.

### A4. Hakkımızda metni
Cümlelerden "uçtan uca" ve "API ile" ifadelerini çıkar. Anlam bozulmasın, "sistemlerini entegre etmesini sağlar" kalsın. İngilizcesinde karşılıklarını da çıkar. Tüm sitede "uçtan uca" / "end-to-end" ara, hepsini temizle.

### A5. Üst menü: dört ayrı sayfa
Üst menüdeki **Hizmetler, Gönderi Takibi, Paketler, Destek** her biri **yeni sekmede** (`target="_blank" rel="noopener"`) kendi sayfasında açılsın. Ana sayfada kaydırma yapmasın. Var olan sayfa varsa (ör. takip) onu zenginleştir, yoksa yaz:
- `/hizmetler`: beş taşıma biçimine genel bakış, her biri kendi sayfasına link (A6).
- `/gonderi-takibi`: takip numarası kutusu, nasıl çalıştığı, "Teslimatı yeniden planla" bağlantısı (A10).
- `/paketler`: Starter, Growth, Scale karşılaştırma tablosu, her paketin altında "Teklif alın" (A7).
- `/destek`: SSS (A2), çalışma saatleri (A3), iletişim, durum sayfası bağlantısı.

Her sayfada arka planda video olsun (yeni büyük dosya ekleme; ana sayfada kullanılan videoyu ve posterini yeniden kullan, sessiz, döngü, `playsinline`, `prefers-reduced-motion` açıksa sadece poster). Video yoksa poster görseli ve hafif CSS arka plan. Her sayfada ana sayfaya dönüş linki ve aynı üst/alt bar.
İçerik daha ayrıntılı olsun, gerekirse kısa uydurma hikâye ("Çınar Mobilya nasıl kullanıyor" gibi, uydurma firmalarla) eklenebilir. Yazı kuralları aşağıda ("Metin kuralları").

### A6. Alt bar ve hizmet sayfaları
Alt bardaki linklerin hiçbiri `#` ya da ölü link kalmasın, her biri şunlardan biri olsun:
- Sayfa içindeki bir bölüme gidiyorsa A1 ile yavaş kaydırma.
- Bir konuyu anlatan kart/link ise kendi sayfası (aynı sekmede).

Beş taşıma biçimi için ayrı sayfa: `/hizmetler/kurye`, `/hizmetler/kargo`, `/hizmetler/deniz`, `/hizmetler/hava`, `/hizmetler/demiryolu`. Her sayfa: kısa giriş, nasıl işliyor (aşamalar), takip numarası biçimi, hangi pakette var, bir örnek akış, "Teklif alın" bağlantısı. Yalnızca uygulamada **gerçekten olan** özellikleri anlat, emin değilsen kodda doğrula. Bilinen gerçekler:
- Kurye: şehir içi aynı gün teslimat, kurye atama, canlı harita, söz verilen süre (SLA) takibi, puan.
- Kargo: hub'dan hub'a ağ, aşamalar (Kabul edildi, Aktarma, Dağıtım, Teslim), firma araçları ve sözleşmeli hub'lar.
- Deniz: booking, konteyner, liman çağrıları ve aşama listesi.
- Hava: AWB, Cargo-IMP aşama kodları (FWB, RCS, MAN, DEP, ARR, RCF, NFD, DLV), canlı uçağa bağlama.
- Demiryolu: vagon numarası, CIM/SMGS belge, sınır geçişi ve bekleme. Mersin–Bakü örneği Malatya ve Erzurum üzerinden gider, Konya ya da Ankara dersen yanlış olur.

### A7. Paketler: "Teklif alın"
- Her paketin altındaki "Teklif alın" doğrudan zıplamasın, A1 ile yavaş kaysın ve teklif formuna gitsin.
- Formda **paket seçici** olsun (Starter / Growth / Scale / Henüz karar vermedim). Tıklanan paket önceden seçili gelsin.
- Form gönderilince kayıt gerçekten oluşsun ve **admin panelde "Teklif talepleri" ekranında** görünsün (paket, firma, kişi, e-posta, telefon, mesaj, tarih, durum "Yeni"). Şu an düşüp düşmediğini önce kontrol et, düşmüyorsa düzelt. Admine bildirim de gitsin.
- Doğrulama (zorunlu alan, e-posta biçimi), gizli bal tuzağı alanı (honeypot) ve IP başına hız sınırı. Başarılı gönderimde teşekkür mesajı, formu temizle. Aynı kaydı iki kez göndermeyi (çift tık) engelle.
- Test: paket seçili geliyor, kayıt oluşuyor, admin listesinde görünüyor, bal tuzağı dolu ise kayıt yok.

### A8. "İhtiyacınız olanı hızla bulun" kartları ve panel önizleme
- Kartlara tıklayınca A1 ile yavaş kayma.
- Panel önizleme bölümünde **Kurye** ve **Kargo** sekmeleri de olsun (şimdi Deniz, Hava, Demiryolu var).
- Kartlar önizleme sekmesini seçsin: "Kargo Dağıtım" → Kargo sekmesi, "Liman ve Havalimanı" → Deniz sekmesi, tren kartı → Demiryolu, diğerleri zaten doğru yere gidiyor, onlara dokunma.
- Önizlemenin kendi iç menüsü (Deniz / Hava / Demiryolu) de ilgili ekran görüntüsüne geçsin.
- Kurye ve Kargo sekmelerinin görselleri için: projede ekran görüntüsü alabilecek bir araç (Playwright vb.) kuruluysa Faz C'de seed yüklendikten sonra çek ve kullan. Yoksa sekmeyi yer tutucuyla bırak ve raporda "Can ekran görüntüsünü şuraya koyacak: <yol>" yaz. Gizli bilgi (şifre, API anahtarı) görüntüde görünmesin.

### A9. Hero kartları
- "Bildirim kur" kartını/linkini kaldır, boşluk düzgün kapansın.
- "Destek al" doğru yere gitsin: yeni sekmede `/destek` (A5).
- "Kurumsal teklif" ve "Paketleri karşılaştırın" kartları A1 ile yavaş kaysın (teklif formu / paketler bölümü).

### A10. Teslimatı yeniden planla
Akış:
1. Kart ya da `/gonderi-takibi` içindeki bağlantı bir form açar. Takip numarası boşken göndermeye çalışırsa **kırmızı uyarı**: "Takip numarası giriniz".
2. Numara girilince sipariş bulunur (bulunamazsa genel, bilgi sızdırmayan bir mesaj). Teslim edilmiş, iptal ya da iade edilmiş sipariş için "bu sipariş için yeniden planlama yapılamaz".
3. Kötüye kullanımı önlemek için alıcının **telefonunun son 4 hanesi** istenir (siparişteki kayıtla eşleşmeli). Yanlışsa genel hata, denemeler hız sınırlı (aynı sipariş için 5 yanlış denemede 15 dk kilit, IP başına sınır).
4. Doğrulanınca form: yeni tarih (bugünden başlayıp en çok 7 gün sonrası, İstanbul saatine göre, geçmiş tarih seçilemez), saat aralığı seçimi, neden (kısa liste: evde olmayacağım, başka adrese, başka gün, diğer + serbest not), gönder.
5. Talep `DeliveryRescheduleRequest` olarak kaydedilir (`scripts-v7`), durum **Bekliyor**. Sipariş detayında ve firma panelinde görünür. Firma/dispatcher **Onayla** ya da **Reddet** yapar. Onayda siparişin planlı teslim zamanı güncellenir, sipariş geçmişine satır eklenir. Reddedilirse sebep yazılabilir. Her adımda **firma yöneticilerine ve atanmış kuryeye bildirim** gider (mevcut bildirim ve SignalR düzeni kullanılır). Takip sayfası talebin durumunu müşteriye gösterir.
6. Bir siparişte aynı anda yalnızca bir bekleyen talep olabilir.

Testler: boş numara, yanlış telefon, kilit, teslim edilmiş sipariş, geçmiş ve çok ileri tarih, onay-ret akışı, bildirim oluşuyor, başka firmanın kullanıcısı bu talebi göremiyor. KO-30419 ve KO-30757 testlerde ve verilerde kullanılmasın.

### A11. Örneklerdeki değişken adı
`/docs/api` sayfasındaki ve diğer örneklerde `$KURYEOPS_API_KEY` → `$TRANSVIA_API_KEY`. Başlık (header) adları gibi teknik izlere (X-KuryeOps-*) dokunma.

### A12. Küçük kusurlar
- `/Durum` 24 saatlik grafik, hiç örnek yokken boş görünüyor. Boşken "Veri toplanıyor" gibi açıklayıcı bir boş durum göster.
- Telefon genişliğinde "Oturum Aç / Hesabım" butonu iki satıra kırılıyor, düzelt (390 px'te kontrol et).

---

## Faz B: Panel

### B1. Sol üst logo
Panelde sol üstte turuncu boş kare görünüyor. Transvia logosunu (T ve yol işareti, mevcut logo dosyası) göster. Tüm panel ekranlarında, Deniz/Hava/Demiryolu üst barında da.

### B2. Başlık üst menünün altında kalıyor
Kargo ekranında "Kargo" başlığı ve üstteki sayılar üst menünün altında kalıyor. Sabit üst bar yüksekliği kadar boşluk bırak. Tüm panel ekranlarını 1440 px ve 390 px genişlikte kontrol et, aynı sorun başka yerdeyse onu da düzelt.

### B3. Deniz / Hava / Demiryolu ekranlarında geri dönüş
Bu ekranlara geçince ana panele dönmenin yolu yalnızca çıkış yapmak. Sol üste **"← Ana panele dön"** düğmesi ekle, "Transvia" yazısı/logosu da ana panele götürsün. Klavye ve ekran okuyucu için etiketli olsun.

### B4. Paket hatası mesajı
Şu an "Demiryolu taşımacılığı Scale paketinde kullanılabilir" gibi genel bir hata veriyor. Davranış doğru (firmanın paketi izin vermiyor), mesaj netleşsin: "{Firma} {Paket} paketinde. {Mod} taşımacılığı {Gerekli paket} paketinde kullanılabilir." Yanında bir bağlantı: admin için firmanın paket düzenleme ekranı, firma kullanıcısı için teklif/yükseltme formu. Admin gönderi formunda firma seçilince planında olmayan modlar pasif ve açıklamalı görünsün. API tarafındaki 403 `mode_not_in_plan` yanıtı aynı kalsın.

### B5. Raporlar: tarih kuralları (sunucu tarafında zorunlu, arayüz de uyarsın)
- Bitiş ve başlangıç **gelecek tarih olamaz** (İstanbul saatine göre bugün dahil son gün). Tarih seçici gelecek günleri seçtirmesin ve sunucu da reddetsin.
- Başlangıç ≤ bitiş. Boş ya da bozuk tarih → anlaşılır hata, varsayılan aralık (son 7 gün).
- En uzun aralık 366 gün, en eski tarih 2 yıl öncesi.
- Veri yoksa "Bu aralıkta veri yok" boş durumu.
- CSV dışa aktarma aynı kurallara uyar.
- Firma kullanıcısı yalnızca kendi firmasının raporunu görür, sorgu parametresiyle başka firmaya geçemez.
- Testler: gelecek, ters aralık, çok uzun aralık, bozuk biçim, saat dilimi sınırı (23:59 İstanbul), başka firma, CSV.

### B6. Raporlar: tüm taşıma biçimleri
Raporlar yalnızca kurye gösteriyor. Üstte mod seçici (Kurye, Kargo, Deniz, Hava, Demiryolu) olsun. Her modun kendi göstergeleri:
- Kurye: mevcut raporlar.
- Kargo: gönderi sayısı, aşamalara göre dağılım, hub'lara göre hacim, zamanında teslim oranı, araç kullanımı.
- Deniz: booking sayısı, konteyner sayısı, liman çağrısı gecikmesi, aşamaya göre dağılım.
- Hava: AWB sayısı, toplam ağırlık, uçuşa göre dağılım, aşama gecikmesi.
- Demiryolu: sevkiyat ve vagon sayısı, sınır bekleme süresi, tren bazında dağılım.

Firma kullanıcısı yalnızca paketindeki modları görür, admin hepsini. B5'in tarih kuralları her moda uygulanır. Her mod için en az bir testi olsun (firma izolasyonu dahil).

### B7. Kargo: dağıtım noktası ve araç, firmaya özel görünürlük
- Daha fazla dağıtım noktası (hub) ve kargo aracı olsun (veriyi Faz C seed'i getirir, ama modeli burada kur).
- Şema (`scripts-v7`, ekleyici): firma–hub sözleşmesi tablosu ve kargo araçlarında firma sahipliği. Mevcut firma ve araç satırlarına dokunma, mevcut firmalar için "mevcut sözleşmelere dokunma" kuralı geçerli.
- Kural: **firma kullanıcısı yalnızca kendi firmasının araçlarını ve yalnızca sözleşmeli olduğu hub'ları görür.** Admin hepsini görür. Gönderi oluştururken hub ve araç seçiciler de aynı kurala uyar. Liste, detay, harita, API ve rapor yanıtlarının hepsi.
- Test: iki firma, çapraz erişim denemeleri (başka firmanın aracı/hub'ı id ile istenince 404 ya da 403), admin her şeyi görüyor.

### B8. Yetki ve firma izolasyonu denetimi
Tüm yönetim ekranları ve API uç noktaları için:
- Yansıma (reflection) ile bütün controller eylemlerini tara. Her eylem ya açıkça yetki gerektirsin ya da bilinçli açık sayfalar listesinde (`/Durum`, `/Teklif`, `/dil`, `/docs/api`, takip ve yeniden planlama, giriş sayfaları) olsun. Listede olmayan korumasız eylem testi kırsın.
- Firma kullanıcısı admin ekranlarını açamasın: Firmalar ve paketler, Teklif talepleri, Servis duyuruları, Denetim kayıtları, Demo kontrol vb. Menüde de görünmesin, doğrudan URL ile de reddedilsin.
- Her liste ve detay yalnızca kendi firmasının verisini döndürsün. İki firma ve admin ile test.
- Bulduklarını ve düzelttiklerini raporda "Güvenlik denetimi" başlığında listele.

---

## Faz C: Seed yükleyici

`docs/seed/demo-seed.json` ve `docs/seed/SEED-OKU-BENI.md` dosyalarını oku, oradaki kurallara göre yükleyiciyi yaz (Faz A ve B'de gelen tablolardan sonra, bu yüzden en sonda). Özet:
- Yalnızca ekleme: var olan satırı güncelleme ya da silme. Eşleme anahtarları: firma slug/ad, kullanıcı e-posta, hub kodu, araç plakası, sipariş no, sevkiyat referansı. İki kez çalışınca sayılar değişmesin.
- Şifre dosyada yok. `Seed:DemoPassword` (user-secrets) varsa onunla, yoksa rastgele şifre üret ve yalnızca git'e girmeyen yerel dosyaya yaz (`.gitignore`'a ekle), konsola ve loga yazma.
- Tablo/sütun yoksa o bölümü atla ve raporla.
- Tarihler "bugüne göre fark", İstanbul saatiyle hesapla.
- Toplu kurye siparişleri `orderProfiles`'tan `rngSeed` ile deterministik üretilir.
- `checks` bölümü teste dönsün: paket kuralları ve hub/araç izolasyonu.
- Admin > Demo kontrol içindeki "Örnek veriyi yenile" akışına bağlanabiliyorsa bağla.
- `docs/GECE_RAPORU_SEED.md` yaz (eklenen satır sayıları, atlanan bölümler, demo giriş e-postaları).

Seed yüklendikten sonra A8'deki ekran görüntülerini (mümkünse) al.

---

## Metin kuralları (A4, A5, A6 ve tüm yeni sayfalar)

Metin yapay zekâ yazmış gibi durmasın.
- Kısa, somut cümleler. Ne yaptığını, kim için olduğunu, nasıl işlediğini söyle.
- Yasaklı kalıplar: "uçtan uca", "kesintisiz", "sorunsuz", "yenilikçi", "çözüm ortağı", "dijital dönüşüm", "güçlü altyapı", "lider", "en iyi", "eşsiz", "tek tıkla", "bir sonraki seviye", "geleceği şekillendir". İngilizce karşılıkları da (end-to-end, seamless, cutting-edge, game-changing, empower, leverage, unlock).
- Gereksiz ünlem, emoji ve uzun tire (—) kullanma. "Hem X hem Y hem Z" listeleri ve üçlü sıfat yığınları yazma.
- Ürüne ait olmayan özellik, sertifika, ödül, müşteri sayısı ya da gerçek firma adı uydurma. Uydurma hikâyelerde sadece seed'deki uydurma firmaları kullan ve sayıları makul tut.
- Başlıklar cümle düzeninde (ilk harf büyük, gerisi küçük), düğmeler ne yaptığını söylesin ("Teklif alın", "Talebi gönder").
- Her yeni metnin TR ve EN sürümü olsun.
