# Transvia açılış sitesi: içerik ve bağlantı haritası

Bu dosya, açılış sitesindeki TÜM metinlerin Türkçe ve İngilizce halini içerir. Claude Code bunu birebir kullanır (resx / json yerelleştirme dosyası olarak); metinleri kendi kafasından yazmaz ve değiştirmez. `[...]` içindeki alanları Can doldurur.

## Sayfa yapısı ve bağlantılar (hepsi dolu bir hedefe gider)

| Öğe | Hedef | İçerik |
|---|---|---|
| Takip kutusu ve "Takip Et" | `GET /t?no=...` | Numarayı arar; `/t/{token}` sayfasına yönlendirir; bulunamazsa "Bu numara ile gönderi bulunamadı" mesajı |
| Destek al (takip kartında) | `#destek` | SSS ve iletişim bölümü |
| Kurumsal teklif, Teklif iste, Teklif alın | `#teklif` | Teklif formu; `POST /Teklif` → `QuoteRequests` tablosu, teşekkür sayfası, Admin panelinde liste |
| Paketleri gör, Paket karşılaştırma | `#paketler` | Karşılaştırma tablosu |
| Kargo Dağıtım, Hizmetler, footer hizmet linkleri | `#hizmetler`, `#kurye`, `#kargo`, `#deniz`, `#hava`, `#demiryolu` | Hizmet kartları |
| Liman ve Havalimanı Operasyonları | `#panel` | Panel tanıtımı ve gerçek ekran görüntüleri |
| Destek Hattı kutusu | `#destek` | SSS ve iletişim bölümü |
| Servis duyuruları (üst çubuk), footer "Servis Durumu" | `/Durum` | Servis durumu sayfası (aşağıda), gerçek ölçümlerle |
| Destek hattı numarası (üst çubuk), Telefon kartı | `tel:+905000000000` | Telefon araması |
| E-posta kartı | `mailto:` | E-posta |
| Oturum Aç, Panele giriş yap | `/Account/Login` | Mevcut giriş; sonra `/Hesap` ve "Panele git" |
| Hakkımızda, Yasal Bilgiler | `#hakkimizda`, `#yasal` | Sayfa içi bölümler |
| TR / EN | dil seçimi | Çerezle saklanır, tüm metinler yerelleşir, `<html lang>` değişir |

## Paket tablosu

Tablo dört gruba ayrılır (grup satırı gri bantlıdır, sadece `n` alanı vardır): Taşıma modülleri, Entegrasyon, Ölçek ve yönetim, Destek. "Aylık ücret" satırı YOKTUR; fiyat bilgisi kurumsal teklifle verilir. Sitede API bölümü ve API PDF'i YOKTUR; API ürünün içinde kalır (Swagger `/docs/api` panelden ve Entegrasyonum sayfasından erişilir), kamuya açık sitede sunulmaz.

Her satırın adının yanında küçük bir "i" simgesi vardır. Fare üzerine gelince (klavyede odaklanınca, dokunmatikte dokununca) büyüyerek açılan koyu lacivert küçük bir kutuda `tip` metni görünür. Son 3 satırın kutusu yukarı açılır. Kutu metinleri aşağıdaki `rows` listesindeki `tip` alanıdır (TR/EN).

Önemli: Yalnızca taşıma modülleri, API anahtarı (yetki kapsamı) ve Webhook satırları kodda karşılığı olan özelliklerdir; tablodaki değerleri kodla birebir aynı tut (paket tablosu/plan tablosu neyse). Kota, kullanıcı sayısı, raporlama, kurulum/eğitim, özel entegrasyon ve SLA satırları satış metnidir; bunlar için kodda yeni bir kısıt yazma, değerleri olduğu gibi göster. Growth ile Scale arasındaki farkı bu satırlar belirgin kılar, azaltma.

## Panel ekran görüntüleri

Sitedeki "Transvia Panel" bölümünde şimdilik 3 sekme vardır: Deniz, Hava, Demiryolu. Kargo modülü bitince "Kargo", kurye ekranı yeni menüyle çekilince "Kurye" sekmesi eklenir. Görüntüler gerçek panelden alınır (`scripts/screenshots.mjs`), TAM 1440x900 (16:10) ve kırpılmadan çekilir; sayfada tarayıcı penceresi çerçevesi içinde `aspect-ratio:16/10` ile gösterilir. MARKA ADI DEĞİŞTİKTEN SONRA yeniden çekilir (tasarımdaki görüntülerde üst çubuktaki eski ad "Transvia" olarak elle değiştirildi). Örnek veri olduğu altyazıda yazar. Dosyalar `wwwroot/img/panel/` (deniz.jpg, hava.jpg, demiryolu.jpg).

## Hero arka planı

Gerçek, telifsiz video (gemi, uçak, tren, kamyon; Mixkit ücretsiz lisansı, atıf gerekmez). Dosyalar `docs/transvia-varliklar/video/` altında hazırdır; web projesinin `wwwroot/video/` klasörüne kopyalanır: `gemi.mp4`, `ucak.mp4`, `tren.mp4`, `kamyon.mp4` ve aynı adlı `.jpg` poster kareleri. Ayrıntı planın Global Kısıtlar bölümünde.

## Yazı tipi

Roboto (Google Fonts): UPS web sitesinin kullandığı sans-serif ile görsel olarak aynı aile. UPS'in kurumsal yazı tipi lisanslıdır, kullanılamaz.

## Metinler (Türkçe)

