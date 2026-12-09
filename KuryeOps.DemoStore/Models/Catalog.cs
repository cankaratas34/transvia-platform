namespace KuryeOps.DemoStore.Models;

public sealed record Product(string Sku, string Title, string Author, decimal Price, int Hue, string Blurb);

public sealed record District(string Code, string Name, decimal Lat, decimal Lng);

/// <summary>Taslak mağazanın sabit kataloğu ve teslimat semtleri (koordinat ilçe listesinden gelir).</summary>
public static class Catalog
{
    public static readonly IReadOnlyList<Product> Products =
    [
        new("KIT-001", "Tutunamayanlar", "Oğuz Atay", 320m, 18, "Modern Türk edebiyatının dönüm noktası."),
        new("KIT-002", "İnce Memed", "Yaşar Kemal", 260m, 95, "Çukurova'da bir eşkıyanın destanı."),
        new("KIT-003", "Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar", 240m, 205, "Bürokrasiye ve zamana ince bir hiciv."),
        new("KIT-004", "Kürk Mantolu Madonna", "Sabahattin Ali", 150m, 340, "Berlin'de başlayan sessiz bir aşk."),
        new("KIT-005", "Aylak Adam", "Yusuf Atılgan", 180m, 45, "Şehirde amaçsızca dolaşan C.'nin hikâyesi."),
        new("KIT-006", "Masumiyet Müzesi", "Orhan Pamuk", 380m, 270, "Bir aşkın eşyalarla anlatıldığı roman."),
        new("KIT-007", "Puslu Kıtalar Atlası", "İhsan Oktay Anar", 210m, 160, "İstanbul'da düşle gerçek arası bir macera."),
        new("KIT-008", "Bir Bilim Adamının Romanı", "Oğuz Atay", 230m, 120, "Mustafa İnan'ın hayatı üzerine."),
    ];

    public static readonly IReadOnlyList<District> Districts =
    [
        new("moda", "Kadıköy · Moda", 40.9862m, 29.0270m),
        new("caferaga", "Kadıköy · Caferağa", 40.9890m, 29.0250m),
        new("fenerbahce", "Kadıköy · Fenerbahçe", 40.9720m, 29.0380m),
        new("uskudar", "Üsküdar · Merkez", 41.0260m, 29.0150m),
        new("besiktas", "Beşiktaş · Merkez", 41.0430m, 29.0070m),
        new("sisli", "Şişli · Mecidiyeköy", 41.0670m, 28.9950m),
        new("atasehir", "Ataşehir · Barbaros", 40.9920m, 29.1240m),
    ];

    public static Product? Find(string? sku) => Products.FirstOrDefault(p => p.Sku == sku);
    public static District? District(string? code) => Districts.FirstOrDefault(d => d.Code == code);
}
