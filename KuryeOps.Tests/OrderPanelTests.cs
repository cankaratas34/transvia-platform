using System.Security.Claims;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class OrderPanelTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));

    private sealed class NoAssign : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    private static OrderPanelService Service(KuryeOpsDbContext db) =>
        new(db, new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(), Clock, NullLogger<OrderStateMachine>.Instance), Clock);

    private static readonly PanelScope Dispatcher = new("Dispatcher", null);
    private static readonly PanelScope Shop1 = new("MerchantStaff", 1);
    private static readonly PanelScope Shop2 = new("MerchantStaff", 2);

    /// <summary>Senaryo siparişi (mağaza 1) + mağaza 2'nin bir siparişi + iki kurye.</summary>
    private static KuryeOpsDbContext Seeded(string status = "Packed")
    {
        var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, status);
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Başka Mağaza", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        db.Orders.Add(new Order
        {
            OrderId = 2, OrderNo = "KO-2", CustomerId = s.CustomerId, MerchantId = 2, DeliveryAddressId = s.AddressId, PackageTypeId = 1,
            SlaPolicyId = 1, OrderStatusId = TestDb.StatusId(db, "Created"), WeightKg = 1, DistanceKm = 1, DeliveryFee = 1, TotalAmount = 1,
            CreatedAt = Clock.GetLocalNow().DateTime, TrackingToken = new string('c', 64), RowVersion = new byte[8]
        });
        db.Couriers.AddRange(
            new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) },
            new Courier { CourierId = 2, FullName = "Ayşe Demir", Phone = "2", MaxActiveOrders = 4, Status = "Available", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = s.OrderId, Status = status });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task MerchantStaff_Lists_Only_Own_Merchant()
    {
        using var db = Seeded();
        var service = Service(db);

        Assert.Equal(["KO-1"], (await service.ListAsync(Shop1, null, default)).Select(o => o.OrderNo));
        Assert.Equal(["KO-2"], (await service.ListAsync(Shop2, null, default)).Select(o => o.OrderNo));
        Assert.Equal(2, (await service.ListAsync(Dispatcher, null, default)).Count);
    }

    [Fact]
    public async Task Detail_Lists_Order_Items()
    {
        using var db = Seeded();
        db.OrderItems.AddRange(
            new OrderItem { OrderId = 1, ItemName = "Roman", Quantity = 2, UnitPrice = 120 },
            new OrderItem { OrderId = 2, ItemName = "Başka", Quantity = 1, UnitPrice = 5 });
        db.SaveChanges();

        var detail = await Service(db).DetailAsync(Shop1, 1, default);

        var item = Assert.Single(detail!.Items);
        Assert.Equal(("Roman", 2, 240m), (item.Name, item.Quantity, item.LineTotal));
    }

    [Fact]
    public async Task Other_Merchant_Detail_And_Actions_Return_Null()
    {
        using var db = Seeded();
        var service = Service(db);

        Assert.Null(await service.DetailAsync(Shop2, 1, default));
        Assert.Null(await service.AdvanceAsync(Shop2, 1, "Cancelled", "u", default));
        Assert.Equal("Packed", db.Orders.Where(o => o.OrderId == 1).Select(o => o.OrderStatus.Code).Single());
        Assert.NotNull(await service.DetailAsync(Shop1, 1, default));
    }

    [Fact]
    public async Task Packed_Without_Courier_Is_Waiting_Assignment()
    {
        using var db = Seeded();

        var row = (await Service(db).ListAsync(Dispatcher, null, default)).Single(o => o.OrderNo == "KO-1");

        Assert.True(row.WaitingAssignment);
        Assert.Null(row.CourierName);
    }

    [Fact]
    public async Task Detail_Next_Statuses_Follow_Role()
    {
        using var db = Seeded("Created");
        var service = Service(db);

        var shop = await service.DetailAsync(Shop1, 1, default);
        Assert.Equal(["Preparing", "Cancelled"], shop!.NextStatuses.Select(n => n.Code));
        Assert.False(shop.CanAssign);
        Assert.False((await service.DetailAsync(Dispatcher, 1, default))!.CanAssign); // "Alındı"da atama yok
    }

    [Fact]
    public async Task Packed_Detail_Offers_Assignment_Only_To_Dispatcher()
    {
        using var db = Seeded("Packed");
        var service = Service(db);

        var dispatcher = await service.DetailAsync(Dispatcher, 1, default);
        Assert.True(dispatcher!.CanAssign);
        Assert.Equal(2, dispatcher.Couriers.Count);
        Assert.DoesNotContain(dispatcher.NextStatuses, n => n.Code == "Assigned");
        Assert.False((await service.DetailAsync(Shop1, 1, default))!.CanAssign);
    }

    [Fact]
    public async Task Manual_Assign_Moves_Packed_To_Assigned_With_Chosen_Courier()
    {
        using var db = Seeded();

        var result = await Service(db).AssignAsync(Dispatcher, 1, 2, "kargo", default);

        Assert.True(result!.Ok, result.Error);
        Assert.Equal("Assigned", db.Orders.Where(o => o.OrderId == 1).Select(o => o.OrderStatus.Code).Single());
        Assert.Equal(2, db.Deliveries.Single(d => d.OrderId == 1).CourierId);
        Assert.Equal("Busy", db.Couriers.Single(c => c.CourierId == 2).Status);
    }

    [Fact]
    public async Task Reassign_Changes_Courier_When_Assigned_And_Writes_Event()
    {
        using var db = Seeded();
        var service = Service(db);
        await service.AssignAsync(Dispatcher, 1, 1, "kargo", default);

        var result = await service.AssignAsync(Dispatcher, 1, 2, "kargo", default);

        Assert.True(result!.Ok, result.Error);
        Assert.Equal(2, db.Deliveries.Single(d => d.OrderId == 1).CourierId);
        Assert.Equal("Available", db.Couriers.Single(c => c.CourierId == 1).Status);
        Assert.Contains(db.DeliveryEvents.ToList(), e => e.OldStatus == "Assigned" && e.NewStatus == "Assigned" && e.Note!.Contains("Ayşe Demir"));
    }

    [Fact]
    public async Task MerchantStaff_Cannot_Assign()
    {
        using var db = Seeded();

        var result = await Service(db).AssignAsync(Shop1, 1, 2, "magaza", default);

        Assert.False(result!.Ok);
        Assert.Null(db.Deliveries.Single(d => d.OrderId == 1).CourierId);
    }

    [Fact]
    public async Task Assign_In_Wrong_Stage_Is_Conflict()
    {
        using var db = Seeded("Created");

        var result = await Service(db).AssignAsync(Dispatcher, 1, 2, "kargo", default);

        Assert.False(result!.Ok);
        Assert.True(result.Conflict);
    }

    [Theory]
    [InlineData(new[] { "Admin", "MerchantStaff" }, "1", "Admin", null)]
    [InlineData(new[] { "Dispatcher" }, null, "Dispatcher", null)]
    [InlineData(new[] { "MerchantStaff" }, "7", "MerchantStaff", 7)]
    [InlineData(new[] { "MerchantStaff" }, null, "MerchantStaff", 0)]   // mağazası olmayan personel hiçbir şey görmez
    public void Scope_From_User(string[] roles, string? merchantClaim, string role, int? merchantId)
    {
        var claims = roles.Select(r => new Claim(ClaimTypes.Role, r)).ToList();
        if (merchantClaim is not null) claims.Add(new Claim("merchant_id", merchantClaim));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        var scope = PanelScope.For(user);

        Assert.Equal(role, scope!.ActorRole);
        Assert.Equal(merchantId, scope.MerchantId);
    }
}
