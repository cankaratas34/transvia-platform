using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Tracking;

namespace KuryeOps.Tests;

public class RatingTests
{
    private static readonly string Token = new('a', 64);

    [Fact]
    public async Task Rating_Only_After_Delivered_And_Once()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "OnTheWay");
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, Status = "OnTheWay" });
        db.SaveChanges();
        var service = new RatingService(db, TimeProvider.System);

        Assert.Equal(RatingOutcome.NotDelivered, await service.RateAsync(Token, 5, "Harika", default));
        Assert.False((await service.StateAsync(Token, default))!.CanRate);

        db.Orders.Single().OrderStatusId = TestDb.StatusId(db, "Delivered");
        db.Deliveries.Single().Status = "Delivered";
        db.SaveChanges();
        Assert.True((await service.StateAsync(Token, default))!.CanRate);

        Assert.Equal(RatingOutcome.Saved, await service.RateAsync(Token, 4, "  Hızlıydı  ", default));
        Assert.Equal(RatingOutcome.AlreadyRated, await service.RateAsync(Token, 1, "değiştiriyorum", default));

        var rating = db.Ratings.Single();
        Assert.Equal(4, rating.Score);
        Assert.Equal("Hızlıydı", rating.Comment);
        Assert.Equal(1, rating.CustomerId);
        Assert.Equal(1, rating.DeliveryId);
        var state = await service.StateAsync(Token, default);
        Assert.False(state!.CanRate);
        Assert.Equal(4, state.Score);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Rating_Out_Of_Range_Is_Invalid(int score)
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Delivered");
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, Status = "Delivered" });
        db.SaveChanges();

        Assert.Equal(RatingOutcome.Invalid, await new RatingService(db, TimeProvider.System).RateAsync(Token, score, null, default));
        Assert.Empty(db.Ratings);
    }

    [Theory]
    [InlineData("kisa")]
    [InlineData("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb")]
    public async Task Unknown_Or_Malformed_Token_Is_NotFound(string token)
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Delivered");
        var service = new RatingService(db, TimeProvider.System);
        Assert.Equal(RatingOutcome.NotFound, await service.RateAsync(token, 5, null, default));
        Assert.Null(await service.StateAsync(token, default));
    }
}

public class RoutePlannerTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 14, 0, 0));

    /// <summary>Kurye Kadıköy'de (40.990, 29.029); teslimat adresleri uzak → yakın karışık sırayla eklenir.</summary>
    private static Web.Data.KuryeOpsDbContext Seed(params (int Id, decimal Lat, decimal Lng, string Status)[] stops)
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.VehicleTypes.Add(new VehicleType { VehicleTypeId = 1, TypeName = "Motosiklet", MaxLoadKg = 20, AvgSpeedKmh = 30 });
        db.Vehicles.Add(new Vehicle { VehicleId = 1, VehicleTypeId = 1, PlateNo = "34 KO 1", Status = "InUse" });
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", VehicleId = 1, MaxActiveOrders = 5, Status = "Busy", IsActive = true });
        db.CourierLocations.Add(new CourierLocation { CourierId = 1, Lat = 40.990m, Lng = 29.029m, RecordedAt = Clock.GetLocalNow().DateTime });
        foreach (var s in stops)
        {
            db.CustomerAddresses.Add(new CustomerAddress { AddressId = 100 + s.Id, CustomerId = 1, ZoneId = 1, Title = "A", AddressLine = "x", Lat = s.Lat, Lng = s.Lng });
            db.Orders.Add(new Order { OrderId = 100 + s.Id, OrderNo = "KO-" + (100 + s.Id), CustomerId = 1, DeliveryAddressId = 100 + s.Id, PackageTypeId = 1,
                SlaPolicyId = 1, OrderStatusId = TestDb.StatusId(db, s.Status), WeightKg = 1, CreatedAt = Clock.GetLocalNow().DateTime,
                TrackingToken = new string((char)('c' + s.Id), 64), RowVersion = new byte[8] });
            db.Deliveries.Add(new Delivery { DeliveryId = s.Id, OrderId = 100 + s.Id, CourierId = 1, Status = s.Status });
        }
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Plan_Orders_Stops_By_Nearest_Neighbor()
    {
        using var db = Seed(
            (1, 41.040m, 29.000m, "Assigned"),    // Beşiktaş: en uzak
            (2, 40.992m, 29.030m, "OnTheWay"),    // hemen yanı
            (3, 41.005m, 29.020m, "PickedUp"),    // ortada
            (4, 41.100m, 29.100m, "Delivered"));  // biten teslimat plana girmez
        var planner = new RoutePlanner(db, Clock);

        var plan = await planner.PlanAsync(1, default);

        Assert.NotNull(plan);
        Assert.Equal([2, 3, 1], plan.Stops.Select(s => s.DeliveryId));
        var saved = db.RoutePlans.Single();
        Assert.Equal("Active", saved.Status);
        Assert.Equal(new DateOnly(2026, 12, 9), saved.PlanDate);
        Assert.Equal([1, 2, 3], db.RouteStops.OrderBy(s => s.StopOrder).Select(s => s.StopOrder));
        Assert.Equal([2, 3, 1], db.RouteStops.OrderBy(s => s.StopOrder).Select(s => s.DeliveryId));
        Assert.True(saved.TotalDistanceKm > 6m && saved.TotalDistanceKm < 12m, saved.TotalDistanceKm.ToString());
        var arrivals = db.RouteStops.OrderBy(s => s.StopOrder).Select(s => s.PlannedArrival!.Value).ToList();
        Assert.True(arrivals[0] < arrivals[1] && arrivals[1] < arrivals[2]);

        // Tekrar planlama aynı günün planını günceller, yeni satır açmaz.
        await planner.PlanAsync(1, default);
        Assert.Single(db.RoutePlans);
        Assert.Equal(3, db.RouteStops.Count());
    }

    [Fact]
    public async Task No_Plan_For_Single_Delivery()
    {
        using var db = Seed((1, 41.040m, 29.000m, "Assigned"), (2, 41.0m, 29.0m, "Delivered"));

        Assert.Null(await new RoutePlanner(db, Clock).PlanAsync(1, default));
        Assert.Empty(db.RoutePlans);
    }

    [Fact]
    public async Task Plan_Is_Closed_When_Active_Deliveries_Drop_Below_Two()
    {
        using var db = Seed((1, 41.040m, 29.000m, "Assigned"), (2, 40.992m, 29.030m, "OnTheWay"));
        var planner = new RoutePlanner(db, Clock);
        Assert.NotNull(await planner.PlanAsync(1, default));

        db.Deliveries.Single(d => d.DeliveryId == 2).Status = "Delivered";
        db.SaveChanges();

        Assert.Null(await planner.PlanAsync(1, default));
        Assert.Equal("Completed", db.RoutePlans.Single().Status);
    }
}
