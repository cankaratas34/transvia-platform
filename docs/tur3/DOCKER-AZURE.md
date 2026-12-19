# Transvia: Docker, GitHub Actions ve Azure Container Apps hazırlığı

Üniversite ders projesi. Sunum 21 Aralık 2026 Pazartesi. Canlıya çıkış bonus: sunum yerel demoyla yapılabilir, bu iş onu bozmamalı. Bu pakette yalnızca senin yerelde yapıp doğrulayabileceğin işler var. Azure ya da GitHub kimlik bilgisi gerektiren adımlara girme: orada dur, dosyaları hazırla, DEPLOY.md'ye adım adım yaz.

## Başlangıç koşulu

Branch `yemek-kuryesi` olmalı, `git status` temiz olmalı (bu paketin `docs/tur3/DOCKER-AZURE.md` ve `docs/tur3/PROMPT-D.txt` dosyaları hariç, onlar yeni dosya olarak görünebilir, ilk commit'e ekle). `docs/GECE_RAPORU_11.md` dosyası mevcut olmalı: bu, yemek düzeltme turunun (`yemek-duzeltme`) bu branch'e birleştirildiği anlamına gelir. Yoksa dur, nedenini raporla, başka bir şey yapma. Sonra testleri çalıştır (yeşil olmalı), sonra `git switch -c deploy-hazirlik`.

## Değişmez kurallar

1. `deneme1` API anahtarına, KO-30419 ve KO-30757 siparişlerine dokunma. Okuma da yapma, test verisi olarak da kullanma, imaja ya da dosyaya kopyalama.
2. `git push`, `git reset --hard`, `git clean`, main'e merge yok. Yalnızca kendi branch'inde commit.
3. `git add .` yasak, dosyaları tek tek ekle. `KuryeOps giris bilgileri.txt`, `seed-passwords.local.txt`, `backups/`, `docs/transvia-varliklar/` commit'e girmez.
4. Alt ajan (subagent) kullanma.
5. Şema değişikliği yalnızca ekleme olabilir, beklenmiyor.
6. Testler yeşil kalacak, normal ve `TZ=UTC` ile.
7. Sırlar kodda, imajda, repoda, günlükte ve raporda yok. Bağlantı dizeleri, API anahtarları, şifreler yalnızca ortam değişkeni ya da Container Apps sırrı olur.
8. `az login`, `gh auth`, `docker login ghcr.io`, `git push` ve ağdaki bir servise kimlik bilgisiyle bağlanmak yasak.
9. Saat kuralı: veritabanında İstanbul yerel saati, her yerde `TrTime`.
10. Metinler kısa ve somut. Yasak ifadeler: "uçtan uca", "kesintisiz", "sorunsuz", "yenilikçi", "çözüm ortağı", "dijital dönüşüm", "güçlü altyapı", "lider", "en iyi", "eşsiz", "tek tıkla". Emoji, ünlem, uzun tire yok.
11. Karar vermen gerekirse basit olanı seç, `docs/GECE_RAPORU_10.md` içinde "Kararlarım" altına yaz. Soru sorma.
12. Yapamadığını ya da yarım bıraktığını "Bilinen sınırlamalar" altına yaz. Yapmadıysan yaptım deme.

## Azure'da şu an var olanlar (Can portaldan kurdu)

- Kaynak grubu `rg-can-ai-lab` (etiket ExpiryDate 2026-12-23, yani canlı bağlantı geçici).
- Azure SQL sunucusu `transvia-sql-can.database.windows.net` (Germany West Central, SQL kimlik doğrulaması, yönetici `transvia_admin`), veritabanı `transvia`. Ücretsiz teklif: sunucusuz, ayda 100.000 vCore saniyesi, limit dolunca otomatik duraklatma. Güvenlik duvarı: "Azure hizmetlerine izin ver" açık, Can'ın IP'si ekli. Şifreyi bilmiyorsun ve yazmayacaksın.
- Container Apps ortamı `transvia-env` (Germany West Central, yalnızca Tüketim) ve yer tutucu uygulama `transvia-web` (hızlı başlangıç imajı). Bunlar, Metin `Microsoft.App` sağlayıcısını abonelikte kaydettikten sonra oluşacak. DEPLOY.md bu isimleri kullansın, yoksa oluşturma adımlarını da yazsın.
- West Europe'ta SQL sunucusu açma izni yok. Tüm kaynaklar Germany West Central.
- Can bu aboneliğin değil kaynak grubunun Katılımcısı. Abonelik düzeyinde işlem (sağlayıcı kaydı) Metin'e ait. Entra'da uygulama kaydı oluşturma yetkisi yok sayılsın: GitHub Actions'tan OIDC ile otomatik dağıtım varsayılan kapalı kalır, dağıtım Can'ın kendi `az` oturumu ya da portaldan elle yapılır.

## Kararlar (değiştirme)

- Üç imaj: `transvia-web` (KuryeOps.Web), `transvia-sicak-sepet` (KuryeOps.SicakSepet), `transvia-moda-kitabevi` (KuryeOps.DemoStore). Üçü de zorunlu. Moda Kitabevi sunumda canlı gösterilecek.
- Her imaj tek rol, tek kopya (en fazla 1). Web uygulamasında arka plan hizmetleri (webhook teslimi, durum örnekleyici, simülasyon) aynı süreçte kalır. Webhook sırası bellekte olduğu için işçiyi ayrı çalıştırma ve ikinci kopya açma. Veritabanı tabanlı outbox bu pakette yok, "Bilinen sınırlamalar"a yaz.
- Boyut: web 0,5 CPU ve 1 Gi, diğer ikisi 0,25 CPU ve 0,5 Gi.
- Ücretsiz veritabanı saniyesi: arka plan hizmetleri veritabanını sürekli uyandırdığı için web uygulaması çalıştıkça saniye harcanır. Bu yüzden en az kopya sayısı varsayılan 0, yalnızca test ve sunum sırasında 1 olur. DEPLOY.md bunu açıkça yazsın (sunum sabahı `--min-replicas 1`, sonra 0). Soğuk açılış ve uyuyan veritabanının ilk bağlantıda bir dakikaya kadar gecikmesi "Bilinen sınırlamalar"da yer alsın, sunumdan önce ısıtma adımı DEPLOY.md'de olsun.
- Kayıt defteri: GitHub Container Registry (`ghcr.io/<sahip>/transvia-web` gibi). Sahip adını bilmiyorsan yer tutucu bırak. İmajlarda sır yok, bu yüzden paketleri herkese açık yapmak önerilir (çekme anahtarı gerekmez). Özel paket seçeneğini de yaz.
- Azure SQL şemasını mevcut `scripts_v*.sql` dosyalarından üret. LocalDB'ye özel şeyler (dosya yolu, CREATE DATABASE) varsa ayır ve yaz.

## Yapılacaklar

1. **Mevcut durumu oku:** yapılandırma anahtarları (`ConnectionStrings`, `App:PublicBaseUrl`, `Transvia:PublicBaseUrl`, `Demo:*`, `Seed:*`, `Weather:*`, Sıcak Sepet ve Moda Kitabevi'nin Transvia adresi ve API anahtarı), arka plan hizmetleri, SignalR, veri koruma anahtarları (kapsayıcı yeniden başlayınca oturumlar düşmesin diye anahtarların yeri), dosya yazan yerler (log, yedek, yükleme), `/healthz` var mı. Eksikse en küçük haliyle ekle: veritabanını denemeden 200 dönen `/healthz` ve veritabanını da deneyen `/healthz/ready`. Üç projede de olsun.
2. **Üç Dockerfile:** çok aşamalı (sdk ile derle, aspnet ile çalıştır), kök dizin bağlamı, `.dockerignore` (bin, obj, backups, `*.bak`, `KuryeOps giris bilgileri.txt`, `seed-passwords.local.txt`, `docs/transvia-varliklar`, `.git`, user-secrets). Root olmayan kullanıcı, 8080 portu, `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` (TLS giriş katmanında sonlanır, uygulama doğru adres ve güvenli cookie üretmeli). .NET 10 imaj etiketlerini doğrula.
3. **Moda Kitabevi'nin Transvia bağlantısı:** DemoStore'un Transvia'ya nasıl bağlandığını oku (API anahtarı, webhook, takip). `deneme1` anahtarını kullanıyorsa o anahtara dokunma, değerini okuma, kopyalama. Bunun yerine Sıcak Sepet için yaptığın `provision-sicak-sepet` kalıbında ayrı bir komut ekle (örn. `provision-moda-kitabevi`): yeni, ayrı bir demo API anahtarı üretir, anahtarı ekrana, rapora ve repoya yazmaz, yalnızca yerel ve gitignore'lu `deploy/azure-secrets.local.txt` dosyasına yazar. Aynı dosya Sıcak Sepet için de kullanılsın. Mevcut yerel çalışmayı (user-secrets ile) bozma, yerelde eskisi gibi çalışmaya devam etsin.
4. **Ortam değişkeni uyumu:** tüm yapılandırma `__` ayracıyla ortam değişkeninden okunabilmeli (test et). `Demo:EnableSeedButton` üretimde kapalı kalsın. Tohumlama komut satırından: `dotnet KuryeOps.Web.dll seed-demo`, `seed-yemek`, `provision-sicak-sepet` ve yeni Moda komutu. Bu komutların imajın içinden çalıştığını ve bir `ConnectionStrings` ortam değişkeniyle uzak bir SQL'e karşı da çalıştığını doğrula.
5. **SQL paketi:** `deploy/sql/build-sql.ps1`: `scripts_v*.sql` dosyalarını doğru sırayla birleştirip tek `all.sql` üretir. `all.sql` repoda tutulmaz (`.gitignore`). Sıra testi zaten var, onu kullan. Azure SQL'de çalışmayan ifade varsa (LocalDB'ye özel) ayır ve yaz.
6. **Yerel uçtan uca doğrulama:** `docker-compose.yml` (yalnızca yerel): `mcr.microsoft.com/mssql/server` konteyneri ve üç uygulama. Şifreler `.env.local` dosyasından (gitignore), örneği `.env.example` olarak commit edilir, değerler sahte. `deploy/test-compose.ps1`: compose'u kaldırır, SQL paketini uygular, `seed-demo`, `seed-yemek`, `provision-sicak-sepet` ve Moda komutunu çalıştırır. Sonra: üç uygulamada `/healthz` ve `/healthz/ready` 200, Transvia giriş sayfası açılıyor, bir takip numarası herkese açık sayfada çözülüyor, Sıcak Sepet ana sayfası açılıyor ve Elif ile bir yemek siparişi kurulabiliyor, Moda Kitabevi ana sayfası açılıyor ve bir sipariş Transvia'da gönderi oluşturuyor. Hepsi geçince compose'u kapat. Docker Desktop çalışmıyorsa dur ve raporla.
7. **GitHub Actions:** `.github/workflows/docker.yml`. Tetikleyici: `workflow_dispatch` ve `v*` etiketi. Adımlar: derle ve testleri çalıştır (Linux'ta çalışmayan testler varsa `windows-latest` kullan ya da veritabanı gerektirenleri ayır ve raporla), yeşilse üç imajı derle ve GHCR'ye `:sha` ve `:latest` olarak gönder (`GITHUB_TOKEN`, `packages: write`). Dağıtım işi (deploy) ayrı ve varsayılan kapalı: `vars.AZURE_DEPLOY == 'true'` iken çalışır, `azure/login` OIDC ile (`secrets.AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`), `az containerapp update --image ...` ile. Actions çalışmazsa kullanılacak yedek yolu da DEPLOY.md'de yaz: Can'ın yerelde `docker build` ve `docker push` ile göndermesi.
8. **DEPLOY.md** (`docs/deploy/DEPLOY.md`): adım adım, portal ve `az` komutlarıyla, yer tutuculu. Başlıklar:
   - Kim ne yapacak: Metin yalnızca `Microsoft.App` (yoksa `Microsoft.OperationalInsights`) sağlayıcı kaydı. Can geri kalan her şey.
   - İmajları GHCR'ye gönderme (Actions yolu ve yerel yol) ve paketleri herkese açık yapma.
   - SQL'e `all.sql` uygulama (`sqlcmd`, kendi IP'ni güvenlik duvarına ekleme, şifreyi ortam değişkeninden verme, komut satırına yazma).
   - Tohumlama: Azure SQL'e karşı yerelde (imajla ya da `dotnet`), kısa tut (ücretsiz saniye). Komutların sırası ve çıktının yerel dosyaya yazılması.
   - Üç Container App: ad, imaj, hedef port 8080, dış giriş, CPU ve bellek, en az 0 ve en fazla 1 kopya, ortam değişkeni ve sır tablosu (hangisi düz değişken, hangisi `secretref`). Tablo: `ConnectionStrings`, `App__PublicBaseUrl`, `Transvia__PublicBaseUrl` (Sıcak Sepet), Transvia adresi ve API anahtarı (Sıcak Sepet ve Moda), `Weather__BaseUrl`, `Demo__EnableSeedButton=false`.
   - İlk açılan adreslerle ayarları güncelleme (`App__PublicBaseUrl`, `Transvia__PublicBaseUrl`) ve webhook adreslerini (Sıcak Sepet, Moda) Transvia tarafında yeni adreslere çevirme (panelden ya da SQL ile, hangisi mümkünse).
   - Sağlık kontrolü ve günlük akışı.
   - Maliyet: kalan ücretsiz vCore saniyesini nerede göreceği, en az kopya 0 ve sunum sabahı 1, ısıtma adımı.
   - Geri alma (`az containerapp revision list` ve `activate`).
   - En sonda 8 maddelik elle kontrol listesi ve sunum sabahı listesi.
9. **Üç imajın `latest` etiketi ve sürüm bilgisi:** `/healthz` yanıtında kısa bir sürüm (git sha) göstersin, dağıtımdan sonra hangi imajın çalıştığı anlaşılsın.

## Bu pakette olmayanlar

Veritabanı tabanlı webhook outbox. Foundry (yapay zeka) bağlantısı ve yönetilen kimlik. TomTom ve AIS. Özel alan adı. Azure'da gerçek kaynak oluşturma ve gerçek dağıtım.

## Son kontrol ve rapor

Derleme ve tüm testler yeşil (normal ve `TZ=UTC`). `git status` yalnızca bu paketin dosyaları. `docs/GECE_RAPORU_10.md`: yapılanlar, yapılmayanlar, Kararlarım, Bilinen sınırlamalar, test sonuçları (compose betiği çıktısı dahil), Can'ın ve Metin'in yapacakları kısa liste. Hiçbir şifre, anahtar ya da bağlantı dizesi yok.
