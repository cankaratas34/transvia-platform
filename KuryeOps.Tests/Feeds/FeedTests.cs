using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests.Feeds;

public class SimulatedWorldTests
{
    private static readonly DateTime T0 = FreightTestDb.Now;

    private static CargoSpec Sea(params string[] done) => new(
        UnitId: 1, ShipmentId: 10, Mode: TransportModes.Sea, Label: "MV Marmara Star",
        Stops: [new("TRAMB", 41.0, 28.98), new("GRPIR", 37.94, 23.64), new("ESVLC", 39.44, -0.32), new("NLRTM", 51.97, 3.95)],
        Done: [.. done]);

    private static CargoSpec Rail(params string[] done) => new(
        UnitId: 3, ShipmentId: 30, Mode: TransportModes.Rail, Label: "BT-5521",
        Stops: [new("TRMRS", 36.8, 34.64), new("GEAHK", 41.4, 43.49), new("AZBAK", 40.4, 49.87)],
        Done: [.. done]);

    private static PositionUpdate Ours(SimulatedWorld w, int unitId) => w.Snapshot(TransportModes.All, T0).Single(p => p.UnitId == unitId);

    [Fact]
    public void Vessel_stays_in_port_until_departure_milestone()
    {
        var w = new SimulatedWorld(seed: 1, background: false);
        w.Sync([Sea("BKG", "EMP", "GTI", "LOD")]);
        for (var i = 0; i < 120; i++) w.Step(TransportModes.Sea, 1);
        var p = Ours(w, 1);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 41.0, 28.98) < 0.5, $"{p.Lat},{p.Lon}");
        Assert.Equal(0, p.SpeedKmh);

        w.Sync([Sea("BKG", "EMP", "GTI", "LOD", "DEP")]);
        for (var i = 0; i < 5; i++) w.Step(TransportModes.Sea, 1);
        p = Ours(w, 1);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 41.0, 28.98) > 20);
        Assert.True(p.SpeedKmh > 0);
    }

    [Fact]
    public void Rail_halts_at_border_until_customs_released()
    {
        var w = new SimulatedWorld(seed: 1, background: false);
        w.Sync([Rail("CNT", "WGN", "DEP")]);
        for (var i = 0; i < 600; i++) w.Step(TransportModes.Rail, 1);
        var p = Ours(w, 3);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 41.4, 43.49) < 1, $"sınırda beklemeli: {p.Lat},{p.Lon}");

        w.Sync([Rail("CNT", "WGN", "DEP", "BRD", "RCN")]);           // yeniden konsinye yetmez
        for (var i = 0; i < 30; i++) w.Step(TransportModes.Rail, 1);
        p = Ours(w, 3);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 41.4, 43.49) < 1);

        w.Sync([Rail("CNT", "WGN", "DEP", "BRD", "RCN", "CUS")]);    // gümrük serbest → devam
        for (var i = 0; i < 30; i++) w.Step(TransportModes.Rail, 1);
        p = Ours(w, 3);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 41.4, 43.49) > 5);
    }

    [Fact]
    public void Movement_never_skips_an_intermediate_stop_within_one_step()
    {
        // Çok büyük adımda bile gemi Pire'de bir kez "durur": otomatik liman çağrısı coğrafi çitte yakalanabilsin.
        var w = new SimulatedWorld(seed: 1, background: false);
        w.Sync([Sea("BKG", "EMP", "GTI", "LOD", "DEP")]);
        w.Step(TransportModes.Sea, 3600);
        var p = Ours(w, 1);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 37.94, 23.64) < 0.5, $"{p.Lat},{p.Lon}");
    }

    [Fact]
    public void Resumes_from_last_reached_stop_after_restart()
    {
        var w = new SimulatedWorld(seed: 1, background: false);
        w.Sync([Rail("CNT", "WGN", "DEP", "BRD")]);
        var p = Ours(w, 3);
        Assert.True(Geo.DistanceKm(p.Lat, p.Lon, 41.4, 43.49) < 1);
    }

    [Fact]
    public void Background_traffic_has_valid_coordinates_for_every_mode()
    {
        var w = new SimulatedWorld(seed: 7, background: true);
        foreach (var m in TransportModes.All) for (var i = 0; i < 50; i++) w.Step(m, 30);
        var all = w.Snapshot(TransportModes.All, T0).ToList();
        Assert.Contains(all, p => p.Mode == TransportModes.Sea);
        Assert.Contains(all, p => p.Mode == TransportModes.Air && p.AltitudeFt > 0);
        Assert.Contains(all, p => p.Mode == TransportModes.Rail);
        Assert.All(all, p => Assert.True(Geo.IsValid(p.Lat, p.Lon)));
        Assert.All(all, p => Assert.Equal(FeedKind.Sim, p.Source));
    }

    [Fact]
    public void Removed_shipment_unit_disappears()
    {
        var w = new SimulatedWorld(seed: 1, background: false);
        w.Sync([Sea()]);
        w.Sync([]);
        Assert.Empty(w.Snapshot(TransportModes.All, T0));
    }
}

