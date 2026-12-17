using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Status;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests.Status;

/// <summary>Servis durumu kontrolleri: (a) veritabanı, (b) yanıt süresi eşiği, (c) webhook başarısızlık oranı, (d) harita sağlayıcısı, (e) istisna.</summary>
public class ServiceHealthCheckerTests
{
    private sealed class Ping(Func<CancellationToken, Task<bool>> f) : IDatabasePing
    {
        public Task<bool> CanConnectAsync(CancellationToken ct) => f(ct);
    }

    private sealed class Http(Func<HttpMethod, string, CancellationToken, Task<int>> f) : IStatusHttp
    {
        public List<string> Calls { get; } = [];
        public Task<int> SendAsync(HttpMethod method, string path, CancellationToken ct) { Calls.Add(method + " " + path); return f(method, path, ct); }
    }

    private sealed class Fixed(string service, ProbeResult result) : IServiceProbe
    {
        public string Service => service;
        public Task<ProbeResult> RunAsync(CancellationToken ct) => Task.FromResult(result);
    }

    private sealed class Throwing(string service) : IServiceProbe
    {
        public string Service => service;
        public Task<ProbeResult> RunAsync(CancellationToken ct) => throw new InvalidOperationException("bozuk kontrol");
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(f(request));
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static IOptions<StatusOptions> Options(int slowMs = 1000, int timeoutMs = 2000) =>
        Microsoft.Extensions.Options.Options.Create(new StatusOptions { SlowMs = slowMs, ProbeTimeoutMs = timeoutMs });

    private static ServiceHealthChecker Checker(IOptions<StatusOptions> options, params IServiceProbe[] probes) =>
        new(probes, options, NullLogger<ServiceHealthChecker>.Instance);

    private static Http Ok() => new((_, _, _) => Task.FromResult(200));

    private static IServiceProbe[] AllOperationalExcept(params string[] skip) =>
        StatusServiceCodes.All.Where(s => !skip.Contains(s)).Select(s => (IServiceProbe)new Fixed(s, new ProbeResult(HealthLevel.Operational, 20))).ToArray();

    [Fact]
    public async Task A_Database_reachable_is_operational_unreachable_or_timeout_is_outage()
    {
        var up = new SelfHttpProbe(StatusServiceCodes.Panel, "/Account/Login", Ok(), new Ping(_ => Task.FromResult(true)));
        var down = new SelfHttpProbe(StatusServiceCodes.Panel, "/Account/Login", Ok(), new Ping(_ => Task.FromResult(false)));
        var hang = new SelfHttpProbe(StatusServiceCodes.Panel, "/Account/Login", Ok(), new Ping(async ct => { await Task.Delay(Timeout.Infinite, ct); return true; }));
        var errors = new SelfHttpProbe(StatusServiceCodes.Panel, "/Account/Login", Ok(), new Ping(_ => throw new TimeoutException()));

        Assert.Equal(HealthLevel.Operational, Assert.Single(await Checker(Options(), up).CheckAllAsync(default)).Status);
        Assert.Equal(HealthLevel.Outage, Assert.Single(await Checker(Options(), down).CheckAllAsync(default)).Status);
        Assert.Equal(HealthLevel.Outage, Assert.Single(await Checker(Options(timeoutMs: 150), hang).CheckAllAsync(default)).Status);
        Assert.Equal(HealthLevel.Outage, Assert.Single(await Checker(Options(), errors).CheckAllAsync(default)).Status);
    }

    [Fact]
    public async Task A_Http_error_from_own_endpoint_is_outage()
    {
        var http = new Http((_, _, _) => Task.FromResult(503));
        var probe = new SelfHttpProbe(StatusServiceCodes.Api, "/api/v1/health", http);
        var check = Assert.Single(await Checker(Options(), probe).CheckAllAsync(default));
        Assert.Equal(HealthLevel.Outage, check.Status);
        Assert.Equal(["GET /api/v1/health"], http.Calls);
    }

