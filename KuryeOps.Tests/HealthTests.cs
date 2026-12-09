using System.Net;
using KuryeOps.Web.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class HealthTests
{
    private sealed class Fixed(HealthStatus status, string description) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
            Task.FromResult(new HealthCheckResult(status, description));
    }

    private static async Task<HttpClient> Client(string environment, HealthStatus db, HealthStatus osrm)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddHealthChecks()
            .AddCheck("veritabani", new Fixed(db, "Veritabanı açıklaması"))
            .AddCheck("osrm", new Fixed(osrm, "Rota açıklaması"));
        var app = builder.Build();
        app.MapKuryeOpsHealth(detailed: app.Environment.IsDevelopment());
        await app.StartAsync();
        return app.GetTestClient();
    }

    [Fact]
    public async Task Development_Shows_Each_Check()
    {
        var response = await (await Client("Development", HealthStatus.Healthy, HealthStatus.Degraded)).GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);   // Degraded hâlâ 200: uygulama yedekle çalışıyor
        Assert.StartsWith("application/json", response.Content.Headers.ContentType!.ToString());
        Assert.Contains("\"status\": \"Degraded\"", body);
        Assert.Contains("\"name\": \"veritabani\"", body);
        Assert.Contains("\"name\": \"osrm\"", body);
        Assert.Contains("Rota açıklaması", body);
    }

    [Fact]
    public async Task Production_Shows_Only_Status()
    {
        var response = await (await Client("Production", HealthStatus.Healthy, HealthStatus.Healthy)).GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
    }

    [Fact]
    public async Task Unhealthy_Database_Returns_503_Without_Details_In_Production()
    {
        var response = await (await Client("Production", HealthStatus.Unhealthy, HealthStatus.Healthy)).GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", body);
        Assert.DoesNotContain("veritabani", body);
    }

    [Fact]
    public async Task Database_Check_Is_Healthy_When_Connectable()
    {
        using var db = TestDb.Create();
        var result = await new DatabaseHealthCheck(db, NullLogger<DatabaseHealthCheck>.Instance).CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    private sealed class Handler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(respond());
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { BaseAddress = new Uri("http://osrm.test/") };
    }

    [Fact]
    public async Task Osrm_Down_Is_Degraded_Not_Unhealthy_And_Cached()
    {
        var handler = new Handler(() => throw new HttpRequestException("bağlantı reddedildi (sunucu-adi)"));
        var check = new OsrmHealthCheck(new Factory(handler), new MemoryCache(new MemoryCacheOptions()), NullLogger<OsrmHealthCheck>.Instance);

        var first = await check.CheckHealthAsync(new HealthCheckContext());
        var second = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, first.Status);
        Assert.DoesNotContain("sunucu-adi", first.Description);       // hata metni yanıta sızmaz
        Assert.Equal(1, handler.Calls);                                // 60 sn önbellek
        Assert.Equal(first.Status, second.Status);
    }

    [Fact]
    public async Task Osrm_Ok_Is_Healthy()
    {
        var handler = new Handler(() => new HttpResponseMessage(HttpStatusCode.OK));
        var check = new OsrmHealthCheck(new Factory(handler), new MemoryCache(new MemoryCacheOptions()), NullLogger<OsrmHealthCheck>.Instance);
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
    }

    [Fact]
    public void Slow_Query_Warns_Only_Above_Threshold()
    {
        var logger = new ListLogger();
        var interceptor = new SlowQueryInterceptor(logger, new Microsoft.AspNetCore.Http.HttpContextAccessor(), TimeSpan.FromMilliseconds(200));

        Assert.False(interceptor.Record("SELECT 1", TimeSpan.FromMilliseconds(199)));
        Assert.True(interceptor.Record("SELECT 2", TimeSpan.FromMilliseconds(250)));
        var warning = Assert.Single(logger.Messages);
        Assert.Contains("Yavaş sorgu: 250 ms", warning);
        Assert.Contains("SELECT 2", warning);
    }

    private sealed class ListLogger : ILogger<SlowQueryInterceptor>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning) Messages.Add(formatter(state, exception));
        }
    }
}
