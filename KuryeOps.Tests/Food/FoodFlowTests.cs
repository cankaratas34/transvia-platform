using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Site;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Food;

/// <summary>YEMEK-KURYESI.md Faz 2: en yakın kurye, yaka, minimum sepet, sıralı geçişler (409), ret, kurye yoksa bekleme.</summary>
public class FoodFlowTests
{
    // ------------------------------------------------------------------ en yakın kurye (saf fonksiyon)

    private static readonly GeoPoint Kadikoy = new(40.990, 29.030);

    [Fact]
    public void Picker_Takes_Nearest_Idle_Courier_On_The_Same_Side()
    {
        var pick = FoodCourierPicker.Pick(
        [
            new(1, "YK-A01", "Anadolu", Busy: false, 41.050, 29.030),   // ~6,7 km
            new(2, "YK-A02", "Anadolu", Busy: false, 40.995, 29.030),   // ~0,6 km
            new(3, "YK-A03", "Anadolu", Busy: true, 40.990, 29.030),    // restoranda ama meşgul
            new(4, "YK-E01", "Avrupa", Busy: false, 40.991, 29.030)     // en yakın ama karşı yaka
        ], "Anadolu", Kadikoy);
        Assert.Equal("YK-A02", pick?.Code);
    }

    [Fact]
    public void Picker_Breaks_Ties_By_Smaller_Code_And_Returns_Null_Without_Candidates()
    {
        var tie = FoodCourierPicker.Pick(
        [
            new(5, "YK-A05", "Anadolu", false, 41.000, 29.030),
            new(2, "YK-A02", "Anadolu", false, 41.000, 29.030)
        ], "Anadolu", Kadikoy);
        Assert.Equal("YK-A02", tie?.Code);

        Assert.Null(FoodCourierPicker.Pick([], "Anadolu", Kadikoy));
        Assert.Null(FoodCourierPicker.Pick([new(1, "YK-E01", "Avrupa", false, 40.99, 29.03)], "Anadolu", Kadikoy));
        Assert.Null(FoodCourierPicker.Pick([new(1, "YK-A01", "Anadolu", true, 40.99, 29.03)], "Anadolu", Kadikoy));
    }

    // ------------------------------------------------------------------ akış

