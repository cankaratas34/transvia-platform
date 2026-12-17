using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Freight;

/// <summary>Hava ekranı ayrıntıları: havalimanı paneli (uçuş tahtası, AWB, yer hizmetleri adımları, manifesto) ve uçuş kartı.</summary>
public class AirportPanelTests
{
    private static async Task<(FreightWebHost Host, int Id)> SeedAsync(params string[] codes)
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db, clock: host.Clock);
        var created = await svc.CreateAsync(FreightTestDb.AirRequest(), 1);
        foreach (var c in codes)
            await svc.RecordMilestoneAsync(created.ShipmentId, c, MilestoneSource.Manual, Roles.AirOperator, "u", null, null);
        return (host, created.ShipmentId);
    }

    private static AirportOpsService Ops(FreightWebHost host) => new(host.Db, new ShipmentQueries(host.Db, host.Clock), host.Cache, host.Clock);

    [Fact]
    public async Task Origin_airport_lists_awb_with_ground_handling_steps_and_manifest()
    {
        var (host, _) = await SeedAsync("FWB", "RCS", "MAN");
        var p = await Ops(host).GetAsync("IST", null);
        Assert.NotNull(p);
        var awb = Assert.Single(p!.Awbs);
        Assert.Equal("235-4417 8821", awb.Awb);
        Assert.Equal(["Kabul", "Tartı", "ULD yükleme", "Uçağa yükleme", "İniş", "Boşaltma", "Gümrük", "Teslim"], awb.Steps.Select(s => s.Name));
        Assert.Equal([true, true, true, false, false, false, false, false], awb.Steps.Select(s => s.Done));
        var manifest = Assert.Single(p.Manifests);
        Assert.Equal("TK6652", manifest.Flight);
        Assert.Equal(12, manifest.Pieces);
        Assert.Equal(184m, manifest.WeightKg);
        Assert.Contains("AKE 12345 AK", manifest.Lines.Single().Uld);
        Assert.Contains(p.Departures, d => d.Flight == "TK6652" && d.To == "FRA");
    }

    [Fact]
    public async Task Destination_airport_shows_our_flight_on_arrivals_until_landed()
    {
        var (host, id) = await SeedAsync("FWB", "RCS", "MAN", "DEP");
        var p = await Ops(host).GetAsync("FRA", null);
        Assert.Contains(p!.Arrivals, a => a.Flight == "TK6652" && a.From == "IST" && a.Status == "Havada");
        Assert.Empty(p.Manifests);   // manifesto kalkış havalimanında
        var svc = FreightTestDb.Service(host.Db, clock: host.Clock);
        await svc.RecordMilestoneAsync(id, "ARR", MilestoneSource.Manual, Roles.Admin, "u", null, null);
        p = await Ops(host).GetAsync("FRA", null);
        Assert.Contains(p!.Arrivals, a => a.Flight == "TK6652" && a.Status == "İndi");
        Assert.True(Assert.Single(p.Awbs).Steps.Single(s => s.Name == "İniş").Done);
    }

    [Fact]
    public async Task Flight_boards_include_simulated_traffic_from_the_feed()
    {
        var (host, _) = await SeedAsync();
        host.Cache.Upsert(new PositionUpdate("sim:air:1", "air", 45, 20, 820, 90, 36000, "LH8123 IST→FRA", FreightTestDb.Now, FeedKind.Sim, null, "cargo"));
        host.Cache.Upsert(new PositionUpdate("sim:air:2", "air", 45, 20, 820, 270, 36000, "BA676 LHR→IST", FreightTestDb.Now, FeedKind.Sim, null, "pax"));
        var p = await Ops(host).GetAsync("IST", null);
        Assert.Contains(p!.Departures, d => d.Flight == "LH8123" && d.Cargo);
        Assert.Contains(p.Arrivals, a => a.Flight == "BA676" && !a.Cargo && a.Eta is not null);
        Assert.Null(await Ops(host).GetAsync("TRAMB", null));   // liman, havalimanı değil
        var other = await Ops(host).GetAsync("IST", 2);
        Assert.Empty(other!.Awbs);
    }

    [Fact]
    public async Task Plane_card_has_eta_aircraft_type_and_cargo_flag()
    {
        var (host, _) = await SeedAsync();
        host.Cache.Upsert(new PositionUpdate("sim:air:1", "air", 45, 20, 820, 90, 36000, "LH8123 IST→FRA", FreightTestDb.Now, FeedKind.Sim, null, "cargo"));
        var panel = host.Services<FreightPanelService>();
        var card = panel.Plane("sim:air:1")!;
        Assert.True(card.Cargo);
        Assert.NotNull(card.EtaUtc);
        Assert.True(card.EtaUtc > FreightTestDb.Now);
        Assert.Contains(card.AircraftType, AircraftTypes.Freighters);
    }

    [Theory]
    [InlineData("FDX5521", true)]
    [InlineData("GTI8813", true)]
    [InlineData("THY1AB", false)]
    [InlineData("TK6652", true)]
    [InlineData("TK1981", false)]
    public void Cargo_callsigns_are_recognised(string callsign, bool cargo) =>
        Assert.Equal(cargo, AircraftTypes.IsCargoCallsign(callsign));

    [Fact]
    public void Simulation_mixes_cargo_and_passenger_flights()
    {
        var world = new SimulatedWorld(seed: 3, background: true);
        var planes = world.Snapshot(["air"], FreightTestDb.Now).ToList();
        Assert.Contains(planes, p => p.Kind == "cargo");
        Assert.Contains(planes, p => p.Kind == "pax");
    }

    [Fact]
    public async Task Airport_panel_endpoint_is_air_only()
    {
        var (host, _) = await SeedAsync("FWB", "RCS");
        var (status, html, _) = await host.GetAsync("/yuk/air/havalimani/IST", Roles.AirOperator);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Kalkışlar", html);
        Assert.Contains("Yer hizmetleri", html);
        Assert.Contains("Manifesto", html);
        (status, _, _) = await host.GetAsync("/yuk/air/havalimani/IST", Roles.SeaOperator);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await host.GetAsync("/yuk/air/havalimani/ZZZ", Roles.AirOperator);
        Assert.Equal(HttpStatusCode.NotFound, status);
    }
}