    [Fact]
    public async Task B_Response_slower_than_threshold_is_degraded()
    {
        var slow = new Http(async (_, _, ct) => { await Task.Delay(150, ct); return 200; });
        var check = Assert.Single(await Checker(Options(slowMs: 50), new SelfHttpProbe(StatusServiceCodes.Api, "/api/v1/health", slow)).CheckAllAsync(default));
        Assert.Equal(HealthLevel.Degraded, check.Status);
        Assert.True(check.ResponseMs >= 100, $"ölçülen {check.ResponseMs} ms");

        var fast = Assert.Single(await Checker(Options(slowMs: 1000), new SelfHttpProbe(StatusServiceCodes.Api, "/api/v1/health", Ok())).CheckAllAsync(default));
        Assert.Equal(HealthLevel.Operational, fast.Status);
        Assert.Equal(1000, new StatusOptions().SlowMs);   // varsayılan eşik
    }

    [Fact]
    public async Task C_Webhook_failure_ratio_over_20_percent_in_last_hour_is_degraded()
    {
        using var db = FreightTestDb.Create();
        var clock = new UtcFixedTime(FreightTestDb.Now);
        db.WebhookEndpoints.Add(new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "https://ornek.test/hook", Secret = "s", IsActive = true, CreatedAt = FreightTestDb.Now });
        void Add(bool ok, int minutesAgo, int attempts = 1) => db.WebhookDeliveries.Add(new WebhookDelivery
        {
            WebhookEndpointId = 1, EventType = "order.updated", Payload = "{}", Success = ok, Attempts = attempts, CreatedAt = FreightTestDb.Now.AddMinutes(-minutesAgo)
        });
        for (var i = 0; i < 8; i++) Add(true, 10);
        Add(false, 20);
        for (var i = 0; i < 6; i++) Add(false, 90);   // bir saatten eski: sayılmaz
        Add(false, 5, attempts: 0);                    // henüz denenmemiş: sayılmaz
        await db.SaveChangesAsync();
        var probe = new WebhookProbe(db, clock, Options());
        Assert.Equal(HealthLevel.Operational, (await probe.RunAsync(default)).Status);   // 1/9 ≈ %11

        Add(false, 15); Add(false, 15);
        await db.SaveChangesAsync();
        var result = await probe.RunAsync(default);                                       // 3/11 ≈ %27
        Assert.Equal(HealthLevel.Degraded, result.Status);
        Assert.Null(result.ResponseMs);
    }

    [Fact]
    public async Task C_No_webhook_traffic_is_operational()
    {
        using var db = FreightTestDb.Create();
        var result = await new WebhookProbe(db, new UtcFixedTime(FreightTestDb.Now), Options()).RunAsync(default);
        Assert.Equal(HealthLevel.Operational, result.Status);
    }

    [Fact]
    public async Task D_Map_provider_down_degrades_only_map_layers_and_result_is_cached()
    {
        var handler = new Handler(r => new HttpResponseMessage(r.RequestUri!.Host.Contains("openstreetmap") ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK));
        var cache = new MemoryCache(new MemoryCacheOptions());
        var maps = new MapsProbe(new Factory(handler), cache);
        var checks = await Checker(Options(), [.. AllOperationalExcept(StatusServiceCodes.Maps), maps]).CheckAllAsync(default);

        Assert.Equal(StatusServiceCodes.All, checks.Select(c => c.Service));
        Assert.Equal(HealthLevel.Degraded, checks.Single(c => c.Service == StatusServiceCodes.Maps).Status);
        Assert.All(checks.Where(c => c.Service != StatusServiceCodes.Maps), c => Assert.Equal(HealthLevel.Operational, c.Status));
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Head, r.Method));
        Assert.Equal(2, handler.Requests.Count);   // OSM + Esri

        await maps.RunAsync(default);
        Assert.Equal(2, handler.Requests.Count);   // 60 sn önbellek: yeni istek yok

        var unreachable = new MapsProbe(new Factory(new Handler(_ => throw new HttpRequestException("yok"))), new MemoryCache(new MemoryCacheOptions()));
        Assert.Equal(HealthLevel.Degraded, (await unreachable.RunAsync(default)).Status);   // dış sağlayıcı: asla Outage
    }

    [Fact]
    public async Task E_Throwing_check_marks_only_that_service_outage()
    {
        var checks = await Checker(Options(), [.. AllOperationalExcept(StatusServiceCodes.Realtime), new Throwing(StatusServiceCodes.Realtime)]).CheckAllAsync(default);
        Assert.Equal(6, checks.Count);
        Assert.Equal(HealthLevel.Outage, checks.Single(c => c.Service == StatusServiceCodes.Realtime).Status);
        Assert.Equal(5, checks.Count(c => c.Status == HealthLevel.Operational));
    }
}
