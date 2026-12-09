using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class OrderStateMachineTests
{
    private static OrderStateMachine Machine(KuryeOpsDbContext db, ICourierAssignmentService? assignment = null) =>
        new(db, assignment ?? new NoCourier(), new NullNotificationService(), new NullWebhookDispatcher(),
            TimeProvider.System, NullLogger<OrderStateMachine>.Instance);

    private static string StatusOf(KuryeOpsDbContext db, int orderId) =>
        db.Orders.Where(o => o.OrderId == orderId).Select(o => o.OrderStatus.Code).Single();

    [Fact]
    public async Task Courier_Cannot_Prepare_Order()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db);

        var result = await Machine(db).TransitionAsync(s.OrderId, "Preparing", "Courier", "u-courier", null);

        Assert.False(result.Ok);
        Assert.Equal("Bu işlem için yetkiniz yok.", result.Error);
        Assert.Equal("Created", StatusOf(db, s.OrderId));
        Assert.Equal(0, db.DeliveryEvents.Count());
    }

    [Fact]
    public async Task MerchantStaff_Can_Move_Created_To_Preparing()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db);

        var result = await Machine(db).TransitionAsync(s.OrderId, "Preparing", "MerchantStaff", "u-store", null);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("Preparing", result.NewStatusCode);
        Assert.Equal("Preparing", StatusOf(db, s.OrderId));
        Assert.Equal("Preparing", db.Deliveries.Single(d => d.OrderId == s.OrderId).Status);
    }

    [Fact]
    public async Task Cannot_Go_Delivered_To_Preparing()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, status: "Delivered");

        var result = await Machine(db).TransitionAsync(s.OrderId, "Preparing", "Admin", "u-admin", null);

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Equal("Delivered", StatusOf(db, s.OrderId));
        Assert.Equal(0, db.DeliveryEvents.Count());
    }

    [Fact]
    public async Task Transition_Writes_DeliveryEvent_With_Actor_And_Note()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db);

        await Machine(db).TransitionAsync(s.OrderId, "Preparing", "MerchantStaff", "u-store", "Raf B3'ten alındı");

        var ev = Assert.Single(db.DeliveryEvents.ToList());
        Assert.Equal("Created", ev.OldStatus);
        Assert.Equal("Preparing", ev.NewStatus);
        Assert.Equal("u-store", ev.CreatedBy);
        Assert.Equal("Raf B3'ten alındı", ev.Note);
    }

    [Fact]
    public async Task Concurrent_Same_Transition_Only_One_Wins()
    {
        var name = Guid.NewGuid().ToString("N");
        using (var seed = TestDb.Create(name)) TestDb.SeedOrderScenario(seed);

        using var dbA = TestDb.Create(name);
        using var dbB = TestDb.Create(name);
        // B siparişi A'dan önce okumuş olsun: B'nin elindeki kopya hâlâ "Created".
        _ = dbB.Orders.Single(o => o.OrderId == 1);

        var first = await Machine(dbA).TransitionAsync(1, "Preparing", "MerchantStaff", "u-a", null);
        var second = await Machine(dbB).TransitionAsync(1, "Preparing", "Dispatcher", "u-b", null);

        Assert.True(first.Ok, first.Error);
        Assert.False(second.Ok);
        Assert.True(second.Conflict);
        using var check = TestDb.Create(name);
        Assert.Single(check.DeliveryEvents.Where(e => e.NewStatus == "Preparing").ToList());
    }

    [Fact]
    public async Task Packed_Triggers_Auto_Assignment_As_System()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, status: "Preparing");
        db.Couriers.Add(new Courier { CourierId = 7, FullName = "Emre Kaya", Phone = "0532", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.SaveChanges();

        var result = await Machine(db, new FixedCourier(db, 7)).TransitionAsync(s.OrderId, "Packed", "MerchantStaff", "u-store", null);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("Assigned", result.NewStatusCode);
        Assert.Equal("Assigned", StatusOf(db, s.OrderId));
        var delivery = db.Deliveries.Single(d => d.OrderId == s.OrderId);
        Assert.Equal(7, delivery.CourierId);
        Assert.Contains(db.DeliveryEvents.ToList(), e => e.NewStatus == "Assigned" && e.CreatedBy == "System");
    }

    [Fact]
    public async Task Packed_Stays_Packed_When_No_Courier()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, status: "Preparing");

        var result = await Machine(db).TransitionAsync(s.OrderId, "Packed", "MerchantStaff", "u-store", null);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("Packed", result.NewStatusCode);
        Assert.Equal("Packed", StatusOf(db, s.OrderId));
    }

    [Fact]
    public async Task AllowedNext_Is_Filtered_By_Role()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db);

        var staff = await Machine(db).AllowedNextAsync(s.OrderId, "MerchantStaff");
        var courier = await Machine(db).AllowedNextAsync(s.OrderId, "Courier");

        Assert.Equal(["Cancelled", "Preparing"], staff.Order().ToArray());
        Assert.Empty(courier);
    }

    private sealed class NoCourier : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    /// <summary>Gerçek atama servisi gibi teslimat satırına kuryeyi yazar.</summary>
    private sealed class FixedCourier(KuryeOpsDbContext db, int courierId) : ICourierAssignmentService
    {
        public async Task<int?> AssignAsync(int orderId, CancellationToken ct = default)
        {
            db.Deliveries.Single(d => d.OrderId == orderId).CourierId = courierId;
            await db.SaveChangesAsync(ct);
            return courierId;
        }
    }

    [Fact]
    public async Task Failed_To_Returned_Creates_One_Return_Request()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Failed");
        db.FailureReasons.Add(new FailureReason { FailureReasonId = 1, ReasonName = "Alıcı adreste yok" });
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, CourierId = null, Status = "Failed", FailureReasonId = 1, Note = "Kapı açılmadı" });
        db.SaveChanges();

        var result = await Machine(db).TransitionAsync(1, "Returned", Roles.Dispatcher, "disp-1", null);

        Assert.True(result.Ok, result.Error);
        var request = db.ReturnRequests.Single();
        Assert.Equal(1, request.OrderId);
        Assert.Equal(1, request.CustomerId);
        Assert.Equal("Pending", request.Status);
        Assert.Equal("Teslim edilemedi: Alıcı adreste yok (Kapı açılmadı)", request.Reason);
    }
}