    private static async Task<FoodFixture> Ready(int couriersPerSide = 2)
    {
        var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide));
        return f;
    }

    private static int Customer(FoodFixture f, string email) => f.Db.FoodCustomers.Single(c => c.Email == email).FoodCustomerId;
    private static int Item(FoodFixture f, string name) => f.Db.MenuItems.Single(m => m.ItemName == name).MenuItemId;

    private static async Task<FoodOrder> Place(FoodFixture f, string restaurant = "YR-A01", string item = "Adana kebap", int qty = 1)
    {
        var r = await f.Food.PlaceAsync(new PlaceFoodOrder(Customer(f, "elif@sicak-sepet.example"), restaurant, [new FoodLine(Item(f, item), qty)]), "test");
        Assert.True(r.Ok, r.ErrorKey);
        return r.Order!;
    }

    private static Order Linked(FoodFixture f, FoodOrder o) =>
        f.Db.Orders.Include(x => x.OrderStatus).Include(x => x.Deliveries).AsNoTracking().Single(x => x.OrderId == o.OrderId);

    [Fact]
    public async Task Order_Creates_A_Linked_Courier_Order_Through_The_Existing_Intake()
    {
        using var f = await Ready();
        var o = await Place(f);

        Assert.Equal(FoodStatuses.Received, o.Status);
        Assert.StartsWith("YM-", o.TrackingNo);
        Assert.Equal(420m, o.TotalAmount);
        var linked = Linked(f, o);
        Assert.Equal("Created", linked.OrderStatus.Code);
        Assert.Equal(o.TrackingNo, linked.ExternalRef);
        Assert.Equal(f.Db.Restaurants.Single(r => r.Code == "YR-A01").MerchantId, linked.MerchantId);
        Assert.Single(linked.Deliveries);
        Assert.Contains(f.Db.AuditLogs, a => a.EntityName == "FoodOrder" && a.EntityId == o.TrackingNo);
    }

    [Fact]
    public async Task Order_From_The_Other_Side_Is_Rejected_On_The_Server()
    {
        using var f = await Ready();
        // Elif Anadolu'da (Moda); Ocakbaşı Avrupa'da.
        var r = await f.Food.PlaceAsync(new PlaceFoodOrder(Customer(f, "elif@sicak-sepet.example"), "YR-E01", [new FoodLine(Item(f, "Urfa kebap"), 1)]), "test");
        Assert.Equal(FoodError.WrongSide, r.Error);
        Assert.Equal("food.err.side", r.ErrorKey);

        // Adresi değiştirse bile karşı yakadaki mahalle reddedilir.
        var levent = f.Db.FoodNeighborhoods.Single(n => n.NeighborhoodName == "Levent").FoodNeighborhoodId;
        var r2 = await f.Food.PlaceAsync(new PlaceFoodOrder(Customer(f, "elif@sicak-sepet.example"), "YR-A01", [new FoodLine(Item(f, "Adana kebap"), 1)], levent, "Büyükdere Cd. 1"), "test");
        Assert.Equal(FoodError.WrongSide, r2.Error);
        Assert.Empty(f.Db.FoodOrders);
        Assert.Empty(f.Db.Orders.Where(o => o.ExternalRef != null && o.ExternalRef.StartsWith("YM-")));
    }

    [Fact]
    public async Task Basket_Below_Minimum_Is_Rejected_On_The_Server()
    {
        using var f = await Ready();
        // Közcü minimum 250; iki ayran 110.
        var r = await f.Food.PlaceAsync(new PlaceFoodOrder(Customer(f, "elif@sicak-sepet.example"), "YR-A01", [new FoodLine(Item(f, "Ayran"), 2)]), "test");
        Assert.Equal(FoodError.BelowMinimum, r.Error);
        // Başka restoranın menü kalemi de geçersiz.
        var r2 = await f.Food.PlaceAsync(new PlaceFoodOrder(Customer(f, "elif@sicak-sepet.example"), "YR-A01", [new FoodLine(Item(f, "Kıymalı pide"), 2)]), "test");
        Assert.Equal(FoodError.Invalid, r2.Error);
        Assert.Empty(f.Db.FoodOrders);
    }

    [Fact]
    public async Task Accept_Assigns_The_Nearest_Courier_On_The_Same_Side()
    {
        using var f = await Ready();
        var o = await Place(f);
        var r = await f.Food.AcceptAsync(o.TrackingNo, 30, f.RestaurantScope("YR-A01"), "a01");

        Assert.True(r.Ok);
        var row = f.Db.FoodOrders.Include(x => x.FoodCourier).AsNoTracking().Single();
        Assert.Equal(FoodStatuses.CourierAssigned, row.Status);
        Assert.Equal(30, row.PrepMinutes);
        Assert.Equal(FoodFixture.Now, row.AcceptedAt);
        // YK-A01 restorana 0,01° (~1,1 km), YK-A02 ~2,2 km uzakta başlar.
        Assert.Equal("YK-A01", row.FoodCourier!.Code);
        var linked = Linked(f, o);
        Assert.Equal("Assigned", linked.OrderStatus.Code);
        Assert.Equal(row.FoodCourier.CourierId, linked.Deliveries.Single().CourierId);
    }

    [Fact]
    public async Task Default_Prep_Is_The_Restaurants_And_Out_Of_Range_Prep_Is_Refused()
    {
        using var f = await Ready();
        var o = await Place(f);
        Assert.Equal(FoodError.Invalid, (await f.Food.AcceptAsync(o.TrackingNo, 500, f.Admin, "x")).Error);
        Assert.True((await f.Food.AcceptAsync(o.TrackingNo, null, f.Admin, "x")).Ok);
        Assert.Equal(20, f.Db.FoodOrders.AsNoTracking().Single().PrepMinutes);
    }

    [Fact]
    public async Task Out_Of_Order_Steps_Return_Conflict()
    {
        using var f = await Ready();
        var o = await Place(f);
        Assert.True((await f.Food.AcceptAsync(o.TrackingNo, null, f.Admin, "x")).Ok);
        Assert.Equal(FoodError.Conflict, (await f.Food.AcceptAsync(o.TrackingNo, null, f.Admin, "x")).Error);
        Assert.Equal(FoodError.Conflict, (await f.Food.RejectAsync(o.TrackingNo, f.Admin, "x")).Error);

        // Kurye "Teslim ettim"i "Siparişi aldım"dan önce basamaz: durum makinesi reddeder, yemek durumu değişmez.
        var skip = await f.Machine.TransitionAsync(o.OrderId!.Value, DeliveryStatuses.Delivered, Roles.Courier, "k", null);
        Assert.False(skip.Ok);
        Assert.Equal(FoodStatuses.CourierAssigned, f.Db.FoodOrders.AsNoTracking().Single().Status);
    }

    [Fact]
    public async Task Restaurant_User_Cannot_Act_On_Another_Restaurants_Order()
    {
        using var f = await Ready();
        var o = await Place(f);
        Assert.Equal(FoodError.NotFound, (await f.Food.AcceptAsync(o.TrackingNo, null, f.RestaurantScope("YR-A02"), "a02")).Error);
        Assert.Equal(FoodError.NotFound, (await f.Food.RejectAsync(o.TrackingNo, f.RestaurantScope("YR-E01"), "e01")).Error);
        Assert.Equal(FoodError.NotFound, (await f.Food.AcceptAsync(o.TrackingNo, null, FoodScope.None, "x")).Error);
        Assert.Equal(FoodStatuses.Received, f.Db.FoodOrders.AsNoTracking().Single().Status);
    }

    [Fact]
    public async Task Reject_Cancels_And_Notifies_The_Customer()
    {
        using var f = await Ready();
        var o = await Place(f);
        Assert.True((await f.Food.RejectAsync(o.TrackingNo, f.RestaurantScope("YR-A01"), "a01")).Ok);

        var row = f.Db.FoodOrders.AsNoTracking().Single();
        Assert.Equal(FoodStatuses.Cancelled, row.Status);
        Assert.Equal("Restoran reddetti", row.CancelReason);
        Assert.Equal("Cancelled", Linked(f, o).OrderStatus.Code);
        var notes = f.Db.Notifications.Where(n => n.Title == FoodOrderService.RejectedTitle).ToList();
        Assert.Equal(["Email", "Sms"], notes.Select(n => n.Channel).OrderBy(c => c));
        Assert.All(notes, n => Assert.Contains("Restoran reddetti", n.Body));
        Assert.Contains(f.Db.AuditLogs, a => a.ActionName == "Reddet" && a.EntityId == o.TrackingNo);
    }

    [Fact]
    public async Task Without_A_Free_Courier_The_Order_Waits_And_Is_Assigned_When_One_Finishes()
    {
        using var f = await Ready(couriersPerSide: 1);
        var first = await Place(f);
        await f.Food.AcceptAsync(first.TrackingNo, null, f.Admin, "x");
        var second = await Place(f, "YR-A02", "Kıymalı pide");
        await f.Food.AcceptAsync(second.TrackingNo, null, f.Admin, "x");

        var waiting = f.Db.FoodOrders.AsNoTracking().Single(x => x.TrackingNo == second.TrackingNo);
        Assert.Equal(FoodStatuses.Preparing, waiting.Status);
        Assert.Null(waiting.FoodCourierId);
        Assert.Equal(0, await f.Food.RetryPendingAsync());

        // Kurye ilk siparişi teslim edince ikinci sipariş hemen ona atanır.
        var id = first.OrderId!.Value;
        foreach (var step in new[] { DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay, DeliveryStatuses.Delivered })
            Assert.True((await f.Machine.TransitionAsync(id, step, Roles.Courier, "k", null)).Ok);

        var assigned = f.Db.FoodOrders.AsNoTracking().Single(x => x.TrackingNo == second.TrackingNo);
        Assert.Equal(FoodStatuses.CourierAssigned, assigned.Status);
        Assert.Equal("Assigned", Linked(f, second).OrderStatus.Code);
    }

    [Fact]
    public async Task Courier_Steps_Flow_Into_The_Food_Order_With_A_Tracking_Link()
    {
        using var f = await Ready();
        var o = await Place(f);
        await f.Food.AcceptAsync(o.TrackingNo, null, f.Admin, "x");
        var id = o.OrderId!.Value;

        Assert.True((await f.Machine.TransitionAsync(id, DeliveryStatuses.PickedUp, Roles.Courier, "k", null)).Ok);
        var picked = f.Db.FoodOrders.AsNoTracking().Single();
        Assert.Equal(FoodStatuses.PickedUp, picked.Status);
        Assert.Equal(FoodFixture.Now, picked.PickedUpAt);
        Assert.Contains(f.Db.Notifications, n => n.OrderId == id && n.Title == "Kurye siparişinizi teslim aldı" && n.Body!.Contains("http://test/t/"));

        await f.Machine.TransitionAsync(id, DeliveryStatuses.OnTheWay, Roles.Courier, "k", null);
        Assert.Equal(FoodStatuses.OnTheWay, f.Db.FoodOrders.AsNoTracking().Single().Status);
        f.Clock.Advance(TimeSpan.FromMinutes(12));
        await f.Machine.TransitionAsync(id, DeliveryStatuses.Delivered, Roles.Courier, "k", null);
        var done = f.Db.FoodOrders.AsNoTracking().Single();
        Assert.Equal(FoodStatuses.Delivered, done.Status);
        Assert.Equal(FoodFixture.Now.AddMinutes(12), done.DeliveredAt);
        Assert.Equal(6, FoodStatuses.StepOf(done.Status));
    }

    private sealed class StraightRoutes : KuryeOps.Web.Services.IRouteService
    {
        public Task<KuryeOps.Web.Services.RouteResult> GetRouteAsync(IReadOnlyList<KuryeOps.Web.Services.GeoPoint> w, CancellationToken ct = default) =>
            Task.FromResult(new KuryeOps.Web.Services.RouteResult(w, KuryeOps.Web.Services.GeoPoint.PathKm(w), "fallback"));
    }

    private sealed class NoTraffic : KuryeOps.Web.Services.ITrafficService
    {
        public Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default) => Task.FromResult(1m);
        public Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
        public KuryeOps.Web.Services.TrafficEstimate Estimate(double d, double s, decimal f) => new(d, s, f, 0, 0);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task Demo_Simulation_Drives_A_Food_Courier_From_The_Restaurant_Unless_It_Is_A_Showcase_Order(bool frozen)
    {
        using var f = await Ready();
        var o = await Place(f);
        await f.Food.AcceptAsync(o.TrackingNo, null, f.Admin, "x");
        Assert.True((await f.Machine.TransitionAsync(o.OrderId!.Value, DeliveryStatuses.PickedUp, Roles.Courier, "k", null)).Ok);
        // Elle "Siparişi aldı": kurye restorana oturur (yeni bacağın başı).
        var restaurant = f.Db.Restaurants.AsNoTracking().Single(r => r.Code == "YR-A01");
        var snapped = Assert.Single(f.Db.CourierLocations.AsNoTracking());
        Assert.Equal((restaurant.Lat, restaurant.Lng), (snapped.Lat, snapped.Lng));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(f.Db);
        services.AddSingleton<TimeProvider>(f.Clock);
        services.AddSingleton(f.Services.GetRequiredService<KuryeOps.Web.Services.ITrackingLinks>());
        FoodFixture.AddFood(services);
        services.AddScoped<KuryeOps.Web.Services.IRouteService, StraightRoutes>();
        services.AddScoped<KuryeOps.Web.Services.ITrafficService, NoTraffic>();
        services.AddSingleton<KuryeOps.Web.Services.Couriers.ICourierPresence, KuryeOps.Web.Services.Couriers.CourierPresence>();
        using var sp = services.BuildServiceProvider();
        var options = new KuryeOps.Web.Services.Demo.CourierSimulationOptions { SpeedFactor = 1 };
        // Vitrin dondurma YM numarasıyla yapılır (bağlı siparişin ExternalRef'i).
        if (frozen) options.FrozenOrderNos.Add(o.TrackingNo);
        var sim = new KuryeOps.Web.Services.Demo.CourierSimulationService(sp.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<KuryeOps.Web.Services.Demo.CourierSimulationService>.Instance, options);

        await sim.TickAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        if (frozen)
        {
            Assert.Equal(FoodStatuses.PickedUp, f.Db.FoodOrders.AsNoTracking().Single().Status);
            Assert.Single(f.Db.CourierLocations);
            return;
        }
        Assert.Equal(FoodStatuses.OnTheWay, f.Db.FoodOrders.AsNoTracking().Single().Status);
        var first = f.Db.CourierLocations.AsNoTracking().OrderBy(l => l.CourierLocationId).Skip(1).First();
        Assert.True(KuryeOps.Web.Services.GeoPoint.DistanceKm(new((double)restaurant.Lat, (double)restaurant.Lng), new((double)first.Lat, (double)first.Lng)) < 0.5,
            "kurye restorandan yola çıkmalı");
    }

    [Fact]
    public async Task Ym_Number_Opens_The_Public_Tracking_Page_Of_The_Linked_Order()
    {
        using var f = await Ready();
        var o = await Place(f);
        var lookup = new TrackingLookup(f.Db);
        Assert.Equal(Linked(f, o).TrackingToken, await lookup.FindTokenAsync(o.TrackingNo.ToLowerInvariant()));
        Assert.Null(await lookup.FindTokenAsync("YM-99999"));
    }

    [Fact]
    public async Task Customer_Sees_Only_Own_Orders_And_Only_The_Courier_First_Name()
    {
        using var f = await Ready();
        var o = await Place(f);
        await f.Food.AcceptAsync(o.TrackingNo, null, f.Admin, "x");
        var q = new FoodQueries(f.Db);
        var merchant = f.Db.Merchants.Single(m => m.Slug == "sicak-sepet").MerchantId;

        var mine = await q.OrderAsync(merchant, o.TrackingNo, "ELIF@sicak-sepet.example", default);
        Assert.NotNull(mine);
        Assert.Equal("Anadolu", mine!.CourierFirstName);
        Assert.Equal("+905320000101", mine.Phone);
        Assert.Equal(3, mine.Step);
        Assert.Null(await q.OrderAsync(merchant, o.TrackingNo, "mert@sicak-sepet.example", default));
        Assert.Null(await q.OrderAsync(merchant + 99, o.TrackingNo, "elif@sicak-sepet.example", default));
        Assert.Equal(["YR-A01", "YR-A02"], (await q.RestaurantsAsync(merchant, "Anadolu", default)).Select(r => r.Code));
    }
}
