using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Demiryolu hat ağı: TCDD ana hatları, Marmaray ve Bakü-Tiflis-Kars (BTK). İstasyon koordinatları gerçek istasyonların yaklaşık
/// konumudur (OpenStreetMap'ten elle alınmış, ~1 km); hatlar istasyonları sırayla birleştirir. Rota iki istasyon arasında ağ üzerinde
/// en kısa yoldur, yani tren hat dışına çıkmaz.
/// </summary>
public static class RailNetwork
{
    public sealed record Station(string Name, double Lat, double Lon, bool IsBorder = false);

    public sealed record Line(string Name, IReadOnlyList<string> StationNames, IReadOnlyList<(double Lat, double Lon)> Points);

    public static readonly IReadOnlyList<Station> Stations =
    [
        new("Kapıkule", 41.718, 26.360, true), new("Edirne", 41.665, 26.565), new("Pehlivanköy", 41.346, 26.925), new("Çerkezköy", 41.285, 28.000),
        new("Halkalı", 41.016, 28.674), new("Kazlıçeşme", 40.992, 28.920), new("Yenikapı", 41.004, 28.952), new("Sirkeci", 41.014, 28.977),
        new("Üsküdar", 41.025, 29.015), new("Ayrılık Çeşmesi", 41.001, 29.031), new("Söğütlüçeşme", 40.993, 29.040), new("Bostancı", 40.952, 29.095),
        new("Pendik", 40.877, 29.235), new("Gebze", 40.798, 29.431), new("İzmit", 40.766, 29.920), new("Arifiye", 40.712, 30.364),
        new("Doğançay", 40.552, 30.318), new("Bilecik", 40.140, 29.980), new("Bozüyük", 39.908, 30.037), new("Eskişehir", 39.776, 30.522),
        new("Polatlı", 39.582, 32.146), new("Sincan", 39.969, 32.582), new("Ankara", 39.936, 32.844), new("Kırıkkale", 39.846, 33.515),
        new("Yerköy", 39.638, 34.467), new("Kayseri", 38.731, 35.485), new("Şarkışla", 39.351, 36.410), new("Sivas", 39.748, 37.016),
        new("Çetinkaya", 39.250, 37.610), new("Divriği", 39.371, 38.118), new("İliç", 39.453, 38.564), new("Erzincan", 39.743, 39.490),
        new("Erzurum", 39.908, 41.277), new("Horasan", 40.045, 42.172), new("Sarıkamış", 40.332, 42.590), new("Kars", 40.608, 43.097),
        new("Çıldır", 41.128, 43.133), new("Ahılkelek", 41.400, 43.490, true), new("Marabda", 41.452, 44.735), new("Tiflis", 41.720, 44.800),
        new("Gardabani", 41.460, 45.090), new("Böyük Kəsik", 41.383, 45.168, true), new("Ağstafa", 41.118, 45.454), new("Gence", 40.682, 46.360),
        new("Yevlax", 40.618, 47.150), new("Kürdəmir", 40.345, 48.160), new("Bakü", 40.400, 49.867),
        new("Alayunt", 39.400, 30.080), new("Afyon", 38.760, 30.540), new("Konya", 37.871, 32.485), new("Karaman", 37.181, 33.222),
        new("Ereğli", 37.513, 34.047), new("Ulukışla", 37.548, 34.483), new("Yenice", 36.970, 35.050), new("Tarsus", 36.917, 34.893),
        new("Mersin", 36.800, 34.640), new("Adana", 36.999, 35.330), new("Ceyhan", 37.025, 35.814), new("Toprakkale", 37.066, 36.142),
        new("Fevzipaşa", 37.096, 36.650), new("Narlı", 37.393, 37.149), new("Gaziantep", 37.072, 37.384), new("Malatya", 38.350, 38.310),
        new("Hekimhan", 38.815, 37.930), new("İzmir Basmane", 38.423, 27.144), new("Manisa", 38.612, 27.430), new("Soma", 39.187, 27.609),
        new("Balıkesir", 39.649, 27.886), new("Bandırma", 40.352, 27.970), new("Alaşehir", 38.350, 28.517), new("Uşak", 38.672, 29.404),
    ];

