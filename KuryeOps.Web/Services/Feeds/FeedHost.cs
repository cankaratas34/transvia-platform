using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Mod başına akış seçimi: <c>Feeds:Sea|Air|Rail</c> = Simulated (varsayılan) | Replay | Live.
/// Live kaynağı kayıtlı değilse ya da anahtar yoksa Simulated'a düşer; FeedStatus rozeti buna göre "SİMÜLASYON" gösterir.
/// </summary>
public sealed class FeedOptions
{
    public const string Section = "Feeds";
    public string Sea { get; set; } = "Simulated";
    public string Air { get; set; } = "Simulated";
    public string Rail { get; set; } = "Simulated";
    public string ReplayDirectory { get; set; } = "data/replay";

    public string For(string mode) => mode switch { TransportModes.Sea => Sea, TransportModes.Air => Air, _ => Rail };
}

/// <summary>Canlı akış fabrikası (Task 11: AIS, OpenSky, Digitraffic). Uygun kaynak yoksa null.</summary>
public interface ILiveFeedFactory
{
    IPositionFeed? Create(string mode);
}

public sealed class NoLiveFeeds : ILiveFeedFactory
{
    public IPositionFeed? Create(string mode) => null;
}

/// <summary>Kaynak "şimdi değil, şu kadar sonra" dedi (429 / Retry-After, art arda bağlantı hatası).</summary>
public sealed class FeedBackoffException(string reason, TimeSpan retryAfter, Exception? inner = null) : Exception(reason, inner)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>
/// Bir modun arka plan akışını seçer ve bir tur çalıştırır. Canlı kaynak yoksa (anahtar yok), hata verirse (ağ kesildi)
/// ya da geri çekil derse (429) simülasyona düşer: arka plan simülasyonu geri açılır, rozet "SİMÜLASYON" olur,
/// FeedStatus.Degraded nedeni yazar. Dönen süre kadar sonra yeniden denenir; null = yeniden deneme yok (Simulated seçili).
/// </summary>
public sealed class FeedSupervisor(
    SimulatedWorld world, FeedStatus status, FeedOptions options, ILiveFeedFactory live, string replayDirectory, TimeProvider clock, ILogger logger)
{
    public static readonly TimeSpan RetryLive = TimeSpan.FromMinutes(2);

    public async Task<TimeSpan?> RunOnceAsync(string mode, Func<IPositionFeed, CancellationToken, Task> pump, CancellationToken ct)
    {
        var configured = options.For(mode);
        var replay = Path.Combine(replayDirectory, mode + ".json");
        IPositionFeed? feed = configured switch
        {
            "Live" => live.Create(mode),
            "Replay" => ReplayFeed.Load(replay) is not null ? new ReplayFeed(replay, mode, clock) : null,
            _ => null
        };
        if (feed is null)
        {
            Fallback(mode, configured, configured switch
            {
                "Simulated" => null,
                "Live" => "Canlı kaynak anahtarı ya da bağlantısı yok",
                _ => "Kayıt dosyası yok"
            });
            return configured == "Simulated" ? null : RetryLive;
        }

        world.SetBackground(mode, false);
        status.Set(mode, configured, feed.Name, feed.Kind, null, clock.GetUtcNow().UtcDateTime);
        var wait = RetryLive;
        string reason;
        try
        {
            await pump(feed, ct);
            logger.LogWarning("{Mode} akışı ({Feed}) bitti; simülasyona dönülüyor.", mode, feed.Name);
            reason = $"{feed.Name} kesildi; yeniden denenecek";
        }
        catch (FeedBackoffException ex)
        {
            logger.LogWarning("{Mode} akışı ({Feed}) geri çekiliyor: {Reason}", mode, feed.Name, ex.Message);
            wait = ex.RetryAfter > TimeSpan.Zero ? ex.RetryAfter : RetryLive;
            reason = $"{feed.Name}: {ex.Message}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "{Mode} akışı ({Feed}) hata verdi; simülasyona dönülüyor.", mode, feed.Name);
            reason = $"{feed.Name} kesildi; yeniden denenecek";
        }
        finally
        {
            if (feed is IDisposable d) d.Dispose();
        }
        Fallback(mode, configured, reason);
        return wait;
    }

    private void Fallback(string mode, string configured, string? reason)
    {
        world.SetBackground(mode, true);
        status.Set(mode, configured, "Simülasyon", FeedKind.Sim, reason, clock.GetUtcNow().UtcDateTime);
    }
}

