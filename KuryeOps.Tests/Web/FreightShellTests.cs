using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests.Screens;

public class FreightShellTests
{
    private sealed class HeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.Name, "test"), new(ClaimTypes.Role, role.ToString()) };
            if (Request.Headers.TryGetValue("X-Test-Merchant", out var m)) claims.Add(new Claim(AppClaims.MerchantId, m.ToString()));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")), "Test")));
        }
    }

    internal static async Task<HttpClient> Client(string plan)
    {
        var db = FreightTestDb.Create(plan);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderAuth>("Test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(FreightController).Assembly);
        builder.Services.AddSingleton<KuryeOpsDbContext>(db);
        builder.Services.AddSingleton<IPlanService>(FreightTestDb.Plans(db));
        builder.Services.AddScoped<IFeatureGate, FeatureGate>();
        builder.Services.AddScoped<IFreightModeAccess, FreightModeAccess>();
        builder.Services.AddSingleton<FeedStatus>();
        builder.Services.AddScoped<SectorContext>();
        builder.Services.AddScoped<ISectorContext>(sp => sp.GetRequiredService<SectorContext>());
        builder.Services.AddScoped<ITermService, TermService>();
        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return app.GetTestClient();
    }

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
        var (status, html) = await Get(c, "/Demiryolu", Roles.Dispatcher);
        Assert.Equal(HttpStatusCode.OK, status);
        foreach (var href in new[] { "/Deniz", "/Hava", "/Demiryolu" }) Assert.Contains($"href=\"{href}\"", html);
        (status, _) = await Get(c, "/Deniz", Roles.Courier);
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }
}
