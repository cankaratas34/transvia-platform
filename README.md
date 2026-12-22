# Transvia

[![CI](https://github.com/cankaratas34/transvia-platform/actions/workflows/ci.yml/badge.svg)](https://github.com/cankaratas34/transvia-platform/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Azure](https://img.shields.io/badge/Azure-Container%20Apps-0078D4)

**Kurye, kargo, yemek, deniz, hava ve demiryolu operasyonlarını tek panelden yöneten B2B SaaS teslimat ve lojistik platformu.**

İşletmeler siparişlerini Transvia'ya API ile gönderir. Operasyon ekibi tüm taşıma modlarını tek ekrandan izler. Son müşteri ise gönderisini giriş yapmadan, takip numarasıyla sorgular.

![Transvia operasyon paneli](docs/readme/panel.jpg)

> Işık Üniversitesi, Yönetim Bilişim Sistemleri bölümünde **YÖBİ3210.1 İleri Web Uygulamaları Geliştirme** dersi için geliştirildi. Kod içindeki proje adı `KuryeOps`'tur. Canlı demo, ders sunumundan sonra kapatıldı.

## Öne çıkanlar

- **Altı taşıma modu, tek panel:** şehir içi kurye, kargo ve dağıtım, yemek, deniz, hava ve demiryolu.
- **Canlı harita:** kurye konumları, rotalar, tahmini teslim süresi ve trafik zaman çizelgesi. Güncellemeler SignalR ile anında gelir.
- **Herkese açık gönderi takibi:** müşteri, takip numarasıyla haritalı durum sayfasını giriş yapmadan görür.
- **REST API:** sipariş, yemek ve sevkiyat uç noktaları. API anahtarları kapsamlıdır ve yalnızca özetleri saklanır. `Idempotency-Key` desteği vardır, OpenAPI belgesi uygulamanın içinden sunulur.
- **Webhook:** durum değişiklikleri HMAC-SHA256 imzasıyla gönderilir. Başarısız teslimler kademeli olarak yeniden denenir (hemen, 5 sn, 30 sn, 2 dk).
- **Paketler:** Starter, Growth ve Scale. Firmanın erişebildiği taşıma modları ve API kapsamları pakete göre belirlenir.
- **Raporlar ve SLA:** teslim süresi, SLA uyumu, kurye performansı, bölge yoğunluğu ve CSV dışa aktarma.
- **Yapay zeka operasyon asistanı:** Azure OpenAI (gpt-4.1-mini) ile sipariş, kurye yükü ve trafik verisini okur, hiçbir kaydı değiştirmez.
- **Servis durumu sayfası:** hizmetlerin erişilebilirliği ve yanıt süreleri.
- **İki örnek müşteri sitesi:** *Sıcak Sepet* (yemek platformu) ve *Moda Kitabevi* (e-ticaret), Transvia'ya yalnızca herkese açık API üzerinden bağlanır.

## Ekranlar

| | |
|---|---|
| ![Ana sayfa](docs/readme/ana-sayfa.jpg) | ![Hizmetler](docs/readme/hizmetler.jpg) |
| Ana sayfa | Hizmetler |
| ![Canlı harita](docs/readme/canli-harita.jpg) | ![Gönderi takibi](docs/readme/gonderi-takibi.jpg) |
| Canlı harita | Herkese açık gönderi takibi |
| ![Kargo](docs/readme/kargo.jpg) | ![Deniz yolu](docs/readme/deniz.jpg) |
| Kargo ve dağıtım | Deniz taşımacılığı |
| ![Hava kargo](docs/readme/hava.jpg) | ![Demiryolu](docs/readme/demiryolu.jpg) |
| Hava kargo | Demiryolu taşımacılığı |
| ![Raporlar](docs/readme/raporlar.jpg) | ![Operasyon asistanı](docs/readme/asistan.jpg) |
| Raporlar | Yapay zeka operasyon asistanı |
| ![Mağaza API'si](docs/readme/magaza-api.jpg) | ![Servis durumu](docs/readme/servis-durumu.jpg) |
| Mağaza API'si belgesi | Servis durumu |
| ![Paketler](docs/readme/paketler.jpg) | |
| Paket karşılaştırma | |

## Teknolojiler

| Alan | Kullanılanlar |
|---|---|
| Uygulama | .NET 10, ASP.NET Core MVC, Web API (aynı uygulamada), Razor |
| Veri | SQL Server / Azure SQL, Entity Framework Core (DB-first), ASP.NET Core Identity |
| Gerçek zamanlı | SignalR, 8 arka plan servisi (`BackgroundService`) |
| Arayüz | Bootstrap 5, Leaflet |
| Yapay zeka | Azure OpenAI (gpt-4.1-mini) |
| Açık veri | Open-Meteo, OpenSky, AISStream, Digitraffic, TomTom Traffic (anahtar yoksa simülasyon) |
| Konteyner | Docker (çok aşamalı imaj, root olmayan kullanıcı, port 8080) |
| CI/CD | GitHub Actions, GitHub Container Registry |
| Bulut | Azure Container Apps (3 uygulama), Azure SQL Database |

## Mimari

Transvia bir **modüler monolittir**: panel, Web API, SignalR ve arka plan servisleri tek bir uygulamada çalışır ve tek veritabanını paylaşır. Örnek müşteri siteleri ayrı uygulamalardır ve Transvia ile yalnızca API ve webhook üzerinden konuşur.

```mermaid
flowchart LR
    subgraph Musteri["Müşteri siteleri"]
        SS["Sıcak Sepet"]
        MK["Moda Kitabevi"]
    end
    U["Operasyon ekibi ve son müşteri"] -->|"HTTPS"| W
    SS -->|"REST API + API anahtarı"| W
    MK -->|"REST API + API anahtarı"| W
    W["Transvia Web<br/>MVC + Web API + SignalR<br/>arka plan servisleri"] -->|"Webhook, HMAC-SHA256"| MK
    W --> DB[("Azure SQL")]
    W --> AI["Azure OpenAI"]
    W --> EXT["Açık veri kaynakları"]
    GH["GitHub Actions"] -->|"3 imaj"| GHCR["GitHub Container Registry"]
    GHCR --> ACA["Azure Container Apps"]
```

**Sayılarla:** 82 tablo, 3 görünüm ve 8 Identity tablosu, 43 controller, 44 servis sınıfı, 8 arka plan servisi ve 760'tan fazla test metodu.

## Klasör yapısı

```
KuryeOps.Web/          Ana uygulama: panel, Web API, SignalR, arka plan servisleri
KuryeOps.SicakSepet/   Örnek yemek platformu (API istemcisi)
KuryeOps.DemoStore/    Örnek e-ticaret sitesi, Moda Kitabevi (API ve webhook istemcisi)
KuryeOps.Tests/        Birim ve entegrasyon testleri
scripts*.sql           DB-first veritabanı betikleri
docker/, deploy/       Yerel Docker yığını ve dağıtım betikleri
docs/                  Tasarım, belgeler ve ekran görüntüleri
.github/workflows/     CI ve Docker imaj yayını
```

## Yerelde çalıştırma

Gereken: Docker Desktop ve PowerShell.

```powershell
git clone https://github.com/cankaratas34/transvia-platform.git
cd transvia-platform
powershell -ExecutionPolicy Bypass -File deploy\test-compose.ps1 -Birak
```

Betik `.env.local` yoksa rastgele parolalarla kendisi oluşturur. SQL Server 2022'yi açar, veritabanını kurup örnek veriyle doldurur, üç imajı derler, uygulamaları başlatıp kontrollerini yapar. `-Birak` verilmezse kontroller bitince yığını kapatır.

| Uygulama | Adres |
|---|---|
| Transvia | http://localhost:5005 |
| Moda Kitabevi | http://localhost:5100 |
| Sıcak Sepet | http://localhost:5200 |

Ayrıntılar ve oturum açmayla ilgili not için [docs/DOCKER.md](docs/DOCKER.md), Azure'a dağıtım için [docs/deploy/DEPLOY.md](docs/deploy/DEPLOY.md).

## CI/CD

- `ci.yml`: her push'ta derleme (uyarılar hata sayılır) ve tüm testler.
- `docker.yml`: `v*` etiketiyle ya da elle tetiklenir. Testleri koşar, üç imajı derleyip GitHub Container Registry'ye gönderir.

## Güvenlik

- Repoda gerçek anahtar ya da parola yoktur. Sırlar yerelde `user-secrets` ve `.env.local`'da, Azure'da Container Apps sırlarında tutulur. `.env.example` yalnızca sahte değerler içerir.
- API anahtarları kapsamlıdır (`shipments:read`, `milestones:write` vb.), ham anahtar yalnızca bir kez gösterilir ve veritabanında özeti saklanır.
- Webhook gövdeleri HMAC-SHA256 ile imzalanır, webhook adresleri SSRF'ye karşı denetlenir.
- Rol tabanlı erişim: platform yöneticisi, firma personeli ve kurye rolleri birbirinin verisini görmez.

## Yol haritası

Kurumsal ölçeğe geçiş için planlanan adımlar:

- Açık portların ve güvenlik açıklarının sürekli taranması (açık kaynak araçlarla)
- Bulunan açıkları otomatik olarak kapatan bir süreç
- Sırların Azure Key Vault'a taşınması
- Veritabanı ve servisler için Private Endpoint
- Ağ trafiğinin NSG kurallarıyla sınırlandırılması

## Teşekkür

Proje boyunca yol gösteren ders hocam ve proje mentörüm **Dr. Şahin Aydın**'a teşekkür ederim.

Geliştirme sürecinde Claude Code gibi yapay zeka destekli araçlardan yararlanıldı.

---

**Can Karataş** · Işık Üniversitesi, Yönetim Bilişim Sistemleri
