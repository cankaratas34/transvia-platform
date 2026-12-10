using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>Kırık çizgi rota: noktalar (enlem, boylam) ve kümülatif km. Prototipteki mkPath / at() karşılığı.</summary>
public sealed class SimPath
{
    public IReadOnlyList<(double Lat, double Lon)> Points { get; }
    private readonly double[] cum;
    public double LengthKm => cum[^1];

    public SimPath(IReadOnlyList<(double Lat, double Lon)> points)
    {
        if (points.Count == 0) throw new ArgumentException("Rota boş olamaz.", nameof(points));
        Points = points.Count == 1 ? [points[0], points[0]] : points;
        cum = new double[Points.Count];
        for (var i = 1; i < Points.Count; i++)
            cum[i] = cum[i - 1] + Geo.DistanceKm(Points[i - 1].Lat, Points[i - 1].Lon, Points[i].Lat, Points[i].Lon);
    }

    /// <summary>Rotada d km ilerideki nokta (doğrusal ara değer; boylam farkı 180'i aşarsa kısa yoldan).</summary>
    public (double Lat, double Lon) At(double d)
    {
        d = Math.Clamp(d, 0, LengthKm);
        var i = 1;
        while (i < cum.Length - 1 && cum[i] < d) i++;
        var seg = cum[i] - cum[i - 1];
        var t = seg <= 0 ? 0 : (d - cum[i - 1]) / seg;
        var a = Points[i - 1];
        var b = Points[i];
        var dLon = b.Lon - a.Lon;
        if (dLon > 180) dLon -= 360;
        if (dLon < -180) dLon += 360;
        var lon = a.Lon + dLon * t;
        if (lon > 180) lon -= 360;
        if (lon < -180) lon += 360;
        return (a.Lat + (b.Lat - a.Lat) * t, lon);
    }

    public double HeadingAt(double d, int direction = 1)
    {
        var a = At(d);
        var b = At(d + direction * Math.Max(1, LengthKm / 500));
        if (Math.Abs(a.Lat - b.Lat) < 1e-9 && Math.Abs(a.Lon - b.Lon) < 1e-9)
        {
            a = At(d - direction * 1);
            b = At(d);
        }
        return Geo.BearingDeg(a.Lat, a.Lon, b.Lat, b.Lon);
    }

    /// <summary>Noktaya en yakın köşenin rotadaki km'si (prototipteki idxDist).</summary>
    public double DistanceOf(double lat, double lon)
    {
        var best = 0;
        var bestKm = double.MaxValue;
        for (var i = 0; i < Points.Count; i++)
        {
            var km = Geo.DistanceKm(Points[i].Lat, Points[i].Lon, lat, lon);
            if (km < bestKm) { bestKm = km; best = i; }
        }
        return cum[best];
    }

    /// <summary>Büyük daire (uçuş rotası) örnekleri; 180°'yi geçen uçuşta boylam doğru sarılır.</summary>
    public static SimPath GreatCircle(double lat1, double lon1, double lat2, double lon2, int samples = 64)
    {
        static double R(double d) => d * Math.PI / 180;
        static double D(double r) => r * 180 / Math.PI;
        var p1 = (X: Math.Cos(R(lat1)) * Math.Cos(R(lon1)), Y: Math.Cos(R(lat1)) * Math.Sin(R(lon1)), Z: Math.Sin(R(lat1)));
        var p2 = (X: Math.Cos(R(lat2)) * Math.Cos(R(lon2)), Y: Math.Cos(R(lat2)) * Math.Sin(R(lon2)), Z: Math.Sin(R(lat2)));
        var dot = Math.Clamp(p1.X * p2.X + p1.Y * p2.Y + p1.Z * p2.Z, -1, 1);
        var omega = Math.Acos(dot);
        var pts = new List<(double, double)>(samples + 1);
        for (var i = 0; i <= samples; i++)
        {
            var t = (double)i / samples;
            double a, b;
            if (omega < 1e-9) { a = 1 - t; b = t; }
            else { a = Math.Sin((1 - t) * omega) / Math.Sin(omega); b = Math.Sin(t * omega) / Math.Sin(omega); }
            var x = a * p1.X + b * p2.X;
            var y = a * p1.Y + b * p2.Y;
            var z = a * p1.Z + b * p2.Z;
            pts.Add((D(Math.Atan2(z, Math.Sqrt(x * x + y * y))), D(Math.Atan2(y, x))));
        }
        return new SimPath(pts);
    }
}

