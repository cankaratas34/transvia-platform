using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Tests;

public class BillingTests
{
    private static readonly DateTime Dec9 = new(2026, 12, 9, 10, 0, 0);

    /// <summary>Üç paket (quota küçük: test için) ve mağaza 1 verilen pakette.</summary>
    internal static KuryeOpsDbContext Seed(string plan = "growth", bool ai = false, int growthQuota = 10000)
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        db.Plans.AddRange(
            new Plan { PlanId = 1, Code = "starter", PlanName = "Starter", MonthlyPriceUsd = 49, MonthlyOrderQuota = 1000, RequestsPerMinute = 30, OverageUsdPerOrder = 0.05m,
                FeaturesJson = """{"webhooks":false,"reports":false,"sla":false,"priority_assignment":false}""", IsActive = true },
            new Plan { PlanId = 2, Code = "growth", PlanName = "Growth", MonthlyPriceUsd = 199, MonthlyOrderQuota = growthQuota, RequestsPerMinute = 120, OverageUsdPerOrder = 0.05m,
                FeaturesJson = """{"webhooks":true,"reports":true,"sla":true,"priority_assignment":false}""", IsActive = true },
            new Plan { PlanId = 3, Code = "scale", PlanName = "Scale", MonthlyPriceUsd = 599, MonthlyOrderQuota = 50000, RequestsPerMinute = 600, OverageUsdPerOrder = 0.05m,
                FeaturesJson = """{"webhooks":true,"reports":true,"sla":true,"priority_assignment":true}""", IsActive = true });
        db.Subscriptions.Add(new Subscription { MerchantId = 1, PlanId = plan switch { "starter" => 1, "scale" => 3, _ => 2 }, StartedAt = Dec9.AddMonths(-2), Status = "Active" });
        db.MerchantAddOns.Add(new MerchantAddOn { MerchantId = 1, AddOnCode = AddOnCatalog.AiAssistant, IsEnabled = ai, ChangedAt = Dec9 });
        db.SaveChanges();
        return db;
    }

    internal static PlanService Plans(KuryeOpsDbContext db) => new(db, new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public async Task Starter_Has_No_Webhooks()
    {
        using var starter = Seed("starter");
        using var growth = Seed("growth");

        Assert.False(await new FeatureGate(starter, Plans(starter)).IsEnabledAsync(1, Features.Webhooks));
        Assert.True(await new FeatureGate(growth, Plans(growth)).IsEnabledAsync(1, Features.Webhooks));
        Assert.False(await new FeatureGate(growth, Plans(growth)).IsEnabledAsync(1, Features.PriorityAssignment));
        Assert.Equal("Bu özellik Growth paketinden itibaren kullanılabilir.", FeatureGate.UpgradeMessage(Features.Webhooks));
    }

    [Fact]
    public async Task AiAddOn_Independent_Of_Plan()
    {
        using var starterWithAi = Seed("starter", ai: true);
        using var scaleWithoutAi = Seed("scale", ai: false);

        Assert.True(await new FeatureGate(starterWithAi, Plans(starterWithAi)).IsEnabledAsync(1, Features.AiAssistant));
        Assert.False(await new FeatureGate(scaleWithoutAi, Plans(scaleWithoutAi)).IsEnabledAsync(1, Features.AiAssistant));
        Assert.False(await new FeatureGate(scaleWithoutAi, Plans(scaleWithoutAi)).IsEnabledAsync(99, Features.Webhooks));   // aboneliksiz mağaza
    }

    [Fact]
    public async Task Quota_Never_Blocks_Orders_Marks_Overage()
    {
        using var db = Seed(growthQuota: 2);
        var quota = new QuotaService(db, Plans(db), new FixedTime(Dec9));

        var decisions = new List<QuotaDecision>();
        for (var i = 0; i < 4; i++) decisions.Add(await quota.CountOrderAsync(1));

        Assert.All(decisions, d => Assert.True(d.Allowed));
        Assert.Equal([false, false, true, true], decisions.Select(d => d.IsOverage));
        Assert.Equal((4, 2), (decisions[^1].Used, decisions[^1].Limit));
        var counter = db.UsageCounters.Single();
        Assert.Equal((new DateOnly(2026, 12, 1), 4, 2), (counter.PeriodStart, counter.OrderCount, counter.OverageOrders));
    }

    [Fact]
    public async Task Invoice_Is_Plan_Fee_Plus_Overage_Plus_AddOn()
    {
        using var db = Seed(ai: true);
        db.UsageCounters.Add(new UsageCounter { MerchantId = 1, PeriodStart = new DateOnly(2026, 12, 1), OrderCount = 10003, OverageOrders = 3 });
        db.SaveChanges();

        var id = await new BillingService(db, Plans(db), new FixedTime(Dec9)).GenerateMonthlyInvoiceAsync(1, new DateOnly(2026, 12, 1));

        var invoice = db.Invoices.Single(i => i.InvoiceId == id);
        Assert.Equal(199m + 3 * 0.05m + 79m, invoice.Subtotal);
        Assert.Equal(invoice.Subtotal, invoice.Total);
        Assert.Equal(("USD", 1, new DateOnly(2026, 12, 1), (int?)null), (invoice.Currency, invoice.MerchantId!.Value, invoice.PeriodStart!.Value, invoice.OrderId));
        Assert.Equal("ABN-202612-001", invoice.InvoiceNo);
    }

    [Fact]
    public async Task Invoice_Is_Idempotent_Per_Period()
    {
        using var db = Seed();
        var billing = new BillingService(db, Plans(db), new FixedTime(Dec9));

        var first = await billing.GenerateMonthlyInvoiceAsync(1, new DateOnly(2026, 12, 1));
        var second = await billing.GenerateMonthlyInvoiceAsync(1, new DateOnly(2026, 12, 17));   // ay içindeki herhangi bir gün aynı dönem

        Assert.Equal(first, second);
        Assert.Single(db.Invoices.Where(i => i.MerchantId == 1));
        Assert.Equal(199m, db.Invoices.Single(i => i.InvoiceId == first).Total);   // kullanım yok, ek paket kapalı
    }

    [Fact]
    public async Task Period_Boundary_Month_Rollover()
    {
        using var db = Seed(growthQuota: 1);
        var plans = Plans(db);

        await new QuotaService(db, plans, new FixedTime(new DateTime(2026, 12, 31, 23, 59, 59))).CountOrderAsync(1);
        await new QuotaService(db, plans, new FixedTime(new DateTime(2026, 12, 31, 23, 59, 59))).CountOrderAsync(1);
        var jan = await new QuotaService(db, plans, new FixedTime(new DateTime(2027, 1, 1, 0, 0, 0))).CountOrderAsync(1);

        Assert.False(jan.IsOverage);   // yeni ay, sayaç sıfırdan
        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 1)], db.UsageCounters.OrderBy(c => c.PeriodStart).Select(c => c.PeriodStart));
        var billing = new BillingService(db, plans, new FixedTime(new DateTime(2027, 1, 2)));
        var decId = await billing.GenerateMonthlyInvoiceAsync(1, new DateOnly(2026, 12, 1));
        var dec = db.Invoices.Single(i => i.InvoiceId == decId);
        Assert.Equal(199m + 0.05m, dec.Total);
        Assert.Equal(new DateOnly(2027, 1, 2), dec.IssueDate);
    }

    [Fact]
    public async Task Api_Calls_Are_Counted_Per_Month()
    {
        using var db = Seed();
        var quota = new QuotaService(db, Plans(db), new FixedTime(Dec9));
        await quota.CountApiCallAsync(1);
        await quota.CountApiCallAsync(1);
        Assert.Equal(2, db.UsageCounters.Single().ApiCalls);
    }

    [Fact]
    public async Task Api_Key_Prefix_Follows_Plan_And_Old_Live_Keys_Still_Work()
    {
        using var db = Seed("starter");
        var keys = new ApiKeyService(db, TimeProvider.System);

        var (_, raw) = await keys.CreateAsync(1, "Yeni");
        Assert.StartsWith("ko_starter_", raw);
        Assert.Equal(1, await keys.ValidateAsync(raw));

        var old = "ko_live_" + new string('A', ApiKeyService.RandomLength);
        db.ApiKeys.Add(new ApiKey { MerchantId = 1, Name = "Eski", KeyPrefix = old[..ApiKeyService.LookupLength], KeyHash = ApiKeyService.Hash(old), IsActive = true, CreatedAt = Dec9 });
        db.SaveChanges();
        Assert.Equal(1, await keys.ValidateAsync(old));
        Assert.Null(await keys.ValidateAsync("ko_platinum_" + new string('A', ApiKeyService.RandomLength)));
    }

    [Fact]
    public async Task Plan_Rate_Limit_Is_Per_Merchant()
    {
        var limiter = new MerchantRateLimiter();

        Assert.True(limiter.TryAcquire(1, 2));
        Assert.True(limiter.TryAcquire(1, 2));
        Assert.False(limiter.TryAcquire(1, 2));
        Assert.True(limiter.TryAcquire(2, 2));    // başka mağaza etkilenmez
        Assert.True(limiter.TryAcquire(1, 3));    // paket yükseltilince yeni sınır hemen geçerli
        await Task.CompletedTask;
    }
}

