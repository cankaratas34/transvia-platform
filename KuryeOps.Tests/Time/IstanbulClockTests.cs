using System.Text.RegularExpressions;
using KuryeOps.Tests.Site;
using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests.Time;

/// <summary>Sunucu UTC'de (Docker, Azure) çalışan bir saat: makinenin yerel saati UTC.</summary>
public sealed class UtcServerClock(DateTime utc) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>
/// Veritabanındaki sipariş alanı zamanları İstanbul yerel saatidir; sunucunun saat diliminden bağımsız olarak
/// TrTime üzerinden hesaplanır. 18 Aralık 2026 21:30 UTC = 19 Aralık 00:30 İstanbul (gün sınırı).
/// </summary>
public class IstanbulClockTests
{
    private static readonly DateTime Utc = new(2026, 12, 18, 21, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime Istanbul = new(2026, 12, 19, 0, 30, 0);
    private readonly UtcServerClock clock = new(Utc);

    [Fact]
    public void TrTime_now_and_today_ignore_server_zone()
    {
        Assert.Equal(Istanbul, TrTime.Now(clock));
        Assert.Equal(DateTimeKind.Unspecified, TrTime.Now(clock).Kind);
        Assert.Equal(new DateOnly(2026, 12, 19), TrTime.Today(clock));
    }

    [Fact]
    public async Task Audit_log_is_written_in_istanbul_time_on_utc_server()
    {
        using var db = TestDb.Create();
        await new AuditService(db, clock).LogAsync("u", "Güncelle", "Zone", "1", "x");
        Assert.Equal(Istanbul, db.AuditLogs.Single().CreatedAt);
    }

    private sealed class NoAssign : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    [Fact]
    public async Task Order_created_and_promised_times_are_istanbul_on_utc_server()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var machine = new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(),
            clock, NullLogger<OrderStateMachine>.Instance);
        var intake = new OrderIntakeService(db, machine, new NullNotificationService(), new NullWebhookDispatcher(),
            new Links(), clock, NullLogger<OrderIntakeService>.Instance);

        var result = await intake.CreateAsync(1, new CreateOrderRequest
        {
            ExternalRef = "TZ-1",
            Customer = new CustomerInput { Name = "Saat Testi", Phone = "0532 000 11 22" },
            Dropoff = new DropoffInput { Address = "Moda Cd. No: 1, Kadıköy", Lat = 40.988m, Lng = 29.026m },
            Items = [new ItemInput { Sku = "A", Name = "A", Quantity = 1 }],
            WeightKg = 1m, ServiceLevel = "express"
        }, "tz-idem");

        var order = db.Orders.Single(o => o.OrderNo == result.OrderNo);
        Assert.Equal(Istanbul, order.CreatedAt);
        Assert.Equal(Istanbul.AddMinutes(30), result.PromisedAt);
    }

    /// <summary>Uygulama kodunda makine saatine bağlı çağrı kalmasın; hepsi TrTime (ya da UTC alanlar için GetUtcNow).</summary>
    [Fact]
    public void Web_code_has_no_machine_local_clock_calls()
    {
        var banned = new Regex(@"GetLocalNow\(|DateTime\.Now\b|DateTime\.Today\b|DateTimeOffset\.Now\b|\.ToLocalTime\(\)|TimeZoneInfo\.Local\b");
        var offenders = Directory.EnumerateFiles(SiteFiles.Root, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".cshtml"))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, i, line)))
            .Where(x => banned.IsMatch(x.line) && !x.line.TrimStart().StartsWith("///") && !x.line.TrimStart().StartsWith("//"))
            .Select(x => $"{Path.GetRelativePath(SiteFiles.Root, x.f)}:{x.i + 1}")
            .ToList();
        Assert.True(offenders.Count == 0, "Makine saatine bağlı çağrılar: " + string.Join(", ", offenders));
    }
}
