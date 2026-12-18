using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Orders;

namespace KuryeOps.Tests;

public class CourierAssignmentTests
{
    // Saat 10:00, sabah vardiyası (08:00-16:00) içinde.
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));
    private static DateOnly Today => DateOnly.FromDateTime(Clock.GetLocalNow().DateTime);

    private static CourierAssignmentService Service(KuryeOpsDbContext db) => new(db, Clock);

    /// <summary>Paketlenmiş sipariş + sabah/akşam vardiyası + ikinci bölge.</summary>
    private static Scenario Seed(KuryeOpsDbContext db)
    {
        var s = TestDb.SeedOrderScenario(db, status: "Packed");
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = s.OrderId, Status = "Packed" });
        db.Zones.Add(new Zone { ZoneId = 2, ZoneName = "Şişli", City = "İstanbul", CenterLat = 41.06m, CenterLng = 28.98m, IsActive = true });
        db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Sabah", StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0) });
        // Kuryelerin mevcut yükü bu ikinci siparişin teslimatları olarak eklenir (test edilen siparişe karışmasın).
        db.Orders.Add(new Order
        {
            OrderId = 99, OrderNo = "KO-99", CustomerId = 1, MerchantId = 1, DeliveryAddressId = 1, PackageTypeId = 1,
            SlaPolicyId = 1, OrderStatusId = TestDb.StatusId(db, "OnTheWay"), CreatedAt = Clock.GetLocalNow().DateTime,
            TrackingToken = new string('b', 64), RowVersion = new byte[8]
        });
        db.Shifts.Add(new Shift { ShiftId = 2, ShiftName = "Akşam", StartTime = new TimeOnly(16, 0), EndTime = new TimeOnly(23, 59) });
        db.SaveChanges();
        return s;
    }

    private static Courier AddCourier(KuryeOpsDbContext db, int id, int zoneId, int shiftId = 1, int capacity = 4,
        int activeLoad = 0, (decimal Lat, decimal Lng)? location = null, string status = "Available")
    {
        var courier = new Courier
        {
            CourierId = id, FullName = "Kurye " + id, Phone = "0532" + id, MaxActiveOrders = capacity,
            Status = status, IsActive = true, HireDate = new DateOnly(2025, 1, 1)
        };
        courier.Zones.Add(db.Zones.Find(zoneId)!);
        db.Couriers.Add(courier);
        db.CourierShifts.Add(new CourierShift { CourierId = id, ShiftId = shiftId, ShiftDate = Today });
        for (var i = 0; i < activeLoad; i++)
            db.Deliveries.Add(new Delivery { OrderId = 99, CourierId = id, Status = "OnTheWay" });
        if (location is { } l)
            db.CourierLocations.Add(new CourierLocation { CourierId = id, Lat = l.Lat, Lng = l.Lng, RecordedAt = Clock.GetLocalNow().DateTime });
        db.SaveChanges();
        return courier;
    }

    private static int? AssignedCourier(KuryeOpsDbContext db) => db.Deliveries.Single(d => d.DeliveryId == 1).CourierId;

    [Fact]
    public async Task Picks_Courier_Covering_Zone_On_Shift()
    {
        using var db = TestDb.Create();
        var s = Seed(db);
        AddCourier(db, 10, zoneId: 2);              // başka bölge
        AddCourier(db, 11, zoneId: 1, shiftId: 2);  // doğru bölge, vardiyada değil
        AddCourier(db, 12, zoneId: 1);              // doğru bölge, vardiyada

        var result = await Service(db).AssignAsync(s.OrderId);

        Assert.Equal(12, result);
        Assert.Equal(12, AssignedCourier(db));
    }

    [Fact]
    public async Task Skips_Courier_Over_Capacity()
    {
        using var db = TestDb.Create();
        var s = Seed(db);
        AddCourier(db, 20, zoneId: 1, capacity: 2, activeLoad: 2);
        AddCourier(db, 21, zoneId: 1, capacity: 4, activeLoad: 3);

        var result = await Service(db).AssignAsync(s.OrderId);

        Assert.Equal(21, result);
    }

    [Fact]
    public async Task Prefers_Lowest_Load_Then_Nearest()
    {
        using var db = TestDb.Create();
        var s = Seed(db);
        // Teslimat adresi 40.9874, 29.0256 (Kadıköy).
        AddCourier(db, 30, zoneId: 1, activeLoad: 1, location: (40.9875m, 29.0257m)); // en yakın ama yükü fazla
        AddCourier(db, 31, zoneId: 1, activeLoad: 0, location: (41.0500m, 29.1000m)); // boş, uzak
        AddCourier(db, 32, zoneId: 1, activeLoad: 0, location: (40.9950m, 29.0300m)); // boş, yakın

        var result = await Service(db).AssignAsync(s.OrderId);

        Assert.Equal(32, result);
    }

    [Fact]
    public async Task Returns_Null_When_No_Candidate()
    {
        using var db = TestDb.Create();
        var s = Seed(db);
        AddCourier(db, 40, zoneId: 2);
        AddCourier(db, 41, zoneId: 1, status: "Offline");

        var result = await Service(db).AssignAsync(s.OrderId);

        Assert.Null(result);
        Assert.Null(AssignedCourier(db));
    }
}

/// <summary>
/// Sabit İstanbul saati: verilen zaman İstanbul yerel saatidir (uygulama "şimdi"yi TrTime.Now ile bu değer olarak görür).
/// Yerel saat dilimi de İstanbul'dur; testlerdeki GetLocalNow() aynı değeri verir.
/// </summary>
public sealed class FixedTime(DateTime local) : TimeProvider
{
    private static readonly TimeZoneInfo Istanbul = Find();
    private DateTime now = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
    public void Advance(TimeSpan by) => now += by;
    public override DateTimeOffset GetUtcNow() => new(KuryeOps.Web.Services.Freight.TrTime.ToUtc(now));
    public override TimeZoneInfo LocalTimeZone => Istanbul;

    private static TimeZoneInfo Find()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        return TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "TR", "TR");
    }
}
