using System.Net;
using System.Text.Json;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Screens;

public class AirPageTests
{
    private static async Task<(FreightWebHost Host, string Awb)> WithFlight(params string[] done)
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db);
        var created = await svc.CreateAsync(FreightTestDb.AirRequest(), 1);
        foreach (var c in done) await svc.RecordMilestoneAsync(created.ShipmentId, c, MilestoneSource.Manual, Roles.Dispatcher, "u", null, null);
        return (host, created.ReferenceNo);
    }

    [Fact]
    public async Task Selecting_plane_returns_card_data_with_altitude_speed_progress()
    {
        var (host, _) = await WithFlight();
        // IST (41.26, 28.75) → FRA (50.03, 8.57) arasında, yolun yaklaşık yarısında
        host.Cache.Upsert(new PositionUpdate("sim:air:5", "air", 46.0, 18.5, 830, 300, 36000, "LH1301 IST→FRA", host.Clock.Utc, FeedKind.Sim));
        var (status, json, _) = await host.GetAsync("/yuk/air/ucak/sim:air:5", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        Assert.Equal("LH1301", r.GetProperty("flight").GetString());
        Assert.Equal("IST", r.GetProperty("from").GetString());
        Assert.Equal("FRA", r.GetProperty("to").GetString());
        Assert.Equal(36000, r.GetProperty("altitudeFt").GetInt32());
        Assert.Equal(830, r.GetProperty("speedKmh").GetDouble());
        var progress = r.GetProperty("progress").GetDouble();
        Assert.InRange(progress, 0.35, 0.65);
        Assert.Equal("SİMÜLASYON", r.GetProperty("badge").GetString());

        (status, _, _) = await host.GetAsync("/yuk/air/ucak/yok", Roles.AirOperator);
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task Our_flight_shows_awb_milestones_FWB_to_DLV()
    {
        var (host, awb) = await WithFlight("FWB", "RCS");
        var (status, html, _) = await host.GetAsync($"/Hava?ref={Uri.EscapeDataString(awb)}", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(awb, html);
        Assert.Contains("TK6652", html);
        Assert.Contains("Kargo uçuşları", html);
        var codes = new[] { "FWB", "RCS", "MAN", "DEP", "ARR", "RCF", "NFD", "DLV" };
        var positions = codes.Select(c => html.IndexOf($"data-ms=\"{c}\"", StringComparison.Ordinal)).ToList();
        Assert.All(positions, p => Assert.True(p > 0));
        Assert.Equal(positions.Order(), positions);                     // sırayla
        Assert.Contains("data-ms=\"RCS\" data-status=\"Actual\"", html);
        Assert.Contains("data-mark=\"MAN\"", html);                    // TUR3 madde 8: personel manifestoyu onaylar
    }

    [Fact]
    public async Task Dispatcher_can_post_DEP()
    {
        var (host, awb) = await WithFlight("FWB", "RCS", "MAN");
        var page = $"/Hava?ref={Uri.EscapeDataString(awb)}";
        var (_, before, _) = await host.GetAsync(page, Roles.AirOperator);
        Assert.Contains("data-mark=\"DEP\"", before);
        var (status, html, _) = await host.PostFormAsync(page, $"/yuk/air/{Uri.EscapeDataString(awb)}/tas", Roles.AirOperator, null, new() { ["Code"] = "DEP" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-ms=\"DEP\" data-status=\"Actual\"", html);
        Assert.Contains("ADS-B", html);                                   // sıradaki ARR otomatik
        Assert.Equal(ShipmentStatuses.InTransit, (await host.Db.Shipments.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Search_finds_by_flight_number_and_airport_code()
    {
        var (host, awb) = await WithFlight();
        var (_, byFlight, _) = await host.GetAsync("/Hava?q=TK6652", Roles.AirOperator);
        Assert.Contains(awb, byFlight);
        var (_, byAirport, _) = await host.GetAsync("/Hava?q=fra", Roles.AirOperator);
        Assert.Contains(awb, byAirport);
        var (_, none, _) = await host.GetAsync("/Hava?q=LHR", Roles.AirOperator);
        Assert.DoesNotContain($"data-ref=\"{awb}\"", none);
    }
}
