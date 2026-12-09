using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Billing;

namespace KuryeOps.Tests;

public class CompanyTests
{
    private static readonly DateTime Dec9 = new(2026, 12, 9, 10, 0, 0);

    private static CompanyService Service(Web.Data.KuryeOpsDbContext db) =>
        new(db, BillingTests.Plans(db), new AuditService(db, new FixedTime(Dec9)), new FixedTime(Dec9));

    [Fact]
    public async Task Toggle_AddOn_Writes_Audit()
    {
        using var db = BillingTests.Seed(ai: false);
        var service = Service(db);

        Assert.True(await service.ToggleAiAsync(1, "admin-1", default));
        Assert.False(await service.ToggleAiAsync(1, "admin-1", default));

        var addOn = db.MerchantAddOns.Single();
        Assert.Equal(("admin-1", Dec9), (addOn.ChangedBy, addOn.ChangedAt));
        var logs = db.AuditLogs.OrderBy(a => a.AuditLogId).ToList();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l => Assert.Equal(("admin-1", "MerchantAddOn", "1"), (l.UserId, l.EntityName, l.EntityId)));
        Assert.Contains("açıldı", logs[0].Detail);
        Assert.Contains("kapatıldı", logs[1].Detail);
    }

    [Fact]
    public async Task Toggle_Creates_Row_When_Missing_And_Unknown_Merchant_Is_Null()
    {
        using var db = BillingTests.Seed();
        db.MerchantAddOns.RemoveRange(db.MerchantAddOns);
        db.SaveChanges();
        var service = Service(db);

        Assert.True(await service.ToggleAiAsync(1, "admin-1", default));
        Assert.Null(await service.ToggleAiAsync(99, "admin-1", default));
        Assert.Single(db.MerchantAddOns);
    }

    [Fact]
    public async Task Change_Plan_Keeps_One_Active_Subscription_And_Audits()
    {
        using var db = BillingTests.Seed("growth");
        var service = Service(db);

        Assert.Null(await service.ChangePlanAsync(1, "scale", "admin-1", default));
        Assert.Equal("Bu mağaza zaten bu pakette.", await service.ChangePlanAsync(1, "scale", "admin-1", default));
        Assert.Equal("Paket bulunamadı.", await service.ChangePlanAsync(1, "platinum", "admin-1", default));

        Assert.Equal("scale", db.Subscriptions.Where(s => s.Status == "Active").Select(s => s.Plan.Code).Single());
        Assert.Equal(1, db.Subscriptions.Count(s => s.Status == "Cancelled"));
        Assert.Contains(db.AuditLogs, a => a.EntityName == "Subscription" && a.Detail!.Contains("Growth → Scale"));
        Assert.True(await new FeatureGate(db, BillingTests.Plans(db)).IsEnabledAsync(1, Features.PriorityAssignment));
    }

    [Fact]
    public async Task List_Shows_Usage_Against_Quota()
    {
        using var db = BillingTests.Seed(growthQuota: 4);
        db.UsageCounters.Add(new Web.Models.Entities.UsageCounter { MerchantId = 1, PeriodStart = new DateOnly(2026, 12, 1), OrderCount = 5, OverageOrders = 1, ApiCalls = 9, AiCalls = 2 });
        db.SaveChanges();

        var row = (await Service(db).ListAsync(default)).Single();

        Assert.Equal(("growth", 5, 4, 1, 9, false), (row.PlanCode, row.Orders, row.Quota, row.Overage, row.ApiCalls, row.AiEnabled));
        Assert.Equal(100, row.QuotaPercent);
        Assert.Equal(199m + 0.05m, row.EstimatedUsd);
    }
}

public class CompaniesAuthorizationTests
{
    [Fact]
    public void Companies_Screen_Is_Admin_Only()
    {
        var attr = (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(KuryeOps.Web.Controllers.CompaniesController), typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute))!;
        Assert.Equal(KuryeOps.Web.Constants.Roles.Admin, attr.Roles);
    }
}
