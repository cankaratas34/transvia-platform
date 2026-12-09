using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Demo;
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
}