- `announce`: Yeni: Kargo modülü yayında. Şube, depo ve mahalle bazlı dağıtım tek platformda.
- `hotline`: Destek hattı: +90 500 000 00 00 (bağlantı: `tel:+905000000000`)
- `notices`: Servis duyuruları
- `about`: Hakkımızda
- `nav`:
  - t=Hizmetler | h=/hizmetler | b=yeni sekme
  - t=Gönderi Takibi | h=/gonderi-takibi | b=yeni sekme
  - t=Paketler | h=/paketler | b=yeni sekme
  - t=Transvia Panel | h=#panel
  - t=Destek | h=/destek | b=yeni sekme
  - t=Hakkımızda | h=#hakkimizda
- `signin`: Oturum Aç
- `h0` (sayfanın ANA başlığı, hero'da video üstünde, beyaz, `<h1>`): Taşıma operasyonunuzu tek platformdan yönetin
- `s0` (h0 altındaki açıklama): Kurye, kargo, deniz, hava ve demiryolu gönderilerini tek panelde izleyin. Müşterileriniz gönderilerini tek bir takip numarasıyla görsün.
- `h1` (takip kartının başlığı, `<h2>`): Gönderinizi takip edin
- `sub`: Takip numaranızı girin, gönderinizin nerede olduğunu görün.
- `ph`: Takip numarası (örn. KO-30419)
- `track`: Takip Et
- `hl`:
  - t=Teslimatı yeniden planla | h=/yeniden-planla
  - t=Destek al | h=/destek | b=yeni sekme
- `c1t`: Kurumsal teklif
- `c1p`: Operasyonunuza uygun paket ve fiyat bilgisi alın.
- `c1b`: Teklif iste
- `c2t`: Paketleri karşılaştırın
- `c2p`: Starter, Growth ve Scale paketlerinin kapsamını inceleyin.
- `c2b`: Paketleri gör
- `qh`: İhtiyacınız olanı hızla bulun
- `tiles`:
  - t=Gönderi Takibi | l=Takip numarası girin | h=#takip
  - t=Kurumsal Teklif | l=Teklif isteyin | h=#teklif
  - t=Paket Karşılaştırma | l=Paketleri inceleyin | h=#paketler
  - t=Kargo Dağıtım | l=Hizmeti inceleyin | h=#panel | tab=kargo
  - t=Liman ve Havalimanı Operasyonları | l=Panel özelliklerine bakın | h=#panel | tab=deniz
  - t=Destek Hattı | l=Bize ulaşın | h=#destek
- `sh`: Hizmetlerimiz
- `svc`:
  - id=kurye | c=#F59E0B | t=Şehir İçi Kurye | p=Anlık siparişlerde otomatik kurye ataması, canlı konum takibi ve müşteriye gönderilen takip bağlantısı.
  - id=kargo | c=#6366F1 | t=Kargo ve Dağıtım | p=Her kargocu kendi mahalle bölgesindeki gönderilerden sorumludur. Şube, aktarma merkezi ve depolar haritada izlenir; durum bilgisi dağıtıma çıkıştan teslimata kadar güncellenir.
  - id=deniz | c=#14B8A6 | t=Deniz Taşımacılığı | p=Konteyner ve gemi hareketlerinin harita üzerinden izlenmesi. Liman operasyonları, boş konteyner çıkışı, gate-in ve demuraj takibi.
  - id=hava | c=#F5A524 | t=Hava Kargo | p=Uçuş bazlı yük takibi. Hava konşimentosu (AWB), manifesto ve havalimanı operasyon adımları tek ekranda.
  - id=demiryolu | c=#F43F5E | t=Demiryolu Taşımacılığı | p=Tren ve vagon takibi. İstasyon geçişleri, sınır işlemleri ve CIM/SMGS taşıma belgesi durumları.
- `ph2`: Transvia Panel ile operasyonunuzu tek yerden yönetin
- `pp`: Sipariş ve gönderilerinizi canlı harita, kilometre taşları ve durum geçmişi ile izleyin. Her kullanıcı yalnızca yetkili olduğu taşıma moduna ait ekranlara erişir.
- `pl`:
  - Şirket hesabınızla giriş yapın.
  - Üyelik ve firma bilgilerinizi hesabınızdan güncelleyin.
  - Yetkili olduğunuz operasyon paneline tek adımda geçin.
- `pb`: Panele giriş yap
- `cap`: Örnek veriyle hazırlanmış ekran görüntüsü.
- `tabs`:
  - Kurye
  - Kargo
  - Deniz
  - Hava
  - Demiryolu
- `plh`: Paketler
- `pls`: Operasyonunuza uygun paketi seçin; fiyat bilgisi için kurumsal teklif isteyin. Yapay zeka asistanı ek modül olarak etkinleştirilir.
- `plcols`:
  - n=Starter | s=Şehir içi kurye operasyonları için | b=
  - n=Growth | s=Çok modlu, büyüyen operasyonlar için | b=Önerilen
  - n=Scale | s=Tüm taşıma modları ve kurumsal ölçek için | b=Kurumsal
- `rows`:
  - n=Taşıma modülleri | a= | b= | c= | tip=
  - n=Şehir içi kurye | a=✓ | b=✓ | c=✓ | tip=Yemek, market ve belge gibi şehir içi teslimatların yönetimi: kurye atama, canlı konum takibi ve teslim kaydı.
  - n=Kargo ve dağıtım | a=– | b=✓ | c=✓ | tip=Şube, aktarma merkezi ve depo ağıyla çalışan kargo operasyonu. Gönderiler mahalle bazlı bölgelere ve kuryelere otomatik atanır.
  - n=Deniz taşımacılığı | a=– | b=✓ | c=✓ | tip=Konteyner ve gemi hareketlerinin harita üzerinde izlenmesi. Liman çıkışı, gate-in ve demuraj süreçlerinin takibi.
  - n=Hava kargo | a=– | b=✓ | c=✓ | tip=Uçuş bazlı yük takibi. Hava konşimentosu (AWB), manifesto ve havalimanı operasyon adımlarının yönetimi.
  - n=Demiryolu taşımacılığı | a=– | b=– | c=✓ | tip=Tren ve vagon takibi, istasyon ve sınır geçişleri, CIM/SMGS taşıma belgesi durumları.
  - n=Entegrasyon | a= | b= | c= | tip=
  - n=API anahtarı | a=Temel kapsam | b=Genişletilmiş kapsam | c=Tüm kapsamlar | tip=Yazılımınızın Transvia'ya güvenli biçimde bağlanmasını sağlayan şifre benzeri bir anahtar. Sipariş ve gönderi oluşturmak, durum sorgulamak için kullanılır. Yetki kapsamı paketinize göre belirlenir.
  - n=Webhook | a=– | b=✓ | c=✓ | tip=Bir gönderide değişiklik olduğunda (oluşturuldu, yola çıktı, teslim edildi gibi) Transvia'nın yazılımınıza otomatik bildirim göndermesi. Durumu sürekli sorgulamanız gerekmez.
  - n=Özel entegrasyon desteği | a=– | b=– | c=✓ | tip=ERP, depo veya muhasebe yazılımınızla Transvia arasındaki bağlantının Transvia ekibiyle birlikte kurulması.
  - n=Ölçek ve yönetim | a= | b= | c= | tip=
  - n=Aylık gönderi kotası | a=Başlangıç kotası | b=Genişletilmiş kota | c=Yüksek hacim, özel kota | tip=Bir ayda oluşturabileceğiniz sipariş ve gönderi sayısı. Her gönderi kotada bir sipariş olarak sayılır.
  - n=Kullanıcı sayısı | a=Küçük ekip | b=Orta ölçekli ekip | c=Sınırsız | tip=Panele giriş yapacak operasyon, dağıtım ve saha ekibiniz. Her kullanıcı yalnızca yetkili olduğu taşıma modunu görür.
  - n=Raporlama | a=Temel raporlar | b=Gelişmiş raporlar | c=Özel raporlar ve veri dışa aktarma | tip=Teslim performansı, gecikmeler ve operasyon yoğunluğu gibi göstergelerin raporlanması.
  - n=Destek | a= | b= | c= | tip=
  - n=Destek | a=E-posta | b=Öncelikli destek | c=7/24 destek ve özel hesap yöneticisi | tip=Teknik ve operasyonel sorularınız için ulaşabileceğiniz destek kanalı ve yanıt önceliği.
  - n=Kurulum ve eğitim | a=Dokümantasyon | b=Online eğitim | c=Yerinde kurulum ve eğitim | tip=Platformun şirketinizde devreye alınması ve ekibinizin eğitimi.
  - n=Hizmet seviyesi (SLA) | a=– | b=Standart SLA | c=Özel SLA | tip=Platformun erişilebilirliği ve destek yanıt süreleri için verilen taahhüt.
- `plb`: Teklif alın
- `qth`: Kurumsal teklif alın
- `qtp`: Formu doldurun, satış ekibimiz en kısa sürede sizinle iletişime geçsin.
- `f`: {'n': 'Ad soyad', 'c': 'Şirket', 'e': 'E-posta', 'p': 'Telefon', 'm': 'Taşıma modları', 'v': 'Aylık tahmini gönderi sayısı', 'x': 'Mesajınız', 's': 'Teklif talebini gönder', 'k': 'Verileriniz yalnızca teklif sürecinde kullanılır.'}
- `modes`:
  - Kurye
  - Kargo
  - Deniz
  - Hava
  - Demiryolu
- `dh`: Destek
- `faq`:
  - q=Gönderimi nasıl takip ederim? | a=Ana sayfadaki takip alanına gönderi numaranızı girin. Kurye, kargo, deniz, hava ve demiryolu gönderileri aynı alandan sorgulanır.
  - q=Teslimat zamanını değiştirebilir miyim? | a=Teslimat planı gönderen firma tarafından yönetilir. Yeniden planlama için gönderen firmayla iletişime geçin; firma, panelden yeni teslimat planı oluşturabilir.
  - q=Gönderim gecikti, ne yapmalıyım? | a=Takip sayfasındaki son durumu ve tahmini zamanı kontrol edin. Gecikme sürerse destek hattımızı arayın veya aşağıdaki e-posta adresine yazın.
  - q=Şirketim için hesap nasıl açılır? | a=Kurumsal teklif formunu doldurun. Satış ekibimiz paket seçimi ve hesap kurulumu için sizinle iletişime geçer.
  - q=API anahtarını nereden alırım? | a=Panele giriş yaptıktan sonra Entegrasyonum sayfasından anahtar oluşturabilirsiniz. Yetki kapsamları paketinize göre belirlenir.
  - q=Hasar veya kayıp bildirimi nasıl yapılır? | a=Takip numaranızla birlikte destek e-posta adresimize yazın. Başvurunuz kayıt altına alınır ve incelenir.
- `ct`:
  - t=Telefon | v=+90 500 000 00 00 | bağlantı `tel:+905000000000`
  - t=E-posta | v=destek@transvia.example | bağlantı `mailto:destek@transvia.example` (küçük harf, Türkçe karaktersiz; eski `destek@transvia.example` yazımı yanlıştı, her yerde değiştir)
  - t=Adres | v=Şile, İstanbul | bağlantı Google Haritalar araması
  - t=Teklif ve kurumsal görüşmeler | v=09.00 – 18.00
- `abh`: Hakkımızda
- `abp`: Transvia, kurye, kargo, deniz, hava ve demiryolu operasyonlarını tek platformda toplayan bir B2B lojistik operasyon yazılımıdır. Kurumsal müşterilerin gönderilerini izlemesini, ekiplerini taşıma moduna göre yetkilendirmesini ve sistemlerini entegre etmesini sağlar.
- `lh`: Yasal Bilgiler
- `legal`:
  - q=Hüküm ve Koşullar | a=Transvia hizmetleri, kurumsal müşterilerle yapılan hizmet sözleşmesi çerçevesinde sunulur. Taşıma süreleri ve sorumluluk sınırları sözleşmede belirtilir.
  - q=Gizlilik Bildirimi (KVKK) | a=Kişisel veriler 6698 sayılı KVKK kapsamında yalnızca hizmetin sunulması, teklif ve destek süreçleri için işlenir. Veri sahibi olarak başvuru haklarınızı destek e-postası üzerinden kullanabilirsiniz.
  - q=Çerez Politikası | a=Site, oturum ve dil tercihi için zorunlu çerezleri kullanır. İsteğe bağlı çerezler yalnızca onayınızla etkinleştirilir.
- `fc`:
  - t=Bu Site | l=[t=Gönderi Takibi | h=/gonderi-takibi; t=Hizmetler | h=/hizmetler; t=Destek | h=/destek; t=Teklif Al | h=#teklif]
  - t=Hizmetler | l=[t=Kurye | h=/hizmetler/kurye; t=Kargo | h=/hizmetler/kargo; t=Deniz | h=/hizmetler/deniz; t=Hava | h=/hizmetler/hava; t=Demiryolu | h=/hizmetler/demiryolu]
  - t=Transvia | l=[t=Hakkımızda | h=#hakkimizda; t=Yasal Bilgiler | h=#yasal]
- `copy`: © 2026 Transvia. Tüm hakları saklıdır. Bu site, Işık Üniversitesi İleri Web Tasarım dersi kapsamında hazırlanmış bir proje demosudur.

## Metinler (English)

- `announce`: New: the Parcel module is now available. Branch, depot and district-based distribution on one platform.
- `hotline`: Support line: [SUPPORT NUMBER]
- `notices`: Service notices
- `about`: About us
- `nav`:
  - t=Services | h=/hizmetler | b=new tab
  - t=Tracking | h=/gonderi-takibi | b=new tab
  - t=Plans | h=/paketler | b=new tab
  - t=Transvia Panel | h=#panel
  - t=Support | h=/destek | b=new tab
  - t=About us | h=#hakkimizda
- `signin`: Sign in
- `h0` (main page title, white over the hero video, `<h1>`): Run your entire transport operation on one platform
- `s0` (text under h0): Manage courier, parcel, sea, air and rail shipments in one panel, and let your customers follow every shipment with a single tracking number.
- `h1` (tracking card title, `<h2>`): Track your shipment
- `sub`: Enter your tracking number to see where your shipment is.
- `ph`: Tracking number (e.g. KO-30419)
- `track`: Track
- `hl`:
  - t=Reschedule delivery | h=/yeniden-planla
  - t=Get support | h=/destek | b=new tab
- `c1t`: Business quote
- `c1p`: Get plan and pricing information tailored to your operation.
- `c1b`: Request a quote
- `c2t`: Compare plans
- `c2p`: Review what is included in Starter, Growth and Scale.
- `c2b`: View plans
- `qh`: Find what you need
- `tiles`:
  - t=Shipment Tracking | l=Enter a tracking number | h=#takip
  - t=Business Quote | l=Request a quote | h=#teklif
  - t=Plan Comparison | l=Compare plans | h=#paketler
  - t=Parcel Distribution | l=Learn more | h=#panel | tab=kargo
  - t=Port and Airport Operations | l=See platform features | h=#panel | tab=deniz
  - t=Support Line | l=Contact us | h=#destek
- `sh`: Our services
- `svc`:
  - id=kurye | c=#F59E0B | t=City Courier | p=Automatic courier assignment for on-demand orders, live location tracking and a tracking link sent to the customer.
  - id=kargo | c=#6366F1 | t=Parcel and Distribution | p=Each courier is responsible for parcels in an assigned district. Branches, transfer hubs and depots are tracked on the map, with status updates from out for delivery to delivered.
  - id=deniz | c=#14B8A6 | t=Sea Freight | p=Container and vessel movements tracked on a live map, together with port operations, empty container release, gate-in and demurrage monitoring.
  - id=hava | c=#F5A524 | t=Air Cargo | p=Flight-based cargo tracking. Air waybill (AWB), manifest and airport handling steps on a single screen.
  - id=demiryolu | c=#F43F5E | t=Rail Freight | p=Train and wagon tracking, covering station passages, border procedures and CIM/SMGS consignment note status.
- `ph2`: Run your operation from one place with Transvia Platform
- `pp`: Monitor orders and shipments with a live map, milestones and status history. Each user can only access the screens for the transport mode they are authorised for.
- `pl`:
  - Sign in with your company account.
  - Update membership and company details from your account.
  - Go straight to the operations panel you are authorised for.
- `pb`: Go to the platform
- `cap`: Screenshot with sample data.
- `tabs`:
  - Courier
  - Parcel
  - Sea
  - Air
  - Rail
- `plh`: Plans
- `pls`: Choose the plan that fits your operation and request a business quote for pricing. The AI assistant is available as an add-on module.
- `plcols`:
  - n=Starter | s=For city courier operations | b=
  - n=Growth | s=For growing multi-mode operations | b=Recommended
  - n=Scale | s=For all modes and enterprise scale | b=Enterprise
- `rows`:
  - n=Transport modules | a= | b= | c= | tip=
  - n=City courier | a=✓ | b=✓ | c=✓ | tip=Management of city deliveries such as food, groceries and documents: courier assignment, live location tracking and proof of delivery.
  - n=Parcel and distribution | a=– | b=✓ | c=✓ | tip=Parcel operations across branches, transfer hubs and depots. Shipments are assigned automatically to neighbourhood zones and couriers.
  - n=Sea freight | a=– | b=✓ | c=✓ | tip=Container and vessel tracking on a live map, including port release, gate-in and demurrage follow-up.
  - n=Air cargo | a=– | b=✓ | c=✓ | tip=Flight-based cargo tracking with air waybill (AWB), manifest and airport handling steps.
  - n=Rail freight | a=– | b=– | c=✓ | tip=Train and wagon tracking, station and border crossings, and CIM/SMGS consignment note status.
  - n=Integration | a= | b= | c= | tip=
  - n=API key | a=Basic scope | b=Extended scope | c=Full scope | tip=A password-like key that lets your software connect securely to Transvia to create orders and shipments and query their status. Permission scope depends on your plan.
  - n=Webhook | a=– | b=✓ | c=✓ | tip=Transvia automatically notifies your software when a shipment changes (created, departed, delivered). You do not need to keep polling for status.
  - n=Custom integration support | a=– | b=– | c=✓ | tip=Setting up the connection between Transvia and your ERP, warehouse or accounting software together with the Transvia team.
  - n=Scale and management | a= | b= | c= | tip=
  - n=Monthly shipment quota | a=Starter quota | b=Extended quota | c=High volume, custom quota | tip=The number of orders and shipments you can create per month. Each shipment counts as one order.
  - n=Number of users | a=Small team | b=Mid-size team | c=Unlimited | tip=Operations, dispatch and field staff who sign in to the platform. Each user only sees the transport mode they are authorised for.
  - n=Reporting | a=Basic reports | b=Advanced reports | c=Custom reports and data export | tip=Reports on delivery performance, delays and operational load.
  - n=Support | a= | b= | c= | tip=
  - n=Support | a=Email | b=Priority support | c=24/7 support and a dedicated account manager | tip=The support channel and response priority for your technical and operational questions.
  - n=Onboarding and training | a=Documentation | b=Online training | c=On-site setup and training | tip=Getting the platform live in your company and training your team.
  - n=Service level (SLA) | a=– | b=Standard SLA | c=Custom SLA | tip=The commitment on platform availability and support response times.
- `plb`: Get a quote
- `qth`: Request a business quote
- `qtp`: Complete the form and our sales team will contact you shortly.
- `f`: {'n': 'Full name', 'c': 'Company', 'e': 'Email', 'p': 'Phone', 'm': 'Transport modes', 'v': 'Estimated monthly shipments', 'x': 'Your message', 's': 'Submit request', 'k': 'Your details are used only for the quotation process.'}
- `modes`:
  - Courier
  - Parcel
  - Sea
  - Air
  - Rail
- `dh`: Support
- `faq`:
  - q=How do I track my shipment? | a=Enter your shipment number in the tracking field on the home page. Courier, parcel, sea, air and rail shipments are all searched from the same field.
  - q=Can I change the delivery time? | a=The delivery plan is managed by the sending company. To reschedule, contact the sender, who can create a new delivery plan from the platform.
  - q=My shipment is delayed. What should I do? | a=Check the latest status and estimated time on the tracking page. If the delay continues, call our support line or write to the email address below.
  - q=How do I open an account for my company? | a=Complete the business quote form. Our sales team will contact you to select a plan and set up your account.
  - q=Where do I get an API key? | a=After signing in, you can create a key on the Integration page. Permission scopes depend on your plan.
  - q=How do I report damage or loss? | a=Write to our support email with your tracking number. Your report will be logged and reviewed.
- `ct`:
  - t=Phone | v=+90 500 000 00 00 | link `tel:+905000000000`
  - t=Email | v=destek@transvia.example | link `mailto:destek@transvia.example`
  - t=Address | v=Şile, Istanbul | link Google Maps search
  - t=Quotes and corporate meetings | v=09:00 – 18:00
- `abh`: About us
- `abp`: Transvia is a B2B logistics operations platform that brings courier, parcel, sea, air and rail operations together. It lets business customers track their shipments, authorise teams by transport mode and integrate their systems.
- `lh`: Legal information
- `legal`:
  - q=Terms and Conditions | a=Transvia services are provided under the service agreement with business customers. Transit times and liability limits are set out in the agreement.
  - q=Privacy Notice | a=Personal data is processed only to provide the service and for quotation and support, in line with applicable data protection law. You can exercise your data subject rights via the support email.
  - q=Cookie Policy | a=The site uses essential cookies for session and language preference. Optional cookies are enabled only with your consent.
- `fc`:
  - t=This Site | l=[t=Tracking | h=/gonderi-takibi; t=Services | h=/hizmetler; t=Support | h=/destek; t=Get a quote | h=#teklif]
  - t=Services | l=[t=Courier | h=/hizmetler/kurye; t=Parcel | h=/hizmetler/kargo; t=Sea | h=/hizmetler/deniz; t=Air | h=/hizmetler/hava; t=Rail | h=/hizmetler/demiryolu]
  - t=Transvia | l=[t=About us | h=#hakkimizda; t=Legal information | h=#yasal]
- `copy`: © 2026 Transvia. All rights reserved. This site is a project demo prepared for the Advanced Web Design course at Işık University.

## Servis Durumu sayfası (`/Durum`)

Tasarım ekranı: artifact'taki "Servis durumu" tahtası. Canlı sayfada sağ üstteki "Tasarım önizlemesi" kutusu (durum seçici) OLMAZ; durum gerçek ölçümlerden gelir. Ekrandaki sayılar tasarım örneğidir, canlıda uydurma sayı gösterilmez.

Sayfa başlığı: **Servis Durumu** · alt metin: Transvia hizmetlerinin anlık erişilebilirlik ve performans bilgileri. Sayfa 60 saniyede bir otomatik yenilenir.

Durum başlıkları (TR / EN):
- Hepsi normal: Tüm sistemler normal çalışıyor | All systems operational
  - Şu anda bilinen bir sorun yok. Tüm hizmetler son kontrolde yanıt verdi. | No known issues right now. Every service responded at the last check.
- Performans düşüşü: Bazı hizmetlerde performans düşüşü yaşanıyor | Some services are experiencing degraded performance
  - Sipariş ve gönderi API'si normalden yavaş çalışıyor. Ekibimiz konuyu inceliyor. Gönderi ve sipariş kayıtlarınız etkilenmiyor. | The order and shipment API is running slower than normal. Our team is investigating. Your shipment and order records are not affected.
- Kesinti: Bir hizmette kesinti yaşanıyor | A service is currently down
  - Canlı takip hizmetine ulaşılamıyor. Ekibimiz sorun üzerinde çalışıyor. Gönderi kayıtları ve takip sayfaları çalışmaya devam ediyor. | The live tracking service is unreachable. Our team is working on it. Shipment records and tracking pages keep working.

Hizmet satırları: Transvia Panel (Operasyon ve yönetim ekranları); Gönderi takip sayfası (Müşterilerin takip numarasıyla baktığı herkese açık sayfa); Sipariş ve gönderi API'si (Sistem entegrasyonları için REST API); Webhook teslimi (Durum ve kilometre taşı bildirimleri); Canlı takip (Haritada anlık konum ve durum güncellemeleri); Harita katmanları (Harita altlıkları (dış sağlayıcılar))

Durum etiketleri: Çalışıyor, Performans düşüşü, Kesinti

Geçmiş olaylar bölümü: Geçmiş olaylar (son 30 gün); destek bandı: Sorun mu yaşıyorsunuz? Destek ekibimize 7/24 ulaşabilirsiniz.

Bölümler: durum başlığı, 4 özet kutusu (genel durum, 90 günlük erişilebilirlik, ortalama API yanıt süresi, son 30 günde olay), güncel olay (sadece sorun varsa; saat saat güncellemeler), planlı bakım kutusu (sorun yoksa), hizmet satırları (durum, yanıt süresi, 90 gün erişilebilirlik, 90 günlük çubuk), API yanıt süresi grafiği (son 24 saat, ortalama ve p95), geçmiş olaylar (30 gün), destek bandı (telefon, e-posta).

## Giriş, şifremi unuttum ve hesap ayarları (Türkçe)

Giriş sayfası `/Account/Login`, şifre sıfırlama `/Account/ForgotPassword` ve `/Account/ResetPassword`, hesap ayarları `/Hesap`. Tasarım: `docs/tasarim/Giris.dc.html` ve `Hesap.dc.html` (+ `giris-*.png`, `hesap-*.png`). Tasarımdaki sarı kesik çizgili "Tasarım önizlemesi" seçicisi canlı sayfada YOKTUR. Örnek değerler (Ayşe Demir, Örnek Lojistik, anahtarlar, giriş geçmişi, 1.284 gönderi) tasarım örneğidir; canlıda gerçek veri gelir, veri yoksa "—".

### Giriş / şifre sıfırlama metinleri

- `crumb`: Ana sayfa
- `t_login`: Oturum aç
- `s_login`: Transvia hesabınızla devam edin.
- `email`: E-posta
- `pass`: Şifre
- `show`: Göster
- `hide`: Gizle
- `remember`: Beni hatırla
- `btn_login`: Oturum aç
- `forgot`: Şifremi unuttum
- `noacc`: Hesabınız yok mu?
- `quote`: Kurumsal teklif alın
- `err`: E-posta veya şifre hatalı. Tekrar deneyin ya da şifrenizi sıfırlayın.
- `lock`: Çok fazla hatalı deneme yapıldı. Güvenliğiniz için hesap 15 dakika kilitlendi. Beklemek istemezseniz şifrenizi sıfırlayabilirsiniz.
- `t_forgot`: Şifrenizi mi unuttunuz?
- `s_forgot`: Hesabınızın e-posta adresini girin. Şifre sıfırlama bağlantısı göndereceğiz.
- `btn_forgot`: Sıfırlama bağlantısı gönder
- `back`: Girişe dön
- `t_sent`: E-postanızı kontrol edin
- `s_sent`: Bu adres bir hesaba kayıtlıysa şifre sıfırlama bağlantısı gönderdik. Bağlantı 30 dakika geçerlidir. E-posta gelmezse gereksiz klasörüne de bakın.
- `resend`: Bağlantı gelmedi mi? Tekrar gönder
- `t_reset`: Yeni şifre belirleyin
- `s_reset`: Hesabınız için yeni bir şifre seçin.
- `np`: Yeni şifre
- `np2`: Yeni şifre (tekrar)
- `rule`: En az 8 karakter olmalı, harf ve rakam içermelidir.
- `btn_reset`: Şifreyi kaydet
- `t_exp`: Bağlantı geçersiz
- `s_exp`: Bu bağlantının süresi dolmuş veya daha önce kullanılmış. Yeni bir sıfırlama bağlantısı isteyin.
- `btn_exp`: Yeni bağlantı iste
- `t_done`: Şifreniz güncellendi
- `s_done`: Yeni şifrenizle oturum açabilirsiniz. Güvenliğiniz için diğer cihazlardaki oturumlar kapatıldı.
- `btn_done`: Oturum aç

### Hesap ayarları metinleri

- `crumb`: Ana sayfa
- `h1`: Hesabım
- `who`: Örnek Lojistik A.Ş.
- `go`: Panele git
- `logout`: Çıkış yap
- `tabs`: Profil / Firma bilgileri / Güvenlik / Bildirimler / API anahtarları / Paket ve kullanım
- `save`: Değişiklikleri kaydet
- `p_t`: Profil
- `p_s`: Kişisel bilgileriniz ve dil tercihiniz.
- `f_name`: Ad soyad
- `f_email`: E-posta
- `f_phone`: Telefon
- `f_lang`: Arayüz dili
- `f_role`: Rol
- `v_name`: Ayşe Demir
- `v_email`: ayse.demir@ornek.com
- `v_phone`: +90 532 000 00 00
- `v_role`: Firma yöneticisi
- `email_note`: E-posta adresi giriş bilgisidir. Değiştirmek için destek ekibine yazın.
- `langs`: Türkçe / English
- `c_t`: Firma bilgileri
- `c_s`: Faturalarda ve gönderi belgelerinde bu bilgiler kullanılır.
- `c_name`: Firma adı
- `c_tax`: Vergi numarası
- `c_email`: Firma e-postası
- `c_phone`: Firma telefonu
- `c_addr`: Adres
- `cv_name`: Örnek Lojistik A.Ş.
- `cv_tax`: 1234567890
- `cv_email`: operasyon@ornek.com
- `cv_phone`: +90 212 000 00 00
- `cv_addr`: Şile, İstanbul
- `c_note`: Firma bilgilerini yalnızca firma yöneticisi düzenleyebilir.
- `s_t`: Güvenlik
- `s_s`: Şifrenizi değiştirin ve hesabınıza yapılan girişleri izleyin.
- `s_cur`: Mevcut şifre
- `s_new`: Yeni şifre
- `s_new2`: Yeni şifre (tekrar)
- `s_btn`: Şifreyi değiştir
- `s_rule`: En az 8 karakter olmalı, harf ve rakam içermelidir.
- `l_t`: Son oturum açmalar
- `l_h`: Tarih / Cihaz / Durum
- `logins`:
  - d=17 Ara 2026 13:12 | v=Chrome · Windows | r=Başarılı
  - d=16 Ara 2026 09:48 | v=Safari · iPhone | r=Başarılı
  - d=15 Ara 2026 22:03 | v=Chrome · Windows | r=Hatalı şifre
- `out_all`: Tüm cihazlardaki oturumları kapat
- `out_btn`: Tüm oturumları kapat
- `out_note`: Bu cihaz dahil her yerde yeniden giriş yapmanız gerekir.
- `n_t`: Bildirimler
- `n_s`: Hangi e-postaları almak istediğinizi seçin.
- `notes`:
  - t=Teslimat durumu | d=Gönderileriniz durum değiştirdiğinde e-posta alın.
  - t=Servis duyuruları | d=Kesinti ve planlı bakım duyurularını alın.
  - t=Webhook hata uyarısı | d=Webhook gönderimleri başarısız olursa haber alın.
  - t=Haftalık özet | d=Her pazartesi önceki haftanın gönderi özetini alın.
- `k_t`: API anahtarları
- `k_s`: Sistemlerinizi Transvia'ya bağlamak için kullanılır. Anahtar yalnızca oluşturulurken bir kez gösterilir.
- `k_h`: Ad / Anahtar / Oluşturulma / Son kullanım / Durum
- `keys`:
  - n=Üretim | k=tvk_••••••••9f2c | c=2 Ara 2026 | u=Bugün | s=Etkin
  - n=Test ortamı | k=tvk_••••••••41ab | c=20 Kas 2026 | u=3 gün önce | s=Etkin
  - n=Eski entegrasyon | k=tvk_••••••••07de | c=4 Eki 2026 | u=— | s=İptal edildi
- `k_new`: Yeni anahtar oluştur
- `k_rev`: İptal et
- `k_hint`: Webhook ve genişletilmiş kapsam yalnızca Growth ve Scale paketlerinde bulunur.
- `pl_t`: Paket ve kullanım
- `pl_s`: Mevcut paketiniz ve bu ayki kullanımınız.
- `pl_name`: Growth
- `pl_lab`: Mevcut paket
- `pl_mod`: Dahil modüller
- `mods`: Şehir içi kurye / Kargo ve dağıtım / Deniz taşımacılığı / Hava kargo
- `us`:
  - l=Bu ay oluşturulan gönderi | v=1.284
  - l=Etkin kullanıcı | v=6
  - l=Etkin API anahtarı | v=2
- `pl_up`: Paketi değiştirmek için teklif isteyin
- `pl_btn`: Teklif iste
- `saved`: Kaydedildi

## Sign-in, forgot password and account settings (English)

Giriş sayfası `/Account/Login`, şifre sıfırlama `/Account/ForgotPassword` ve `/Account/ResetPassword`, hesap ayarları `/Hesap`. Tasarım: `docs/tasarim/Giris.dc.html` ve `Hesap.dc.html` (+ `giris-*.png`, `hesap-*.png`). Tasarımdaki sarı kesik çizgili "Tasarım önizlemesi" seçicisi canlı sayfada YOKTUR. Örnek değerler (Ayşe Demir, Örnek Lojistik, anahtarlar, giriş geçmişi, 1.284 gönderi) tasarım örneğidir; canlıda gerçek veri gelir, veri yoksa "—".

### Giriş / şifre sıfırlama metinleri

- `crumb`: Home
- `t_login`: Sign in
- `s_login`: Continue with your Transvia account.
- `email`: Email
- `pass`: Password
- `show`: Show
- `hide`: Hide
- `remember`: Remember me
- `btn_login`: Sign in
- `forgot`: Forgot password
- `noacc`: Don't have an account?
- `quote`: Request a business quote
- `err`: Email or password is incorrect. Try again or reset your password.
- `lock`: Too many failed attempts. For your security the account is locked for 15 minutes. You can reset your password instead of waiting.
- `t_forgot`: Forgot your password?
- `s_forgot`: Enter your account email. We will send you a password reset link.
- `btn_forgot`: Send reset link
- `back`: Back to sign in
- `t_sent`: Check your email
- `s_sent`: If this address belongs to an account, we sent a password reset link. The link is valid for 30 minutes. If you don't see it, check your spam folder.
- `resend`: No link? Send again
- `t_reset`: Set a new password
- `s_reset`: Choose a new password for your account.
- `np`: New password
- `np2`: Confirm new password
- `rule`: Use at least 8 characters, with letters and numbers.
- `btn_reset`: Save password
- `t_exp`: This link is not valid
- `s_exp`: This link has expired or was already used. Request a new reset link.
- `btn_exp`: Request a new link
- `t_done`: Your password was updated
- `s_done`: You can now sign in with your new password. For your security, sessions on other devices were signed out.
- `btn_done`: Sign in

### Hesap ayarları metinleri

- `crumb`: Home
- `h1`: My account
- `who`: Sample Logistics Inc.
- `go`: Go to panel
- `logout`: Sign out
- `tabs`: Profile / Company / Security / Notifications / API keys / Plan and usage
- `save`: Save changes
- `p_t`: Profile
- `p_s`: Your personal details and language preference.
- `f_name`: Full name
- `f_email`: Email
- `f_phone`: Phone
- `f_lang`: Interface language
- `f_role`: Role
- `v_name`: Jane Smith
- `v_email`: ayse.demir@ornek.com
- `v_phone`: +90 532 000 00 00
- `v_role`: Company manager
- `email_note`: Your email is your sign-in. Contact support to change it.
- `langs`: Türkçe / English
- `c_t`: Company details
- `c_s`: These details appear on invoices and shipment documents.
- `c_name`: Company name
- `c_tax`: Tax number
- `c_email`: Company email
- `c_phone`: Company phone
- `c_addr`: Address
- `cv_name`: Sample Logistics Inc.
- `cv_tax`: 1234567890
- `cv_email`: operasyon@ornek.com
- `cv_phone`: +90 212 000 00 00
- `cv_addr`: Şile, Istanbul
- `c_note`: Only a company manager can edit company details.
- `s_t`: Security
- `s_s`: Change your password and review sign-ins to your account.
- `s_cur`: Current password
- `s_new`: New password
- `s_new2`: Confirm new password
- `s_btn`: Change password
- `s_rule`: Use at least 8 characters, with letters and numbers.
- `l_t`: Recent sign-ins
- `l_h`: Date / Device / Result
- `logins`:
  - d=17 Dec 2026 13:12 | v=Chrome · Windows | r=Successful
  - d=16 Dec 2026 09:48 | v=Safari · iPhone | r=Successful
  - d=15 Dec 2026 22:03 | v=Chrome · Windows | r=Wrong password
- `out_all`: Sign out of all devices
- `out_btn`: Sign out everywhere
- `out_note`: You will need to sign in again everywhere, including this device.
- `n_t`: Notifications
- `n_s`: Choose which emails you want to receive.
- `notes`:
  - t=Delivery status | d=Get an email when your shipments change status.
  - t=Service announcements | d=Get outage and planned maintenance announcements.
  - t=Webhook failure alert | d=Get notified when webhook deliveries fail.
  - t=Weekly summary | d=Receive last week's shipment summary every Monday.
- `k_t`: API keys
- `k_s`: Used to connect your systems to Transvia. A key is shown only once, when it is created.
- `k_h`: Name / Key / Created / Last used / Status
- `keys`:
  - n=Production | k=tvk_••••••••9f2c | c=2 Dec 2026 | u=Today | s=Active
  - n=Test | k=tvk_••••••••41ab | c=20 Nov 2026 | u=3 days ago | s=Active
  - n=Old integration | k=tvk_••••••••07de | c=4 Oct 2026 | u=— | s=Revoked
- `k_new`: Create new key
- `k_rev`: Revoke
- `k_hint`: Webhooks and extended scope are available on Growth and Scale plans only.
- `pl_t`: Plan and usage
- `pl_s`: Your current plan and this month's usage.
- `pl_name`: Growth
- `pl_lab`: Current plan
- `pl_mod`: Included modules
- `mods`: City courier / Parcel and distribution / Sea freight / Air cargo
- `us`:
  - l=Shipments created this month | v=1.284
  - l=Active users | v=6
  - l=Active API keys | v=2
- `pl_up`: Request a quote to change your plan
- `pl_btn`: Request a quote
- `saved`: Saved

## Bağlantı haritası (giriş ve hesap)
- Üst çubuk "Oturum Aç" → `/Account/Login`. Giriş yapılmışsa aynı buton "Çıkış yap" olur (POST + CSRF), yanına "Hesabım" bağlantısı gelir.
- Giriş sayfası: "Şifremi unuttum" → `/Account/ForgotPassword`; "Kurumsal teklif alın" → `/#teklif`; başarılı giriş → rolün kendi paneli (Admin için mevcut panel), `returnUrl` varsa ona.
- E-postadaki bağlantı → `/Account/ResetPassword?token=...&email=...`. Geçersiz/süresi dolmuş/kullanılmış token aynı "Bağlantı geçersiz" ekranını gösterir.
- `/Hesap` sekmeleri (soldaki liste): Profil, Firma bilgileri, Güvenlik, Bildirimler, API anahtarları, Paket ve kullanım. "Panele git" kullanıcının moduna göre `/Courier`, `/Kargo`, `/Deniz`, `/Hava`, `/Demiryolu`, Admin için mevcut panel.
- "Tüm oturumları kapat" → tüm oturumlar düşer, `/Account/Login`.

## Ayrı sayfalar (2026-12-18)

`/hizmetler`, `/hizmetler/{kurye|kargo|deniz|hava|demiryolu}`, `/gonderi-takibi`, `/paketler`, `/destek` metinleri `KuryeOps.Web/Resources/Site/pages.{tr,en}.json` dosyalarındadır.
