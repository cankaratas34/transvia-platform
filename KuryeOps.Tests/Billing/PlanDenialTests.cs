using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Billing;

namespace KuryeOps.Tests.Billing;

/// <summary>B4: "{Firma} {Paket} paketinde. {Mod} taşımacılığı {Gerekli paket} paketinde kullanılabilir." ve doğru bağlantı.</summary>
public class PlanDenialTests
{
    private static PlanDenialFactory Factory(string plan = "starter", string name = "Lale Çiçekçilik")
    {
        var db = FreightTestDb.Create(plan);
        db.Merchants.Single(m => m.MerchantId == 1).MerchantName = name;
        db.SaveChanges();
        return new PlanDenialFactory(db, FreightTestDb.Plans(db));
    }

    [Fact]
    public async Task Message_format_is_exact()
    {
        var d = await Factory().CreateAsync(1, "rail", isAdmin: false);
        Assert.Equal("Lale Çiçekçilik Starter paketinde. Demiryolu taşımacılığı Scale paketinde kullanılabilir.", d.Message);
    }

    [Theory]
    [InlineData("sea", "Deniz", "Growth")]
    [InlineData("air", "Hava", "Growth")]
    [InlineData("cargo", "Kargo", "Growth")]
    public async Task Required_plan_is_cheapest_plan_with_the_mode(string mode, string label, string required)
    {
        var d = await Factory().CreateAsync(1, mode, isAdmin: false);
        Assert.Equal((label, required), (d.ModeLabel, d.RequiredPlan));
    }

    [Fact]
    public async Task Admin_gets_company_plan_link()
    {
        var d = await Factory().CreateAsync(1, "rail", isAdmin: true);
        Assert.Equal("/Firmalar#co-1", d.ActionUrl);
        Assert.Equal("Firmanın paketini değiştir", d.ActionLabel);
    }

    [Fact]
    public async Task Staff_gets_quote_link_for_required_plan()
    {
        var d = await Factory("growth").CreateAsync(1, "rail", isAdmin: false);
        Assert.Equal("/paketler?plan=scale#teklif", d.ActionUrl);
        Assert.Equal("Scale paketi için teklif iste", d.ActionLabel);
        Assert.StartsWith("Lale Çiçekçilik Growth paketinde.", d.Message);
    }

    [Fact]
    public async Task Staff_mode_screen_shows_message_and_link()
    {
        var host = await FreightWebHost.StartAsync("growth");
        var (status, html, _) = await host.GetAsync("/Demiryolu", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Moda Kitabevi Growth paketinde. Demiryolu taşımacılığı Scale paketinde kullanılabilir.", html);
        Assert.Contains("href=\"/paketler?plan=scale#teklif\"", html);
    }

    [Fact]
    public async Task Staff_cargo_screen_shows_message_and_link()
    {
        var host = await FreightWebHost.StartAsync("starter");
        var (status, html, _) = await host.GetAsync("/Kargo", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Moda Kitabevi Starter paketinde. Kargo taşımacılığı Growth paketinde kullanılabilir.", html);
        Assert.Contains("href=\"/paketler?plan=growth#teklif\"", html);
    }

    [Fact]
    public async Task Admin_new_form_disables_companies_without_the_mode()
    {
        var host = await FreightWebHost.StartAsync("growth");
        var (status, html, _) = await host.GetAsync("/Demiryolu/Yeni", "Admin");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Matches("<option value=\"1\" disabled=\"disabled\"[^>]*>Moda Kitabevi \\(Growth paketinde, Demiryolu için Scale gerekli\\)</option>", html);
        Assert.Matches("<option value=\"2\"(?! disabled)[^>]*>Üsküdar Market</option>", html);
        Assert.Contains("Paketinde bu mod olmayan firmalar seçilemez.", html);
    }

    [Fact]
    public async Task Admin_booking_for_company_without_mode_shows_denial_with_company_link()
    {
        var host = await FreightWebHost.StartAsync("growth");
        var form = new Dictionary<string, string>
        {
            ["MerchantId"] = "1", ["Origin"] = "TRMRS", ["Destination"] = "AZBAK", ["Shipper"] = "A", ["Consignee"] = "B", ["Cargo"] = "Koli",
            ["Pieces"] = "1", ["WeightKg"] = "100", ["FreeDays"] = "2", ["EquipmentKind"] = "Wagon", ["Wagons"] = "W-1"
        };
        var (status, html, _) = await host.PostFormAsync("/Demiryolu/Yeni", "/Demiryolu/Yeni", "Admin", null, form);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Moda Kitabevi Growth paketinde. Demiryolu taşımacılığı Scale paketinde kullanılabilir.", html);
        Assert.Contains("href=\"/Firmalar#co-1\"", html);
    }
}