/// <summary>
/// Prototipteki hatlar (docs/prototip/index.html): deniz ana hattı Ambarlı → Pire → Valencia → Rotterdam ve
/// demiryolu Mersin → Ahılkelek → Bakü. Bilinmeyen çiftte deniz/demiryolu düz çizgi, hava büyük daire.
/// Noktalar (enlem, boylam).
/// </summary>
public static class FreightRoutes
{
    private static (double, double)[] LonLat(params double[][] p) => p.Select(x => (x[1], x[0])).ToArray();

    private static readonly (double, double)[] SeaMain = LonLat(
        [28.98, 41.0], [28.3, 40.85], [27.4, 40.6], [26.7, 40.3], [26.1, 39.9], [25.6, 38.9], [24.7, 37.8], [23.64, 37.94],
        [23.4, 37.3], [22.9, 36.2], [21, 36.3], [17, 36.2], [15, 35.4], [12.2, 36.4], [11.4, 37.6], [10, 38.2], [8, 38.0], [5, 38.5],
        [2.2, 38.7], [0.6, 39.2], [-0.32, 39.44], [0.5, 38.5], [-0.3, 37.3], [-1.5, 36.5], [-2.6, 36.2], [-4.6, 36.0], [-5.6, 35.95],
        [-7, 36.0], [-9.6, 36.6], [-10.2, 38.5], [-10.1, 41.0], [-10, 43.0], [-8, 44.2], [-5.5, 44.3], [-3, 44.7], [-2.2, 46.0],
        [-4.8, 47.8], [-5.6, 48.6], [-3, 49.7], [0, 50.1], [1.5, 50.9], [2.6, 51.5], [3.95, 51.97]);

    private static readonly (double, double)[] RailMain = LonLat(
        [34.64, 36.8], [35.32, 37.0], [34.48, 37.55], [32.48, 37.87], [32.85, 39.93], [37.02, 39.75], [41.27, 39.9], [43.09, 40.6],
        [43.49, 41.4], [44.8, 41.72], [46.36, 40.68], [49.87, 40.4]);

    private static readonly Dictionary<string, (double, double)[]> Segments = new()
    {
        ["TRAMB-GRPIR"] = SeaMain[..8],
        ["GRPIR-ESVLC"] = SeaMain[7..21],
        ["ESVLC-NLRTM"] = SeaMain[20..],
        ["GRPIR-NLRTM"] = SeaMain[7..],
        ["TRAMB-NLRTM"] = SeaMain,
        ["TRMRS-GEAHK"] = RailMain[..9],
        ["GEAHK-AZBAK"] = RailMain[8..],
        ["TRMRS-AZBAK"] = RailMain,
    };

    /// <summary>Arka plan gemi hatları (prototipteki LANES).</summary>
    public static readonly IReadOnlyList<(double, double)[]> SeaLanes =
    [
        SeaMain,
        LonLat([29.2, 41.2], [29.9, 42.4], [29.3, 43.8], [28.8, 44.2]),
        LonLat([34.4, 36.6], [32, 35.0], [28, 35.2], [24, 34.8], [18, 35.6], [15, 35.4], [12.2, 36.4], [10, 38.2], [8, 38.0]),
        LonLat([13.5, 45.5], [14.6, 43.9], [16.6, 42.4], [18.8, 40.2], [19.2, 39.0], [17, 36.2]),
        LonLat([29.9, 31.4], [26, 33.5], [22, 35.4], [17, 36.2]),
        LonLat([8.9, 44.2], [8.3, 43.0], [7.6, 40.2], [7.4, 38.8], [5, 38.5]),
        LonLat([27.1, 38.4], [25.8, 37.4], [24.5, 36.3], [22.9, 36.2]),
    ];

