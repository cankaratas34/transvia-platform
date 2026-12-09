using System.Net;
using KuryeOps.Web.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuryeOps.Tests;

public class SecurityHeadersTests
{
    private static async Task<HttpClient> Client(string environment = "Development")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Services.AddKuryeOpsCookiePolicy(builder.Environment);
        var app = builder.Build();
        app.UseKuryeOpsSecurityHeaders(["https://server.arcgisonline.com/ArcGIS/tile/{z}/{y}/{x}"]);
        app.UseKuryeOpsStatusPages();
        app.UseCookiePolicy();
        app.MapGet("/sayfa", (HttpContext http) =>
        {
            http.Response.Cookies.Append("deneme", "1");
            return Results.Content("<html></html>", "text/html");
        });
        app.MapGet("/Courier", () => Results.Content("<html></html>", "text/html"));
        app.MapGet("/api/v1/ornek", () => Results.Json(new { ok = true }));
        await app.StartAsync();
        return app.GetTestClient();
    }

    [Theory]
    [InlineData("/sayfa", HttpStatusCode.OK)]
    [InlineData("/api/v1/ornek", HttpStatusCode.OK)]
    [InlineData("/api/v1/yok", HttpStatusCode.NotFound)]
    public async Task Security_Headers_Present_On_Html_And_Api(string path, HttpStatusCode status)
    {
        var response = await (await Client()).GetAsync(path);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Header(response, "Referrer-Policy"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Contains("geolocation=()", Header(response, "Permissions-Policy"));
        var csp = Header(response, "Content-Security-Policy-Report-Only");
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("https://server.arcgisonline.com", csp);   // karo sunucusu yapılandırmadan
        Assert.False(response.Headers.Contains("Content-Security-Policy"), "CSP yalnızca rapor kipinde olmalı (sayfaları kırmaz).");
    }

    [Fact]
    public async Task Geolocation_Allowed_Only_On_Courier_Pages()
    {
        var response = await (await Client()).GetAsync("/Courier");

        Assert.Contains("geolocation=(self)", Header(response, "Permissions-Policy"));
    }

    [Fact]
    public async Task Production_Cookies_Are_Secure_HttpOnly_SameSite()
    {
        var response = await (await Client("Production")).GetAsync("/sayfa");

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("deneme="));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Development_Cookies_Are_HttpOnly_But_Work_Over_Http()
    {
        var response = await (await Client()).GetAsync("/sayfa");

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("deneme="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);
    }

    private static string Header(HttpResponseMessage r, string name) =>
        r.Headers.TryGetValues(name, out var v) ? string.Join(",", v)
        : r.Content.Headers.TryGetValues(name, out var c) ? string.Join(",", c) : "";
}
