using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>Konum kaynağının türü: gerçek akış (AIS, ADS-B, Digitraffic) ya da simülasyon. Ekrandaki rozet buna göre.</summary>
public enum FeedKind { Live, Sim }

/// <summary>
/// Bir taşıtın tek konum bildirimi. TrackId: canlı akışta MMSI / icao24 / tren no, simülasyonda "unit:{id}" ya da "sim:...".
/// UnitId yalnızca bizim taşıtlarımızda (TransportUnits) dolu.
/// </summary>
public sealed record PositionUpdate(
    string TrackId, string Mode, double Lat, double Lon, double SpeedKmh, double Heading, int? AltitudeFt, string? Label, DateTime AtUtc,
    FeedKind Source = FeedKind.Sim, int? UnitId = null, string? Kind = null);

/// <summary>Enlem/boylam kutusu. West &gt; East ise kutu 180° boylamını geçer (Pasifik).</summary>
public sealed record BoundingBox(double South, double West, double North, double East)
{
    public static readonly BoundingBox World = new(-90, -180, 90, 180);

    public bool Contains(double lat, double lon)
    {
        if (lat < South || lat > North) return false;
        return West <= East ? lon >= West && lon <= East : lon >= West || lon <= East;
    }

    /// <summary>İstemciden gelen kutuyu geçerli aralığa sıkıştırır; bozuk değerde tüm dünya.</summary>
    public static BoundingBox Sanitize(double south, double west, double north, double east)
    {
        if (!double.IsFinite(south) || !double.IsFinite(west) || !double.IsFinite(north) || !double.IsFinite(east)) return World;
        south = Math.Clamp(south, -90, 90);
        north = Math.Clamp(north, -90, 90);
        if (south > north) (south, north) = (north, south);
        // Leaflet dünya kopyalarında 180'i aşan boylam verebilir: [-180, 180) aralığına sar.
        static double Wrap(double x) => ((x + 180) % 360 + 360) % 360 - 180;
        if (east - west >= 360) return new BoundingBox(south, -180, north, 180);
        return new BoundingBox(south, Wrap(west), north, Wrap(east));
    }
}

public sealed record FeedFilter(BoundingBox? Box = null);

/// <summary>Konum akışı (Simulated / Replay / Live). Akış bitince ya da hata verince FeedHost simülasyona düşer.</summary>
public interface IPositionFeed
{
    string Name { get; }
    FeedKind Kind { get; }
    string Mode { get; }
    IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, CancellationToken ct);
}

/// <summary>İstemciye giden kısa biçim (SignalR "positions" iletisi).</summary>
/// <summary>K: gemi türü (container / tanker / bulk); bilinmiyorsa null.</summary>
public sealed record PositionDto(string Id, string M, double Lat, double Lon, double Hdg, double Spd, int? Alt, string? Lbl, int? Uid, string Src, string? K = null);

public static class FeedModes
{
    public static bool IsValid(string? mode) => TransportModes.IsValid(mode);
}
