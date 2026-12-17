using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Cargo;

namespace KuryeOps.Tests.Cargo;

/// <summary>Kargo ekranları gerçek controller + Razor ile: plan kapısı, rol izolasyonu, kargocu bölge kapsamı, takip sayfası.</summary>
public class CargoPageTests
{
    private static async Task<(FreightWebHost Host, int Mine, int Other)> StartAsync(string plan = "growth")
    {
        var host = await FreightWebHost.StartAsync(plan);
        CargoTestDb.SeedNetwork(host.Db);
        var svc = CargoTestDb.Service(host.Db);
        async Task<int> AtDistribution(string d, string n)
        {
            var id = (await svc.CreateAsync(CargoTestDb.Request(d, n), 1, null)).CargoShipmentId;
            foreach (var st in new[] { CargoStatuses.AtBranch, CargoStatuses.ToTransfer, CargoStatuses.AtTransfer, CargoStatuses.AtDistribution })
                await svc.AdvanceAsync(id, st, CargoTestDb.Operator, "op", null);
            return id;
        }
        return (host, await AtDistribution("Kadıköy", "Caferağa"), await AtDistribution("Üsküdar", "Mimar Sinan"));
    }

    private static string No(FreightWebHost host, int id) => host.Db.CargoShipments.Single(s => s.CargoShipmentId == id).TrackingNo;

    [Fact]
    public async Task Operator_screen_lists_cargo_and_map_hubs()
    {
        var (host, mine, other) = await StartAsync();
        var (status, html, _) = await host.GetAsync("/Kargo", Roles.CargoOperator);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(No(host, mine), html);
        Assert.Contains(No(host, other), html);
        Assert.Contains("Kargo kabul", html);   // oluşturma formu
        var (_, json, _) = await host.GetAsync("/Kargo/harita", Roles.CargoOperator);
        Assert.Contains("Anadolu Aktarma Merkezi", json);
    }

    [Fact]
    public async Task Operator_creates_cargo_from_the_form()
    {
        var (host, _, _) = await StartAsync();
        var (status, _, res) = await host.PostFormAsync("/Kargo", "/Kargo/Yeni", Roles.CargoOperator, null, new()
        {
            ["MerchantId"] = "1", ["OriginHubCode"] = "IST-KDK", ["SenderName"] = "Moda Kitabevi", ["RecipientName"] = "Can Demir",
            ["District"] = "Kadıköy", ["Neighbourhood"] = "Osmanağa", ["AddressLine"] = "Bahariye Cad. 10", ["WeightKg"] = "2,5", ["Desi"] = "4"
        });
        Assert.Equal(HttpStatusCode.Redirect, status);
        var created = host.Db.CargoShipments.OrderByDescending(s => s.CargoShipmentId).First();
        Assert.Equal("Can Demir", created.RecipientName);
        Assert.Equal(2.5m, created.WeightKg);
        Assert.Equal(1, created.DistributionZoneId);
        Assert.Contains($"id={created.CargoShipmentId}", res.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Operator_advances_status_and_out_of_order_is_409()
    {
        var (host, mine, _) = await StartAsync();
        var (status, _, _) = await host.PostFormAsync("/Kargo", $"/Kargo/{mine}/durum", Roles.CargoOperator, null, new() { ["Status"] = CargoStatuses.OutForDelivery });
        Assert.Equal(HttpStatusCode.Redirect, status);
        (status, _, _) = await host.PostFormAsync("/Kargo", $"/Kargo/{mine}/durum", Roles.CargoOperator, null, new() { ["Status"] = CargoStatuses.AtBranch });
        Assert.Equal(HttpStatusCode.Conflict, status);
    }

    [Fact]
    public async Task Plan_without_cargo_shows_upgrade_with_403()
    {
        var host = await FreightWebHost.StartAsync("starter");
        CargoTestDb.SeedNetwork(host.Db);
        var (status, html, _) = await host.GetAsync("/Kargo", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Growth", html);
    }

    [Theory]
    [InlineData(Roles.SeaOperator)]
    [InlineData(Roles.Courier)]
    [InlineData(Roles.Dispatcher)]
    [InlineData(Roles.CargoCourier)]
    public async Task Other_roles_cannot_open_the_operator_screen(string role)
    {
        var (host, _, _) = await StartAsync();
        var (status, _, _) = await host.GetAsync("/Kargo", role);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await host.GetAsync("/Kargo/harita", role == Roles.CargoCourier ? Roles.SeaOperator : role);
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    /// <summary>Review Focus 3: kargocu listesi ve haritası yalnızca kendi bölgesi; başka bölgenin kargosu id ile 404.</summary>
    [Fact]
    public async Task Courier_screen_is_limited_to_own_zone()
    {
        var (host, mine, other) = await StartAsync();
        host.User = CargoTestDb.Courier1;
        var (status, html, _) = await host.GetAsync("/Kargo/Kargocu", Roles.CargoCourier);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(No(host, mine), html);
        Assert.DoesNotContain(No(host, other), html);

        var (_, map, _) = await host.GetAsync("/Kargo/harita", Roles.CargoCourier);
        Assert.Contains(No(host, mine), map);
        Assert.DoesNotContain(No(host, other), map);

        (status, _, _) = await host.GetAsync($"/Kargo/Kargocu/kargo/{other}", Roles.CargoCourier);
        Assert.Equal(HttpStatusCode.NotFound, status);
        (status, html, _) = await host.GetAsync($"/Kargo/Kargocu/kargo/{mine}", Roles.CargoCourier);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Dağıtıma çıktı", html);
    }

    [Fact]
    public async Task Courier_delivers_with_one_tap_but_cannot_touch_other_zone()
    {
        var (host, mine, other) = await StartAsync();
        host.User = CargoTestDb.Courier1;
        var page = $"/Kargo/Kargocu/kargo/{mine}";
        var (status, _, _) = await host.PostFormAsync(page, $"/Kargo/Kargocu/kargo/{mine}/durum", Roles.CargoCourier, null, new() { ["Status"] = CargoStatuses.OutForDelivery });
        Assert.Equal(HttpStatusCode.Redirect, status);
        (status, _, _) = await host.PostFormAsync(page, $"/Kargo/Kargocu/kargo/{mine}/durum", Roles.CargoCourier, null, new() { ["Status"] = CargoStatuses.Delivered });
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal(CargoStatuses.Delivered, host.Db.CargoShipments.Single(s => s.CargoShipmentId == mine).Status);

        (status, _, _) = await host.PostFormAsync("/Kargo/Kargocu", $"/Kargo/Kargocu/kargo/{other}/durum", Roles.CargoCourier, null, new() { ["Status"] = CargoStatuses.OutForDelivery });
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task Tracking_page_shows_cargo_steps()
    {
        var (host, mine, _) = await StartAsync();
        var token = host.Db.CargoShipments.Single(s => s.CargoShipmentId == mine).TrackingToken;
        var (status, html, _) = await host.GetAsync($"/t/{token}", "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(No(host, mine), html);
        Assert.Contains("Aktarma merkezinde", html);
        Assert.Contains("Dağıtım şubesinde", html);
        Assert.DoesNotContain("Moda Cad. No:5", html);
        Assert.DoesNotContain("532 000", html);
    }
}
