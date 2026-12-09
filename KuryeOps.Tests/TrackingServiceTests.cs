using System.Text.Json;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Tracking;

namespace KuryeOps.Tests;

public class TrackingServiceTests
{
    private const string Token = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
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
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor)
        {
            var minutes = (int)Math.Ceiling(distanceKm / speedKmh * 60 * (double)factor);
            return new TrafficEstimate(distanceKm, speedKmh, factor, minutes, minutes);
        }
    }

    private static TrackingService Service(KuryeOpsDbContext db, CourierSimulationOptions? demo = null) =>
        new(db, new FlatTraffic(), new StraightRoutes(), Clock, demo ?? new CourierSimulationOptions());

    /// <summary>Kurye yolda: telefonlu müşteri, telefonlu kurye, sırayla üç olay.</summary>
    private static KuryeOpsDbContext OnTheWay()
    {
        var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, "OnTheWay");
        db.VehicleTypes.Add(new VehicleType { VehicleTypeId = 1, TypeName = "Motosiklet", MaxLoadKg = 30, AvgSpeedKmh = 30 });
        db.Vehicles.Add(new Vehicle { VehicleId = 1, VehicleTypeId = 1, PlateNo = "34 KO 001", Status = "Active" });
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "0555 999 88 77", VehicleId = 1, MaxActiveOrders = 4, Status = "Busy", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        var delivery = new Delivery { DeliveryId = 1, OrderId = s.OrderId, CourierId = 1, Status = "OnTheWay" };
        db.Deliveries.Add(delivery);
        // Kayıt sırası zaman sırasından farklı: servis zamana göre sıralamalı.
        db.DeliveryEvents.AddRange(
            new DeliveryEvent { DeliveryId = 1, OldStatus = "PickedUp", NewStatus = "OnTheWay", CreatedAt = Clock.GetLocalNow().DateTime.AddMinutes(-2), CreatedBy = "x" },
            new DeliveryEvent { DeliveryId = 1, OldStatus = null, NewStatus = "Created", CreatedAt = Clock.GetLocalNow().DateTime.AddMinutes(-20), CreatedBy = "x", Note = "İç not" },
            new DeliveryEvent { DeliveryId = 1, OldStatus = "Assigned", NewStatus = "PickedUp", CreatedAt = Clock.GetLocalNow().DateTime.AddMinutes(-5), CreatedBy = "x" });
        // Teslimat adresi 40.9874, 29.0256; kurye ~3 km kuzeyinde.
        db.CourierLocations.Add(new CourierLocation { CourierId = 1, Lat = 41.0144m, Lng = 29.0256m, RecordedAt = Clock.GetLocalNow().DateTime });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Unknown_Token_Returns_Null()
    {
        using var db = OnTheWay();
        var service = Service(db);

        Assert.Null(await service.GetAsync(new string('b', 64), CancellationToken.None));
        Assert.Null(await service.GetAsync("kisa", CancellationToken.None));
        Assert.Null(await service.GetAsync("", CancellationToken.None));
        Assert.NotNull(await service.GetAsync(Token, CancellationToken.None));
    }

    [Fact]
    public async Task Does_Not_Expose_Customer_Phone_Or_Courier_Phone()
    {
        using var db = OnTheWay();

        var model = await Service(db).GetAsync(Token, CancellationToken.None, includeRoute: true);
        var json = JsonSerializer.Serialize(model);

        Assert.DoesNotContain("0555", json);
        Assert.DoesNotContain("05330000001", json);
        Assert.DoesNotContain("Moda Cd.", json);       // adres satırı yok
        Assert.DoesNotContain("Kaya", json);           // soyadın tamamı yok
        Assert.Equal("Emre K.", model!.Courier!.Name);
        Assert.Equal("Motosiklet", model.Courier.VehicleType);
    }

    [Fact]
    public async Task Courier_Change_Shows_As_Kurye_Degisti_Without_Note()
    {
        using var db = OnTheWay();
        db.DeliveryEvents.Add(new DeliveryEvent
        {
            DeliveryId = 1, OldStatus = "OnTheWay", NewStatus = "OnTheWay", CreatedAt = Clock.GetLocalNow().DateTime.AddMinutes(-1),
            CreatedBy = "Demo", Note = "Kurye değişti (araç arızası): Seda Tunç → Emre Kaya"
        });
        db.SaveChanges();

        var model = await Service(db).GetAsync(Token, CancellationToken.None);

        var last = model!.Events[^1];
        Assert.Equal("Kurye değişti", last.Label);
        Assert.DoesNotContain(model.Events, e => e.Label.Contains("Seda"));   // iç not (tam adlar) müşteriye gösterilmez
    }

    [Fact]
    public async Task Timeline_Lists_Events_In_Order()
    {
        using var db = OnTheWay();

        var model = await Service(db).GetAsync(Token, CancellationToken.None);

        Assert.Equal(["Created", "PickedUp", "OnTheWay"], model!.Events.Select(e => e.Status));
        Assert.Equal("Alındı", model.Events[0].Label);
        Assert.All(model.Events, e => Assert.Null(typeof(TrackingEvent).GetProperty("Note")));
    }

    [Fact]
    public async Task OnTheWay_Has_Eta_From_Courier_Position_And_Step_Yolda()
    {
        using var db = OnTheWay();

        var model = await Service(db).GetAsync(Token, CancellationToken.None, includeRoute: true);

        Assert.Equal(3, model!.StepIndex);              // Alındı, Hazırlanıyor, Paketlendi, [Yolda], Teslim
        Assert.Equal(5, model.Steps.Count);
        Assert.NotNull(model.EtaMinutes);
        Assert.InRange(model.EtaMinutes!.Value, 5, 12); // ~3 km × 1,3 / 30 km/s ≈ 8 dk
        Assert.NotNull(model.Courier!.Position);
        Assert.NotNull(model.Route);
        Assert.True(model.Route!.Count >= 2);
    }

    [Fact]
    public async Task Created_Has_No_Courier_And_Uses_Promised_Time()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Created");
        var order = db.Orders.Single();
        order.PromisedAt = new DateTime(2026, 12, 9, 10, 30, 0);
        db.SaveChanges();

        var model = await Service(db).GetAsync(Token, CancellationToken.None);

        Assert.Equal(0, model!.StepIndex);
        Assert.Null(model.Courier);
        Assert.Null(model.EtaMinutes);
        Assert.Equal(new DateTime(2026, 12, 9, 10, 30, 0), model.ExpectedAt);
    }

    [Fact]
    public async Task Demo_Eta_Is_Divided_By_SpeedFactor()
    {
        using var db = OnTheWay();
        var real = (await Service(db).GetAsync(Token, CancellationToken.None))!.EtaMinutes!.Value;

        var live = await Service(db, new CourierSimulationOptions { LiveSimulation = true, SpeedFactor = 8 }).GetAsync(Token, CancellationToken.None);
        var off = await Service(db, new CourierSimulationOptions { LiveSimulation = false, SpeedFactor = 8 }).GetAsync(Token, CancellationToken.None);

        Assert.True(real >= 5);
        Assert.Equal((int)Math.Ceiling(real / 8.0), live!.EtaMinutes);
        Assert.Equal(real, off!.EtaMinutes);
        Assert.Equal(Clock.GetLocalNow().DateTime.AddMinutes(live.EtaMinutes!.Value), live.ExpectedAt);
    }
}
