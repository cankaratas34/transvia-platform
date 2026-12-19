using System.Net;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Food;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Food;

/// <summary>Faz 4 Transvia tarafı: telefon biçimi (madde 19) ve kurye ekranının alt boşluğu (madde 18).</summary>
public class FoodFormatTests
{
    [Theory]
    [InlineData("+905320000101")]
    [InlineData("05320000101")]
    [InlineData("905320000101")]
    [InlineData("5320000101")]
    [InlineData("+90 532 000 01 01")]
    [InlineData("0 (532) 000-01-01")]
    public void Turkish_Mobile_Numbers_Share_One_Display_Format(string raw) =>
        Assert.Equal("+90 532 000 01 01", PhoneFormat.Display(raw));

    [Theory]
    [InlineData("12345")]
    [InlineData("+44 20 7946 0958")]
    [InlineData("belirtilmedi")]
    [InlineData("0532000010")]
    [InlineData("")]
    [InlineData(null)]
    public void Unrecognised_Values_Stay_As_They_Are(string? raw) => Assert.Equal(raw, PhoneFormat.Display(raw));

    [Fact]
    public async Task Panel_Food_Screen_Shows_The_Formatted_Phone_And_Keeps_The_Stored_Value_Raw()
    {
        var c = await FoodDisplayTests.StartAsync();
        var placed = await FoodDisplayTests.Place(c.Host);
        var (_, incoming, _) = await c.Host.GetAsync("/Yemek?tab=" + FoodTabs.Incoming, Roles.Admin);
        Assert.Contains("+90 532 000 01 01", incoming);
        await c.Host.Services<FoodOrderService>().AcceptAsync(placed.TrackingNo, 20, new FoodScope(true, null, null, Roles.Admin), "t");
        var (_, active, _) = await c.Host.GetAsync("/Yemek?tab=" + FoodTabs.Active, Roles.Admin);
        Assert.Contains("+90 532 000 01 01", active);
        Assert.Equal("+905320000101", c.Host.Db.FoodCustomers.AsNoTracking().Single(x => x.Email == "elif@sicak-sepet.example").Phone);

        // Herkese açık takipte telefon yok (maskeleme değişmedi).
        var token = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId).TrackingToken;
        var (_, tracking, _) = await c.Host.GetAsync("/t/" + token, "");
        Assert.DoesNotContain("532 000", tracking);
        Assert.DoesNotContain("5320000101", tracking);
    }

    [Fact]
    public async Task Courier_Detail_Shows_The_Formatted_Phone_For_A_Food_Order()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide: 1));
        var customer = f.Db.FoodCustomers.Single(x => x.Email == "elif@sicak-sepet.example").FoodCustomerId;
        var item = f.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId;
        var placed = (await f.Food.PlaceAsync(new PlaceFoodOrder(customer, "YR-A01", [new FoodLine(item, 1)]), "t")).Order!;
        await f.Food.AcceptAsync(placed.TrackingNo, 20, f.Admin, "t");
        var userId = f.Db.FoodOrders.Include(x => x.FoodCourier!).ThenInclude(x => x.Courier).AsNoTracking().Single().FoodCourier!.Courier.UserId!;
        var work = new CourierWorkService(f.Db, f.Machine, new CourierPresence(), new NoTraffic(), new Straight(), f.Clock, new CourierSimulationOptions());
        var card = Assert.Single(await work.ListMineAsync(userId));
        Assert.Equal("+90 532 000 01 01", card.CustomerPhone);

        var view = Site.SiteFiles.Read("Views/Courier/Delivery.cshtml");
        Assert.Contains("d.CustomerPhone is { } phone", view);
        Assert.Contains("href=\"tel:", view);
    }

    [Fact]
    public void Courier_Screen_Bottom_Space_Clears_The_Nav_And_Failure_Starts_Closed()
    {
        var css = Site.SiteFiles.Read("wwwroot/css/courier.css");
        Assert.Contains("--nav-space: calc(var(--nav-h) + var(--nav-gap) + env(safe-area-inset-bottom));", css);
        Assert.Contains("padding-bottom: calc(var(--nav-space) + var(--nav-gap));", css);
        // Konum düğmesi gizlenince iki öğeli menü de eşit bölünür.
        Assert.Contains("grid-auto-flow: column; grid-auto-columns: 1fr;", css);
        var view = Site.SiteFiles.Read("Views/Courier/Delivery.cshtml");
        Assert.Contains("<details class=\"cr-fail\">", view);
        Assert.DoesNotContain("<details class=\"cr-fail\" open", view);
    }

    private sealed class Straight : IRouteService
    {
        public Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default) =>
            Task.FromResult(new RouteResult(waypoints, GeoPoint.PathKm(waypoints), "fallback"));
    }

    private sealed class NoTraffic : ITrafficService
    {
        public Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default) => Task.FromResult(1m);
        public Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) =>
            new(distanceKm, speedKmh, factor, (int)Math.Ceiling(distanceKm / speedKmh * 60), (int)Math.Ceiling(distanceKm / speedKmh * 60));
    }
}
