using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Freight;

/// <summary>Demiryolu: hat ağı (TCDD ana hatları, Marmaray, BTK), ağ üzerinde rota, trenlerin hatta kalması, durak/bekleme ve sınır geçişi.</summary>
public class RailNetworkTests
{
    private static double ToNetworkKm(double lat, double lon) =>
        RailNetwork.Lines.SelectMany(l => l.Points.Zip(l.Points.Skip(1)))
            .Min(e => SegmentDistanceKm(lat, lon, e.First, e.Second));

    private static double SegmentDistanceKm(double lat, double lon, (double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        // Küçük ölçekte düzlem yaklaşımı (yeterli: hat üzerinde mi, değil mi).
        var k = Math.Cos(lat * Math.PI / 180);
        double ax = a.Lon * k, ay = a.Lat, bx = b.Lon * k, by = b.Lat, px = lon * k, py = lat;
        var dx = bx - ax; var dy = by - ay;
        var t = dx == 0 && dy == 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0, 1);
        var (qx, qy) = (ax + t * dx, ay + t * dy);
        return Math.Sqrt((px - qx) * (px - qx) + (py - qy) * (py - qy)) * 111.2;
    }

    [Fact]
    public void Network_has_tcdd_main_lines_marmaray_and_btk()
    {
        var names = RailNetwork.Lines.Select(l => l.Name).ToList();
        Assert.Contains("Marmaray", names);
        Assert.Contains(names, n => n.Contains("BTK"));
        Assert.Contains(names, n => n.Contains("Ankara") && n.Contains("Kars"));
        Assert.Contains(RailNetwork.Stations, s => s.Name == "Kapıkule" && s.IsBorder);
        Assert.Contains(RailNetwork.Stations, s => s.Name == "Ahılkelek" && s.IsBorder);
        Assert.Contains(FreightRoutes.RailStations, s => s.Name == "Halkalı");
        Assert.True(RailNetwork.Stations.Count >= 50);
    }

    [Fact]
    public void Mersin_to_Baku_follows_the_network_through_main_stations()
    {
        var (path, stopKm) = FreightRoutes.Build("rail",
            [new StopSpec("TRMRS", 36.8, 34.64), new StopSpec("GEAHK", 41.4, 43.49), new StopSpec("AZBAK", 40.4, 49.87)]);
        // En kısa ağ yolu: Mersin–Adana–Malatya–Çetinkaya–Erzurum–Kars–Ahılkelek–Tiflis (gerçek yük koridoru).
        foreach (var (lat, lon) in new[] { (36.999, 35.33), (38.35, 38.31), (39.908, 41.277), (40.6, 43.09), (41.72, 44.8) })
            Assert.True(path.Points.Min(p => Geo.DistanceKm(p.Lat, p.Lon, lat, lon)) < 3, $"rota {lat},{lon} yakınından geçmiyor");
        Assert.All(path.Points, p => Assert.True(ToNetworkKm(p.Lat, p.Lon) < 0.5));
        Assert.True(stopKm[1] > 0 && stopKm[1] < stopKm[2]);
        // Sınır kapısının coğrafi çiti (10 km) rotanın üzerinde.
        Assert.True(Geo.DistanceKm(path.At(stopKm[1]).Lat, path.At(stopKm[1]).Lon, 41.4, 43.49) < 10);
    }

    [Fact]
    public void Any_two_network_stations_route_along_lines_not_straight()
    {
        var (path, _) = FreightRoutes.Build("rail", [new StopSpec("TRANK", 39.93, 32.85), new StopSpec("TRKRS", 40.6, 43.09)]);
        Assert.True(path.LengthKm > Geo.DistanceKm(39.93, 32.85, 40.6, 43.09) * 1.1);
        Assert.All(path.Points, p => Assert.True(ToNetworkKm(p.Lat, p.Lon) < 0.5));
    }

    [Fact]
    public void Simulated_trains_stay_on_the_lines()
    {
        var world = new SimulatedWorld(seed: 11, background: true);
        for (var i = 0; i < 5; i++)
        {
            world.Step("rail", 600);
            var trains = world.Snapshot(["rail"], FreightTestDb.Now).ToList();
            Assert.True(trains.Count >= 30);
            Assert.All(trains, t => Assert.True(ToNetworkKm(t.Lat, t.Lon) < 0.5, $"{t.TrackId} hat dışında"));
        }
        Assert.Contains(world.Snapshot(["rail"], FreightTestDb.Now), t => t.Label!.StartsWith("Marmaray"));
    }

    [Fact]
    public async Task Trip_stops_show_dwell_and_border_crossing_state()
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db, clock: host.Clock);
        var created = await svc.CreateAsync(FreightTestDb.RailRequest(), 1);
        foreach (var c in new[] { "CNT", "WGN", "DEP", "BRD" })
            await svc.RecordMilestoneAsync(created.ShipmentId, c, MilestoneSource.Manual, Roles.RailOperator, "u", null, null);
        var view = (await new ShipmentQueries(host.Db, host.Clock).GetByIdAsync(created.ShipmentId, null))!;

        var trip = RailTrip.For(view, FreightTestDb.Now.AddHours(5));
        Assert.Equal(3, trip.Stops.Count);
        Assert.NotNull(trip.Stops[0].Departed);
        Assert.Equal("Sınırda bekliyor", trip.Border!.State);
        Assert.Equal(TimeSpan.FromHours(5), trip.Stops[1].Dwell);
        Assert.Equal("CIM", trip.Border.Regime);
        Assert.False(trip.Border.Reconsigned);

        foreach (var c in new[] { "RCN", "CUS" })
            await svc.RecordMilestoneAsync(created.ShipmentId, c, MilestoneSource.Manual, Roles.RailOperator, "u", null, null);
        view = (await new ShipmentQueries(host.Db, host.Clock).GetByIdAsync(created.ShipmentId, null))!;
        trip = RailTrip.For(view, FreightTestDb.Now.AddHours(9));
        Assert.Equal("Geçti", trip.Border!.State);
        Assert.Equal("SMGS", trip.Border.Regime);
        Assert.True(trip.Border.Reconsigned);
        Assert.Equal(3, trip.Wagons.Count);
        Assert.All(trip.Wagons, w => Assert.Equal("SMGS", w.DocumentKind));

        var (status, html, _) = await host.GetAsync($"/Demiryolu?ref={Uri.EscapeDataString(view.Reference)}", Roles.RailOperator);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Duraklar ve beklemeler", html);
        Assert.Contains("Sınır geçişi", html);
        Assert.Contains("CIM/SMGS", html);
    }
}
