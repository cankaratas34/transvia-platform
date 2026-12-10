using KuryeOps.Web.Models.Entities;

namespace KuryeOps.Web.Services.Freight;

/// <summary>Küre üzerinde mesafe ve koordinat geçerliliği (double; 180° boylamını doğru geçer).</summary>
public static class Geo
{
    private const double EarthRadiusKm = 6371.0;

    public static bool IsValid(double lat, double lon) =>
        double.IsFinite(lat) && double.IsFinite(lon) && lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

    /// <summary>Haversine: boylam farkı sinüs içinde olduğu için 179,95 ile -179,95 arası ~11 km çıkar (360° değil).</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180.0;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>a'dan b'ye ilk yön (derece, 0 = kuzey, saat yönünde).</summary>
    public static double BearingDeg(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180.0;
        var y = Math.Sin(Rad(lon2 - lon1)) * Math.Cos(Rad(lat2));
        var x = Math.Cos(Rad(lat1)) * Math.Sin(Rad(lat2)) - Math.Sin(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Cos(Rad(lon2 - lon1));
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }
}

/// <summary>Konum, bir limanın / havalimanının / sınır kapısının coğrafi çiti (Locations.GeofenceKm) içinde mi.</summary>
public static class GeofenceEvaluator
{
    public static bool Inside(PositionSnapshot p, Location l) => Inside((double)p.Lat, (double)p.Lon, l);

    public static bool Inside(double lat, double lon, Location l) =>
        Geo.IsValid(lat, lon) && Geo.DistanceKm(lat, lon, (double)l.Lat, (double)l.Lon) <= (double)l.GeofenceKm;
}
