using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class DemoTests
{
    private static readonly GeoPoint A = new(41.0, 29.0);
    private static readonly GeoPoint B = new(41.0, 29.1);   // A'nın ~8,4 km doğusu
    private static readonly GeoPoint C = new(41.1, 29.1);   // B'nin ~11,1 km kuzeyi

    [Fact]
    public void RouteProgress_Returns_Start_At_Zero_And_End_Beyond_Length()
    {
        var route = new RouteProgress([A, B, C]);

        Assert.Equal(A, route.PointAt(0));
        Assert.Equal(C, route.PointAt(route.LengthKm + 5));
    }

    [Fact]
    public void RouteProgress_Interpolates_Within_Segment()
    {
        var route = new RouteProgress([A, B, C]);
        var firstLeg = GeoPoint.DistanceKm(A, B);

        var mid = route.PointAt(firstLeg / 2);

        Assert.Equal(41.0, mid.Lat, 4);
        Assert.Equal(29.05, mid.Lng, 3);
        var onSecond = route.PointAt(firstLeg + 0.1);
        Assert.Equal(29.1, onSecond.Lng, 4);
        Assert.True(onSecond.Lat > 41.0);
    }

    [Fact]
    public void RouteProgress_Remaining_Points_Start_At_Current_Position()
    {
        var route = new RouteProgress([A, B, C]);
        var firstLeg = GeoPoint.DistanceKm(A, B);

        var rest = route.RemainingFrom(firstLeg / 2);

        Assert.Equal(3, rest.Count);           // şu anki nokta + B + C
        Assert.Equal(B, rest[1]);
        Assert.Equal(C, rest[^1]);
    }

    [Fact]
    public async Task Refresh_Adds_History_With_Mixed_OnTime_Rate_And_Puts_Couriers_On_Shift()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Sabah", StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0) });
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Busy", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.SaveChanges();
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));
        var service = new DemoDataService(db, clock, NullLogger<DemoDataService>.Instance);

        await service.RefreshAsync(CancellationToken.None);
        await service.RefreshAsync(CancellationToken.None); // tekrar çalıştırılabilir olmalı

        var history = db.Orders.Where(o => o.OrderNo.StartsWith(DemoDataService.HistoryPrefix)).ToList();
        Assert.NotEmpty(history);
        var deliveries = db.Deliveries.Where(d => history.Select(h => h.OrderId).Contains(d.OrderId)).ToList();
        var onTime = deliveries.Count(d => d.DeliveredAt <= history.Single(h => h.OrderId == d.OrderId).PromisedAt);
        Assert.InRange(onTime, 1, deliveries.Count - 1);
        Assert.Contains(db.CourierShifts.ToList(), s => s.CourierId == 1 && s.ShiftDate == new DateOnly(2026, 12, 9));
        Assert.Equal(history.Count, history.Select(h => h.TrackingToken).Distinct().Count());
    }

    [Fact]
    public async Task Refresh_Removes_Rows_That_Reference_Old_History_Orders()
    {
        // Geçmiş siparişlere sonradan puan, rota durağı, SLA olayı, iade ve kalem bağlanabilir;
        // SQL Server bunlar varken siparişi silmez (FK). Yenileme önce bağlı satırları temizlemeli.
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.IncidentTypes.Add(new IncidentType { IncidentTypeId = 1, TypeName = "SLA", Code = "SLA_LATE" });
        db.PaymentMethods.Add(new PaymentMethod { PaymentMethodId = 1, MethodName = "Kart", IsActive = true });
        db.SaveChanges();
        var service = new DemoDataService(db, new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0)), NullLogger<DemoDataService>.Instance);
        await service.RefreshAsync(CancellationToken.None);

        var h = db.Deliveries.First(d => d.Order.OrderNo.StartsWith(DemoDataService.HistoryPrefix));
        db.Ratings.Add(new Rating { DeliveryId = h.DeliveryId, CustomerId = 1, Score = 4, CreatedAt = DateTime.Now });
        var plan = new RoutePlan { CourierId = 1, PlanDate = new DateOnly(2026, 12, 9), Status = "Completed" };
        plan.RouteStops.Add(new RouteStop { DeliveryId = h.DeliveryId, StopOrder = 1 });
        db.RoutePlans.Add(plan);
        var incident = new Incident { OrderId = h.OrderId, DeliveryId = h.DeliveryId, IncidentTypeId = 1, Severity = "High", Status = "Open", CreatedAt = DateTime.Now };
        incident.Compensations.Add(new Compensation { CustomerId = 1, Amount = 10, Status = "Pending", CreatedAt = DateTime.Now });
        db.Incidents.Add(incident);
        db.ReturnRequests.Add(new ReturnRequest { OrderId = h.OrderId, CustomerId = 1, Reason = "x", Status = "Pending", CreatedAt = DateTime.Now });
        db.OrderItems.Add(new OrderItem { OrderId = h.OrderId, ItemName = "Kitap", Quantity = 1, UnitPrice = 1 });
        db.Notifications.Add(new Notification { OrderId = h.OrderId, Channel = "Email", Recipient = "a@b.c", Title = "x", DeliveryStatus = "Sent", CreatedAt = DateTime.Now });
        db.Payments.Add(new Payment { OrderId = h.OrderId, PaymentMethodId = 1, Amount = 1, Status = "Paid" });
        db.Invoices.Add(new Invoice { OrderId = h.OrderId, InvoiceNo = "F-1", IssueDate = new DateOnly(2026, 12, 9), Subtotal = 1, TaxAmount = 0, Total = 1 });
        db.SaveChanges();

        await service.RefreshAsync(CancellationToken.None);

        var orderIds = db.Orders.Select(o => o.OrderId).ToList();
        var deliveryIds = db.Deliveries.Select(d => d.DeliveryId).ToList();
        Assert.DoesNotContain(orderIds, id => id == h.OrderId);
        Assert.All(db.Ratings, r => Assert.Contains(r.DeliveryId, deliveryIds));
        Assert.All(db.RouteStops, r => Assert.Contains(r.DeliveryId, deliveryIds));
        Assert.All(db.Incidents, i => Assert.Contains(i.OrderId, orderIds));
        Assert.Empty(db.Compensations);
        Assert.All(db.ReturnRequests, r => Assert.Contains(r.OrderId, orderIds));
        Assert.All(db.OrderItems, r => Assert.Contains(r.OrderId, orderIds));
        Assert.All(db.Notifications, r => Assert.Contains(r.OrderId!.Value, orderIds));
        Assert.All(db.Payments, r => Assert.Contains(r.OrderId, orderIds));
        Assert.All(db.Invoices, r => Assert.Contains(r.OrderId!.Value, orderIds));
    }

    [Fact]
    public async Task History_Uses_Only_Seed_Order_Customers_When_Present()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.Orders.Single().OrderNo = "KO-20418"; // örnek sipariş, müşteri 1
        // API'den gelmiş başka bir müşteri: geçmişte kullanılmamalı.
        db.Customers.Add(new Customer { CustomerId = 2, FullName = "API Müşterisi", Phone = "05339999999", CustomerType = "Individual", CreatedAt = DateTime.Now });
        db.CustomerAddresses.Add(new CustomerAddress { AddressId = 2, CustomerId = 2, ZoneId = 1, Title = "Teslimat", AddressLine = "Başka adres 5", Lat = 40.99m, Lng = 29.03m });
        db.SaveChanges();

        await new DemoDataService(db, new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0)), NullLogger<DemoDataService>.Instance).RefreshAsync(CancellationToken.None);

        var history = db.Orders.Where(o => o.OrderNo.StartsWith(DemoDataService.HistoryPrefix)).ToList();
        Assert.NotEmpty(history);
        Assert.All(history, h => Assert.Equal(1, h.CustomerId));
    }

    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    private sealed class StraightRoutes : IRouteService
    {
        public Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default) =>
            Task.FromResult(new RouteResult(waypoints, GeoPoint.PathKm(waypoints), "fallback"));
    }

    private sealed class NoTraffic : ITrafficService
    {
        public Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default) => Task.FromResult(1m);
        public Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) => new(distanceKm, speedKmh, factor, 0, 0);
    }

    /// <summary>Örnek sipariş KO-20417 (gecikmiş, kurye 2), mağazanın webhook adresi var; gerçek bildirim ve webhook servisleri.</summary>
    private static (ServiceProvider Sp, string Name) SeededDemo()
    {
        var name = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0)));
        services.AddScoped(_ => TestDb.Create(name));
        services.AddSingleton<ITrackingLinks, Links>();
        services.AddScoped<IOrderStateMachine, OrderStateMachine>();
        services.AddScoped<ICourierAssignmentService, CourierAssignmentService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IWebhookDispatcher, WebhookDispatcher>();
        services.AddScoped<IRouteService, StraightRoutes>();
        services.AddScoped<ITrafficService, NoTraffic>();
        services.AddSingleton<KuryeOps.Web.Services.Couriers.ICourierPresence, KuryeOps.Web.Services.Couriers.CourierPresence>();
        services.AddScoped<DemoDataService>();
        var sp = services.BuildServiceProvider();

        using var db = TestDb.Create(name);
        TestDb.SeedOrderScenario(db);
        db.Orders.Single().OrderNo = "KO-20417";
        db.Couriers.Add(new Courier { CourierId = 2, FullName = "Seda Tunç", Phone = "2", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.CourierLocations.Add(new CourierLocation { CourierId = 2, Lat = 41.0274m, Lng = 29.0256m, RecordedAt = new DateTime(2026, 12, 9, 9, 59, 0) });
        db.WebhookEndpoints.Add(new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "http://magaza.test/hook", Secret = "s", IsActive = true, CreatedAt = DateTime.Now });
        db.SaveChanges();
        return (sp, name);
    }

    private static async Task RefreshAsync(ServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoDataService>().RefreshAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Startup_Refresh_Does_Not_Create_Notifications_Or_Webhooks()
    {
        var (sp, name) = SeededDemo();

        // Açılış = örnek veriyi yenile + simülasyonun ilk adımı.
        await RefreshAsync(sp);
        int eventsAfterRefresh;
        using (var db = TestDb.Create(name)) eventsAfterRefresh = db.DeliveryEvents.Count();
        await new CourierSimulationService(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<CourierSimulationService>.Instance,
            new CourierSimulationOptions { LiveSimulation = true, SpeedFactor = 8 }).TickAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        using var check = TestDb.Create(name);
        Assert.Empty(check.Notifications);
        Assert.Empty(check.WebhookDeliveries);
        Assert.Equal(eventsAfterRefresh, check.DeliveryEvents.Count());
    }

    [Fact]
    public async Task Refresh_Is_Idempotent_Same_Status_No_Events()
    {
        var (sp, name) = SeededDemo();

        await RefreshAsync(sp);
        List<int> first; string status;
        using (var db = TestDb.Create(name))
        {
            first = db.DeliveryEvents.Where(e => e.Delivery.Order.OrderNo == "KO-20417").OrderBy(e => e.DeliveryEventId).Select(e => e.DeliveryEventId).ToList();
            status = db.Orders.Where(o => o.OrderNo == "KO-20417").Select(o => o.OrderStatus.Code).Single();
        }

        await RefreshAsync(sp);

        using var check = TestDb.Create(name);
        Assert.Equal(status, check.Orders.Where(o => o.OrderNo == "KO-20417").Select(o => o.OrderStatus.Code).Single());
        Assert.Equal(first, check.DeliveryEvents.Where(e => e.Delivery.Order.OrderNo == "KO-20417").OrderBy(e => e.DeliveryEventId).Select(e => e.DeliveryEventId).ToList());
        Assert.Empty(check.Notifications);
        Assert.Empty(check.WebhookDeliveries);
    }
}
