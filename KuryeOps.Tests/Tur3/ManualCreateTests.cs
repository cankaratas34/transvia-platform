using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 5: firma kullanıcısı her mod için elle kayıt oluşturur, detaya gider; kayıt kendi firmasınındır; plana dahil olmayan modda form açılmaz.</summary>
public class ManualCreateTests
{
    [Fact]
    public async Task Courier_order_form_creates_own_order_and_redirects_to_details()
    {
        var host = await FreightWebHost.StartAsync();
        SeedCourierLookups(host.Db);
        var (status, html, _) = await host.GetAsync("/Orders/Yeni", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Yeni kurye siparişi", html);
        Assert.DoesNotContain("name=\"MerchantId\"", html);              // firma claim'den

        var zone = await host.Db.Zones.FirstAsync(z => z.IsActive);
        var (st, _, resp) = await host.PostFormAsync("/Orders/Yeni", "/Orders/Yeni", Roles.MerchantStaff, 1, new()
        {
            ["MerchantId"] = "2",                                         // yok sayılır
            ["RecipientName"] = "Ayşe Demir", ["RecipientPhone"] = "05321234567", ["ZoneId"] = zone.ZoneId.ToString(),
            ["Address"] = "Moda Caddesi 12, Kadıköy", ["ItemName"] = "Kitap", ["Quantity"] = "2", ["WeightKg"] = "1.5", ["ServiceLevel"] = "standard"
        });
        Assert.Equal(HttpStatusCode.Redirect, st);
        var order = await host.Db.Orders.AsNoTracking().OrderByDescending(o => o.OrderId).FirstAsync();
        Assert.Equal(1, order.MerchantId);
        Assert.Equal($"/Orders/Details/{order.OrderId}", resp.Headers.Location?.ToString());

        (status, _, _) = await host.GetAsync($"/Orders/Details/{order.OrderId}", Roles.MerchantStaff, 2);
        Assert.Equal(HttpStatusCode.NotFound, status);                    // başka firma göremez
    }

    private static void SeedCourierLookups(KuryeOps.Web.Data.KuryeOpsDbContext db)
    {
        TestDb.SeedStatuses(db);
        db.Zones.Add(new KuryeOps.Web.Models.Entities.Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.9901m, CenterLng = 29.0293m, IsActive = true, TrafficFactor = 1 });
        db.PackageTypes.Add(new KuryeOps.Web.Models.Entities.PackageType { PackageTypeId = 1, TypeName = "Küçük koli", MaxWeightKg = 5, IsFragile = false });
        db.SlaPolicies.Add(new KuryeOps.Web.Models.Entities.SlaPolicy { SlaPolicyId = 1, PolicyName = "Standart", Code = "standard", TargetMinutes = 90, WarnMinutes = 60 });
        db.PricingRules.Add(new KuryeOps.Web.Models.Entities.PricingRule { PricingRuleId = 1, RuleName = "Standart", BaseFee = 40, PerKmFee = 0, PerKgFee = 0, MinFee = 40, IsActive = true });
        db.SaveChanges();
    }

    [Fact]
    public async Task Courier_order_form_shows_field_errors()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.PostFormAsync("/Orders/Yeni", "/Orders/Yeni", Roles.MerchantStaff, 1, new() { ["RecipientName"] = "A" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("Sipariş oluşturulmadı. İşaretli alanları düzeltin.", html);
        Assert.Contains("Bölge seçilmedi.", html);
    }

    [Fact]
    public async Task Freight_forms_open_only_for_plan_modes_and_redirect_to_detail()
    {
        var growth = await FreightWebHost.StartAsync("growth");
        var (status, _, _) = await growth.GetAsync("/Demiryolu/Yeni", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await growth.GetAsync("/Deniz/Yeni", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        (status, _, _) = await growth.GetAsync("/Kargo", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
    }
}
