using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class CourierWorkTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));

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

    private sealed class NoAssign : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    /// <summary>KO-1 → kurye 1 (u1, Emre), KO-2 → kurye 2 (u2, Seda); ikisi de "Kuryeye atandı".</summary>
    private static KuryeOpsDbContext Seeded(string status = "Assigned")
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, status);
        db.Couriers.Add(new Courier { CourierId = 1, UserId = "u1", FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Busy", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.Couriers.Add(new Courier { CourierId = 2, UserId = "u2", FullName = "Seda Tunç", Phone = "2", MaxActiveOrders = 4, Status = "Busy", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.Orders.Add(new Order
        {
            OrderId = 2, OrderNo = "KO-2", CustomerId = 1, MerchantId = 1, DeliveryAddressId = 1, PackageTypeId = 1, SlaPolicyId = 1,
            OrderStatusId = TestDb.StatusId(db, status), WeightKg = 1, CreatedAt = DateTime.Now, PromisedAt = DateTime.Now.AddMinutes(30),
            TrackingToken = new string('b', 64), RowVersion = new byte[8]
        });
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, CourierId = 1, Status = status });
        db.Deliveries.Add(new Delivery { DeliveryId = 2, OrderId = 2, CourierId = 2, Status = status });
        db.FailureReasons.Add(new FailureReason { FailureReasonId = 1, ReasonName = "Müşteri adreste yok" });
        db.CourierLocations.Add(new CourierLocation { CourierId = 1, Lat = 41.0000m, Lng = 29.0256m, RecordedAt = Clock.GetLocalNow().DateTime.AddMinutes(-1) });
        db.SaveChanges();
        return db;
    }

    private static (CourierWorkService Service, CourierPresence Presence) Service(KuryeOpsDbContext db)
    {
        var presence = new CourierPresence();
        var machine = new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(), Clock,
            NullLogger<OrderStateMachine>.Instance);
        return (new CourierWorkService(db, machine, presence, new FlatTraffic(), new StraightRoutes(), Clock, new CourierSimulationOptions()), presence);
    }

    [Fact]
    public async Task ListMine_Returns_Only_Own_Deliveries()
    {
        using var db = Seeded();

        var mine = await Service(db).Service.ListMineAsync("u1");

        var item = Assert.Single(mine);
        Assert.Equal("KO-1", item.OrderNo);
        Assert.Equal("Elif Y.", item.CustomerName);           // kısaltılmış ad
        Assert.Equal("Moda Cd. No: 24", item.AddressLine);
        Assert.NotNull(item.DistanceKm);                       // kuryenin konumu biliniyor
        Assert.Empty(await Service(db).Service.ListMineAsync("kurye-olmayan"));
    }

    [Fact]
    public async Task GetMine_Other_Couriers_Delivery_Returns_Null()
    {
        using var db = Seeded();
        var (service, _) = Service(db);

        Assert.Null(await service.GetMineAsync("u1", 2));
        Assert.Null(await service.GetMineAsync("u1", 999));
        var own = await service.GetMineAsync("u1", 1);
        Assert.NotNull(own);
        Assert.Equal(new CourierAction("PickedUp", "Teslim aldım"), own!.Next);
        Assert.NotEmpty(own.Route);
    }

    [Fact]
    public async Task Advance_Uses_StateMachine_With_Courier_Role()
    {
        using var db = Seeded();
        var (service, _) = Service(db);

        var foreign = await service.AdvanceAsync("u1", 2, "PickedUp", null, null);
        Assert.False(foreign.Ok);
        Assert.Equal("Teslimat bulunamadı.", foreign.Error);
        Assert.Equal("Assigned", db.Orders.Where(o => o.OrderId == 2).Select(o => o.OrderStatus.Code).Single());

        var ok = await service.AdvanceAsync("u1", 1, "PickedUp", null, null);
        Assert.True(ok.Ok);
        var ev = db.DeliveryEvents.Single(e => e.DeliveryId == 1);
        Assert.Equal("PickedUp", ev.NewStatus);
        Assert.Equal("Emre Kaya (kurye)", ev.CreatedBy);

        // Kurye rolünün yetkisi olmayan geçiş (iptal) durum makinesinden reddedilir.
        var cancel = await service.AdvanceAsync("u1", 1, "Cancelled", null, null);
        Assert.False(cancel.Ok);
        Assert.Equal("PickedUp", db.Orders.Where(o => o.OrderId == 1).Select(o => o.OrderStatus.Code).Single());
    }

    [Fact]
    public async Task Advance_Failed_Requires_FailureReason()
    {
        using var db = Seeded("OnTheWay");
        var (service, _) = Service(db);

        var missing = await service.AdvanceAsync("u1", 1, "Failed", null, "kapı kapalı");
        Assert.False(missing.Ok);
        Assert.Equal("Teslim edilemedi için bir neden seçin.", missing.Error);
        Assert.False((await service.AdvanceAsync("u1", 1, "Failed", "99", null)).Ok);   // olmayan neden
        Assert.Empty(db.DeliveryEvents);

        var ok = await service.AdvanceAsync("u1", 1, "Failed", "1", "kapı kapalı");
        Assert.True(ok.Ok);
        var delivery = db.Deliveries.Single(d => d.DeliveryId == 1);
        Assert.Equal(1, delivery.FailureReasonId);
        Assert.Contains("Müşteri adreste yok", db.DeliveryEvents.Single().Note);
        Assert.Equal("Available", db.Couriers.Single(c => c.CourierId == 1).Status);   // başka işi yok: boşa çıktı
    }

    [Theory]
    [InlineData(91, 29)]
    [InlineData(-91, 29)]
    [InlineData(41, 181)]
    [InlineData(41, -181)]
    [InlineData(double.NaN, 29)]
    public async Task ReportLocation_Rejects_Out_Of_Range(double lat, double lng)
    {
        using var db = Seeded();
        var (service, presence) = Service(db);
        var before = db.CourierLocations.Count();

        Assert.False(await service.ReportLocationAsync("u1", lat, lng));
        Assert.Equal(before, db.CourierLocations.Count());
        Assert.False(presence.HasRecentRealDevice(1, Clock.GetLocalNow().DateTime));
    }

    [Fact]
    public async Task ReportLocation_Marks_Courier_As_Real_Device()
    {
        using var db = Seeded();
        var (service, presence) = Service(db);
        var now = Clock.GetLocalNow().DateTime;

        Assert.True(await service.ReportLocationAsync("u1", 40.99, 29.03));

        var last = db.CourierLocations.Where(l => l.CourierId == 1).OrderByDescending(l => l.RecordedAt).First();
        Assert.Equal(40.99m, last.Lat);
        Assert.Equal(now, last.RecordedAt);
        Assert.True(presence.HasRecentRealDevice(1, now.AddSeconds(30)));
        Assert.False(presence.HasRecentRealDevice(1, now.AddSeconds(31)));
        Assert.False(presence.HasRecentRealDevice(2, now));
        Assert.False(await service.ReportLocationAsync("kurye-olmayan", 40.99, 29.03));
    }

    [Fact]
    public async Task Demo_Courier_User_Is_Linked_By_Name()
    {
        using var db = Seeded();
        db.Couriers.Single(c => c.CourierId == 2).UserId = null;
        db.SaveChanges();

        Assert.True(await IdentitySeeder.LinkCourierAsync(db, "kurye2-id", "Seda Tunç", NullLogger.Instance));
        Assert.True(await IdentitySeeder.LinkCourierAsync(db, "kurye2-id", "Seda Tunç", NullLogger.Instance));   // tekrar: değişiklik yok
        Assert.False(await IdentitySeeder.LinkCourierAsync(db, "x", "Olmayan Kurye", NullLogger.Instance));

        Assert.Equal("kurye2-id", db.Couriers.Single(c => c.CourierId == 2).UserId);
        Assert.Equal("u1", db.Couriers.Single(c => c.CourierId == 1).UserId);
        Assert.Single(await Service(db).Service.ListMineAsync("kurye2-id"));
    }

    [Theory]
    [InlineData("Assigned", true)]
    [InlineData("OnTheWay", false)]
    public async Task Pickup_Hub_Is_Shown_Only_Before_PickUp(string status, bool shown)
    {
        using var db = Seeded(status);
        db.Hubs.Add(new Hub { HubId = 1, HubName = "Kadıköy Dağıtım Merkezi", ZoneId = 1, Lat = 40.9920m, Lng = 29.0300m, IsActive = true });
        db.Orders.Single(o => o.OrderId == 1).HubId = 1;
        db.SaveChanges();

        var detail = await Service(db).Service.GetMineAsync("u1", 1);

        Assert.Equal(shown ? "Kadıköy Dağıtım Merkezi" : null, detail!.PickupName);
        Assert.Equal(shown, detail.Pickup is not null);
    }
}
