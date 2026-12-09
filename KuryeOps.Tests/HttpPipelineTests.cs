using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuryeOps.Tests;

/// <summary>Gerçek controller'lar ve Program.cs'in kullandığı aynı uzantılarla küçük bir test sunucusu.</summary>
public class HttpPipelineTests
{
    private sealed class FakeTracking : ITrackingService
    {
        public Task<TrackingViewModel?> GetAsync(string token, CancellationToken ct, bool includeRoute = false) =>
            Task.FromResult<TrackingViewModel?>(null);
    }

    private static async Task<HttpClient> Client(int trackingLimit = 60)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(TrackingController).Assembly);
        builder.Services.AddSingleton<ITrackingService, FakeTracking>();
        builder.Services.AddKuryeOpsRateLimits(trackingLimit);
        var app = builder.Build();
        app.UseKuryeOpsStatusPages();
        app.UseRouting();
        app.UseRateLimiter();
        app.MapControllers();
        await app.StartAsync();
        return app.GetTestClient();
    }

    [Fact]
    public async Task Tracking_Data_Is_Rate_Limited()
    {
        var client = await Client(trackingLimit: 3);
        var token = new string('a', 64);

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/t/{token}/data")).StatusCode);

        var limited = await client.GetAsync($"/t/{token}/data");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        var body = await limited.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Çok fazla istek", body.GetProperty("title").GetString());
        Assert.True(limited.Headers.RetryAfter is not null);

        // Sınır token başına: başka bir takip bağlantısı etkilenmez.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/t/{new string('b', 64)}/data")).StatusCode);
    }

    [Fact]
    public async Task Api_405_Returns_Problem_Json()
    {
        var client = await Client();

        var response = await client.DeleteAsync("/api/v1/orders");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(405, body.GetProperty("status").GetInt32());
        Assert.Equal("Bu adres bu HTTP yöntemini desteklemiyor", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Api_Unknown_Path_Returns_Problem_Json_404()
    {
        var client = await Client();

        var response = await client.GetAsync("/api/v1/yok");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Kaynak bulunamadı", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
    }
}
