using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Site;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Reschedule;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Reschedule;

/// <summary>A10: teslimatı yeniden planlama iş kuralları (KO-30419 / KO-30757 kullanılmaz).</summary>
public class RescheduleServiceTests
{
    // 18 Aralık 2026 09:00 UTC = 12:00 İstanbul.
    private static readonly DateTime Noon = new(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 18);

    private sealed class Fixture
    {
        public required KuryeOpsDbContext Db { get; init; }
        public required UtcFixedTime Clock { get; init; }
        public required FakeUserDirectory Users { get; init; }
        public required RecordingRealtime Realtime { get; init; }
        public required RescheduleService Service { get; init; }
    }

    private static Fixture Create(string status = "OnTheWay", DateTime? now = null, string? dbName = null)
    {
        var db = TestDb.Create(dbName);
        TestDb.SeedOrderScenario(db, status);
        var order = db.Orders.Single();
        order.OrderNo = "KO-69990";
        db.Couriers.Add(new Courier { CourierId = 7, UserId = "kurye-user-7", FullName = "Test Kurye", Phone = "05000000007", MaxActiveOrders = 3, Status = "Busy", HireDate = new DateOnly(2025, 1, 1), IsActive = true });
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = order.OrderId, CourierId = 7, Status = "OnTheWay" });
        db.SaveChanges();
        var clock = new UtcFixedTime(now ?? Noon);
        var users = new FakeUserDirectory();
        users.Managers[1] = ["yonetici-1"];
        var realtime = new RecordingRealtime();
        var notifier = new RescheduleNotifier(db, users, realtime, clock);
        return new Fixture { Db = db, Clock = clock, Users = users, Realtime = realtime,
            Service = new RescheduleService(db, new RescheduleLockout(clock), notifier, clock, new InMemoryRescheduleClaim(db)) };
    }

    private static readonly RescheduleActor Admin = new("admin@transvia.example", SeesAll: true, MerchantId: null);
    private static readonly RescheduleActor OwnStaff = new("personel@moda.example", SeesAll: false, MerchantId: 1);
    private static readonly RescheduleActor OtherStaff = new("personel@baska.example", SeesAll: false, MerchantId: 2);

    [Theory, InlineData(null), InlineData(""), InlineData("   ")]
    public async Task Empty_number_is_empty(string? number)
    {
        var f = Create();
        Assert.Equal(RescheduleLookup.Empty, await f.Service.FindAsync(number));
    }

    [Fact]
    public async Task Lowercase_number_with_spaces_is_found()
    {
        var f = Create();
        Assert.Equal(RescheduleLookup.Found, await f.Service.FindAsync("  ko-69990 "));
        Assert.Equal(RescheduleLookup.NotFound, await f.Service.FindAsync("KO-00000"));
    }

    [Theory, InlineData("Delivered"), InlineData("Cancelled"), InlineData("Returned")]
    public async Task Final_orders_are_not_eligible(string status)
    {
        var f = Create(status);
        Assert.Equal(RescheduleLookup.NotEligible, await f.Service.FindAsync("KO-69990"));
        Assert.Equal(RescheduleLookup.NotEligible, (await f.Service.VerifyAsync("KO-69990", "0001")).Result);
    }

    [Fact]
    public async Task Correct_last4_verifies_wrong_fails()
    {
        var f = Create();
        Assert.Equal(RescheduleLookup.Mismatch, (await f.Service.VerifyAsync("KO-69990", "9999")).Result);
        var ok = await f.Service.VerifyAsync("KO-69990", "0001");
        Assert.Equal(RescheduleLookup.Found, ok.Result);
        Assert.Equal("KO-69990", ok.Ticket!.OrderNo);
    }

    [Fact]
    public async Task Order_recipient_phone_is_checked_before_customer_card()
    {
        var f = Create();   // müşteri kartı 05330000001
        var order = await f.Db.Orders.SingleAsync();
        order.RecipientPhone = "0533 444 55 66";
        await f.Db.SaveChangesAsync();
        Assert.Equal(RescheduleLookup.Mismatch, (await f.Service.VerifyAsync("KO-69990", "0001")).Result);
        Assert.Equal(RescheduleLookup.Found, (await f.Service.VerifyAsync("KO-69990", "5566")).Result);
    }

    [Fact]
    public async Task Customer_card_phone_used_when_order_has_no_recipient_phone()
    {
        var f = Create();
        Assert.Null((await f.Db.Orders.SingleAsync()).RecipientPhone);
        Assert.Equal(RescheduleLookup.Found, (await f.Service.VerifyAsync("KO-69990", "0001")).Result);
    }

    [Fact]
    public async Task Unknown_order_and_wrong_phone_are_indistinguishable_to_caller()
    {
        var f = Create();
        Assert.Equal(RescheduleLookup.Mismatch, (await f.Service.VerifyAsync("KO-00000", "0001")).Result);
    }

    [Fact]
    public async Task Five_wrong_attempts_lock_for_15_minutes_then_unlock()
    {
        var f = Create();
        for (var i = 0; i < 5; i++) await f.Service.VerifyAsync("KO-69990", "1111");
        Assert.Equal(RescheduleLookup.Locked, (await f.Service.VerifyAsync("KO-69990", "0001")).Result);
        f.Clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(RescheduleLookup.Locked, (await f.Service.VerifyAsync("KO-69990", "0001")).Result);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(RescheduleLookup.Found, (await f.Service.VerifyAsync("KO-69990", "0001")).Result);
    }

    [Fact]
    public async Task Past_date_rejected()
    {
        var f = Create();
        Assert.Equal(RescheduleCreateResult.InvalidDate, await f.Service.CreateAsync(1, Today.AddDays(-1), "15:00-18:00", "not_home", null));
    }

    [Fact]
    public async Task Eight_days_ahead_rejected_seven_accepted()
    {
        var f = Create();
        Assert.Equal(RescheduleCreateResult.InvalidDate, await f.Service.CreateAsync(1, Today.AddDays(8), "09:00-12:00", "other_day", null));
        Assert.Equal(RescheduleCreateResult.Created, await f.Service.CreateAsync(1, Today.AddDays(7), "09:00-12:00", "other_day", null));
    }

    [Fact]
    public async Task Today_window_already_started_is_rejected()
    {
        var f = Create();   // İstanbul 12:00
        Assert.Equal(RescheduleCreateResult.InvalidWindow, await f.Service.CreateAsync(1, Today, "09:00-12:00", "not_home", null));
        Assert.Equal(RescheduleCreateResult.InvalidWindow, await f.Service.CreateAsync(1, Today, "08:00-10:00", "not_home", null));
        Assert.Equal(RescheduleCreateResult.Created, await f.Service.CreateAsync(1, Today, "15:00-18:00", "not_home", null));
    }

    [Fact]
    public async Task Istanbul_midnight_boundary()
    {
        // 18 Aralık 21:30 UTC = 19 Aralık 00:30 İstanbul: "bugün" 19 Aralık, 18 Aralık geçmiş sayılır.
        var f = Create(now: new DateTime(2026, 12, 18, 21, 30, 0, DateTimeKind.Utc));
        Assert.Equal(RescheduleCreateResult.InvalidDate, await f.Service.CreateAsync(1, Today, "18:00-21:00", "not_home", null));
        Assert.Equal(RescheduleCreateResult.InvalidDate, await f.Service.CreateAsync(1, Today.AddDays(9), "09:00-12:00", "not_home", null));
        Assert.Equal(RescheduleCreateResult.Created, await f.Service.CreateAsync(1, Today.AddDays(8), "09:00-12:00", "not_home", null));
        Assert.Equal(new DateOnly(2026, 12, 19), RescheduleRules.TodayIstanbul(f.Clock));
    }

    [Fact]
    public async Task Invalid_reason_or_window_rejected()
    {
        var f = Create();
        Assert.Equal(RescheduleCreateResult.InvalidWindow, await f.Service.CreateAsync(1, Today.AddDays(1), "03:00-04:00", "not_home", null));
        Assert.Equal(RescheduleCreateResult.InvalidReason, await f.Service.CreateAsync(1, Today.AddDays(1), "09:00-12:00", "uzaylilar", null));
    }

    [Fact]
    public async Task Second_pending_request_rejected()
    {
        var f = Create();
        Assert.Equal(RescheduleCreateResult.Created, await f.Service.CreateAsync(1, Today.AddDays(1), "09:00-12:00", "not_home", null));
        Assert.Equal(RescheduleCreateResult.AlreadyPending, await f.Service.CreateAsync(1, Today.AddDays(2), "12:00-15:00", "other_day", null));
        Assert.Equal(1, await f.Db.DeliveryRescheduleRequests.CountAsync());
    }

    [Fact]
    public async Task Approve_updates_promised_at_and_adds_history_event()
    {
        var f = Create();
        await f.Service.CreateAsync(1, Today.AddDays(1), "15:00-18:00", "not_home", "Kapıcıya bırakmayın");
        var id = (await f.Db.DeliveryRescheduleRequests.SingleAsync()).DeliveryRescheduleRequestId;
        Assert.Equal(RescheduleDecision.Done, await f.Service.DecideAsync(id, approve: true, null, Admin));
        var order = await f.Db.Orders.SingleAsync();
        // Sipariş alanı (PromisedAt, DeliveryEvents, Notifications) yerel saat tutar (OrderIntakeService ile aynı): 19 Aralık 18:00.
        Assert.Equal(new DateTime(2026, 12, 19, 18, 0, 0), order.PromisedAt);
        var req = await f.Db.DeliveryRescheduleRequests.SingleAsync();
        Assert.Equal(("Approved", "admin@transvia.example"), (req.Status, req.DecidedBy));
        var ev = await f.Db.DeliveryEvents.SingleAsync();
        Assert.Contains("yeniden planlandı", ev.Note);
        Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0), ev.CreatedAt);   // 09:00 UTC = 12:00 yerel
        Assert.All(await f.Db.Notifications.ToListAsync(), n => Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0), n.CreatedAt));
        Assert.Equal(RescheduleDecision.AlreadyDecided, await f.Service.DecideAsync(id, approve: false, "geç", Admin));
    }

    [Fact]
    public async Task Reject_stores_reason_and_keeps_promised_at()
    {
        var f = Create();
        var before = (await f.Db.Orders.SingleAsync()).PromisedAt;
        await f.Service.CreateAsync(1, Today.AddDays(1), "18:00-21:00", "other", "Akşam");
        var id = (await f.Db.DeliveryRescheduleRequests.SingleAsync()).DeliveryRescheduleRequestId;
        Assert.Equal(RescheduleDecision.Done, await f.Service.DecideAsync(id, approve: false, "Bu saatte kurye yok", OwnStaff));
        var req = await f.Db.DeliveryRescheduleRequests.SingleAsync();
        Assert.Equal(("Rejected", "Bu saatte kurye yok"), (req.Status, req.RejectReason));
        Assert.Equal(before, (await f.Db.Orders.SingleAsync()).PromisedAt);
        // Reddedildikten sonra yeni talep açılabilir.
        Assert.Equal(RescheduleCreateResult.Created, await f.Service.CreateAsync(1, Today.AddDays(2), "09:00-12:00", "other_day", null));
    }

    [Fact]
    public async Task Each_step_notifies_company_managers_and_assigned_courier()
    {
        var f = Create();
        await f.Service.CreateAsync(1, Today.AddDays(1), "09:00-12:00", "not_home", null);
        var created = await f.Db.Notifications.Where(n => n.Title.Contains("talebi")).Select(n => n.UserId).ToListAsync();
        Assert.Equal(["kurye-user-7", "yonetici-1"], created.Order());
        var id = (await f.Db.DeliveryRescheduleRequests.SingleAsync()).DeliveryRescheduleRequestId;
        await f.Service.DecideAsync(id, approve: true, null, Admin);
        Assert.Equal(4, await f.Db.Notifications.CountAsync());
        Assert.Equal(2, f.Realtime.OrderChanges.Count);
    }

    [Fact]
    public async Task Other_merchant_cannot_list_or_decide()
    {
        var f = Create();
        await f.Service.CreateAsync(1, Today.AddDays(1), "09:00-12:00", "not_home", null);
        var id = (await f.Db.DeliveryRescheduleRequests.SingleAsync()).DeliveryRescheduleRequestId;
        Assert.Empty(await f.Service.ListAsync(OtherStaff, null));
        Assert.Single(await f.Service.ListAsync(OwnStaff, null));
        Assert.Single(await f.Service.ListAsync(Admin, "Pending"));
        Assert.Equal(RescheduleDecision.NotFound, await f.Service.DecideAsync(id, approve: true, null, OtherStaff));
        Assert.Equal("Pending", (await f.Db.DeliveryRescheduleRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task Latest_for_order_shows_status_without_personal_data()
    {
        var f = Create();
        Assert.Null(await f.Service.LatestForOrderAsync(1));
        await f.Service.CreateAsync(1, Today.AddDays(1), "09:00-12:00", "not_home", "Telefonum 0533");
        var row = await f.Service.LatestForOrderAsync(1);
        Assert.Equal("Pending", row!.Status);
        Assert.Equal(Today.AddDays(1), row.RequestedDate);
    }

    // ---- Bağımsız inceleme düzeltmeleri ----------------------------------------------------------------------------

    private static async Task<int> PendingAsync(Fixture f, DateOnly? date = null, string window = "15:00-18:00")
    {
        Assert.Equal(RescheduleCreateResult.Created, await f.Service.CreateAsync(1, date ?? Today.AddDays(1), window, "not_home", null));
        return (await f.Db.DeliveryRescheduleRequests.SingleAsync(r => r.Status == "Pending")).DeliveryRescheduleRequestId;
    }

    [Fact]
    public async Task Concurrent_approve_and_reject_only_one_wins_and_notifies_once()
    {
        var f = Create();
        var id = await PendingAsync(f);
        var before = (await f.Db.Orders.SingleAsync()).PromisedAt;
        var notesBefore = await f.Db.Notifications.CountAsync();
        // Onaylayan talebi "Bekliyor" olarak okudu; tam karar yazılacakken başka biri reddetti.
        var racing = new RacingClaim(new InMemoryRescheduleClaim(f.Db), async () =>
        {
            var other = new InMemoryRescheduleClaim(f.Db);
            Assert.True(await other.TryDecideAsync(id, "Rejected", "Kurye yok", DateTime.UtcNow, "dispatcher@transvia.example", default));
        });
        var approver = new RescheduleService(f.Db, new RescheduleLockout(f.Clock), new RescheduleNotifier(f.Db, f.Users, f.Realtime, f.Clock), f.Clock, racing);

        Assert.Equal(RescheduleDecision.AlreadyDecided, await approver.DecideAsync(id, approve: true, null, Admin));
        var req = await f.Db.DeliveryRescheduleRequests.AsNoTracking().SingleAsync();
        Assert.Equal("Rejected", req.Status);
        Assert.Equal(before, (await f.Db.Orders.AsNoTracking().SingleAsync()).PromisedAt);   // kaybeden siparişe dokunmaz
        Assert.Empty(await f.Db.DeliveryEvents.ToListAsync());
        Assert.Equal(notesBefore, await f.Db.Notifications.CountAsync());                    // kaybeden bildirim göndermez
    }

    [Theory, InlineData("Delivered"), InlineData("Cancelled"), InlineData("Returned")]
    public async Task Approve_refused_when_order_closed_meanwhile(string status)
    {
        var f = Create();
        var id = await PendingAsync(f);
        var before = (await f.Db.Orders.SingleAsync()).PromisedAt;
        var order = await f.Db.Orders.SingleAsync();
        order.OrderStatusId = (await f.Db.OrderStatuses.SingleAsync(s => s.Code == status)).OrderStatusId;
        await f.Db.SaveChangesAsync();

        Assert.Equal(RescheduleDecision.OrderClosed, await f.Service.DecideAsync(id, approve: true, null, Admin));
        Assert.Equal("Pending", (await f.Db.DeliveryRescheduleRequests.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(before, (await f.Db.Orders.AsNoTracking().SingleAsync()).PromisedAt);
        // Ret hâlâ mümkün: bekleyen talep kapatılabilsin.
        Assert.Equal(RescheduleDecision.Done, await f.Service.DecideAsync(id, approve: false, "Sipariş kapandı", Admin));
    }

    [Fact]
    public async Task Approve_refused_when_requested_window_already_over()
    {
        var f = Create();   // İstanbul 18 Aralık 12:00
        var id = await PendingAsync(f, Today, "15:00-18:00");
        f.Clock.Advance(TimeSpan.FromHours(6));   // İstanbul 18:00: pencere bitti
        Assert.Equal(RescheduleDecision.Expired, await f.Service.DecideAsync(id, approve: true, null, Admin));
        Assert.Equal("Pending", (await f.Db.DeliveryRescheduleRequests.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Approve_allowed_while_window_still_open()
    {
        var f = Create();
        var id = await PendingAsync(f, Today, "15:00-18:00");
        f.Clock.Advance(TimeSpan.FromHours(5));   // İstanbul 17:00
        Assert.Equal(RescheduleDecision.Done, await f.Service.DecideAsync(id, approve: true, null, Admin));
    }

    [Fact]
    public void Only_pending_index_violation_counts_as_already_pending()
    {
        var dup = new DbUpdateException("x", new Exception(
            "Cannot insert duplicate key row in object 'dbo.DeliveryRescheduleRequests' with unique index 'UX_DeliveryRescheduleRequests_Pending'."));
        var other = new DbUpdateException("x", new Exception("The INSERT statement conflicted with the FOREIGN KEY constraint."));
        Assert.True(RescheduleService.IsPendingConflict(dup));
        Assert.False(RescheduleService.IsPendingConflict(other));
    }

    [Fact]
    public async Task Other_save_errors_are_logged_and_rethrown()
    {
        var name = Guid.NewGuid().ToString("N");
        var f = Create(dbName: name);
        var logger = new ListLogger<RescheduleService>();
        var throwing = new ThrowingSaveContext(name);
        var service = new RescheduleService(throwing, new RescheduleLockout(f.Clock),
            new RescheduleNotifier(throwing, f.Users, f.Realtime, f.Clock), f.Clock, new InMemoryRescheduleClaim(throwing), logger);
        await Assert.ThrowsAsync<DbUpdateException>(() => service.CreateAsync(1, Today.AddDays(1), "09:00-12:00", "not_home", null));
        Assert.Contains(logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
    }

    [Fact]
    public async Task For_order_filters_in_query_even_with_more_than_500_requests()
    {
        var f = Create();
        var id = await PendingAsync(f);
        Assert.Equal(RescheduleDecision.Done, await f.Service.DecideAsync(id, approve: false, "eski", Admin));
        // Başka siparişlere ait 600 yeni talep: liste sınırı (500) bu siparişin talebini dışarıda bırakmamalı.
        var other = await f.Db.Orders.AsNoTracking().SingleAsync();
        for (var i = 0; i < 600; i++)
        {
            var o = new Order
            {
                OrderNo = $"KO-7{i:0000}", CustomerId = other.CustomerId, DeliveryAddressId = other.DeliveryAddressId, MerchantId = other.MerchantId,
                PackageTypeId = other.PackageTypeId, SlaPolicyId = other.SlaPolicyId, OrderStatusId = other.OrderStatusId,
                CreatedAt = other.CreatedAt, PromisedAt = other.PromisedAt, TrackingToken = $"tok-{i}", RowVersion = new byte[8]
            };
            f.Db.Orders.Add(o);
            f.Db.DeliveryRescheduleRequests.Add(new DeliveryRescheduleRequest
            {
                Order = o, RequestedDate = Today.AddDays(2), WindowStart = new TimeOnly(9, 0), WindowEnd = new TimeOnly(12, 0),
                ReasonCode = "other", Status = "Pending", CreatedAt = Noon.AddMinutes(i + 1)
            });
        }
        await f.Db.SaveChangesAsync();
        var rows = await f.Service.ForOrderAsync(1, Admin);
        Assert.Single(rows);
        Assert.Equal(id, rows[0].Id);
    }
}

/// <summary>
/// Testte UPDATE ... WHERE Status='Pending' yerine: bellek içi sağlayıcı ExecuteUpdate desteklemez. Aynı anlam:
/// talep hâlâ bekliyorsa sonuçlandırır ve true döner, değilse false.
/// </summary>
public sealed class InMemoryRescheduleClaim(KuryeOpsDbContext db) : IRescheduleClaim
{
    private static readonly object Gate = new();

    public Task<bool> TryDecideAsync(int requestId, string status, string? rejectReason, DateTime decidedAt, string decidedBy, CancellationToken ct)
    {
        lock (Gate)
        {
            var row = db.DeliveryRescheduleRequests.Local.FirstOrDefault(r => r.DeliveryRescheduleRequestId == requestId)
                      ?? db.DeliveryRescheduleRequests.FirstOrDefault(r => r.DeliveryRescheduleRequestId == requestId);
            if (row is null || row.Status != "Pending") return Task.FromResult(false);
            row.Status = status; row.RejectReason = rejectReason; row.DecidedAt = decidedAt; row.DecidedBy = decidedBy;
            db.SaveChanges();
            return Task.FromResult(true);
        }
    }
}

/// <summary>Karar yazılmadan hemen önce rakip isteği çalıştırır (yarış durumu).</summary>
public sealed class RacingClaim(IRescheduleClaim inner, Func<Task> competitor) : IRescheduleClaim
{
    public async Task<bool> TryDecideAsync(int requestId, string status, string? rejectReason, DateTime decidedAt, string decidedBy, CancellationToken ct)
    {
        await competitor();
        return await inner.TryDecideAsync(requestId, status, rejectReason, decidedAt, decidedBy, ct);
    }
}

/// <summary>Kaydetmede tekil indeks dışı bir hata (ör. yabancı anahtar) üreten bağlam.</summary>
public sealed class ThrowingSaveContext(string name) : KuryeOpsDbContext(
    new DbContextOptionsBuilder<KuryeOpsDbContext>().UseInMemoryDatabase(name, o => o.EnableNullChecks(false))
        .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options)
{
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        ChangeTracker.Entries<DeliveryRescheduleRequest>().Any(e => e.State == EntityState.Added)
            ? throw new DbUpdateException("x", new Exception("The INSERT statement conflicted with the FOREIGN KEY constraint."))
            : base.SaveChangesAsync(cancellationToken);
}

public sealed class ListLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
{
    public List<(Microsoft.Extensions.Logging.LogLevel Level, string Message)> Entries { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
    public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
}

/// <summary>Gerçek zamanlı yayınları sayar (SignalR yok).</summary>
public sealed class RecordingRealtime : KuryeOps.Web.Services.Realtime.IRealtimePublisher
{
    public List<string> OrderChanges { get; } = [];
    public Task OrderChangedAsync(int? merchantId, string orderNo, string status, string? trackingToken, CancellationToken ct = default)
    { OrderChanges.Add(orderNo); return Task.CompletedTask; }
    public Task CourierMovedAsync(int courierId, IReadOnlyCollection<string> trackingTokens, CancellationToken ct = default) => Task.CompletedTask;
    public Task SlaChangedAsync(CancellationToken ct = default) => Task.CompletedTask;
}
