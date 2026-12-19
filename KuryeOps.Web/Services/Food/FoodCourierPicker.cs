namespace KuryeOps.Web.Services.Food;

/// <summary>Atama adayı: yaka, boşta mı, son bilinen konum (yoksa başlangıç noktası).</summary>
public sealed record FoodCourierCandidate(int FoodCourierId, string Code, string Side, bool Busy, double Lat, double Lng);

/// <summary>
/// En yakın boştaki kurye (YEMEK-KURYESI.md Faz 2). Saf fonksiyon: veritabanı ve saat yok.
/// Aynı yaka, boşta; restorana kuş uçuşu (haversine) en kısa olan; eşitlikte kurye kodu küçük olan; aday yoksa null.
/// </summary>
public static class FoodCourierPicker
{
    public static FoodCourierCandidate? Pick(IEnumerable<FoodCourierCandidate> candidates, string side, GeoPoint restaurant) =>
        candidates
            .Where(c => c.Side == side && !c.Busy)
            .Select(c => (Courier: c, Km: GeoPoint.DistanceKm(new GeoPoint(c.Lat, c.Lng), restaurant)))
            .OrderBy(x => x.Km)
            .ThenBy(x => x.Courier.Code, StringComparer.Ordinal)
            .Select(x => x.Courier)
            .FirstOrDefault();

    /// <summary>Yol payı ve ortalama hızla kaba süre (dakika). Kesin değildir; ekranda "yaklaşık" olarak gösterilir.</summary>
    public static int TravelMinutes(double straightKm) => (int)Math.Ceiling(straightKm * RoadFactor / AvgSpeedKmh * 60) + HandoverMinutes;

    public const double RoadFactor = 1.3;
    public const double AvgSpeedKmh = 22;
    public const int HandoverMinutes = 5;
}
