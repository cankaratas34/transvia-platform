using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class CourierSimulationTests
{
    /// <summary>Düz çizgi döndüren rota servisi (ağ yok).</summary>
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

    private static (ServiceProvider Sp, string DbName) Build(string status)
    {
        var name = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0)));
        services.AddScoped(_ => TestDb.Create(name));
        services.AddScoped<IOrderStateMachine, OrderStateMachine>();
        services.AddScoped<ICourierAssignmentService, CourierAssignmentService>();
        services.AddScoped<INotificationService, NullNotificationService>();
        services.AddScoped<IWebhookDispatcher, NullWebhookDispatcher>();
        services.AddScoped<IRouteService, StraightRoutes>();
        services.AddScoped<ITrafficService, NoTraffic>();
        services.AddSingleton<ICourierPresence, CourierPresence>();
        var sp = services.BuildServiceProvider();

        using var db = TestDb.Create(name);
        var s = TestDb.SeedOrderScenario(db, status);
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Busy", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.Deliveries.Add(new Delivery { OrderId = s.OrderId, CourierId = 1, Status = status });
        // Teslimat adresi 40.9874, 29.0256; kurye ~1,1 km kuzeyinde.
        db.CourierLocations.Add(new CourierLocation { CourierId = 1, Lat = 40.9974m, Lng = 29.0256m, RecordedAt = new DateTime(2026, 12, 9, 9, 59, 0) });
        db.SaveChanges();
        return (sp, name);
    }

    private static CourierSimulationService Sim(ServiceProvider sp, double speedMultiplier) =>
        new(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<CourierSimulationService>.Instance,
            new CourierSimulationOptions { SpeedFactor = speedMultiplier });

    [Fact]
    public async Task Tick_Moves_OnTheWay_Courier_Toward_Destination()
    {
        var (sp, name) = Build("OnTheWay");
        await Sim(sp, speedMultiplier: 1).TickAsync(TimeSpan.FromSeconds(30), CancellationToken.None);

        using var db = TestDb.Create(name);
        var last = db.CourierLocations.OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId).First();
        Assert.True(last.Lat < 40.9974m, "kurye güneye (adrese doğru) ilerlemeli");
        Assert.True(last.Lat > 40.9874m, "30 sn'de varmamalı");
        Assert.Equal("OnTheWay", db.Orders.Select(o => o.OrderStatus.Code).Single());
    }

    [Fact]
    public async Task Tick_Delivers_On_Arrival_Through_State_Machine()
    {
        var (sp, name) = Build("OnTheWay");
        await Sim(sp, speedMultiplier: 100).TickAsync(TimeSpan.FromSeconds(30), CancellationToken.None);

        using var db = TestDb.Create(name);
        Assert.Equal("Delivered", db.Orders.Select(o => o.OrderStatus.Code).Single());
        Assert.Contains(db.DeliveryEvents.ToList(), e => e.NewStatus == "Delivered" && e.OldStatus == "OnTheWay");
    }

    [Fact]
    public async Task Tick_Sends_PickedUp_Courier_On_The_Way()
    {
        var (sp, name) = Build("PickedUp");
        await Sim(sp, speedMultiplier: 1).TickAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        using var db = TestDb.Create(name);
        Assert.Equal("OnTheWay", db.Orders.Select(o => o.OrderStatus.Code).Single());
    }

    [Theory, InlineData("OnTheWay"), InlineData("PickedUp")]
    public async Task Tick_leaves_frozen_showcase_orders_untouched(string status)
    {
        var (sp, name) = Build(status);
        string orderNo;
        int locations;
        using (var db = TestDb.Create(name)) { orderNo = db.Orders.Single().OrderNo; locations = db.CourierLocations.Count(); }
        var options = new CourierSimulationOptions { SpeedFactor = 100 };
        options.FrozenOrderNos.Add(orderNo);
        var sim = new CourierSimulationService(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<CourierSimulationService>.Instance, options);

        await sim.TickAsync(TimeSpan.FromMinutes(5), CancellationToken.None);

        using var check = TestDb.Create(name);
        Assert.Equal(status, check.Orders.Select(o => o.OrderStatus.Code).Single());   // vitrin siparişi bitmez
        Assert.Equal(locations, check.CourierLocations.Count());
        Assert.Empty(check.DeliveryEvents);
    }

    [Fact]
    public void Showcase_numbers_come_from_seed_file()
    {
        var seed = KuryeOps.Web.Services.Demo.Seed.DemoSeedFile.Load(
            KuryeOps.Web.Services.Demo.Seed.DemoSeedFile.DefaultPath(KuryeOps.Tests.Site.SiteFiles.Root));
        var frozen = CourierSimulationOptions.ShowcaseNumbers(seed);
        Assert.Contains("KO-69001", frozen);
        Assert.Contains("KO-69008", frozen);
        Assert.DoesNotContain("KO-30419", frozen);
        Assert.DoesNotContain("KO-30757", frozen);
    }

    [Fact]
    public async Task Tick_Skips_Courier_Sending_Real_Location()
    {
        var (sp, name) = Build("PickedUp");
        // Kurye 20 sn önce telefondan konum gönderdi: simülasyon ne yola çıkarır ne de hareket ettirir.
        sp.GetRequiredService<ICourierPresence>().MarkRealDevice(1, new DateTime(2026, 12, 9, 9, 59, 40));
        int locations;
        using (var db = TestDb.Create(name)) locations = db.CourierLocations.Count();

        await Sim(sp, speedMultiplier: 50).TickAsync(TimeSpan.FromMinutes(5), CancellationToken.None);

        using var check = TestDb.Create(name);
        Assert.Equal(locations, check.CourierLocations.Count());
        Assert.Equal("PickedUp", check.Orders.Select(o => o.OrderStatus.Code).Single());
        Assert.Empty(check.DeliveryEvents);
    }
}