public class PlanLimitFilterTests
{
    private static Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext Context(int merchantId)
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(KuryeOps.Web.Constants.AppClaims.MerchantId, merchantId.ToString())], "ApiKey"));
        return new(new Microsoft.AspNetCore.Mvc.ActionContext(http, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
            [], new Dictionary<string, object?>(), controller: new object());
    }

    [Fact]
    public async Task Over_Plan_Limit_Gets_Turkish_429_And_Calls_Are_Counted()
    {
        using var db = BillingTests.Seed("starter");
        db.Plans.Single(p => p.Code == "starter").RequestsPerMinute = 2;
        db.SaveChanges();
        var plans = BillingTests.Plans(db);
        var filter = new PlanLimitFilter(plans, new QuotaService(db, plans, TimeProvider.System), new MerchantRateLimiter());
        var executed = 0;
        Task<Microsoft.AspNetCore.Mvc.Filters.ActionExecutedContext> Next(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext c)
        {
            executed++;
            return Task.FromResult(new Microsoft.AspNetCore.Mvc.Filters.ActionExecutedContext(c, [], c.Controller));
        }

        var results = new List<Microsoft.AspNetCore.Mvc.IActionResult?>();
        for (var i = 0; i < 3; i++)
        {
            var ctx = Context(1);
            await filter.OnActionExecutionAsync(ctx, () => Next(ctx));
            results.Add(ctx.Result);
        }

        Assert.Equal(2, executed);
        var rejected = Assert.IsType<Microsoft.AspNetCore.Mvc.ObjectResult>(results[2]);
        Assert.Equal(429, rejected.StatusCode);
        var problem = Assert.IsType<Microsoft.AspNetCore.Mvc.ProblemDetails>(rejected.Value);
        Assert.Contains("Starter", problem.Detail);
        Assert.Contains("2", problem.Detail);
        Assert.Equal(2, db.UsageCounters.Single().ApiCalls);
    }
}