/// <summary>
/// Konum akışlarını çalıştıran arka plan servisi:
/// 1) her 5 sn aktif sevkiyatların taşıtlarını simülasyon dünyasına eşitler (kilometre taşı durumu dahil),
/// 2) her mod için seçili akışı (canlı / kayıt / simülasyon) önbelleğe akıtır; canlı akış hata verirse simülasyona düşer,
/// 3) bizim taşıtlarımızın simüle konumu her zaman üretilir (canlıya bağlı ve canlı konumu taze olanlar hariç),
/// 4) saniyede bir abonelere toplu konum gönderir, dakikada bir bizim taşıtlarımızın konumunu PositionSnapshots'a yazar.
/// </summary>
public sealed class FeedHost(
    IServiceScopeFactory scopes,
    SimulatedWorld world,
    IPositionCache cache,
    FeedBroadcaster broadcaster,
    FeedStatus status,
    FeedOptions options,
    ILiveFeedFactory live,
    CourierSimulationOptions demo,
    IWebHostEnvironment env,
    TimeProvider clock,
    ILogger<FeedHost> logger) : BackgroundService
{
    public static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PersistInterval = TimeSpan.FromSeconds(60);
    private readonly FeedSupervisor supervisor = new(world, status, options, live, Path.Combine(env.ContentRootPath, options.ReplayDirectory), clock, logger);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        world.Scale = Math.Max(0.1, demo.SpeedFactor / 8.0);
        status.Scale = world.Scale;
        try { await SyncAsync(stoppingToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Sevkiyat taşıtları simülasyona yüklenemedi."); }

        var tasks = TransportModes.All.Select(m => RunModeAsync(m, stoppingToken)).ToList();
        tasks.Add(LoopAsync(stoppingToken));
        await Task.WhenAll(tasks);
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        var lastSync = clock.GetUtcNow();
        var lastPersist = clock.GetUtcNow();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                world.Scale = Math.Max(0.1, demo.SpeedFactor / 8.0);
                status.Scale = world.Scale;
                var now = clock.GetUtcNow();
                if (now - lastSync >= SyncInterval) { await SyncAsync(ct); lastSync = now; }
                if (now - lastPersist >= PersistInterval) { await PersistAsync(ct); lastPersist = now; }
                await broadcaster.PumpAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Konum yayını turu başarısız.");
            }
            try { await Task.Delay(TimeSpan.FromMilliseconds(500), clock, ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Bir mod: bizim taşıtlarımızın simülasyonu her zaman; arka plan trafiği seçili akıştan (FeedSupervisor).</summary>
    private async Task RunModeAsync(string mode, CancellationToken ct)
    {
        var sim = Task.Run(() => PumpAsync(new SimulatedFeed(world, mode, clock), ct), ct);
        while (!ct.IsCancellationRequested)
        {
            var wait = await supervisor.RunOnceAsync(mode, PumpAsync, ct);
            if (wait is null) break;
            try { await Task.Delay(wait.Value, clock, ct); }
            catch (OperationCanceledException) { break; }
        }
        try { await sim; } catch (OperationCanceledException) { }
    }

    private async Task PumpAsync(IPositionFeed feed, CancellationToken ct)
    {
        await foreach (var p in feed.StreamAsync(new FeedFilter(), ct)) cache.Upsert(p);
    }

    /// <summary>Aktif sevkiyatların taşıtlarını dünyaya verir. Bir taşıt birden çok sevkiyat taşıyorsa en eskisi yön verir.</summary>
    private async Task SyncAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KuryeOpsDbContext>();
        var rows = await db.Shipments.AsNoTracking()
            .Where(s => s.TransportUnitId != null && s.Status != ShipmentStatuses.Cancelled && s.Status != ShipmentStatuses.Delivered)
            .OrderBy(s => s.CreatedAt)
            .AsSplitQuery()
            .Select(s => new
            {
                s.ShipmentId, s.Mode, UnitId = s.TransportUnitId!.Value, s.TransportUnit!.UnitName, s.TransportUnit.ExternalTrackId,
                Legs = s.ShipmentLegs.OrderBy(l => l.Seq).Select(l => new { From = l.FromLocation, To = l.ToLocation }).ToList(),
                Origin = s.OriginLocation, Destination = s.DestinationLocation,
                Done = s.ShipmentMilestones.Where(m => m.Status == MilestoneStatus.Actual).Select(m => m.MilestoneTemplate.Code).ToList()
            })
            .ToListAsync(ct);

        var specs = new List<CargoSpec>();
        foreach (var r in rows.GroupBy(r => r.UnitId).Select(g => g.First()))
        {
            var stops = r.Legs.Count == 0
                ? new List<Location> { r.Origin, r.Destination }
                : r.Legs.Select(l => l.From).Append(r.Legs[^1].To).ToList();
            var liveFresh = !string.IsNullOrEmpty(r.ExternalTrackId) && cache.Get(r.ExternalTrackId) is { Source: FeedKind.Live };
            specs.Add(new CargoSpec(r.UnitId, r.ShipmentId, r.Mode, r.UnitName,
                stops.Select(l => new StopSpec(l.Code, (double)l.Lat, (double)l.Lon)).ToList(), r.Done.ToHashSet(), liveFresh));
        }
        world.Sync(specs);
    }

    /// <summary>Bizim taşıtlarımızın son konumu veritabanına (API /position ve yeniden başlatma için).</summary>
    private async Task PersistAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KuryeOpsDbContext>();
        var unitIds = await db.Shipments.AsNoTracking()
            .Where(s => s.TransportUnitId != null && (s.Status == ShipmentStatuses.Booked || s.Status == ShipmentStatuses.InTransit))
            .Select(s => new { Id = s.TransportUnitId!.Value, s.TransportUnit!.ExternalTrackId }).Distinct().ToListAsync(ct);
        foreach (var u in unitIds)
        {
            var p = (!string.IsNullOrEmpty(u.ExternalTrackId) ? cache.Get(u.ExternalTrackId) : null) ?? cache.ForUnit(u.Id);
            if (p is null) continue;
            db.PositionSnapshots.Add(new PositionSnapshot
            {
                TransportUnitId = u.Id, Lat = (decimal)Math.Round(p.Lat, 6), Lon = (decimal)Math.Round(p.Lon, 6),
                SpeedKmh = (decimal)Math.Round(p.SpeedKmh, 1), Heading = (decimal)Math.Round(p.Heading, 1), AltitudeFt = p.AltitudeFt,
                RecordedAt = p.AtUtc, Source = p.Source == FeedKind.Live ? "Live" : "Sim"
            });
        }
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Önce bellekteki son konum (canlı bağlıysa canlı), yoksa veritabanındaki son anlık görüntü.</summary>
public sealed class CachedPositionLookup(IPositionCache cache, DbPositionLookup db, KuryeOpsDbContext context) : IPositionLookup
{
    public async Task<PositionFix?> LatestAsync(int transportUnitId, string mode, CancellationToken ct = default)
    {
        var ext = await context.TransportUnits.AsNoTracking().Where(u => u.TransportUnitId == transportUnitId)
            .Select(u => u.ExternalTrackId).FirstOrDefaultAsync(ct);
        var p = (!string.IsNullOrEmpty(ext) ? cache.Get(ext) : null) ?? cache.ForUnit(transportUnitId);
        if (p is not null)
            return new PositionFix(p.Lat, p.Lon, p.SpeedKmh, p.Heading, p.AltitudeFt, p.AtUtc, p.Source == FeedKind.Live ? "Live" : "Sim");
        return await db.LatestAsync(transportUnitId, mode, ct);
    }
}
