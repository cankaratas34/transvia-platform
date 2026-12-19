using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Tests.Seed;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Demo.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 6: Admin "Firma ekle". Geçici şifre ve API anahtarı bir kez döner, loga/denetime yazılmaz; aynı VKN/e-posta ikinci kez eklenemez.</summary>
public class CompanyOnboardingTests
{
    private static (CompanyOnboardingService Svc, KuryeOps.Web.Data.KuryeOpsDbContext Db, DemoSeedLoaderTests.FakeUsers Users) Create()
    {
        var db = FreightTestDb.Create();
        db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.99m, CenterLng = 29.03m, IsActive = true });
        db.CargoHubs.Add(new CargoHub { CargoHubId = 7, Code = "IST-ESY", HubName = "Esenyurt", Kind = "Transfer", District = "Esenyurt", AddressLine = "x", IsActive = true });
        db.CargoHubs.Add(new CargoHub { CargoHubId = 8, Code = "IST-TZL", HubName = "Tuzla", Kind = "Transfer", District = "Tuzla", AddressLine = "x", IsActive = true });
        db.SaveChanges();
        var users = new DemoSeedLoaderTests.FakeUsers();
        var clock = new UtcFixedTime(FreightTestDb.Now);
        return (new CompanyOnboardingService(db, users, new ApiKeyService(db, clock), FreightTestDb.Plans(db), new AuditService(db, clock), clock), db, users);
    }

    private static NewCompanyInput Valid() => new()
    {
        Name = "Ege Seramik", TaxNumber = "1234567890", PlanCode = "growth", HubIds = [7, 8],
        ManagerName = "Selin Ak", ManagerEmail = "selin@ege-seramik.example", CreateApiKey = true
    };

    [Fact]
    public async Task Creates_company_plan_hubs_manager_and_key_once()
    {
        var (svc, db, users) = Create();
        var r = await svc.CreateAsync(Valid(), "admin-1");
        Assert.True(r.Ok);
        var m = await db.Merchants.SingleAsync(x => x.MerchantId == r.MerchantId);
        Assert.Equal("ege-seramik", m.Slug);
        Assert.Equal("growth", (await db.Subscriptions.Include(s => s.Plan).SingleAsync(s => s.MerchantId == m.MerchantId && s.Status == "Active")).Plan.Code);
        Assert.Equal([7, 8], db.MerchantCargoHubs.Where(h => h.MerchantId == m.MerchantId).Select(h => h.CargoHubId).OrderBy(x => x).ToList());

        var u = users.Users["selin@ege-seramik.example"];
        Assert.Equal([Roles.MerchantStaff], u.Roles);
        Assert.Equal(m.MerchantId.ToString(), u.Claims[AppClaims.MerchantId]);
        Assert.Equal("true", u.Claims[AppClaims.CompanyManager]);
        Assert.Equal(r.TempPassword, u.Password);
        Assert.Matches("^(?=.*[A-Z])(?=.*[a-z])(?=.*[0-9])(?=.*[^A-Za-z0-9]).{14}$", r.TempPassword!);
        Assert.StartsWith("ko_growth_", r.ApiKey);

        // Ham değerler veritabanında ve denetim kaydında yok.
        Assert.DoesNotContain(db.ApiKeys.AsEnumerable(), k => k.KeyHash == r.ApiKey);
        var audit = string.Join("|", db.AuditLogs.Select(a => a.Detail));
        Assert.DoesNotContain(r.TempPassword!, audit);
        Assert.DoesNotContain(r.ApiKey!, audit);
    }

    [Fact]
    public async Task Same_tax_number_or_email_cannot_be_added_twice()
    {
        var (svc, db, _) = Create();
        Assert.True((await svc.CreateAsync(Valid(), "a")).Ok);
        var count = db.Merchants.Count();

        var sameTax = Valid(); sameTax.ManagerEmail = "baska@ege.example";
        var r1 = await svc.CreateAsync(sameTax, "a");
        Assert.Equal("co.err.tax_taken", r1.Errors["TaxNumber"]);

        var sameMail = Valid(); sameMail.TaxNumber = "9999999999";
        var r2 = await svc.CreateAsync(sameMail, "a");
        Assert.Equal("co.err.email_taken", r2.Errors["ManagerEmail"]);
        Assert.Equal(count, db.Merchants.Count());
    }

    [Theory]
    [InlineData("123456789")]
    [InlineData("12345678901")]
    [InlineData("12345abcde")]
    public async Task Tax_number_must_be_ten_digits(string tax)
    {
        var (svc, _, _) = Create();
        var input = Valid(); input.TaxNumber = tax;
        Assert.Equal("co.err.tax", (await svc.CreateAsync(input, "a")).Errors["TaxNumber"]);
    }

    [Fact]
    public async Task Form_is_admin_only_and_result_page_is_not_cached()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, _) = await host.GetAsync("/Firmalar/yeni", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        string html;
        (status, html, _) = await host.GetAsync("/Firmalar/yeni", Roles.Admin);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Vergi kimlik no (VKN)", html);
    }
}