    /// <summary>Arka plan tren hatları (Türkiye ana hatları, yaklaşık).</summary>
    public static readonly IReadOnlyList<(double, double)[]> RailLines =
    [
        RailMain,
        LonLat([29.02, 40.99], [29.9, 40.77], [30.4, 40.7], [31.6, 40.2], [32.85, 39.93]),
        LonLat([27.15, 38.42], [28.3, 38.6], [30.5, 38.75], [31.2, 39.1], [32.85, 39.93]),
        LonLat([32.85, 39.93], [33.5, 39.85], [35.5, 39.4], [37.02, 39.75], [38.3, 38.35], [39.2, 38.67]),
        LonLat([35.32, 37.0], [36.2, 36.6], [36.4, 37.07], [37.38, 37.07], [38.8, 37.15]),
        LonLat([29.9, 40.77], [30.4, 39.78], [30.55, 38.75]),
    ];

    public static readonly (string Code, double Lat, double Lon)[] Airports =
    [
        ("IST", 41.26, 28.75), ("SAW", 40.9, 29.31), ("ESB", 40.12, 32.99), ("ADB", 38.29, 27.15), ("AYT", 36.9, 30.8),
        ("FRA", 50.03, 8.57), ("LHR", 51.47, -0.45), ("CDG", 49.01, 2.55), ("AMS", 52.31, 4.76), ("MUC", 48.35, 11.79),
        ("FCO", 41.8, 12.25), ("MAD", 40.47, -3.57), ("ATH", 37.94, 23.95), ("DXB", 25.25, 55.36), ("DOH", 25.27, 51.61),
        ("TBS", 41.67, 44.96), ("GYD", 40.47, 50.05), ("CAI", 30.12, 31.41), ("VIE", 48.11, 16.57), ("WAW", 52.17, 20.97),
        ("BEY", 33.82, 35.49), ("SVO", 55.97, 37.41)
    ];

    /// <summary>Hat şemasında gösterilen ara istasyonlar (prototipteki STN); rotaya 25 km'den yakın olanlar şemaya girer.</summary>
    public static readonly (string Name, double Lat, double Lon)[] RailStations =
    [
        ("Mersin", 36.8, 34.64), ("Adana", 37.0, 35.32), ("Konya", 37.87, 32.48), ("Ankara", 39.93, 32.85), ("Sivas", 39.75, 37.02),
        ("Erzurum", 39.9, 41.27), ("Kars", 40.6, 43.09), ("Ahılkelek", 41.4, 43.49), ("Tiflis", 41.72, 44.8), ("Gence", 40.68, 46.36), ("Bakü", 40.4, 49.87)
    ];

    /// <summary>Duraklar arası birleşik rota ve her durağın rotadaki km'si.</summary>
    public static (SimPath Path, double[] StopKm) Build(string mode, IReadOnlyList<StopSpec> stops)
    {
        var pts = new List<(double Lat, double Lon)>();
        var stopKm = new double[stops.Count];
        for (var i = 1; i < stops.Count; i++)
        {
            var a = stops[i - 1];
            var b = stops[i];
            IEnumerable<(double, double)> seg = mode == TransportModes.Air
                ? SimPath.GreatCircle(a.Lat, a.Lon, b.Lat, b.Lon).Points
                : Segments.TryGetValue($"{a.Code}-{b.Code}", out var known) ? known
                : Segments.TryGetValue($"{b.Code}-{a.Code}", out var rev) ? rev.Reverse()
                : [(a.Lat, a.Lon), (b.Lat, b.Lon)];
            var list = seg.ToList();
            if (pts.Count > 0) list.RemoveAt(0);   // ortak uç nokta bir kez
            pts.AddRange(list);
            stopKm[i] = new SimPath(pts).LengthKm;
        }
        if (pts.Count == 0) pts.Add((stops[0].Lat, stops[0].Lon));
        return (new SimPath(pts), stopKm);
    }
}

public sealed record StopSpec(string Code, double Lat, double Lon);
