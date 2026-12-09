using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

/// <summary>İnceleme odağı 3: kurye yoksa sipariş Paketlendi'de bekler, sonraki turda kurye çıkınca atanır.</summary>
public class UnassignedRetryTests
{
    [Fact]
    public async Task Waiting_Packed_Order_Is_Assigned_When_A_Courier_Becomes_Available()
    {
        var name = Guid.NewGuid().ToString("N");
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));
        using (var db = TestDb.Create(name))
        {
            TestDb.SeedOrderScenario(db, "Packed");
            db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Sabah", StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0) });
            var courier = new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Offline", IsActive = true, HireDate = new DateOnly(2025, 1, 1) };
            courier.Zones.Add(db.Zones.Find(1)!);
            db.Couriers.Add(courier);
            db.CourierShifts.Add(new CourierShift { CourierId = 1, ShiftId = 1, ShiftDate = new DateOnly(2026, 12, 9) });
            db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, Status = "Packed" });
            db.SaveChanges();
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services.AddScoped(_ => TestDb.Create(name));
        services.AddScoped<ICourierAssignmentService, CourierAssignmentService>();
        services.AddScoped<IOrderStateMachine, OrderStateMachine>();
        services.AddScoped<INotificationService, NullNotificationService>();
        services.AddScoped<IWebhookDispatcher, NullWebhookDispatcher>();
        var sp = services.BuildServiceProvider();
        var retry = new UnassignedRetryService(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<UnassignedRetryService>.Instance);

        // Kurye çevrimdışı: atanamaz, sipariş "Atama bekliyor" olarak kalır.
        Assert.Equal(0, await retry.RunOnceAsync(CancellationToken.None));
        using (var db = TestDb.Create(name))
        {
            Assert.Equal("Packed", db.Orders.Select(o => o.OrderStatus.Code).Single());
            Assert.Null(db.Deliveries.Single().CourierId);
            Assert.Empty(db.DeliveryEvents); // hiç olay yazılmadı
        }

        // Kurye müsait oldu: bir sonraki tur atar.
        using (var db = TestDb.Create(name)) { db.Couriers.Single().Status = "Available"; db.SaveChanges(); }
        Assert.Equal(1, await retry.RunOnceAsync(CancellationToken.None));
        using (var db = TestDb.Create(name))
        {
            Assert.Equal("Assigned", db.Orders.Select(o => o.OrderStatus.Code).Single());
            Assert.Equal(1, db.Deliveries.Single().CourierId);
            var ev = Assert.Single(db.DeliveryEvents.ToList());
            Assert.Equal("System", ev.CreatedBy);
        }
    }
}
