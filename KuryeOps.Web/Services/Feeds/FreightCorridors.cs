namespace KuryeOps.Web.Services.Feeds;

/// <summary>Haritada adıyla çizilen ana deniz koridorları; simülasyon bu hatlara ek gemi koyar. Noktalar (enlem, boylam).</summary>
public static class FreightCorridors
{
    public sealed record Corridor(string Name, (double Lat, double Lon)[] Points, int Ships);

    private static (double, double)[] LonLat(params double[][] p) => p.Select(x => (x[1], x[0])).ToArray();

    public static readonly IReadOnlyList<Corridor> Sea =
    [
        new("İstanbul Boğazı ve Çanakkale", LonLat([29.12, 41.23], [29.06, 41.12], [29.0, 41.02], [28.6, 40.9], [27.6, 40.65], [26.7, 40.35],
            [26.4, 40.1], [26.15, 39.95]), 14),
        new("Süveyş Kanalı", LonLat([32.3, 31.35], [32.32, 31.0], [32.35, 30.6], [32.55, 30.0], [32.57, 29.9], [32.7, 29.4], [33.6, 27.8]), 10),
        new("Kızıldeniz", LonLat([33.6, 27.8], [35.5, 24.5], [38.5, 20.0], [41.5, 15.5], [43.4, 12.6]), 10),
        new("Cebelitarık Boğazı", LonLat([-3.6, 36.1], [-4.6, 36.0], [-5.35, 35.95], [-5.8, 35.9], [-6.6, 35.95], [-8.5, 36.4]), 10),
        new("Akdeniz ana hattı", LonLat([32.3, 31.35], [30, 32.4], [26, 33.6], [22, 34.8], [18, 35.4], [15, 35.6], [12, 36.9], [9.5, 37.6],
            [5, 37.6], [1, 37.0], [-2, 36.4], [-3.6, 36.1]), 22),
        new("Ege ve İzmir", LonLat([26.15, 39.95], [25.9, 39.2], [26.3, 38.6], [26.9, 38.45], [27.1, 38.43]), 6),
    ];
}
