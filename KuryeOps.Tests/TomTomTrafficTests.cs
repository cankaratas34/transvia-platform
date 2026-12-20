using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Traffic;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

/// <summary>Sahte HTTP işleyicisiyle: TomTom'a gerçek çağrı yok. Anahtar sahtedir.</summary>
public class TomTomTrafficTests
{
    private const string Flow = """{"flowSegmentData":{"currentSpeed":25,"freeFlowSpeed":50,"currentTravelTime":120,"freeFlowTravelTime":60,"confidence":0.95,"roadClosure":false}}""";
    // Üsküdar çevresi; İstanbul saati 12:00 (09:00 UTC).
    private static UtcFixedTime Clock() => new(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc));

    private static TomTomFlowClient Client(FakeHttpHandler handler, UtcFixedTime? clock = null, string? key = "sahte-anahtar", Action<TomTomOptions>? tweak = null)
    {
        var o = new TrafficOptions { Provider = "TomTom", TomTom = { ApiKey = key } };
        tweak?.Invoke(o.TomTom);
        return new TomTomFlowClient(new HttpClient(handler), Options.Create(o), clock ?? Clock());
    }

    // ---- istemci ----

    [Fact]
    public async Task Normal_Response_Becomes_Free_Flow_Over_Current_Speed()
    {
        var handler = FakeHttpHandler.Json(Flow);

        var factor = await Client(handler).GetFactorAsync(41.0256, 29.0150);

        Assert.Equal(2.00m, factor);
        var (req, _) = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Get, req.Method);
        Assert.StartsWith("https://api.tomtom.com/traffic/services/4/flowSegmentData/absolute/10/json?point=", req.RequestUri!.ToString());
        Assert.Contains("unit=KMPH", req.RequestUri.Query);
        Assert.Contains("key=sahte-anahtar", req.RequestUri.Query);
    }

    [Theory]
    [InlineData("""{"flowSegmentData":{"currentSpeed":60,"freeFlowSpeed":50}}""", 1.00)]          // hızlıysa akıcı: 1'in altına inmez
    [InlineData("""{"flowSegmentData":{"currentSpeed":1,"freeFlowSpeed":50}}""", 4.00)]           // üst sınır
    public async Task Factor_Is_Clamped(string json, double expected) =>
        Assert.Equal((decimal)expected, await Client(FakeHttpHandler.Json(json)).GetFactorAsync(41.0, 29.0));

    [Theory]
    [InlineData("""{"flowSegmentData":{"currentSpeed":0,"freeFlowSpeed":50}}""")]
    [InlineData("""{"flowSegmentData":{"roadClosure":true,"currentSpeed":5,"freeFlowSpeed":50}}""")]
    [InlineData("""{"baska":1}""")]
    [InlineData("degil json")]
    public async Task Unusable_Body_Gives_Null(string body) =>
        Assert.Null(await Client(FakeHttpHandler.Json(body)).GetFactorAsync(41.0, 29.0));

    [Fact]
    public async Task Same_Grid_Cell_Is_Served_From_Cache_Until_It_Expires()
    {
        var clock = Clock();
        var handler = FakeHttpHandler.Json(Flow);
        var client = Client(handler, clock);

        await client.GetFactorAsync(41.0301, 29.0101);
        await client.GetFactorAsync(41.0302, 29.0102);   // aynı hücre (≈2 km ızgara)
        Assert.Single(handler.Calls);

        clock.Advance(TimeSpan.FromMinutes(9));
        await client.GetFactorAsync(41.0301, 29.0101);
        Assert.Single(handler.Calls);

        clock.Advance(TimeSpan.FromMinutes(2));          // varsayılan 10 dk geçti
        await client.GetFactorAsync(41.0301, 29.0101);
        Assert.Equal(2, handler.Calls.Count);

        await client.GetFactorAsync(41.5, 29.5);          // başka hücre
        Assert.Equal(3, handler.Calls.Count);
    }

    [Fact]
    public async Task Cache_Never_Drops_Below_Five_Minutes()
    {
        var clock = Clock();
        var handler = FakeHttpHandler.Json(Flow);
        var client = Client(handler, clock, tweak: t => t.CacheMinutes = 1);

        await client.GetFactorAsync(41.0, 29.0);
        clock.Advance(TimeSpan.FromMinutes(4));
        await client.GetFactorAsync(41.0, 29.0);
        Assert.Single(handler.Calls);
        clock.Advance(TimeSpan.FromMinutes(2));
        await client.GetFactorAsync(41.0, 29.0);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task Parallel_Requests_For_One_Cell_Make_One_Call()
    {
        var handler = new FakeHttpHandler(async (_, _) =>
        {
            await Task.Delay(100);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Flow) };
        });
        var client = Client(handler);

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.GetFactorAsync(41.0, 29.0)));

        Assert.All(results, r => Assert.Equal(2.00m, r));
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task Outbound_Concurrency_Is_Limited()
    {
        int running = 0, peak = 0;
        var handler = new FakeHttpHandler(async (_, _) =>
        {
            var now = Interlocked.Increment(ref running);
            lock (handler0) peak = Math.Max(peak, now);
            await Task.Delay(80);
            Interlocked.Decrement(ref running);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Flow) };
        });
        var client = Client(handler, tweak: t => t.MaxConcurrency = 2);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => client.GetFactorAsync(40.0 + i, 29.0)));

        Assert.Equal(8, handler.Calls.Count);
        Assert.InRange(peak, 1, 2);
    }
    private static readonly object handler0 = new();

    [Fact]
    public async Task Http_Error_Gives_Null_And_Is_Not_Retried_Immediately()
    {
        var clock = Clock();
        var handler = FakeHttpHandler.Json("""{"error":"x"}""", HttpStatusCode.Forbidden);
        var client = Client(handler, clock);

        Assert.Null(await client.GetFactorAsync(41.0, 29.0));
        Assert.Null(await client.GetFactorAsync(41.0, 29.0));
        Assert.Single(handler.Calls);                       // hata kısa süre önbellekte: kotayı yakmaz

        clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Null(await client.GetFactorAsync(41.0, 29.0));
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task Timeout_Gives_Null()
    {
        var handler = new FakeHttpHandler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(); });

        Assert.Null(await Client(handler, tweak: t => t.TimeoutSeconds = 1).GetFactorAsync(41.0, 29.0));
    }

    [Fact]
    public async Task Network_Error_Gives_Null()
    {
        var handler = new FakeHttpHandler((_, _) => throw new HttpRequestException("bağlantı yok"));

        Assert.Null(await Client(handler).GetFactorAsync(41.0, 29.0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Missing_Key_Never_Calls_The_Network(string? key)
    {
        var handler = FakeHttpHandler.Json(Flow);
        var client = Client(handler, key: key);

        Assert.False(client.IsConfigured);
        Assert.Null(await client.GetFactorAsync(41.0, 29.0));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Daily_Budget_Stops_Calls_And_Resets_Next_Day()
    {
        var clock = Clock();
        var handler = FakeHttpHandler.Json(Flow);
        var client = Client(handler, clock, tweak: t => t.DailyBudget = 2);

        Assert.NotNull(await client.GetFactorAsync(40.0, 29.0));
        Assert.NotNull(await client.GetFactorAsync(41.0, 29.0));
        Assert.Null(await client.GetFactorAsync(42.0, 29.0));    // bütçe doldu
        Assert.Equal(2, handler.Calls.Count);

        clock.Advance(TimeSpan.FromDays(1));
        Assert.NotNull(await client.GetFactorAsync(42.0, 29.0));
        Assert.Equal(3, handler.Calls.Count);
    }

    // ---- servis: simülasyon yedeği ----

    private sealed class FakeFlow(Func<decimal?> answer, bool configured = true) : ITomTomFlowClient
    {
        public int Calls;
        public bool IsConfigured => configured;
        public Task<decimal?> GetFactorAsync(double lat, double lon, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(answer());
        }
    }

    private static (TomTomTrafficService Svc, TrafficService Sim) Service(ITomTomFlowClient flow)
    {
        var db = TestDb.Create();
        db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.99m, CenterLng = 29.03m, IsActive = true, TrafficFactor = 1.4m });
        db.SaveChanges();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var sim = new TrafficService(db, cache);
        return (new TomTomTrafficService(sim, flow, db, cache, Clock()), sim);
    }

    [Fact]
    public async Task Live_Factor_Is_Used_For_Now()
    {
        var flow = new FakeFlow(() => 1.85m);
        var (svc, _) = Service(flow);

        Assert.Equal(1.85m, await svc.GetFactorAsync(1, 12.0));
        Assert.Equal(1.85m, (await svc.GetFactorsAsync(12.2))[1]);
        Assert.Equal(TrafficLevel.Jammed, TrafficService.LevelOf(await svc.GetFactorAsync(1, 12.0)));
    }

    [Fact]
    public async Task Other_Hours_Use_The_Simulation_Without_Calling_TomTom()
    {
        var flow = new FakeFlow(() => 1.85m);
        var (svc, sim) = Service(flow);

        Assert.Equal(await sim.GetFactorAsync(1, 3.0), await svc.GetFactorAsync(1, 3.0));   // saat kaydırıcısı
        Assert.Equal(0, flow.Calls);
    }

    [Fact]
    public async Task No_Live_Data_Falls_Back_To_The_Simulation()
    {
        var (svc, sim) = Service(new FakeFlow(() => null));

        Assert.Equal(await sim.GetFactorAsync(1, 12.0), await svc.GetFactorAsync(1, 12.0));
        Assert.Equal(1.4m, (await svc.GetFactorsAsync(12.0))[1]);
    }

    [Fact]
    public async Task A_Throwing_Client_Never_Surfaces()
    {
        var (svc, sim) = Service(new FakeFlow(() => throw new InvalidOperationException("patladı")));

        Assert.Equal(await sim.GetFactorAsync(1, 12.0), await svc.GetFactorAsync(1, 12.0));
        Assert.Equal(1.4m, (await svc.GetFactorsAsync(12.0))[1]);
    }

    [Fact]
    public async Task Missing_Key_Uses_The_Simulation_And_Never_Asks()
    {
        var flow = new FakeFlow(() => 3m, configured: false);
        var (svc, sim) = Service(flow);

        Assert.Equal(await sim.GetFactorAsync(1, 12.0), await svc.GetFactorAsync(1, 12.0));
        Assert.Equal(0, flow.Calls);
    }

    [Fact]
    public async Task Unknown_Zone_Uses_The_Simulation()
    {
        var flow = new FakeFlow(() => 3m);
        var (svc, sim) = Service(flow);

        Assert.Equal(await sim.GetFactorAsync(99, 12.0), await svc.GetFactorAsync(99, 12.0));
        Assert.Equal(0, flow.Calls);
    }

    [Fact]
    public void Estimate_Is_Unchanged()
    {
        var (svc, sim) = Service(new FakeFlow(() => 1m));

        Assert.Equal(sim.Estimate(10, 30, 1.5m), svc.Estimate(10, 30, 1.5m));
    }

    // ---- ayar ve DI ----

    private static ITrafficService Resolve(Dictionary<string, string?> settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(TestDb.Create());
        services.Configure<TrafficOptions>(config.GetSection(TrafficOptions.Section));
        services.AddKuryeOpsTraffic();
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ITrafficService>();
    }

    [Fact]
    public void Provider_Setting_Selects_The_Service()
    {
        Assert.IsType<TrafficService>(Resolve([]));
        Assert.IsType<TrafficService>(Resolve(new() { ["Traffic:Provider"] = "Simulated", ["Traffic:TomTom:ApiKey"] = "x" }));
        Assert.IsType<TrafficService>(Resolve(new() { ["Traffic:Provider"] = "TomTom" }));                                  // anahtar yok
        Assert.IsType<TomTomTrafficService>(Resolve(new() { ["Traffic:Provider"] = "TomTom", ["Traffic:TomTom:ApiKey"] = "x" }));
    }

    [Fact]
    public void Key_Is_Not_In_Repo_Json()
    {
        var root = Directory.GetParent(Directory.GetCurrentDirectory())!;
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "KuryeOps.slnx"))) root = root.Parent;
        foreach (var file in Directory.GetFiles(Path.Combine(root!.FullName, "KuryeOps.Web"), "appsettings*.json"))
            Assert.DoesNotContain("tomtom", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
    }
}
