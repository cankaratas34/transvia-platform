using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Account;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Screens;

/// <summary>/Hesap: üyelik ve firma bilgileri, şifre, paket özeti, API anahtarları ve moda göre "Panele git".</summary>
public class AccountPageTests
{
    private static async Task<FreightWebHost> Host(string plan = "scale")
    {
        var host = await FreightWebHost.StartAsync(plan);
        host.User = "u-1";
        host.Profiles.Users["u-1"] = new AccountProfile("u-1", "Deniz Kaya", "deniz@ornek.com", "+90 500 000 00 01");
        return host;
    }

    private static string PanelButton(string html) =>
        Regex.Match(html, "<a[^>]*class=\"[^\"]*btn-panel[^\"]*\"[^>]*href=\"([^\"]+)\"|<a[^>]*href=\"([^\"]+)\"[^>]*class=\"[^\"]*btn-panel").Groups.Values.Skip(1).First(g => g.Success).Value;

    [Theory]
    [InlineData(Roles.SeaOperator, "/Deniz")]
    [InlineData(Roles.AirOperator, "/Hava")]
    [InlineData(Roles.RailOperator, "/Demiryolu")]
    [InlineData(Roles.CargoOperator, "/Kargo")]
    [InlineData(Roles.CargoCourier, "/Kargo/Kargocu")]
    [InlineData(Roles.Courier, "/Courier")]
    [InlineData(Roles.Dispatcher, "/Dashboard")]
    public async Task Go_to_panel_leads_to_the_users_own_screen(string role, string expected)
    {
        var host = await Host();
        var (status, html, _) = await host.GetAsync("/Hesap", role);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(expected, PanelButton(html));
        Assert.Contains("Deniz Kaya", html);
    }

    [Fact]
    public async Task Merchant_sees_company_plan_keys_and_only_plan_modes()
    {
        var host = await Host("growth");
        host.Db.ApiKeys.Add(new ApiKey { MerchantId = 1, Name = "Mağaza sunucusu", KeyPrefix = "ko_growth_ab12", KeyHash = "x", IsActive = true, CreatedAt = FreightTestDb.Now });
        host.Db.ApiKeys.Add(new ApiKey { MerchantId = 2, Name = "Başka firma", KeyPrefix = "ko_scale_zz99", KeyHash = "y", IsActive = true, CreatedAt = FreightTestDb.Now });
        await host.Db.SaveChangesAsync();

        var (_, html, _) = await host.GetAsync("/Hesap", Roles.MerchantStaff, 1);
        Assert.Contains("Moda Kitabevi", html);
        Assert.Contains("Growth", html);
        Assert.Contains("ko_growth_ab12", html);
        Assert.DoesNotContain("ko_scale_zz99", html);
        Assert.DoesNotContain("KeyHash", html);
        // Growth: kurye (firma için sipariş paneli /Orders), kargo, deniz, hava; demiryolu yok.
        foreach (var p in new[] { "/Orders", "/Kargo", "/Deniz", "/Hava" }) Assert.Contains($"href=\"{p}\"", html);
        Assert.DoesNotContain("href=\"/Courier\"", html);
        Assert.DoesNotContain("href=\"/Demiryolu\"", html);
    }

    [Fact]
    public async Task Merchant_updates_own_company_only()
    {
        var host = await Host();
        var (status, _, res) = await host.PostFormAsync("/Hesap", "/Hesap/firma", Roles.MerchantStaff, 1, new()
        {
            ["MerchantName"] = "Moda Kitabevi Ltd.", ["TaxNumber"] = "1234567890", ["AddressLine"] = "Moda Cad. 1, Kadıköy",
            ["Phone"] = "+90 216 000 00 00", ["Email"] = "info@moda.com", ["MerchantId"] = "2"
        });
        Assert.Equal(HttpStatusCode.Redirect, status);
        var m1 = await host.Db.Merchants.AsNoTracking().SingleAsync(m => m.MerchantId == 1);
        var m2 = await host.Db.Merchants.AsNoTracking().SingleAsync(m => m.MerchantId == 2);
        Assert.Equal(("Moda Kitabevi Ltd.", "1234567890", "info@moda.com"), (m1.MerchantName, m1.TaxNumber, m1.Email));
        Assert.Equal("Üsküdar Market", m2.MerchantName);   // formdaki MerchantId yok sayılır

        (status, _, _) = await host.PostFormAsync("/Hesap", "/Hesap/firma", Roles.SeaOperator, null, new() { ["MerchantName"] = "X" });
        Assert.Equal(HttpStatusCode.Forbidden, status);   // firmasız kullanıcı firma düzenleyemez
    }

    [Fact]
    public async Task Membership_and_password_changes_go_through_identity()
    {
        var host = await Host();
        var (status, _, _) = await host.PostFormAsync("/Hesap", "/Hesap/uyelik", Roles.SeaOperator, null, new()
        {
            ["FullName"] = "Deniz Kaya Yılmaz", ["PhoneNumber"] = "+90 500 000 00 02"
        });
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("Deniz Kaya Yılmaz", host.Profiles.Users["u-1"].FullName);

        string html;
        (status, html, _) = await host.PostFormAsync("/Hesap", "/Hesap/sifre", Roles.SeaOperator, null, new()
        {
            ["CurrentPassword"] = "Eski.Parola1", ["NewPassword"] = "Yeni.Parola2", ["ConfirmPassword"] = "Baska.Parola3"
        });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Yeni şifreler eşleşmiyor", html);
        Assert.Empty(host.Profiles.PasswordChanges);

        (status, _, _) = await host.PostFormAsync("/Hesap", "/Hesap/sifre", Roles.SeaOperator, null, new()
        {
            ["CurrentPassword"] = "Eski.Parola1", ["NewPassword"] = "Yeni.Parola2", ["ConfirmPassword"] = "Yeni.Parola2"
        });
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal(("u-1", "Eski.Parola1", "Yeni.Parola2"), Assert.Single(host.Profiles.PasswordChanges));
    }
}
