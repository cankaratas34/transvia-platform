namespace KuryeOps.Web.Services;

/// <summary>Enlem/boylam çifti (WGS84).</summary>
public readonly record struct GeoPoint(double Lat, double Lng)
{
    private const double EarthRadiusKm = 6371.0;

    /// <summary>İki nokta arasındaki kuş uçuşu mesafe (haversine), km.</summary>
    public static double DistanceKm(GeoPoint a, GeoPoint b)
    {
        static double Rad(double d) => d * Math.PI / 180.0;
        var dLat = Rad(b.Lat - a.Lat);
        var dLng = Rad(b.Lng - a.Lng);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) +
                Math.Cos(Rad(a.Lat)) * Math.Cos(Rad(b.Lat)) * Math.Pow(Math.Sin(dLng / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>Ardışık noktalar boyunca toplam kuş uçuşu mesafe, km.</summary>
    public static double PathKm(IReadOnlyList<GeoPoint> points)
    {
        var total = 0.0;
        for (var i = 1; i < points.Count; i++) total += DistanceKm(points[i - 1], points[i]);
        return total;
    }
}
