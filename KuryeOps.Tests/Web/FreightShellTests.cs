using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Billing;

namespace KuryeOps.Tests.Screens;

public class FreightShellTests
{
    internal static async Task<HttpClient> Client(string plan) => (await FreightWebHost.StartAsync(plan)).Client;

    internal static async Task<(HttpStatusCode Status, string Html)> Get(HttpClient c, string path, string role, int? merchant = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Add("X-Test-Role", role);
        if (merchant is { } m) req.Headers.Add("X-Test-Merchant", m.ToString());
        var res = await c.SendAsync(req);
        return (res.StatusCode, WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Shell_renders_mode_theme_attribute_and_nav_for_entitled_modes_only()
    {
        var c = await Client("growth");
        var (status, html) = await Get(c, "/Deniz", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-mode=\"sea\"", html);
        Assert.Contains("href=\"/Deniz\"", html);
        Assert.Contains("href=\"/Hava\"", html);
        Assert.DoesNotContain("href=\"/Demiryolu\"", html);
        Assert.Contains("SİMÜLASYON", html);
        Assert.Contains("/js/map/entity-layer.js", html);
        Assert.Contains("leaflet.js", html);

        (status, html) = await Get(c, "/Hava", Roles.MerchantStaff, 1);
        Assert.Contains("data-mode=\"air\"", html);
    }

    [Fact]
    public async Task Mode_outside_plan_shows_upgrade_message_with_403()
    {
        var c = await Client("growth");
        var (status, html) = await Get(c, "/Demiryolu", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Scale", html);
        Assert.Contains("data-mode=\"rail\"", html);

        var starter = await Client("starter");
        (status, _) = await Get(starter, "/Deniz", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Operations_see_every_mode_and_courier_is_refused()
    {
        var c = await Client("starter");
        var (status, html) = await Get(c, "/Demiryolu", Roles.Admin);
        Assert.Equal(HttpStatusCode.OK, status);
        foreach (var href in new[] { "/Deniz", "/Hava", "/Demiryolu" }) Assert.Contains($"href=\"{href}\"", html);
        (status, _) = await Get(c, "/Deniz", Roles.Courier);
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Assistant_panel_on_mode_screens_only_when_ai_addon_is_on()
    {
        var host = await FreightWebHost.StartAsync();

        // Mağaza 1: ek paket yok → mod ekranında asistan hiç yok (ek paket kartı da yok).
        var (_, off, _) = await host.GetAsync("/Deniz", Roles.MerchantStaff, 1);
        Assert.DoesNotContain("as-drawer", off);
        Assert.DoesNotContain("as-fab", off);

        host.Db.MerchantAddOns.Add(new MerchantAddOn { MerchantId = 1, AddOnCode = AddOnCatalog.AiAssistant, IsEnabled = true, ChangedAt = FreightTestDb.Now });
        await host.Db.SaveChangesAsync();
        var (_, on, _) = await host.GetAsync("/Deniz", Roles.MerchantStaff, 1);
        Assert.Contains("id=\"as-drawer\"", on);
        Assert.Contains("data-sheet-panel=\"Asistan\"", on);          // mobilde çekmece sekmesi
        Assert.Contains("Hangi konteynerlerde demuraj riski var?", on);
        Assert.Contains("data-as-suggest", on);

        // Admin her zaman görür; demiryolu ekranında taslak önerisi. (Mod operatörlerine asistan açılmaz: araçları modlar arası.)
        var (_, rail, _) = await host.GetAsync("/Demiryolu", Roles.Admin);
        Assert.Contains("id=\"as-drawer\"", rail);
        Assert.Contains("bilgilendirme taslağı", rail);
    }
}
