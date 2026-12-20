# Docker ve CI

> **Güncelleme (20 Aralık 2026):** Aşağıdaki anlatım 10 Aralık'taki ilk haldir. Güncel yığın: üç imaj (`transvia-web`, `transvia-sicak-sepet`, `transvia-moda-kitabevi`), `docker-compose.yml` yerel doğrulama içindir (Production ortamı, parolalar `.env.local`'dan), doğrulama betiği `deploy/test-compose.ps1`, Azure adımları `docs/deploy/DEPLOY.md`, sonuçlar `docs/GECE_RAPORU_10.md`. Docker bu makinede artık var ve imajlar derlenip çalıştırıldı.

> **Durum:** Bu dosyalar 10 Aralık 2026 gecesi **Docker kurulu olmayan** bir makinede yazıldı. İmajlar derlenmedi,
> `docker compose up` çalıştırılmadı. Aşağıda neyin doğrulandığı ve neyin doğrulanamadığı ayrı ayrı yazılı.

## Dosyalar

| Dosya | Ne yapar |
|---|---|
| `KuryeOps.Web/Dockerfile` | Çok aşamalı: `sdk:10.0` ile restore + publish, `aspnet:10.0` ile çalıştırma (port 8080, root olmayan `app` kullanıcısı). |
| `KuryeOps.DemoStore/Dockerfile` | Aynı kalıp, taslak mağaza sitesi. |
| `docker-compose.yml` | `sqlserver` (SQL Server 2022, Developer), `db-init` (veritabanını ilk açılışta kurar), `web` (5005), `demostore` (5100). |
| `docker/db-init.sh` | `KuryeOpsDb` yoksa `scripts.sql` + v2/v3/v4 betiklerini sırayla çalıştırır; varsa hiçbir şey yapmaz. |
| `.env.example` | Sırların şablonu. `.env` git'e girmez (`.gitignore`). |
| `.dockerignore`, `.gitattributes` | Derleme bağlamından bin/obj/.env çıkar; `*.sh` her zaman LF (Windows'ta CRLF'e dönüşürse konteynerde bash çalışmaz). |
| `.github/workflows/ci.yml` | Push/PR'da restore, `-warnaserror` ile Release derleme, test, trx sonuçlarını yükleme. |

## Çalıştırma (Docker kurulu bir makinede)

```bash
cp .env.example .env          # SA_PASSWORD, SEED_ADMIN_PASSWORD, SEED_DEMO_PASSWORD doldurun
docker compose up --build     # http://localhost:5005
# Taslak mağaza için: Admin > Entegrasyon ekranında Moda Kitabevi'ne anahtar üretin, webhook adresi
# http://demostore:8080/webhooks/kuryeops; anahtarı ve sırrı .env'e yazıp:
docker compose up -d demostore
```

## Doğrulananlar (bu makinede, Docker olmadan)

- Dockerfile'lardaki derleme adımının karşılığı (`dotnet publish -c Release /p:UseAppHost=false`) iki projede de hatasız; çıktıda `wwwroot/lib` (SignalR, Swagger UI dahil) var.
- CI'ın komutları yerelde birebir çalıştırıldı: `dotnet build KuryeOps.slnx -c Release -warnaserror` 0 uyarı, `dotnet test -c Release --no-build --logger trx` 345/345, trx dosyası oluştu.
- `docker-compose.yml` ve `ci.yml` YAML olarak ayrıştırılabiliyor; `db-init.sh` için `bash -n` sözdizimi temiz.
- Release çıktısı **Production** ortamında (LocalDB'ye karşı, http://localhost:5015) çalıştırıldı: `/health` yalnızca `Healthy`, `/DemoKontrol` ve `/Demo/Refresh` 404, anonim kullanıcı `/hubs/ops`'a bağlanınca 401, giriş sayfası 200. Günlükte hata yok.

## Doğrulanamayanlar ve bilinen sınırlar

- **İmaj derleme ve compose hiç çalıştırılmadı.** Özellikle denenmesi gerekenler:
  - `mssql/server:2022-latest` imajında `/opt/mssql-tools18/bin/sqlcmd` var mı (sağlık denetimi ve `db-init` buna dayanıyor; betik eski `/opt/mssql-tools` yoluna da düşüyor).
  - `scripts.sql`'in Linux SQL Server'da `-f 65001` ile Türkçe karakterleri doğru yazması.
  - Identity migration'ının konteynerde açılışta çalışması.
- **Ortam:** compose varsayılanı `Development`. Production'da çerezler `Secure` olur ve http://localhost üzerinden giriş çalışmaz; önüne HTTPS sonlandıran bir ters vekil gerekir. Development'ta açılışta örnek veri yenilenir, kurye simülasyonu ve `/DemoKontrol` açıktır.
- **Webhook adresi:** Mağaza personelinin `/Entegrasyonum` ekranı Production'da yalnızca https ve özel ağ dışı adresleri kabul eder (SSRF koruması). `http://demostore:8080` bu yüzden Development'ta ya da Admin'in `/ApiKeys` ekranından eklenmeli.
- **CI** GitHub'a gönderilmediği için hiç koşmadı. Runner `windows-latest`: geliştirme Windows'ta yapıldı ve bir test Windows yol ayırıcısını sınıyor. Linux runner denenmedi.
- Veri koruma anahtarları ve yüklenen kurye belgeleri adlandırılmış birimlerde tutulur; SQL verisi `sqldata` biriminde. `docker compose down -v` hepsini siler.
