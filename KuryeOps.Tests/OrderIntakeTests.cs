using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class OrderIntakeTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));

    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    private static OrderIntakeService Service(KuryeOpsDbContext db)
    {
        var machine = new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(),
            Clock, NullLogger<OrderStateMachine>.Instance);
        return new OrderIntakeService(db, machine, new NullNotificationService(), new NullWebhookDispatcher(),
            new Links(), Clock, NullLogger<OrderIntakeService>.Instance);
    }

    private sealed class NoAssign : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    private static CreateOrderRequest Request(string phone = "0532 111 22 33") => new()
    {
        ExternalRef = "SHOP-1001",
        Customer = new CustomerInput { Name = "Mert Aydın", Phone = phone, Email = "mert@ornek.com" },
        Dropoff = new DropoffInput { Address = "Caferağa Mah., Moda Cd. No: 10, Kadıköy", Lat = 40.9880m, Lng = 29.0260m },
        Items = [new ItemInput { Sku = "KIT-001", Name = "Roman", Quantity = 2 }],
        WeightKg = 0.8m,
        ServiceLevel = "express"
    };

    private static KuryeOpsDbContext Seeded()
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Başka Mağaza", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        db.SaveChanges();
        return db;
    }

    private sealed class RecordingRealtime : KuryeOps.Web.Services.Realtime.IRealtimePublisher
    {
        public List<(int? Merchant, string OrderNo, string Status)> Orders { get; } = [];
        public Task OrderChangedAsync(int? merchantId, string orderNo, string status, string? trackingToken, CancellationToken ct = default)
        { Orders.Add((merchantId, orderNo, status)); return Task.CompletedTask; }
        public Task CourierMovedAsync(int courierId, IReadOnlyCollection<string> trackingTokens, CancellationToken ct = default) => Task.CompletedTask;
        public Task SlaChangedAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task New_Order_Publishes_To_Hub_Once()
    {
        using var db = Seeded();
        var realtime = new RecordingRealtime();
        var machine = new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(),
            Clock, NullLogger<OrderStateMachine>.Instance, realtime);
        var service = new OrderIntakeService(db, machine, new NullNotificationService(), new NullWebhookDispatcher(),
            new Links(), Clock, NullLogger<OrderIntakeService>.Instance, realtime);

        var first = await service.CreateAsync(1, Request(), "idem-rt");
        var again = await service.CreateAsync(1, Request(), "idem-rt");

        Assert.True(again.Duplicate);
        var sent = Assert.Single(realtime.Orders);   // aynı Idempotency-Key ikinci kez yayınlanmaz
        Assert.Equal((1, first.OrderNo, "Created"), sent);
    }

    [Fact]
    public async Task Creates_Order_With_Tracking_Token_And_Created_Status()
    {
        using var db = Seeded();

        var result = await Service(db).CreateAsync(1, Request(), "idem-1");

        Assert.False(result.Duplicate);
        Assert.Equal("Created", result.Status);
        Assert.StartsWith("KO-", result.OrderNo);
        Assert.Equal(Clock.GetLocalNow().DateTime.AddMinutes(30), result.PromisedAt);
        var order = db.Orders.Single(o => o.OrderNo == result.OrderNo);
        Assert.True(order.TrackingToken.Length >= 24);
        Assert.Equal("http://test/t/" + order.TrackingToken, result.TrackingUrl);
        Assert.Equal("SHOP-1001", order.ExternalRef);
        Assert.Equal(1, order.MerchantId);
        Assert.Equal(2, db.OrderItems.Single(i => i.OrderId == order.OrderId).Quantity);
        var ev = Assert.Single(db.DeliveryEvents.Where(e => e.Delivery.OrderId == order.OrderId).ToList());
        Assert.Equal("Created", ev.NewStatus);
        Assert.Null(ev.OldStatus);
    }

    [Fact]
    public async Task Same_IdempotencyKey_Returns_Same_Order_Duplicate_True()
    {
        using var db = Seeded();
        var service = Service(db);

        var first = await service.CreateAsync(1, Request(), "idem-42");
        var second = await service.CreateAsync(1, Request(), "idem-42");

        Assert.True(second.Duplicate);
        Assert.Equal(first.OrderNo, second.OrderNo);
        Assert.Equal(first.TrackingUrl, second.TrackingUrl);
        Assert.Equal(2, db.Orders.Count()); // senaryodaki 1 + yeni 1
    }

    [Fact]
    public async Task Same_IdempotencyKey_From_Other_Merchant_Creates_New_Order()
    {
        using var db = Seeded();
        var service = Service(db);

        var a = await service.CreateAsync(1, Request(), "ortak-anahtar");
        var b = await service.CreateAsync(2, Request(), "ortak-anahtar");

        Assert.False(b.Duplicate);
        Assert.NotEqual(a.OrderNo, b.OrderNo);
    }

    [Fact]
    public async Task PromisedAt_Has_Whole_Seconds_So_Duplicate_Response_Matches()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0).AddMilliseconds(549));
        var machine = new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(), clock, NullLogger<OrderStateMachine>.Instance);
        var service = new OrderIntakeService(db, machine, new NullNotificationService(), new NullWebhookDispatcher(), new Links(), clock, NullLogger<OrderIntakeService>.Instance);

        var result = await service.CreateAsync(1, Request(), "ms");

        Assert.Equal(new DateTime(2026, 12, 9, 10, 30, 0), result.PromisedAt);
    }

    [Fact]
    public async Task Reuses_Customer_By_Phone_Without_UserId()
    {
        using var db = Seeded();
        var service = Service(db);

        await service.CreateAsync(1, Request(phone: "0532 111 22 33"), null);
        await service.CreateAsync(1, Request(phone: "05321112233"), null);

        var customers = db.Customers.Where(c => c.FullName == "Mert Aydın").ToList();
        var customer = Assert.Single(customers);
        Assert.Null(customer.UserId);
    }

    [Fact]
    public async Task Order_keeps_its_own_recipient_phone_when_customer_matched_by_email()
    {
        using var db = Seeded();
        db.Customers.Add(new Customer { CustomerId = 8, FullName = "Mert Aydın", Phone = "05440000000", Email = "mert@ornek.com",
            CustomerType = "Individual", CreatedAt = new DateTime(2026, 12, 1) });
        db.SaveChanges();

        var created = await Service(db).CreateAsync(1, Request(phone: "0532 111 22 33"), null);

        var order = db.Orders.Single(o => o.OrderNo == created.OrderNo);
        Assert.Equal(8, order.CustomerId);                       // e-postayla aynı müşteri
        Assert.Equal("05440000000", db.Customers.Single(c => c.CustomerId == 8).Phone);   // müşteri kartı değişmez
        Assert.Equal("05321112233", order.RecipientPhone);       // siparişte verilen telefon saklanır
    }

    [Fact]
    public async Task Does_Not_Match_Portal_Account_By_Email()
    {
        using var db = Seeded();
        db.Customers.Add(new Customer { CustomerId = 7, UserId = "portal-user", FullName = "Mert Aydın (portal)", Phone = "05440000000",
            Email = "mert@ornek.com", CustomerType = "Individual", CreatedAt = DateTime.Now });
        db.SaveChanges();

        var created = await Service(db).CreateAsync(1, Request(phone: "0532 111 22 33"), null);

        var order = db.Orders.Single(o => o.OrderNo == created.OrderNo);
        Assert.NotEqual(7, order.CustomerId);                       // mağaza siparişi portal hesabına düşmez
        var customer = db.Customers.Single(c => c.CustomerId == order.CustomerId);
        Assert.Null(customer.UserId);
        Assert.Null(customer.Email);                                // e-posta benzersiz: portal hesabında kayıtlı
    }

    [Fact]
    public async Task Other_Merchant_Cannot_Read_Order()
    {
        using var db = Seeded();
        var service = Service(db);
        var created = await service.CreateAsync(1, Request(), null);

        Assert.NotNull(await service.GetAsync(1, created.OrderNo));
        Assert.Null(await service.GetAsync(2, created.OrderNo));
        Assert.Null(await service.GetAsync(1, "KO-YOK"));
        Assert.Null(await service.CancelAsync(2, created.OrderNo, "deneme"));
    }

    [Fact]
    public async Task Rejects_Missing_Items()
    {
        using var db = Seeded();
        var request = Request();
        request.Items = [];

        var ex = await Assert.ThrowsAsync<OrderValidationException>(() => Service(db).CreateAsync(1, request, null));

        Assert.Contains("En az bir ürün gönderilmelidir.", ex.Errors.SelectMany(e => e.Value));
        Assert.Equal(1, db.Orders.Count());
    }

    [Fact]
    public async Task Cancel_Moves_Created_Order_To_Cancelled()
    {
        using var db = Seeded();
        var service = Service(db);
        var created = await service.CreateAsync(1, Request(), null);

        var result = await service.CancelAsync(1, created.OrderNo, "Müşteri vazgeçti");

        Assert.NotNull(result);
        Assert.True(result.Ok, result.Error);
        Assert.Equal("Cancelled", (await service.GetAsync(1, created.OrderNo))!.Status);
    }

    // ---------- kupon ----------

    private static void SeedCoupons(KuryeOpsDbContext db)
    {
        var today = DateOnly.FromDateTime(Clock.GetLocalNow().DateTime);
        db.PricingRules.Add(new PricingRule { PricingRuleId = 1, RuleName = "Standart", BaseFee = 40, PerKmFee = 0, PerKgFee = 0, MinFee = 40, IsActive = true });
        db.Coupons.AddRange(
            new Coupon { CouponId = 1, Code = "HOSGELDIN", DiscountType = "Amount", DiscountValue = 15, ValidFrom = today.AddDays(-1), ValidTo = today.AddDays(10), MaxUses = 5, UsedCount = 0, IsActive = true },
            new Coupon { CouponId = 2, Code = "YARI", DiscountType = "Percent", DiscountValue = 50, ValidFrom = today, ValidTo = today, MaxUses = 5, UsedCount = 0, IsActive = true },
            new Coupon { CouponId = 3, Code = "ESKI", DiscountType = "Amount", DiscountValue = 10, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(-1), MaxUses = 5, UsedCount = 0, IsActive = true },
            new Coupon { CouponId = 4, Code = "DOLU", DiscountType = "Amount", DiscountValue = 10, ValidFrom = today, ValidTo = today, MaxUses = 2, UsedCount = 2, IsActive = true },
            new Coupon { CouponId = 5, Code = "KAPALI", DiscountType = "Amount", DiscountValue = 10, ValidFrom = today, ValidTo = today, MaxUses = 2, UsedCount = 0, IsActive = false },
            new Coupon { CouponId = 6, Code = "BUYUK", DiscountType = "Amount", DiscountValue = 500, ValidFrom = today, ValidTo = today, MaxUses = 2, UsedCount = 0, IsActive = true });
        db.SaveChanges();
    }

    [Theory]
    [InlineData("HOSGELDIN", 15, 1)]
    [InlineData("yari", 20, 2)]          // büyük/küçük harf duyarsız, %50
    [InlineData(" BUYUK ", 40, 6)]       // indirim ücreti aşamaz
    public async Task Coupon_Reduces_Fee(string code, decimal expectedDiscount, int couponId)
    {
        using var db = Seeded();
        SeedCoupons(db);
        var req = Request();
        req.CouponCode = code;

        var result = await Service(db).CreateAsync(1, req, null);

        var order = db.Orders.Single(o => o.OrderNo == result.OrderNo);
        Assert.Equal(40m, order.DeliveryFee);
        Assert.Equal(expectedDiscount, order.DiscountAmount);
        Assert.Equal(40m - expectedDiscount, order.TotalAmount);
        Assert.Equal(couponId, order.CouponId);
        Assert.Equal(1, db.Coupons.Single(c => c.CouponId == couponId).UsedCount);
    }

    [Theory]
    [InlineData("ESKI", "Kuponun süresi dolmuş.")]
    [InlineData("DOLU", "Kuponun kullanım hakkı dolmuş.")]
    [InlineData("KAPALI", "Kupon geçerli değil.")]
    [InlineData("YOK", "Kupon geçerli değil.")]
    public async Task Expired_Coupon_Rejected(string code, string message)
    {
        using var db = Seeded();
        SeedCoupons(db);
        var req = Request();
        req.CouponCode = code;
        var before = db.Orders.Count();

        var ex = await Assert.ThrowsAsync<OrderValidationException>(() => Service(db).CreateAsync(1, req, null));

        Assert.Equal([message], ex.Errors["CouponCode"]);
        Assert.Equal(before, db.Orders.Count());
        Assert.All(db.Coupons.Where(c => c.Code != "DOLU"), c => Assert.Equal(0, c.UsedCount));
    }

    [Fact]
    public async Task No_Coupon_Keeps_Total_Equal_To_Fee()
    {
        using var db = Seeded();
        SeedCoupons(db);

        var result = await Service(db).CreateAsync(1, Request(), null);

        var order = db.Orders.Single(o => o.OrderNo == result.OrderNo);
        Assert.Equal(0m, order.DiscountAmount);
        Assert.Equal(order.DeliveryFee, order.TotalAmount);
        Assert.Null(order.CouponId);
    }
}
