using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Freight;

/// <summary>Bir taşıtın bilinen son konumu. Source: "Live" (AIS/ADS-B/Digitraffic) ya da "Sim".</summary>
public sealed record PositionFix(double Lat, double Lon, double SpeedKmh, double Heading, int? AltitudeFt, DateTime AtUtc, string Source);

public interface IPositionLookup
{
    Task<PositionFix?> LatestAsync(int transportUnitId, string mode, CancellationToken ct = default);
}

/// <summary>Veritabanındaki son anlık görüntü (PositionSnapshots).</summary>
public sealed class DbPositionLookup(KuryeOpsDbContext db) : IPositionLookup
{
    public async Task<PositionFix?> LatestAsync(int transportUnitId, string mode, CancellationToken ct = default)
    {
        var p = await db.PositionSnapshots.AsNoTracking()
            .Where(x => x.TransportUnitId == transportUnitId)
            .OrderByDescending(x => x.RecordedAt).ThenByDescending(x => x.PositionSnapshotId)
            .FirstOrDefaultAsync(ct);
        return p is null ? null : new PositionFix((double)p.Lat, (double)p.Lon, (double)p.SpeedKmh, (double)p.Heading, p.AltitudeFt,
            DateTime.SpecifyKind(p.RecordedAt, DateTimeKind.Utc), p.Source);
    }
}

/// <summary>Dürüstlük rozeti: canlı veri yoksa her yerde "SİMÜLASYON".</summary>
public static class FreightBadges
{
    public const string Simulated = "SİMÜLASYON";

    public static string For(string? source, string mode) => source == "Live"
        ? mode switch
        {
            TransportModes.Sea => "CANLI · AIS",
            TransportModes.Air => "CANLI · ADS-B",
            _ => "CANLI · Digitraffic"
        }
        : Simulated;
}
