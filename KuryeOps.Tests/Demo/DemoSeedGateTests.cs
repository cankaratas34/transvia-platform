using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests.Demo;

/// <summary>
/// "Demo verisini yükle": Development'ta her zaman, canlıda yalnızca Demo:EnableSeedButton=true iken; ikisinde de yalnızca Admin.
/// Kapalıyken anonim de Admin de 404 alır (uç noktanın varlığı sızmaz).
/// </summary>
public class DemoSeedGateTests
{
    private sealed class RoleAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Headers["X-Test-Role"].ToString() is not { Length: > 0 } role) return Task.FromResult(AuthenticateResult.NoResult());
            var id = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Role, role)], "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(id), "Test")));
        }
    }

    private static async Task<HttpClient> Client(string environment, bool? seedButton)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (seedButton is { } on) builder.Configuration["Demo:EnableSeedButton"] = on ? "true" : "false";
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, RoleAuth>("Test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddKuryeOpsDevelopmentOnly(builder.Environment);
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(DemoControlController).Assembly);
        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return app.GetTestClient();
    }

    private static async Task<HttpStatusCode> Send(HttpClient client, string method, string path, string role = "")
    {
        var req = new HttpRequestMessage(new HttpMethod(method), path);
        if (role.Length > 0) req.Headers.Add("X-Test-Role", role);
        return (await client.SendAsync(req)).StatusCode;
    }

    public static TheoryData<string, string> Endpoints => new()
    {
        { "GET", "/DemoVerisi" },
        { "POST", "/DemoKontrol/seed-yukle" }
    };

    [Theory, MemberData(nameof(Endpoints))]
    public async Task Production_without_setting_is_404_for_everyone(string method, string path)
    {
        foreach (var setting in new bool?[] { null, false })
        {
            var client = await Client("Production", setting);
            Assert.Equal(HttpStatusCode.NotFound, await Send(client, method, path));
            Assert.Equal(HttpStatusCode.NotFound, await Send(client, method, path, Roles.Admin));
        }
    }

    [Theory, MemberData(nameof(Endpoints))]
    public async Task Production_with_setting_is_admin_only(string method, string path)
    {
        var client = await Client("Production", true);
        Assert.Equal(HttpStatusCode.Unauthorized, await Send(client, method, path));
        Assert.Equal(HttpStatusCode.Forbidden, await Send(client, method, path, Roles.Dispatcher));
        Assert.Equal(HttpStatusCode.Forbidden, await Send(client, method, path, Roles.MerchantStaff));
        if (method == "POST") Assert.Equal(HttpStatusCode.BadRequest, await Send(client, method, path, Roles.Admin));   // antiforgery'siz
    }

    [Fact]
    public async Task Development_keeps_seed_button_for_admin_without_setting()
    {
        var client = await Client("Development", null);
        Assert.Equal(HttpStatusCode.Unauthorized, await Send(client, "POST", "/DemoKontrol/seed-yukle"));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(client, "POST", "/DemoKontrol/seed-yukle", Roles.Admin));
    }

    [Fact]
    public async Task Other_demo_controls_stay_development_only_even_with_setting()
    {
        var client = await Client("Production", true);
        Assert.Equal(HttpStatusCode.NotFound, await Send(client, "POST", "/DemoKontrol/sifirla", Roles.Admin));
        Assert.Equal(HttpStatusCode.NotFound, await Send(client, "GET", "/DemoKontrol", Roles.Admin));
    }
}
