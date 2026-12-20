using KuryeOps.Web.Constants;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Site;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Food;

/// <summary>Madde 10, 13, 15, 16: yemek kuryesinin konumu ve kalan süre tek yerden (FoodMotion + FoodLiveService).</summary>
public class FoodLiveTests
{
    private const double Speed = FoodOptions.DefaultSpeedKmh;   // 25 km/sa

    // ------------------------------------------------------------------ kalan süre (birim)

    [Fact]
    public void Sixteen_Km_Before_Pickup_Is_Travel_Time_Not_Five_Minutes()
    {
        // Kurye restoranda, yemek hazır: 16 km / 25 km/sa = 38,4 dk.
        Assert.Equal(38, FoodMotion.EtaMinutes(FoodStatuses.CourierAssigned, 0, 0, 16, 16, Speed));
    }

    [Fact]
    public void Three_Km_Before_Pickup()
    {
        // Kurye restorana 1 km (2,4 dk), hazırlık bitti: 2,4 + 7,2 = 9,6 → 10.
        Assert.Equal(10, FoodMotion.EtaMinutes(FoodStatuses.CourierAssigned, 0, 1, 3, 4, Speed));
    }

    [Fact]
    public void After_Pickup_Is_Remaining_Distance_Over_Speed()
    {
        Assert.Equal(5, FoodMotion.EtaMinutes(FoodStatuses.OnTheWay, 30, 9, 16, 2, Speed));   // 4,8 → 5; hazırlık ve ilk bacak sayılmaz
        Assert.Equal(7, FoodMotion.EtaMinutes(FoodStatuses.PickedUp, 0, 0, 3, 3, Speed));
        Assert.Equal(1, FoodMotion.EtaMinutes(FoodStatuses.OnTheWay, 0, 0, 3, 0, Speed));    // en az 1 dk
    }

    [Fact]
    public void Preparation_Longer_Than_The_Way_To_The_Restaurant_Wins()
    {
        // Kalan hazırlık 20 dk, kurye restorana 2 km (4,8 dk): max(20; 4,8) + 3 km (7,2) = 27,2 → 27.
        Assert.Equal(27, FoodMotion.EtaMinutes(FoodStatuses.CourierAssigned, 20, 2, 3, 5, Speed));
        // Tersi: hazırlık 2 dk, kurye 4 km uzakta (9,6 dk): 9,6 + 7,2 = 16,8 → 17.
        Assert.Equal(17, FoodMotion.EtaMinutes(FoodStatuses.CourierAssigned, 2, 4, 3, 7, Speed));
    }

    [Fact]
    public void Promise_Is_Prep_Plus_Travel_Plus_Ten_Minutes()
    {
        var start = new DateTime(2026, 12, 19, 13, 0, 0);
        Assert.Equal(start.AddMinutes(20 + 8 + 10), FoodMotion.PromisedAt(start, 20, 3, Speed));      // 7,2 → 8 dk
        Assert.Equal(start.AddMinutes(15 + 39 + 10), FoodMotion.PromisedAt(start, 15, 16, Speed));    // 38,4 → 39 dk
    }

    [Fact]
    public void Courier_Moves_On_A_Straight_Line_And_Stops_On_Arrival()
    {
        var a = new GeoPoint(41.0, 29.0);
        var b = new GeoPoint(41.0 + 3 / 111.2, 29.0);   // ~3 km kuzey
        var t0 = new DateTime(2026, 12, 19, 13, 0, 0);
        Assert.Equal(a, FoodMotion.OnLeg(a, b, t0, t0, Speed));
        var mid = FoodMotion.OnLeg(a, b, t0, t0.AddMinutes(3.6), Speed);   // 1,5 km
        Assert.InRange(GeoPoint.DistanceKm(a, mid), 1.45, 1.55);
        Assert.Equal(b, FoodMotion.OnLeg(a, b, t0, t0.AddMinutes(60), Speed));
    }

    // ------------------------------------------------------------------ servis düzeyi: sipariş → kabul → atama → adımlar

