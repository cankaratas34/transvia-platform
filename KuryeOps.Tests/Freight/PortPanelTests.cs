using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Freight;

/// <summary>Deniz ekranı ayrıntıları: liman paneli (rıhtım, gelen/giden, demir, saha, gate, gümrük, vinç, demuraj) ve gemi trafiği.</summary>
public class PortPanelTests
{
    private static async Task<(FreightWebHost Host, int Export, int Import)> SeedAsync()
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db, clock: host.Clock);
        // İhracat: Ambarlı'da sahada (gate-in yapıldı, gemiye yüklenmedi).
        var export = await svc.CreateAsync(FreightTestDb.SeaRequest("EXP-1"), 1);
        foreach (var c in new[] { "BKG", "EMP", "GTI" })
            await svc.RecordMilestoneAsync(export.ShipmentId, c, MilestoneSource.Manual, Roles.SeaOperator, "u", null, null);
        // İthalat: Rotterdam'da boşaltıldı, gümrük bekliyor.
        var import = await svc.CreateAsync(FreightTestDb.SeaRequest("IMP-1"), 1);
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP", "PC1", "PC2", "ARR", "DIS" })
            await svc.RecordMilestoneAsync(import.ShipmentId, c, MilestoneSource.Manual, Roles.Admin, "u", null, null);
        return (host, export.ShipmentId, import.ShipmentId);
    }

    private static PortOpsService Ops(FreightWebHost host) =>
        new(host.Db, new ShipmentQueries(host.Db, host.Clock), host.Cache, host.Clock);

    [Fact]
    public async Task Origin_port_shows_yard_gate_in_and_departures()
    {
        var (host, _, _) = await SeedAsync();
        var p = await Ops(host).GetAsync("TRAMB", null);
        Assert.NotNull(p);
        Assert.Equal("İstanbul / Ambarlı", p!.Name);
        Assert.Contains(p.Departures, d => d.Reference == "EXP-1");
        Assert.Equal(1, p.Yard.ExportContainers);
        Assert.Equal(2, p.GateInToday);   // iki sevkiyat da bugün Ambarlı'dan gate-in yaptı
        Assert.InRange(p.Berths.Count(b => b.Occupied), 0, p.Berths.Count);
        Assert.True(p.Berths.Count >= 6);
        Assert.NotEmpty(p.Cranes);
    }

    [Fact]
    public async Task Destination_port_shows_customs_import_yard_and_demurrage()
    {
        var (host, _, _) = await SeedAsync();
        var p = await Ops(host).GetAsync("NLRTM", null);
        Assert.Contains(p!.Customs, c => c.Reference == "IMP-1" && c.Status == "Gümrükte bekliyor");
        Assert.Equal(1, p.Yard.ImportContainers);
        Assert.Contains(p.Demurrage, d => d.Reference == "IMP-1" && d.Container == "TCNU 4826157");
        Assert.DoesNotContain(p.Arrivals, a => a.Reference == "IMP-1");   // varmış, gelenler listesinde değil
    }

    [Fact]
    public async Task Ports_list_and_company_scope()
    {
        var (host, _, _) = await SeedAsync();
        var ops = Ops(host);
        Assert.Contains(await ops.PortsAsync(), x => x.Code == "GRPIR");
        Assert.Null(await ops.GetAsync("IST", null));            // havalimanı liman değil
        var other = await ops.GetAsync("TRAMB", 2);             // başka firma: kendi kaydı yok
        Assert.Empty(other!.Departures);
        Assert.Equal(0, other.Yard.ExportContainers);
    }

    [Fact]
    public async Task Anchored_vessels_come_from_slow_positions_near_the_port()
    {
        var (host, _, _) = await SeedAsync();
        host.Cache.Upsert(new PositionUpdate("sim:sea:x", "sea", 40.98, 28.9, 0.5, 90, null, "Demir Gemisi", FreightTestDb.Now, FeedKind.Sim, null, "tanker"));
        host.Cache.Upsert(new PositionUpdate("sim:sea:y", "sea", 40.98, 28.9, 25, 90, null, "Seyirde", FreightTestDb.Now, FeedKind.Sim, null, "bulk"));
        var p = await Ops(host).GetAsync("TRAMB", null);
        Assert.Contains(p!.Anchored, a => a.Name == "Demir Gemisi" && a.Kind == "Tanker");
        Assert.DoesNotContain(p.Anchored, a => a.Name == "Seyirde");
    }

    [Fact]
    public async Task Port_panel_endpoint_is_sea_only()
    {
        var (host, _, _) = await SeedAsync();
        var (status, html, _) = await host.GetAsync("/yuk/sea/liman/TRAMB", Roles.SeaOperator);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Rıhtım doluluğu", html);
        Assert.Contains("Gümrük", html);
        Assert.Contains("Demuraj riski", html);
        (status, _, _) = await host.GetAsync("/yuk/sea/liman/TRAMB", Roles.AirOperator);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await host.GetAsync("/yuk/sea/liman/XXXXX", Roles.SeaOperator);
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public void Simulated_sea_traffic_is_dense_and_typed_on_main_corridors()
    {
        var world = new SimulatedWorld(seed: 7, background: true);
        var ships = world.Snapshot(["sea"], FreightTestDb.Now).Where(p => p.TrackId.StartsWith("sim:sea")).ToList();
        Assert.True(ships.Count >= 80, $"yalnızca {ships.Count} gemi");
        Assert.Equal(["bulk", "container", "tanker"], ships.Select(s => s.Kind!).Distinct().OrderBy(x => x));
        // Süveyş kanalı koridorunda (Port Said - Süveyş) gemi var.
        Assert.Contains(ships, s => s.Lat is > 29.5 and < 31.5 && s.Lon is > 32 and < 33);
        Assert.Contains(FreightCorridors.Sea, c => c.Name == "Süveyş Kanalı");
        Assert.Contains(FreightCorridors.Sea, c => c.Name == "Cebelitarık Boğazı");
        Assert.Contains(FreightCorridors.Sea, c => c.Name.Contains("İstanbul Boğazı"));
        Assert.Equal("tanker", FeedBroadcaster.ToDto(ships.First(s => s.Kind == "tanker")).K);
    }
}
