using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Traffic;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

    // ---- günlük ----

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter) =>
            Entries.Add((level, formatter(state, ex) + (ex is null ? "" : " | " + ex)));
    }

    private static (TomTomFlowClient Client, ListLogger<TomTomFlowClient> Log, UtcFixedTime Clock) Logged(FakeHttpHandler handler, Action<TomTomOptions>? tweak = null)
    {
        var clock = Clock();
        var log = new ListLogger<TomTomFlowClient>();
        var o = new TrafficOptions { Provider = "TomTom", TomTom = { ApiKey = "sahte-anahtar-123" } };
        tweak?.Invoke(o.TomTom);
        return (new TomTomFlowClient(new HttpClient(handler), Options.Create(o), clock, log), log, clock);
    }

    [Fact]
    public async Task Real_Call_Logs_Information_With_Cell_And_Factor_But_Cache_Hits_Do_Not()
    {
        var (client, log, _) = Logged(FakeHttpHandler.Json(Flow));

        await client.GetFactorAsync(41.0301, 29.0101);
        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("hücre", entry.Message);
        Assert.Contains("katsayı 2", entry.Message);   // katsayı

        await client.GetFactorAsync(41.0302, 29.0102);   // önbellek
        Assert.Single(log.Entries);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "HTTP 403")]
    [InlineData(HttpStatusCode.TooManyRequests, "HTTP 429")]
    public async Task Http_Failure_Logs_A_Warning_With_The_Reason(HttpStatusCode status, string reason)
    {
        var (client, log, _) = Logged(FakeHttpHandler.Json("{}", status));

        await client.GetFactorAsync(41.0, 29.0);
        await client.GetFactorAsync(41.0, 29.0);   // önbellekteki hata tekrar yazılmaz

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(reason, entry.Message);
        Assert.Contains("simülasyona", entry.Message);
    }

    [Fact]
    public async Task Timeout_Network_Unusable_And_Budget_Each_Log_A_Warning()
    {
        var (c1, l1, _) = Logged(new FakeHttpHandler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(); }), t => t.TimeoutSeconds = 1);
        await c1.GetFactorAsync(41.0, 29.0);
        Assert.Contains("zaman aşımı", Assert.Single(l1.Entries).Message);

        var (c2, l2, _) = Logged(new FakeHttpHandler((_, _) => throw new HttpRequestException("ayrıntı")));
        await c2.GetFactorAsync(41.0, 29.0);
        var network = Assert.Single(l2.Entries);
        Assert.Equal(LogLevel.Warning, network.Level);
        Assert.Contains("HttpRequestException", network.Message);
        Assert.DoesNotContain("ayrıntı", network.Message);   // istisna metni (adres içerebilir) yazılmaz

        var (c3, l3, _) = Logged(FakeHttpHandler.Json("""{"flowSegmentData":{"roadClosure":true}}"""));
        await c3.GetFactorAsync(41.0, 29.0);
        Assert.Equal(LogLevel.Warning, Assert.Single(l3.Entries).Level);

        var (c4, l4, _) = Logged(FakeHttpHandler.Json(Flow), t => t.DailyBudget = 0);
        await c4.GetFactorAsync(41.0, 29.0);
        Assert.Contains("bütçe", Assert.Single(l4.Entries).Message);
    }

    [Fact]
    public async Task No_Key_Writes_No_Log_And_The_Key_Or_Url_Never_Appears_In_Any_Log()
    {
        var (quiet, quietLog, _) = Logged(FakeHttpHandler.Json(Flow), t => t.ApiKey = null);
        await quiet.GetFactorAsync(41.0, 29.0);
        Assert.Empty(quietLog.Entries);

        foreach (var handler in new[]
        {
            FakeHttpHandler.Json(Flow), FakeHttpHandler.Json("{}", HttpStatusCode.Forbidden), FakeHttpHandler.Json("""{"x":1}"""),
            new FakeHttpHandler((_, _) => throw new HttpRequestException("https://api.tomtom.com/x?key=sahte-anahtar-123"))
        })
        {
            var (client, log, _) = Logged(handler);
            await client.GetFactorAsync(41.0, 29.0);
            Assert.NotEmpty(log.Entries);
            Assert.All(log.Entries, e =>
            {
                Assert.DoesNotContain("sahte-anahtar-123", e.Message);
                Assert.DoesNotContain("api.tomtom.com", e.Message);
                Assert.DoesNotContain("key=", e.Message);
            });
        }
    }

    [Fact]
    public async Task Service_Warns_When_It_Falls_Back_Because_Of_An_Exception()
    {
        var db = TestDb.Create();
        db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.99m, CenterLng = 29.03m, IsActive = true, TrafficFactor = 1.4m });
        db.SaveChanges();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var log = new ListLogger<TomTomTrafficService>();
        var svc = new TomTomTrafficService(new TrafficService(db, cache), new FakeFlow(() => throw new InvalidOperationException("gizli ayrıntı")), db, cache, Clock(), null, log);

        Assert.Equal(1.4m, await svc.GetFactorAsync(1, 12.0));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("InvalidOperationException", entry.Message);
        Assert.DoesNotContain("gizli", entry.Message);
    }

    // ---- ekran etiketi ----

    [Theory]
    [InlineData("TomTom", "x", true)]
    [InlineData("tomtom", "x", true)]
    [InlineData("TomTom", null, false)]
    [InlineData("TomTom", " ", false)]
    [InlineData("Simulated", "x", false)]
    [InlineData("", "x", false)]
    public void Live_Label_Needs_Provider_And_Key(string provider, string? key, bool live) =>
        Assert.Equal(live, new TrafficOptions { Provider = provider, TomTom = { ApiKey = key } }.LiveEnabled);

    [Fact]
    public void Dashboard_Source_Label_Exists_In_Both_Languages_And_Never_Carries_The_Key()
    {
        var root = Directory.GetParent(Directory.GetCurrentDirectory())!;
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "KuryeOps.slnx"))) root = root.Parent;
        foreach (var lang in new[] { "tr", "en" })
        {
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root!.FullName, "KuryeOps.Web", "Resources", "Panel", $"panel.{lang}.json")))!;
            Assert.Contains("TomTom", (string)json["dash.traffic.tomtom"]!);
            Assert.Contains("TrafficSnapshots", (string)json["dash.traffic.sim"]!);
        }
        var view = File.ReadAllText(Path.Combine(root!.FullName, "KuryeOps.Web", "Views", "Dashboard", "Index.cshtml"));
        Assert.Contains("TrafficCfg.Value.LiveEnabled", view);
        Assert.DoesNotContain("ApiKey", view);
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
