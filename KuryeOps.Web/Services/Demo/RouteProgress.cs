namespace KuryeOps.Web.Services.Demo;

/// <summary>Bir çoklu çizgi (rota) boyunca, baştan km cinsinden ilerlemeye karşılık gelen nokta.</summary>
public sealed class RouteProgress
{
    private readonly IReadOnlyList<GeoPoint> points;
    private readonly double[] cumulative; // her noktaya kadar toplam km

    public RouteProgress(IReadOnlyList<GeoPoint> points)
    {
        if (points.Count == 0) throw new ArgumentException("Rota en az bir nokta içermeli.", nameof(points));
        this.points = points;
        cumulative = new double[points.Count];
        for (var i = 1; i < points.Count; i++)
            cumulative[i] = cumulative[i - 1] + GeoPoint.DistanceKm(points[i - 1], points[i]);
    }

    public double LengthKm => cumulative[^1];

    public GeoPoint PointAt(double km)
    {
        if (km <= 0) return points[0];
        if (km >= LengthKm) return points[^1];
        var i = SegmentIndex(km);
        var segment = cumulative[i + 1] - cumulative[i];
        var t = segment <= 0 ? 0 : (km - cumulative[i]) / segment;
        var a = points[i];
        var b = points[i + 1];
        return new GeoPoint(a.Lat + (b.Lat - a.Lat) * t, a.Lng + (b.Lng - a.Lng) * t);
    }

    /// <summary>Şu anki nokta ve sonrasındaki rota noktaları (kalan yol).</summary>
    public IReadOnlyList<GeoPoint> RemainingFrom(double km)
    {
        if (km >= LengthKm) return [points[^1]];
        var start = km <= 0 ? 0 : SegmentIndex(km) + 1;
        var rest = new List<GeoPoint> { PointAt(km) };
        for (var i = start; i < points.Count; i++) rest.Add(points[i]);
        return rest;
    }

    /// <summary>km'nin düştüğü parçanın başlangıç indeksi.</summary>
    private int SegmentIndex(double km)
    {
        var i = Array.BinarySearch(cumulative, km);
        if (i < 0) i = ~i - 1;
        return Math.Clamp(i, 0, points.Count - 2);
    }
}