    private static readonly (string Name, string[] Via)[] LineDefs =
    [
        ("Kapıkule–Halkalı", ["Kapıkule", "Edirne", "Pehlivanköy", "Çerkezköy", "Halkalı"]),
        ("Marmaray", ["Halkalı", "Kazlıçeşme", "Yenikapı", "Sirkeci", "Üsküdar", "Ayrılık Çeşmesi", "Söğütlüçeşme", "Bostancı", "Pendik", "Gebze"]),
        ("İstanbul–Ankara", ["Gebze", "İzmit", "Arifiye", "Doğançay", "Bilecik", "Bozüyük", "Eskişehir", "Polatlı", "Sincan", "Ankara"]),
        ("Ankara–Kars", ["Ankara", "Kırıkkale", "Yerköy", "Kayseri", "Şarkışla", "Sivas", "Çetinkaya", "Divriği", "İliç", "Erzincan", "Erzurum", "Horasan", "Sarıkamış", "Kars"]),
        ("BTK: Kars–Tiflis–Bakü", ["Kars", "Çıldır", "Ahılkelek", "Marabda", "Tiflis", "Gardabani", "Böyük Kəsik", "Ağstafa", "Gence", "Yevlax", "Kürdəmir", "Bakü"]),
        ("Eskişehir–Konya", ["Eskişehir", "Alayunt", "Afyon", "Konya"]),
        ("Ankara–Konya", ["Polatlı", "Konya"]),
        ("Konya–Mersin", ["Konya", "Karaman", "Ereğli", "Ulukışla", "Yenice", "Tarsus", "Mersin"]),
        ("Yenice–Malatya", ["Yenice", "Adana", "Ceyhan", "Toprakkale", "Fevzipaşa", "Narlı", "Malatya"]),
        ("Narlı–Gaziantep", ["Narlı", "Gaziantep"]),
        ("Malatya–Çetinkaya", ["Malatya", "Hekimhan", "Çetinkaya"]),
        ("İzmir–Bandırma", ["İzmir Basmane", "Manisa", "Soma", "Balıkesir", "Bandırma"]),
        ("Manisa–Afyon", ["Manisa", "Alaşehir", "Uşak", "Afyon"]),
    ];

    private static readonly Dictionary<string, Station> ByName = Stations.ToDictionary(s => s.Name);

    public static readonly IReadOnlyList<Line> Lines = LineDefs
        .Select(d => new Line(d.Name, d.Via, d.Via.Select(n => (ByName[n].Lat, ByName[n].Lon)).ToList())).ToList();

    /// <summary>Komşuluk: istasyon → (komşu, km).</summary>
    private static readonly Dictionary<string, List<(string To, double Km)>> Edges = BuildEdges();

    private static Dictionary<string, List<(string, double)>> BuildEdges()
    {
        var e = Stations.ToDictionary(s => s.Name, _ => new List<(string, double)>());
        foreach (var (_, via) in LineDefs)
            for (var i = 1; i < via.Length; i++)
            {
                var a = ByName[via[i - 1]]; var b = ByName[via[i]];
                var km = Geo.DistanceKm(a.Lat, a.Lon, b.Lat, b.Lon);
                e[a.Name].Add((b.Name, km));
                e[b.Name].Add((a.Name, km));
            }
        return e;
    }

    /// <summary>Noktaya 20 km'den yakın istasyon (yoksa null): sevkiyat duraklarını ağa bağlamak için.</summary>
    public static Station? Nearest(double lat, double lon, double maxKm = 20)
    {
        var best = Stations.MinBy(s => Geo.DistanceKm(s.Lat, s.Lon, lat, lon))!;
        return Geo.DistanceKm(best.Lat, best.Lon, lat, lon) <= maxKm ? best : null;
    }

    /// <summary>İki istasyon arasında ağ üzerinde en kısa yol (Dijkstra). Bağlantı yoksa null.</summary>
    public static IReadOnlyList<Station>? Route(string from, string to)
    {
        if (!ByName.ContainsKey(from) || !ByName.ContainsKey(to)) return null;
        var dist = new Dictionary<string, double> { [from] = 0 };
        var prev = new Dictionary<string, string>();
        var queue = new PriorityQueue<string, double>();
        queue.Enqueue(from, 0);
        while (queue.TryDequeue(out var u, out var d))
        {
            if (d > dist[u]) continue;
            if (u == to) break;
            foreach (var (v, km) in Edges[u])
            {
                var nd = d + km;
                if (dist.TryGetValue(v, out var old) && old <= nd) continue;
                dist[v] = nd; prev[v] = u;
                queue.Enqueue(v, nd);
            }
        }
        if (!dist.ContainsKey(to)) return null;
        var path = new List<Station>();
        for (var n = to; ; n = prev[n])
        {
            path.Add(ByName[n]);
            if (n == from) break;
        }
        path.Reverse();
        return path;
    }

    /// <summary>
    /// İki nokta arasında hat üzerinden geçen köşeler: uçlar ağa bağlıysa ağ yolu (ilk ve son köşe durağın kendi koordinatı değil,
    /// istasyonun koordinatı: tren hattan çıkmaz). Bağlanamıyorsa null.
    /// </summary>
    public static IReadOnlyList<(double Lat, double Lon)>? Path(double lat1, double lon1, double lat2, double lon2)
    {
        var a = Nearest(lat1, lon1);
        var b = Nearest(lat2, lon2);
        if (a is null || b is null) return null;
        if (a.Name == b.Name) return [(a.Lat, a.Lon)];
        return Route(a.Name, b.Name)?.Select(s => (s.Lat, s.Lon)).ToList();
    }
}