public class PositionCacheTests
{
    private static PositionUpdate P(string id, double lat, double lon, string mode = "sea") =>
        new(id, mode, lat, lon, 20, 90, null, id, FreightTestDb.Now, FeedKind.Sim);

    [Fact]
    public void Cache_returns_only_requested_bbox()
    {
        var c = new PositionCache(new UtcFixedTime(FreightTestDb.Now));
        c.Upsert(P("a", 41, 29));
        c.Upsert(P("b", 51.9, 4));
        c.Upsert(P("c", 41, 29, "air"));
        var marmara = new BoundingBox(South: 40, West: 26, North: 42, East: 30);
        Assert.Equal(["a"], c.Latest("sea", marmara).Select(p => p.TrackId));
        Assert.Equal(["a", "b"], c.Latest("sea", BoundingBox.World).Select(p => p.TrackId).Order());
    }

    [Fact]
    public void Bbox_across_antimeridian_wraps()
    {
        var c = new PositionCache(new UtcFixedTime(FreightTestDb.Now));
        c.Upsert(P("east", 0, 179.5));
        c.Upsert(P("west", 0, -179.5));
        c.Upsert(P("far", 0, 10));
        var pacific = new BoundingBox(South: -5, West: 170, North: 5, East: -170);
        Assert.Equal(["east", "west"], c.Latest("sea", pacific).Select(p => p.TrackId).Order());
    }

    [Fact]
    public void Invalid_coordinates_are_dropped_and_stale_entries_expire()
    {
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var c = new PositionCache(clock);
        c.Upsert(P("bad", 95, 10));
        c.Upsert(P("ok", 10, 10));
        Assert.Null(c.Get("bad"));
        clock.Utc = clock.Utc.AddMinutes(20);
        Assert.Empty(c.Latest("sea", BoundingBox.World));
    }

    [Fact]
    public void Trail_keeps_recent_points_for_geofence_checks()
    {
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var c = new PositionCache(clock);
        c.Upsert(P("u", 1, 1) with { AtUtc = clock.Utc });
        c.Upsert(P("u", 2, 2) with { AtUtc = clock.Utc.AddSeconds(1) });
        Assert.Equal(2, c.Trail("u", clock.Utc.AddSeconds(-1)).Count);
        Assert.Equal(2, c.Get("u")!.Lat);
    }
}

