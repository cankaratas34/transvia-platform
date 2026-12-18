using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Site;

/// <summary>A7: paket seçici, kayıt, admin listesi, admin bildirimi, bal tuzağı, çift gönderim.</summary>
public class QuoteFlowTests
{
    private static Dictionary<string, string> Form(string plan = "growth", string email = "selin@ornek-lojistik.example", string? source = null)
    {
        var f = new Dictionary<string, string>
        {
            ["FullName"] = "Selin Aras", ["Company"] = "Örnek Lojistik", ["Email"] = email, ["Phone"] = "+90 500 000 00 99",
            ["Plan"] = plan, ["Message"] = "İki depo, ayda 900 sipariş", ["Website"] = ""
        };
        if (source is not null) f["Source"] = source;
        return f;
    }

    [Fact]
    public async Task Plan_link_preselects_plan()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/paketler?plan=scale", "");
        Assert.Matches("<option value=\"scale\" selected", html);
        Assert.Contains("value=\"undecided\"", html);
        Assert.Matches("href=\"#teklif\"[^>]*data-plan=\"growth\"", html);
        (_, html, _) = await host.GetAsync("/", "");
        Assert.Matches("<option value=\"undecided\" selected", html);
    }

    [Fact]
    public async Task Valid_post_creates_row_with_plan_and_status_new()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, res) = await host.PostFormAsync("/paketler", "/Teklif", "", null, Form("growth"));
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/Teklif/Tesekkurler", res.Headers.Location!.OriginalString);
        var q = await host.Db.QuoteRequests.SingleAsync();
        Assert.Equal(("growth", "New", "Örnek Lojistik"), (q.PlanCode, q.Status, q.Company));
    }

    [Fact]
    public async Task Unknown_plan_is_stored_as_undecided()
    {
        var host = await FreightWebHost.StartAsync();
        await host.PostFormAsync("/", "/Teklif", "", null, Form("platinum"));
        Assert.Equal("undecided", (await host.Db.QuoteRequests.SingleAsync()).PlanCode);
    }

    [Fact]
    public async Task Created_quote_appears_in_admin_list()
    {
        var host = await FreightWebHost.StartAsync();
        await host.PostFormAsync("/paketler", "/Teklif", "", null, Form("scale"));
        var (status, html, _) = await host.GetAsync("/Teklifler", "Admin");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<th>Paket</th>", html);
        Assert.Contains("Scale", html);
        Assert.Contains("Örnek Lojistik", html);
        Assert.Contains("Selin Aras", html);
        Assert.Contains("Yeni", html);
    }

    [Fact]
    public async Task Honeypot_filled_creates_nothing_and_no_notification()
    {
        var host = await FreightWebHost.StartAsync();
        var bot = Form(); bot["Website"] = "http://spam.example";
        var (status, _, _) = await host.PostFormAsync("/paketler", "/Teklif", "", null, bot);
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal(0, await host.Db.QuoteRequests.CountAsync());
        Assert.Equal(0, await host.Db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Double_submit_within_60_seconds_creates_one_row()
    {
        var host = await FreightWebHost.StartAsync();
        await host.PostFormAsync("/paketler", "/Teklif", "", null, Form());
        var (status, _, res) = await host.PostFormAsync("/paketler", "/Teklif", "", null, Form());
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/Teklif/Tesekkurler", res.Headers.Location!.OriginalString);
        Assert.Equal(1, await host.Db.QuoteRequests.CountAsync());
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        await host.PostFormAsync("/paketler", "/Teklif", "", null, Form());
        Assert.Equal(2, await host.Db.QuoteRequests.CountAsync());
    }

    [Fact]
    public async Task Admins_get_in_app_notification()
    {
        var host = await FreightWebHost.StartAsync();
        await host.PostFormAsync("/paketler", "/Teklif", "", null, Form());
        var notes = await host.Db.Notifications.ToListAsync();
        Assert.Equal(FakeUserDirectory.AdminIds.Order(), notes.Select(n => n.UserId!).Order());
        Assert.All(notes, n => Assert.Equal("Yeni teklif talebi", n.Title));
        Assert.All(notes, n => Assert.Contains("Örnek Lojistik", n.Body));
    }

    [Fact]
    public async Task Invalid_email_on_plans_page_shows_error_on_plans_page()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.PostFormAsync("/paketler", "/Teklif", "", null, Form(email: "gecersiz", source: "paketler"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Geçerli bir e-posta adresi girin.", html);
        Assert.Contains("id=\"page-title\"", html);
        Assert.Matches("<option value=\"growth\" selected", html);
        Assert.Equal(0, await host.Db.QuoteRequests.CountAsync());
    }

    [Fact]
    public void Quote_script_locks_button_and_selects_plan()
    {
        var js = SiteFiles.Read("wwwroot/js/transvia.js");
        Assert.Contains("transvia:plan", js);
        Assert.Contains("form.quote", js);
        Assert.Contains("disabled", js);
    }
}

/// <summary>Testlerde Identity yok: sabit admin ve firma kullanıcıları.</summary>
public sealed class FakeUserDirectory : IUserDirectory
{
    public static readonly string[] AdminIds = ["admin-1", "admin-2"];
    public Dictionary<int, string[]> Managers { get; } = [];

    public Task<IReadOnlyList<string>> UserIdsInRoleAsync(string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(role == "Admin" ? AdminIds : []);

    public Task<IReadOnlyList<string>> CompanyManagerIdsAsync(int merchantId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(Managers.GetValueOrDefault(merchantId) ?? []);
}
