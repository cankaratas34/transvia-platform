using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Otomatik kilometre taşları: aktif sevkiyatın sıradaki taşı "Auto" ise (liman çağrısı, varış, sınıra ulaşma),
/// bağlı taşıtın son konumları (canlıya bağlıysa ExternalTrackId, değilse simülasyon) coğrafi çitte mi bakılır;
/// içerideyse taş Source=Auto ile yazılır. Yazım ShipmentService'ten geçer: sıra ve çift kayıt kuralları aynıdır.
/// </summary>
public sealed class MilestoneAutoEvaluator(
    KuryeOpsDbContext db, IPositionCache cache, IShipmentService shipments, TimeProvider clock, ILogger<MilestoneAutoEvaluator> logger)
{
    /// <summary>Konum izi bu kadar geriye bakılır (5 sn döngü + gecikme payı).</summary>
    public static readonly TimeSpan Lookback = TimeSpan.FromMinutes(2);

    /// <summary>Bir tur: yazılan taş sayısı.</summary>
    public async Task<int> EvaluateOnceAsync(CancellationToken ct = default)
    {
        var candidates = await db.Shipments.AsNoTracking()
            .Where(s => (s.Status == ShipmentStatuses.Booked || s.Status == ShipmentStatuses.InTransit) && s.TransportUnitId != null)
            .Select(s => new
            {
                s.ShipmentId, s.Mode, UnitId = s.TransportUnitId!.Value, s.TransportUnit!.ExternalTrackId, Destination = s.DestinationLocation,
                Next = s.ShipmentMilestones.Where(m => m.Status == MilestoneStatus.Planned).OrderBy(m => m.MilestoneTemplate.Seq)
                    .Select(m => new { m.MilestoneTemplate.Code, m.MilestoneTemplate.Source, m.MilestoneTemplate.AutoRule, m.MilestoneTemplate.AutoLocationCode })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var recorded = 0;
        var since = clock.GetUtcNow().UtcDateTime - Lookback;
        foreach (var s in candidates)
        {
            if (s.Next is null || s.Next.Source != nameof(MilestoneTemplateSource.Auto)) continue;
            var target = s.Next.AutoLocationCode is { } code
                ? await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Code == code, ct)
                : s.Destination;
            if (target is null) continue;

            var trail = new List<PositionUpdate>();
            if (!string.IsNullOrEmpty(s.ExternalTrackId)) trail.AddRange(cache.Trail(s.ExternalTrackId, since));
            trail.AddRange(cache.Trail(SimulatedWorld.TrackIdFor(s.UnitId), since));
            if (!trail.Any(p => GeofenceEvaluator.Inside(p.Lat, p.Lon, target))) continue;

            var result = await shipments.RecordMilestoneAsync(s.ShipmentId, s.Next.Code, MilestoneSource.Auto, Roles.System, null,
                $"Otomatik: {target.LocationName} çitine girildi", null, ct);
            if (result == MilestoneResult.Recorded)
            {
                recorded++;
                logger.LogInformation("Sevkiyat {ShipmentId}: {Code} otomatik işaretlendi ({Location}).", s.ShipmentId, s.Next.Code, target.Code);
            }
        }
        return recorded;
    }
}

/// <summary>5 saniyede bir otomatik kilometre taşı turu.</summary>
public sealed class MilestoneAutoService(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MilestoneAutoService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MilestoneAutoEvaluator>().EvaluateOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Otomatik kilometre taşı turu başarısız.");
            }
            try { await Task.Delay(Interval, clock, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
