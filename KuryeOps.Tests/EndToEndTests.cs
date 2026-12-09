using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Tracking;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

/// <summary>Demo akışının otomatik hâli: API → depo → otomatik atama → teslim; takip ve bildirimler her adımda tutarlı.</summary>
public class EndToEndTests
{
    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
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

    [Fact]
    public async Task Api_Order_Flows_To_Delivered_And_Is_Visible_On_Tracking()
    {
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Gündüz", StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(20, 0) });
        var courier = new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "0555 000 00 01", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) };
        courier.Zones.Add(db.Zones.Find(1)!);
        db.Couriers.Add(courier);
        db.CourierShifts.Add(new CourierShift { CourierId = 1, ShiftId = 1, ShiftDate = new DateOnly(2026, 12, 9) });
        db.CourierLocations.Add(new CourierLocation { CourierId = 1, Lat = 41.0000m, Lng = 29.0250m, RecordedAt = clock.GetLocalNow().DateTime });
        db.SaveChanges();

        var links = new Links();
        var notifications = new NotificationService(db, links, clock);
        var webhooks = new WebhookDispatcher(db, links, clock);
        var machine = new OrderStateMachine(db, new CourierAssignmentService(db, clock), notifications, webhooks, clock, NullLogger<OrderStateMachine>.Instance);
        var intake = new OrderIntakeService(db, machine, notifications, webhooks, links, clock, NullLogger<OrderIntakeService>.Instance);
        var panel = new OrderPanelService(db, machine, clock);
        var tracking = new TrackingService(db, new FlatTraffic(), new StraightRoutes(), clock, new CourierSimulationOptions());
        var shop = new PanelScope("MerchantStaff", 1);
        var ops = new PanelScope("Dispatcher", null);

        var created = await intake.CreateAsync(1, new CreateOrderRequest
        {
            ExternalRef = "SHOP-9",
            Customer = new CustomerInput { Name = "Deniz Yılmaz", Phone = "0533 410 11 01", Email = "deniz@ornek.com" },
            Dropoff = new DropoffInput { Address = "Moda Cd. No: 12, Kadıköy", Lat = 40.9862m, Lng = 29.0270m },
            Items = [new ItemInput { Name = "Roman", Quantity = 1 }],
            ServiceLevel = "express"
        }, "e2e");
        var token = created.TrackingUrl[(created.TrackingUrl.LastIndexOf('/') + 1)..];
        var orderId = db.Orders.Single(o => o.OrderNo == created.OrderNo).OrderId;

        async Task<(string Status, int Step)> Track()
        {
            var m = await tracking.GetAsync(token, CancellationToken.None);
            return (m!.Status, m.StepIndex);
        }

        Assert.Equal(("Created", 0), await Track());
        Assert.True((await panel.AdvanceAsync(shop, orderId, "Preparing", "magaza", default))!.Ok);
        Assert.Equal(("Preparing", 1), await Track());
        Assert.True((await panel.AdvanceAsync(shop, orderId, "Packed", "magaza", default))!.Ok);
        Assert.Equal(("Assigned", 2), await Track());                                  // otomatik atandı
        Assert.True((await panel.AdvanceAsync(ops, orderId, "PickedUp", "kargo", default))!.Ok);
        Assert.True((await panel.AdvanceAsync(ops, orderId, "OnTheWay", "kargo", default))!.Ok);
        var onTheWay = await tracking.GetAsync(token, CancellationToken.None);
        Assert.Equal(3, onTheWay!.StepIndex);
        Assert.NotNull(onTheWay.EtaMinutes);
        Assert.Equal("Emre K.", onTheWay.Courier!.Name);
        Assert.True((await panel.AdvanceAsync(ops, orderId, "Delivered", "kargo", default))!.Ok);
        Assert.Equal(("Delivered", 4), await Track());

        // Her geçiş bir olay; müşteri 4 aşamada e-posta + SMS aldı; mağaza 7 webhook alacak; kurye boşa çıktı.
        Assert.Equal(["Created", "Preparing", "Packed", "Assigned", "PickedUp", "OnTheWay", "Delivered"],
            db.DeliveryEvents.Where(e => e.Delivery.OrderId == orderId).OrderBy(e => e.DeliveryEventId).Select(e => e.NewStatus).ToList());
        Assert.Equal(8, db.Notifications.Count(n => n.OrderId == orderId));
        Assert.Equal("Available", db.Couriers.Single().Status);
        Assert.Equal(0, db.WebhookDeliveries.Count()); // senaryoda webhook adresi yok: kuyruk boş kalır, akış etkilenmez
    }
}
