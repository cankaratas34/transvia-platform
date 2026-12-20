using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Reschedule;
using KuryeOps.Web.Services.Site;
using KuryeOps.Web.Services.Tracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Food;

/// <summary>
/// Elle test düzeltmeleri, Faz 1 (madde 7, 8, 9, 12, 17, 22): yemek siparişinde YM- numarası, yemek dilinde adım ve hareket
/// metinleri, yemekte yeniden planlama yok, takip sayfasında puan bölümü yok.
/// </summary>
public class FoodDisplayTests
{
    internal sealed class StraightRoutes : IRouteService
    {
        public Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default) =>
            Task.FromResult(new RouteResult(waypoints, GeoPoint.PathKm(waypoints), "fallback"));
    }

    internal sealed class FlatTraffic : ITrafficService
    {
        public Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default) => Task.FromResult(1m);
        public Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) =>
            new(distanceKm, speedKmh, factor, (int)Math.Ceiling(distanceKm / speedKmh * 60), (int)Math.Ceiling(distanceKm / speedKmh * 60));
    }

    /// <summary>Yemek siparişinde ekranda geçmemesi gereken kargo kelimeleri (madde 8).</summary>
    private static readonly string[] CargoWords = ["Depoda", "Paketlendi", "Mağaza", "Kargo", "Warehouse", "Packed", "Store API"];

    [Theory]
    [InlineData("KO-37295", "YM-80406", "YM-80406")]
    [InlineData("KO-37295", null, "KO-37295")]
    [InlineData("KO-37295", " ", "KO-37295")]
    public void Display_Number_Is_YM_For_Food_And_KO_Otherwise(string orderNo, string? foodNo, string expected) =>
        Assert.Equal(expected, OrderNumbers.DisplayOrderNumber(orderNo, foodNo));

    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    public void Food_Steps_And_Event_Texts_Have_No_Cargo_Words(string lang)
    {
        var tx = new PanelText().For(lang);
        var facts = new FoodEventFacts(20, "Mehmet A.", 2.44);
        var texts = FoodDisplay.StepLabels(tx).ToList();
        foreach (var status in new[] { DeliveryStatuses.Created, DeliveryStatuses.Preparing, DeliveryStatuses.Packed, DeliveryStatuses.Assigned,
                     DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay, DeliveryStatuses.Delivered, DeliveryStatuses.Cancelled, DeliveryStatuses.Failed })
        {
            texts.Add(FoodDisplay.StatusLabel(tx, status));
            if (FoodDisplay.EventLabel(tx, DeliveryStatuses.Created, status, facts) is { } e) texts.Add(e);
        }
        Assert.Equal(6, FoodDisplay.StepLabels(tx).Count);
        foreach (var t in texts)
        {
            Assert.DoesNotContain(CargoWords, w => t.Contains(w, StringComparison.OrdinalIgnoreCase));
            Assert.NotEqual("Alındı", t);
            Assert.DoesNotContain("{", t);
        }
        // "Paketlendi" ara adımı yemek akışında satır olarak gösterilmez.
        Assert.Null(FoodDisplay.EventLabel(tx, DeliveryStatuses.Preparing, DeliveryStatuses.Packed, facts));
    }

    [Fact]
    public void Turkish_Event_Texts_Match_The_Requested_Wording()
    {
        var tx = new PanelText().For("tr");
        var facts = new FoodEventFacts(20, "Mehmet Aydoğan", 2.44);
        Assert.Equal("Sıcak Sepet'ten sipariş verildi", FoodDisplay.EventLabel(tx, null, DeliveryStatuses.Created, facts));
        Assert.Equal("Restoran siparişi kabul etti, hazırlık 20 dk", FoodDisplay.EventLabel(tx, DeliveryStatuses.Created, DeliveryStatuses.Preparing, facts));
        Assert.Equal("Kurye atandı: Mehmet Aydoğan, restorana 2,4 km", FoodDisplay.EventLabel(tx, DeliveryStatuses.Packed, DeliveryStatuses.Assigned, facts));
        Assert.Equal("Kurye siparişi aldı", FoodDisplay.EventLabel(tx, DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp, facts));
        Assert.Equal("Kurye yola çıktı", FoodDisplay.EventLabel(tx, DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay, facts));
        Assert.Equal("Teslim edildi", FoodDisplay.EventLabel(tx, DeliveryStatuses.OnTheWay, DeliveryStatuses.Delivered, facts));
        Assert.Equal(["Sipariş alındı", "Restoran hazırlıyor", "Kurye atandı", "Siparişi aldı", "Yolda", "Teslim edildi"], FoodDisplay.StepLabels(tx));
    }

    [Fact]
    public async Task New_Food_Events_And_Notifications_Use_Food_Wording_And_The_YM_Number()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create());
        var placed = await Place(f);
        await f.Food.AcceptAsync(placed.TrackingNo, 20, f.Admin, "t");
        var orderId = placed.OrderId!.Value;

        var notes = f.Db.DeliveryEvents.AsNoTracking().Where(e => e.Delivery.OrderId == orderId).OrderBy(e => e.DeliveryEventId)
            .Select(e => new { e.NewStatus, e.Note }).ToList();
        Assert.Equal("Sıcak Sepet'ten sipariş verildi", notes.Single(e => e.NewStatus == DeliveryStatuses.Created).Note);
        Assert.Equal("Restoran siparişi kabul etti, hazırlık 20 dk", notes.Single(e => e.NewStatus == DeliveryStatuses.Preparing).Note);
        Assert.StartsWith("Kurye atandı: Anadolu Kurye 1, restorana ", notes.Single(e => e.NewStatus == DeliveryStatuses.Assigned).Note);
        Assert.DoesNotContain(notes, e => e.Note != null && CargoWords.Any(w => e.Note.Contains(w)));

        var courier = f.Db.FoodOrders.AsNoTracking().Include(o => o.FoodCourier!).ThenInclude(c => c.Courier).Single().FoodCourier!.Courier;
        var work = new CourierWorkService(f.Db, f.Machine, new CourierPresence(), new FlatTraffic(), new StraightRoutes(), f.Clock, new CourierSimulationOptions());
        var card = Assert.Single(await work.ListMineAsync(courier.UserId!));
        Assert.Equal(placed.TrackingNo, card.DisplayNo);
        Assert.True((await work.AdvanceAsync(courier.UserId!, card.DeliveryId, DeliveryStatuses.PickedUp, null, null)).Ok);

        var bodies = f.Db.Notifications.AsNoTracking().Where(n => n.OrderId == orderId).Select(n => n.Body).ToList();
        Assert.NotEmpty(bodies);
        Assert.All(bodies, b => Assert.DoesNotContain("KO-", b));
        Assert.Contains(bodies, b => b!.Contains(placed.TrackingNo + " numaralı siparişiniz: Siparişi aldı."));
    }

    [Fact]
    public async Task Food_Order_Cannot_Be_Rescheduled()
    {
        var c = await StartAsync();
        var placed = await Place(c.Host);
        var koNo = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId).OrderNo;
        var service = c.Host.Services<IRescheduleService>();

        Assert.Equal(RescheduleLookup.NotEligible, await service.FindAsync(koNo));
        var today = RescheduleRules.TodayIstanbul(c.Host.Clock);
        Assert.Equal(RescheduleCreateResult.NotEligible, await service.CreateAsync(placed.OrderId!.Value, today.AddDays(1), "09:00-12:00", "not_home", null));
        Assert.Empty(c.Host.Db.DeliveryRescheduleRequests);
    }

    [Fact]
    public async Task Tracking_Page_Of_A_Food_Order_Shows_YM_Six_Food_Steps_And_No_Cargo_Words()
    {
        var c = await StartAsync();
        var placed = await Place(c.Host);
        await c.Host.Services<FoodOrderService>().AcceptAsync(placed.TrackingNo, 20, new FoodScope(true, null, null, Roles.Admin), "t");
        var order = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId);

        var (status, html, _) = await c.Host.GetAsync("/t/" + order.TrackingToken, "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains($"<title>{placed.TrackingNo} takibi", html);
        Assert.Contains(placed.TrackingNo, html);
        Assert.DoesNotContain(order.OrderNo, html);
        Assert.DoesNotContain("KO-", html);
        foreach (var w in CargoWords) Assert.DoesNotContain(w, html);
        Assert.DoesNotContain("yeniden-planla", html);
        Assert.DoesNotContain("puan", html, StringComparison.OrdinalIgnoreCase);
        foreach (var step in new[] { "Sipariş alındı", "Restoran hazırlıyor", "Kurye atandı", "Siparişi aldı", "Yolda", "Teslim edildi" })
            Assert.Contains(step, html);
        Assert.Contains("Sıcak Sepet'ten sipariş verildi", html);
        Assert.Contains("Restoran siparişi kabul etti, hazırlık 20 dk", html);

        // Müşterinin bildiği numarayla da açılır.
        var (redirect, _, res) = await c.Host.GetAsync("/t/" + placed.TrackingNo, "");
        Assert.Equal(HttpStatusCode.Redirect, redirect);
        Assert.Equal("/t/" + order.TrackingToken, res.Headers.Location!.OriginalString);
        var (missing, _, _) = await c.Host.GetAsync("/t/YM-99999", "");
        Assert.Equal(HttpStatusCode.NotFound, missing);
    }

    [Fact]
    public async Task Tracking_Data_Has_Restaurant_And_Address_Markers_And_Only_The_Current_Leg()
    {
        var c = await StartAsync();
        var placed = await Place(c.Host);
        var order = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId);

        // Sipariş alındı: restoran ve teslimat adresi var, kurye ve çizgi yok.
        var (_, json, _) = await c.Host.GetAsync($"/t/{order.TrackingToken}/data", "");
        using (var doc = System.Text.Json.JsonDocument.Parse(json))
        {
            var m = doc.RootElement;
            Assert.True(m.GetProperty("isFood").GetBoolean());
            Assert.Equal(40.985, m.GetProperty("restaurant")[0].GetDouble());
            Assert.Equal("Közcü", m.GetProperty("restaurantName").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, m.GetProperty("courier").ValueKind);
            Assert.Equal(System.Text.Json.JsonValueKind.Null, m.GetProperty("leg").ValueKind);
            Assert.Equal(System.Text.Json.JsonValueKind.Null, m.GetProperty("route").ValueKind);
            Assert.Equal("Restoran", m.GetProperty("texts").GetProperty("map.restaurant").GetString());
            Assert.Equal("Teslimat adresi", m.GetProperty("texts").GetProperty("map.address").GetString());
        }

        // Kurye atandı: kurye işareti ve kurye → restoran çizgisi.
        await c.Host.Services<FoodOrderService>().AcceptAsync(placed.TrackingNo, 20, new FoodScope(true, null, null, Roles.Admin), "t");
        (_, json, _) = await c.Host.GetAsync($"/t/{order.TrackingToken}/data", "");
        using (var doc = System.Text.Json.JsonDocument.Parse(json))
        {
            var m = doc.RootElement;
            Assert.Equal(System.Text.Json.JsonValueKind.Array, m.GetProperty("courier").GetProperty("position").ValueKind);
            var leg = m.GetProperty("leg");
            Assert.Equal(2, leg.GetArrayLength());
            Assert.Equal(40.985, leg[1][0].GetDouble());
            Assert.DoesNotContain("KO-", json);
        }
    }

    [Fact]
    public async Task Tracking_Page_Ignores_English_Cookie_And_Stays_Turkish()
    {
        var c = await StartAsync();
        var placed = await Place(c.Host);
        var token = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId).TrackingToken;
        c.Host.ExtraHeaders["Cookie"] = SiteLanguage.CookieName + "=en";

        var (_, html, _) = await c.Host.GetAsync("/t/" + token, "");
        Assert.Contains("<html lang=\"tr\"", html);
        Assert.DoesNotContain($"<title>Tracking {placed.TrackingNo}", html);
        Assert.DoesNotContain("Restaurant is preparing", html);
    }

    [Fact]
    public async Task Rating_Section_And_Endpoint_Are_Gone_For_Every_Order()
    {
        var c = await StartAsync();
        var placed = await Place(c.Host);
        var token = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId).TrackingToken;

        var (post, _, _) = await c.Host.SendAsync(HttpMethod.Post, $"/t/{token}/puan", "", null, new Dictionary<string, string> { ["score"] = "5" });
        Assert.True(post is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, post.ToString());
        Assert.Empty(c.Host.Db.Ratings);
        Assert.DoesNotContain(typeof(TrackingService).Assembly.GetTypes(), t => t.Name is "RatingService" or "IRatingService" or "RatingAdmin");
    }

    [Fact]
    public async Task Panel_Order_List_And_Detail_Show_The_YM_Number_For_A_Food_Order()
    {
        var c = await StartAsync();
        var placed = await Place(c.Host);
        var koNo = c.Host.Db.Orders.AsNoTracking().Single(o => o.OrderId == placed.OrderId).OrderNo;
        var panel = c.Host.Services<OrderPanelService>();

        var item = (await panel.ListAsync(new PanelScope(Roles.Admin, null), null, default)).Single(o => o.OrderId == placed.OrderId);
        Assert.Equal(placed.TrackingNo, item.DisplayNo);
        Assert.True(item.IsFood);

        var detail = await panel.DetailAsync(new PanelScope(Roles.Admin, null), placed.OrderId!.Value, default);
        Assert.Equal(placed.TrackingNo, detail!.Order.DisplayNo);
        Assert.NotEqual(koNo, detail.Order.DisplayNo);
        // Görünüm yemek siparişinde kargo aşama düğmelerini ve iç notları çizmez, numarayı DisplayNo'dan alır.
        var view = KuryeOps.Tests.Site.SiteFiles.Read("Views/Orders/Details.cshtml");
        Assert.Contains("<h1>@o.DisplayNo</h1>", view);
        Assert.Contains("o.IsFood ? Enumerable.Empty", view);
    }

    // ---------------------------------------------------------------- yardımcılar

    internal sealed record Ctx(FreightWebHost Host);

    internal static async Task<Ctx> StartAsync(Action<IServiceCollection>? extra = null)
    {
        var h = await FreightWebHost.StartAsync("scale", s =>
        {
            s.AddScoped<FoodOrderService>();
            s.AddScoped<FoodQueries>();
            s.AddScoped<FoodBoardService>();
            s.AddScoped<IOrderTransitionObserver, FoodOrderSync>();
            s.AddScoped<FoodSeedLoader>();
            s.AddScoped<ITrackingService>(sp => new TrackingService(sp.GetRequiredService<KuryeOpsDbContext>(), new FlatTraffic(), new StraightRoutes(),
                sp.GetRequiredService<TimeProvider>(), new CourierSimulationOptions(), sp.GetRequiredService<IPanelText>()));
            extra?.Invoke(s);
        });
        FoodScreenTests.CourierBasics(h.Db);
        await h.Services<FoodSeedLoader>().LoadAsync(MiniFoodSeed.Create(), "Test-Yemek-Parola-9!");
        return new Ctx(h);
    }

    internal static async Task<Web.Models.Entities.FoodOrder> Place(FreightWebHost h)
    {
        var customer = h.Db.FoodCustomers.Single(x => x.Email == "elif@sicak-sepet.example").FoodCustomerId;
        var r = await h.Services<FoodOrderService>().PlaceAsync(
            new PlaceFoodOrder(customer, "YR-A01", [new FoodLine(h.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId, 1)]), "test");
        Assert.True(r.Ok, r.ErrorKey);
        return r.Order!;
    }

    internal static async Task<Web.Models.Entities.FoodOrder> Place(FoodFixture f)
    {
        var customer = f.Db.FoodCustomers.Single(c => c.Email == "elif@sicak-sepet.example").FoodCustomerId;
        var r = await f.Food.PlaceAsync(new PlaceFoodOrder(customer, "YR-A01", [new FoodLine(f.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId, 1)]), "t");
        Assert.True(r.Ok, r.ErrorKey);
        return r.Order!;
    }
}
