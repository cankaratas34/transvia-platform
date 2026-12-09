using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KuryeOps.DemoStore.Controllers;
using KuryeOps.DemoStore.Services;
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
using Microsoft.Extensions.Options;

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

    /// <summary>
    /// Mağaza istemcisinin HTTP isteğini sürecin içinde OrderIntakeService'e bağlar: JSON gövde API'nin bağlayacağı
    /// biçimde (Web varsayılanları) CreateOrderRequest'e çevrilir, başlıklar API controller'ı gibi okunur.
    /// </summary>
    private sealed class IntakeBridge(OrderIntakeService intake, int merchantId) : HttpMessageHandler
    {
        public string? ApiKey;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ApiKey = request.Headers.GetValues("X-Api-Key").Single();
            var body = await request.Content!.ReadFromJsonAsync<CreateOrderRequest>(new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
            var result = await intake.CreateAsync(merchantId, body!, request.Headers.GetValues("Idempotency-Key").Single(), ct);
            return new HttpResponseMessage(result.Duplicate ? HttpStatusCode.OK : HttpStatusCode.Created)
            {
                Content = JsonContent.Create(result, options: new JsonSerializerOptions(JsonSerializerDefaults.Web))
            };
        }
    }

    [Fact]
    public async Task Store_Order_Flows_Through_Api_And_Webhooks_Update_Store()
    {
        const string secret = "whsec_e2e";
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Gündüz", StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(20, 0) });
        var courier = new Courier { CourierId = 1, UserId = "kurye1", FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) };
        courier.Zones.Add(db.Zones.Find(1)!);
        db.Couriers.Add(courier);
        db.CourierShifts.Add(new CourierShift { CourierId = 1, ShiftId = 1, ShiftDate = new DateOnly(2026, 12, 9) });
        db.CourierLocations.Add(new CourierLocation { CourierId = 1, Lat = 41.0000m, Lng = 29.0250m, RecordedAt = clock.GetLocalNow().DateTime });
        db.WebhookEndpoints.Add(new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "http://localhost:5100/webhooks/kuryeops", Secret = secret, IsActive = true, CreatedAt = DateTime.Now });
        db.SaveChanges();

        var links = new Links();
        var notifications = new NotificationService(db, links, clock);
        var webhooks = new WebhookDispatcher(db, links, clock);
        var machine = new OrderStateMachine(db, new CourierAssignmentService(db, clock), notifications, webhooks, clock, NullLogger<OrderStateMachine>.Instance);
        var intake = new OrderIntakeService(db, machine, notifications, webhooks, links, clock, NullLogger<OrderIntakeService>.Instance);
        var panel = new OrderPanelService(db, machine, clock);
        var work = new KuryeOps.Web.Services.Couriers.CourierWorkService(db, machine, new KuryeOps.Web.Services.Couriers.CourierPresence(),
            new FlatTraffic(), new StraightRoutes(), clock, new CourierSimulationOptions());

        // 1) Mağaza sitesi siparişi kendi istemcisiyle gönderir.
        var bridge = new IntakeBridge(intake, merchantId: 1);
        var options = Options.Create(new KuryeOpsOptions { BaseUrl = "http://kuryeops.test/", ApiKey = "ko_live_magaza" });
        var client = new KuryeOpsClient(new HttpClient(bridge) { BaseAddress = new Uri(options.Value.BaseUrl) }, options, NullLogger<KuryeOpsClient>.Instance);
        var storeOrder = new StoreOrder("MK-261209-0001", "Deniz Yılmaz", "0533 410 11 01", "deniz@ornek.com", "Moda Cd. No: 12, Kadıköy · Moda",
            40.9862m, 29.0270m, [new StoreOrderLine("KIT-001", "Tutunamayanlar", 1, 320m)], "express");
        var result = await client.CreateOrderAsync(storeOrder, "idem-e2e");
        Assert.True(result.Ok, result.Error);
        Assert.Equal("ko_live_magaza", bridge.ApiKey);
        Assert.Equal(result.OrderNo, (await client.CreateOrderAsync(storeOrder, "idem-e2e")).OrderNo);   // tekrar: aynı sipariş
        Assert.Equal(1, db.Orders.Count(o => o.ExternalRef == "MK-261209-0001"));

        var book = new StoreOrderBook();
        book.Add(new StoreOrderRecord { OrderNo = result.OrderNo!, ExternalRef = storeOrder.ExternalRef, SessionId = "ziyaretci", CustomerName = storeOrder.CustomerName,
            Lines = storeOrder.Lines, CreatedAt = clock.GetLocalNow(), TrackingUrl = result.TrackingUrl });

        // 2) Depo hazırlar, sistem atar, kurye ekranından teslim edilir. Her adım bir saniye sonra.
        var order = db.Orders.Single(o => o.OrderNo == result.OrderNo);
        var shop = new PanelScope("MerchantStaff", 1);
        clock.Advance(TimeSpan.FromSeconds(1)); Assert.True((await panel.AdvanceAsync(shop, order.OrderId, "Preparing", "magaza", default))!.Ok);
        clock.Advance(TimeSpan.FromSeconds(1)); Assert.True((await panel.AdvanceAsync(shop, order.OrderId, "Packed", "magaza", default))!.Ok);
        var deliveryId = db.Deliveries.Single(d => d.OrderId == order.OrderId).DeliveryId;
        foreach (var step in new[] { "PickedUp", "OnTheWay", "Delivered" })
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True((await work.AdvanceAsync("kurye1", deliveryId, step, null, null)).Ok, step);
        }

        // 3) Kuyruktaki webhook'lar mağazaya ulaşır: imza doğrulanır, gövde mağazanın beklediği biçimde okunur.
        //    Son iki bildirim ters sırada gelse de eski olay teslim edilmiş durumu geri almaz.
        var queued = db.WebhookDeliveries.Where(w => w.OrderId == order.OrderId).OrderBy(w => w.WebhookDeliveryId).ToList();
        Assert.Equal(7, queued.Count);
        (queued[^1], queued[^2]) = (queued[^2], queued[^1]);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var w in queued)
        {
            var signature = WebhookDispatcher.Sign(secret, w.Payload);
            Assert.True(WebhookVerifier.Verify(secret, w.Payload, signature));
            Assert.False(WebhookVerifier.Verify("baska-sir", w.Payload, signature));
            var payload = JsonSerializer.Deserialize<WebhooksController.Payload>(w.Payload, json)!;
            book.ApplyEvent(payload.OrderNo!, payload.Status!, payload.StatusLabel!, payload.OccurredAt!.Value);
        }

        var stored = book.Find(result.OrderNo!)!;
        Assert.Equal("Delivered", stored.Status);
        Assert.Equal("Teslim edildi", stored.StatusLabel);
        Assert.Equal("Delivered", db.Orders.Where(o => o.OrderId == order.OrderId).Select(o => o.OrderStatus.Code).Single());
    }
}