    [Fact]
    public async Task Each_Step_Has_Food_Text_A_Status_Based_Position_And_A_Consistent_Eta()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide: 1));
        var customer = f.Db.FoodCustomers.Single(c => c.Email == "elif@sicak-sepet.example").FoodCustomerId;
        var item = f.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId;
        var placed = (await f.Food.PlaceAsync(new PlaceFoodOrder(customer, "YR-A01", [new FoodLine(item, 1)]), "t")).Order!;
        // Teslimat adresi restorandan ~3 km kuzeye taşınır (mini seed'de adres çok yakın).
        var row = f.Db.FoodOrders.Single();
        row.Lat = 40.985m + 0.027m;
        row.Lng = 29.024m;
        f.Db.SaveChanges();

        var live = new FoodLiveService(f.Db, f.Clock);
        var tx = new PanelText().For("tr");
        var restaurant = new GeoPoint(40.985, 29.024);
        var home = new GeoPoint(41.012, 29.024);
        var orderId = placed.OrderId!.Value;
        string[] Notes() => f.Db.DeliveryEvents.AsNoTracking().Where(e => e.Delivery.OrderId == orderId)
            .OrderBy(e => e.DeliveryEventId).Select(e => e.Note ?? "").ToArray();

        // 1. Sipariş alındı: kurye yok, süre = restoran hazırlığı (20) + yol (~7,2).
        var s = (await live.ForOrderAsync(orderId))!;
        Assert.Equal("Sıcak Sepet'ten sipariş verildi", Notes()[0]);
        Assert.Null(s.Courier);
        Assert.Equal(27, s.EtaMinutes);

        // 2. Kabul (hazırlık 20) ve otomatik atama: kurye başlangıç noktasında, çizgi kurye → restoran.
        Assert.True((await f.Food.AcceptAsync(placed.TrackingNo, 20, f.Admin, "t")).Ok);
        Assert.Contains("Restoran siparişi kabul etti, hazırlık 20 dk", Notes());
        Assert.Contains(Notes(), n => n.StartsWith("Kurye atandı: Anadolu Kurye 1, restorana 1,1 km"));
        s = (await live.ForOrderAsync(orderId))!;
        Assert.Equal(FoodStatuses.CourierAssigned, s.Status);
        Assert.Equal(new GeoPoint(40.995, 29.024), s.Courier);
        Assert.Equal(restaurant, s.Leg![1]);
        Assert.Equal(1.1, s.CourierStartKm);
        Assert.Equal(27, s.EtaMinutes);                  // max(20; 2,7) + 7,2
        Assert.Equal(f.Db.FoodOrders.AsNoTracking().Single().PromisedAt, FoodFixture.Now.AddMinutes(20 + 8 + 10));

        // 3. İki dakika sonra kurye restorana 0,83 km yaklaşmıştır; dört dakika sonra restoranda bekler (varışta durur).
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        s = (await live.ForOrderAsync(orderId))!;
        Assert.InRange(GeoPoint.DistanceKm(s.Courier!.Value, restaurant), 0.25, 0.32);
        Assert.Equal(25, s.EtaMinutes);                  // kalan hazırlık 18 + 7,2
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        s = (await live.ForOrderAsync(orderId))!;
        Assert.Equal(restaurant, s.Courier);

        // 4. Siparişi aldı: kurye restoranda, çizgi restoran → müşteri, süre yalnızca yol.
        Assert.True((await f.Machine.TransitionAsync(orderId, DeliveryStatuses.PickedUp, Roles.Courier, "k", null)).Ok);
        s = (await live.ForOrderAsync(orderId))!;
        Assert.Equal(restaurant, s.Courier);
        Assert.Equal([restaurant, home], s.Leg!);
        Assert.Equal(7, s.EtaMinutes);
        Assert.Equal("Kurye siparişi aldı", FoodDisplay.EventLabel(tx, DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp, new(20, null, null)));

        // 5. Yolda: geçen süre × hız kadar ilerler; 2 dk sonra kalan ~2,2 km → "5 dk içinde kapıda".
        Assert.True((await f.Machine.TransitionAsync(orderId, DeliveryStatuses.OnTheWay, Roles.Courier, "k", null)).Ok);
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        s = (await live.ForOrderAsync(orderId))!;
        Assert.InRange(GeoPoint.DistanceKm(restaurant, s.Courier!.Value), 0.8, 0.87);
        Assert.Equal(5, s.EtaMinutes);
        Assert.Equal("Kurye yola çıktı", FoodDisplay.EventLabel(tx, DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay, new(20, null, null)));
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        s = (await live.ForOrderAsync(orderId))!;
        Assert.Equal(home, s.Courier);                   // varışta durur
        Assert.Equal(1, s.EtaMinutes);

        // 6. Teslim edildi: kurye müşteri adresinde, süre yok.
        Assert.True((await f.Machine.TransitionAsync(orderId, DeliveryStatuses.Delivered, Roles.Courier, "k", null)).Ok);
        s = (await live.ForOrderAsync(orderId))!;
        Assert.Equal(home, s.Courier);
        Assert.Null(s.EtaMinutes);
        Assert.Null(s.Leg);
        Assert.Equal("Teslim edildi", FoodDisplay.EventLabel(tx, DeliveryStatuses.OnTheWay, DeliveryStatuses.Delivered, new(20, null, null)));
    }

    [Fact]
    public async Task Manual_Pickup_Snaps_The_Courier_To_The_Restaurant_And_Delivery_To_The_Customer()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide: 1));
        var o = await PlaceAndAccept(f);
        var courierId = f.Db.FoodOrders.Include(x => x.FoodCourier).AsNoTracking().Single().FoodCourier!.CourierId;
        Assert.True((await f.Machine.TransitionAsync(o.OrderId!.Value, DeliveryStatuses.PickedUp, Roles.Courier, "k", null)).Ok);
        var last = f.Db.CourierLocations.AsNoTracking().Where(l => l.CourierId == courierId).OrderByDescending(l => l.CourierLocationId).First();
        Assert.Equal((40.985m, 29.024m), (last.Lat, last.Lng));
        Assert.True((await f.Machine.TransitionAsync(o.OrderId!.Value, DeliveryStatuses.OnTheWay, Roles.Courier, "k", null)).Ok);
        Assert.True((await f.Machine.TransitionAsync(o.OrderId!.Value, DeliveryStatuses.Delivered, Roles.Courier, "k", null)).Ok);
        var home = f.Db.FoodOrders.AsNoTracking().Single();
        last = f.Db.CourierLocations.AsNoTracking().Where(l => l.CourierId == courierId).OrderByDescending(l => l.CourierLocationId).First();
        Assert.Equal((home.Lat, home.Lng), (last.Lat, last.Lng));
    }

    [Fact]
    public async Task Showcase_Order_Keeps_Its_Courier_Mid_Leg_During_The_Presentation()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide: 1));
        var o = await PlaceAndAccept(f);
        var demo = new CourierSimulationOptions();
        demo.FrozenOrderNos.Add(o.TrackingNo);
        var live = new FoodLiveService(f.Db, f.Clock, null, demo);
        f.Clock.Advance(TimeSpan.FromMinutes(90));
        var s = (await live.ForOrderAsync(o.OrderId!.Value))!;
        var start = new GeoPoint(40.995, 29.024);
        var restaurant = new GeoPoint(40.985, 29.024);
        Assert.InRange(GeoPoint.DistanceKm(start, s.Courier!.Value), 0.5, 0.62);   // 1,1 km'lik bacağın yarısı
        Assert.InRange(GeoPoint.DistanceKm(restaurant, s.Courier!.Value), 0.5, 0.62);
    }

    // ------------------------------------------------------------------ kurye ekranı

    [Fact]
    public async Task Food_Courier_Device_Location_Is_Ignored_And_The_Screen_Uses_The_Same_Eta()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide: 1));
        var o = await PlaceAndAccept(f);
        var courier = f.Db.FoodOrders.Include(x => x.FoodCourier!).ThenInclude(c => c.Courier).AsNoTracking().Single().FoodCourier!.Courier;
        var work = new CourierWorkService(f.Db, f.Machine, new CourierPresence(), new FlatTraffic(), new StraightRoutes(), f.Clock,
            new CourierSimulationOptions { LiveSimulation = true, SpeedFactor = 8 });

        var before = f.Db.CourierLocations.Count();
        Assert.True(await work.ReportLocationAsync(courier.UserId!, 41.2, 28.9));
        Assert.Equal(before, f.Db.CourierLocations.Count());
        Assert.True(await work.IsFoodCourierAsync(courier.UserId!));

        var card = Assert.Single(await work.ListMineAsync(courier.UserId!));
        var expected = (await new FoodLiveService(f.Db, f.Clock).ForOrderAsync(o.OrderId!.Value))!;
        Assert.Equal(expected.EtaMinutes, card.EtaMinutes);   // demo hız çarpanı (8) yemek süresine uygulanmaz

        var detail = (await work.GetMineAsync(courier.UserId!, card.DeliveryId))!;
        Assert.True(detail.IsFood);
        Assert.Equal([40.985, 29.024], detail.Pickup!);
        Assert.Equal([40.995, 29.024], detail.Position!);
        Assert.Equal(2, detail.Route.Count);                  // yalnızca geçerli bacak: kurye → restoran
        Assert.Equal([40.985, 29.024], detail.Route[1]);
    }

    [Fact]
    public async Task Sicak_Sepet_Order_Data_Carries_The_Same_Eta_And_The_Tracking_Token()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create(couriersPerSide: 1));
        var o = await PlaceAndAccept(f);
        var live = new FoodLiveService(f.Db, f.Clock);
        var merchantId = f.Db.Restaurants.Single(r => r.Code == "YR-A01").MerchantId;
        var dto = (await new FoodQueries(f.Db, live).OrderAsync(merchantId, o.TrackingNo, "elif@sicak-sepet.example", default))!;
        Assert.Equal((await live.ForOrderAsync(o.OrderId!.Value))!.EtaMinutes, dto.EtaMinutes);
        Assert.Equal(f.Db.Orders.Single(x => x.OrderId == o.OrderId).TrackingToken, dto.TrackingToken);
    }

    [Fact]
    public void Courier_Views_Label_Both_Addresses_And_Hide_Location_Sharing_For_Food()
    {
        var list = Site.SiteFiles.Read("Views/Courier/Index.cshtml");
        var detail = Site.SiteFiles.Read("Views/Courier/Delivery.cshtml");
        var layout = Site.SiteFiles.Read("Views/Shared/_CourierLayout.cshtml");
        foreach (var view in new[] { list, detail })
        {
            Assert.Contains("ctx[\"food.map.restaurant\"]", view);
            Assert.Contains("ctx[\"food.map.address\"]", view);
        }
        Assert.Contains("HideShareLocation", layout);
        var tr = new PanelText().For("tr");
        var en = new PanelStrings("en", PanelText.Load("en"));   // dil seçimi kapalı; EN kaynak dosyası korunuyor
        Assert.Equal("Restoran", tr["food.map.restaurant"]);
        Assert.Equal("Teslimat adresi", tr["food.map.address"]);
        Assert.Equal("Delivery address", en["food.map.address"]);
    }

    private static async Task<KuryeOps.Web.Models.Entities.FoodOrder> PlaceAndAccept(FoodFixture f)
    {
        var customer = f.Db.FoodCustomers.Single(c => c.Email == "elif@sicak-sepet.example").FoodCustomerId;
        var item = f.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId;
        var placed = (await f.Food.PlaceAsync(new PlaceFoodOrder(customer, "YR-A01", [new FoodLine(item, 1)]), "t")).Order!;
        Assert.True((await f.Food.AcceptAsync(placed.TrackingNo, 20, f.Admin, "t")).Ok);
        return placed;
    }

    private sealed class StraightRoutes : IRouteService
    {
        public Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default) =>
            Task.FromResult(new RouteResult(waypoints, GeoPoint.PathKm(waypoints), "fallback"));
    }

    private sealed class FlatTraffic : ITrafficService
    {
        public Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default) => Task.FromResult(1m);
        public Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) =>
            new(distanceKm, speedKmh, factor, (int)Math.Ceiling(distanceKm / speedKmh * 60), (int)Math.Ceiling(distanceKm / speedKmh * 60));
    }
}