public class FeedBroadcasterTests
{
    private sealed class Sender : IFeedSender
    {
        public List<(string Conn, int Count)> Sent { get; } = [];
        public Task SendPositionsAsync(string connectionId, IReadOnlyList<PositionDto> batch, CancellationToken ct)
        {
            Sent.Add((connectionId, batch.Count));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Hub_throttles_to_one_batch_per_second()
    {
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var cache = new PositionCache(clock);
        cache.Upsert(new PositionUpdate("a", "sea", 41, 29, 20, 90, null, "A", clock.Utc, FeedKind.Sim));
        var subs = new FeedSubscriptions();
        subs.Set("c1", "sea", BoundingBox.World);
        var sender = new Sender();
        var b = new FeedBroadcaster(subs, cache, sender, clock);

        await b.PumpAsync();                                  // t = 0 → gönder
        clock.Utc = clock.Utc.AddMilliseconds(300); await b.PumpAsync();
        clock.Utc = clock.Utc.AddMilliseconds(600); await b.PumpAsync();
        clock.Utc = clock.Utc.AddMilliseconds(200); await b.PumpAsync();   // t = 1,1 sn → gönder
        Assert.Equal(2, sender.Sent.Count);
    }

    [Fact]
    public async Task Subscriber_gets_only_own_mode_and_box_and_at_most_the_cap()
    {
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var cache = new PositionCache(clock);
        for (var i = 0; i < FeedBroadcaster.MaxPerBatch + 50; i++)
            cache.Upsert(new PositionUpdate("s" + i, "sea", 41 + i * 0.0001, 29, 20, 90, null, null, clock.Utc, FeedKind.Sim));
        cache.Upsert(new PositionUpdate("plane", "air", 41, 29, 800, 90, 30000, null, clock.Utc, FeedKind.Sim));
        var subs = new FeedSubscriptions();
        subs.Set("c1", "air", BoundingBox.World);
        subs.Set("c2", "sea", BoundingBox.World);
        var sender = new Sender();
        await new FeedBroadcaster(subs, cache, sender, clock).PumpAsync();
        Assert.Contains(("c1", 1), sender.Sent);
        Assert.Contains(("c2", FeedBroadcaster.MaxPerBatch), sender.Sent);
    }
}

public class MilestoneAutoTests
{
    [Fact]
    public async Task Auto_service_marks_PortCall_when_inside_geofence()
    {
        var db = FreightTestDb.Create();
        var svc = FreightTestDb.Service(db);
        var id = (await svc.CreateAsync(FreightTestDb.SeaRequest(), 1)).ShipmentId;
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP" })
            await svc.RecordMilestoneAsync(id, c, MilestoneSource.Manual, Roles.Dispatcher, "u", null, null);

        var clock = new UtcFixedTime(FreightTestDb.Now);
        var cache = new PositionCache(clock);
        var evaluator = new MilestoneAutoEvaluator(db, cache, svc, clock, NullLogger<MilestoneAutoEvaluator>.Instance);

        cache.Upsert(new PositionUpdate(SimulatedWorld.TrackIdFor(1), "sea", 38.5, 24.5, 30, 230, null, "MV", clock.Utc, FeedKind.Sim, UnitId: 1));
        Assert.Equal(0, await evaluator.EvaluateOnceAsync());       // Pire'ye ~100 km: henüz değil

        clock.Utc = clock.Utc.AddSeconds(5);
        cache.Upsert(new PositionUpdate(SimulatedWorld.TrackIdFor(1), "sea", 37.95, 23.66, 30, 230, null, "MV", clock.Utc, FeedKind.Sim, UnitId: 1));
        Assert.Equal(1, await evaluator.EvaluateOnceAsync());

        var pc1 = await db.ShipmentMilestones.AsNoTracking().SingleAsync(m => m.ShipmentId == id && m.MilestoneTemplate.Code == "PC1");
        Assert.Equal("Actual", pc1.Status);
        Assert.Equal("Auto", pc1.Source);
        Assert.Equal(0, await evaluator.EvaluateOnceAsync());       // ikinci kez yazmaz (PC2 sırada, Valencia uzakta)
    }

    [Fact]
    public async Task Auto_service_ignores_manual_next_milestone_and_missing_position()
    {
        var db = FreightTestDb.Create();
        var svc = FreightTestDb.Service(db);
        await svc.CreateAsync(FreightTestDb.SeaRequest(), 1);          // sıradaki BKG elle
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var evaluator = new MilestoneAutoEvaluator(db, new PositionCache(clock), svc, clock, NullLogger<MilestoneAutoEvaluator>.Instance);
        Assert.Equal(0, await evaluator.EvaluateOnceAsync());
    }

    [Fact]
    public async Task Live_linked_unit_uses_external_track_position()
    {
        var db = FreightTestDb.Create();
        db.TransportUnits.Single(u => u.TransportUnitId == 2).ExternalTrackId = "4baa01";
        db.SaveChanges();
        var svc = FreightTestDb.Service(db);
        var id = (await svc.CreateAsync(FreightTestDb.AirRequest(), 1)).ShipmentId;
        foreach (var c in new[] { "FWB", "RCS", "MAN", "DEP" })
            await svc.RecordMilestoneAsync(id, c, MilestoneSource.Manual, Roles.Dispatcher, "u", null, null);

        var clock = new UtcFixedTime(FreightTestDb.Now);
        var cache = new PositionCache(clock);
        cache.Upsert(new PositionUpdate("4baa01", "air", 50.04, 8.58, 200, 270, 1200, "THY6652", clock.Utc, FeedKind.Live));
        var evaluator = new MilestoneAutoEvaluator(db, cache, svc, clock, NullLogger<MilestoneAutoEvaluator>.Instance);
        Assert.Equal(1, await evaluator.EvaluateOnceAsync());
        Assert.Equal("Arrived", (await db.Shipments.AsNoTracking().SingleAsync(s => s.ShipmentId == id)).Status);
    }
}
