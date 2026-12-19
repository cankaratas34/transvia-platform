using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Site;
using KuryeOps.Web.Services.Weather;
using KuryeOps.Web.ViewComponents;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 16: hava durumu. Gerçek ağ yok: sahte HttpMessageHandler.</summary>
public class WeatherTests
{
    private const string Json = """{"current":{"time":"2026-12-10T12:00","temperature_2m":8.6,"weather_code":61,"wind_speed_10m":22.4,"precipitation":0.4}}""";
    private static readonly WeatherCity Ist = new("İstanbul", 41.01m, 28.98m, true);
    private static readonly PanelStrings Tr = new PanelText().For("tr");

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public int Calls;
        public List<string> Urls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            lock (Urls) Urls.Add(request.RequestUri!.ToString());
            return respond(request, ct);
        }
    }

    private sealed class Factory(HttpMessageHandler h) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
    }

    private static HttpResponseMessage Ok(string body = Json) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static (WeatherService Svc, Handler H, MemoryCache Cache) Make(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond, string? baseUrl = "https://ornek.test/v1/forecast")
    {
        var h = new Handler(respond);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [WeatherService.ConfigKey] = baseUrl }).Build();
        return (new WeatherService(new Factory(h), cache, config, new UtcFixedTime(FreightTestDb.Now), NullLogger<WeatherService>.Instance), h, cache);
    }

    [Fact]
    public async Task Parses_current_values_and_builds_url_from_config()
    {
        var (svc, h, _) = Make((_, _) => Task.FromResult(Ok()));
        var w = Assert.Single(await svc.GetAsync([Ist], default));
        Assert.False(w.Stale);
        Assert.Equal(8.6, w.Now!.TempC);
        Assert.Equal(61, w.Now.Code);
        Assert.Equal(22.4, w.Now.WindKmh);
        Assert.Equal(0.4, w.Now.PrecipMm);
        var url = Assert.Single(h.Urls);
        Assert.StartsWith("https://ornek.test/v1/forecast?latitude=41.01&longitude=28.98&", url);
        Assert.Contains("current=temperature_2m,weather_code,wind_speed_10m,precipitation", url);
        Assert.Contains("timezone=Europe%2FIstanbul", url);
        Assert.Equal("rain", Wmo.Group(61));
    }

    [Fact]
    public async Task Cache_and_concurrent_requests_make_one_call()
    {
        var gate = new TaskCompletionSource();
        var (svc, h, _) = Make(async (_, _) => { await gate.Task; return Ok(); });
        var a = svc.GetAsync([Ist], default);
        var b = svc.GetAsync([Ist], default);
        gate.SetResult();
        await Task.WhenAll(a, b);
        await svc.GetAsync([Ist], default);
        Assert.Equal(1, h.Calls);
        Assert.Equal(TimeSpan.FromMinutes(30), WeatherService.CacheFor);
    }

    [Fact]
    public async Task Timeout_and_error_never_throw_and_keep_last_good_value()
    {
        var fail = false;
        var (svc, h, cache) = Make((_, _) => Task.FromResult(fail ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : Ok()));
        await svc.GetAsync([Ist], default);
        cache.Remove("wx:41.01,28.98");                // 30 dakika doldu
        fail = true;
        var w = Assert.Single(await svc.GetAsync([Ist], default));
        Assert.True(w.Stale);
        Assert.Equal(8.6, w.Now!.TempC);

        var (slow, _, _) = Make(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return Ok(); });
        var started = DateTime.UtcNow;
        var none = Assert.Single(await slow.GetAsync([Ist], default));
        Assert.Null(none.Now);
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(10));

        var (broken, _, _) = Make((_, _) => Task.FromResult(Ok("{\"nope\":1}")));
        Assert.Null(Assert.Single(await broken.GetAsync([Ist], default)).Now);
    }

    [Fact]
    public async Task Cities_come_from_active_shipments_and_hubs_max_four_else_istanbul()
    {
        var db = FreightTestDb.Create();
        var resolver = new WeatherCityResolver(db);
        Assert.Equal(["İstanbul"], (await resolver.ResolveAsync(1, default)).Select(c => c.Name));

        void Ship(int id, int merchant, int origin, int dest, string status) => db.Shipments.Add(new Shipment
        {
            ShipmentId = id, MerchantId = merchant, Mode = "sea", ReferenceNo = "S" + id, TrackingToken = "w" + id, OriginLocationId = origin, DestinationLocationId = dest,
            Shipper = "a", Consignee = "b", CargoDescription = "c", Pieces = 1, WeightKg = 1, Status = status, CreatedAt = FreightTestDb.Now.AddHours(-id), RowVersion = new byte[8]
        });
        Ship(1, 1, 1, 4, "InTransit");      // İstanbul / Ambarlı → Rotterdam
        Ship(2, 1, 5, 9, "Booked");         // Mersin Limanı → Ahılkelek (sınır, şehir sayılmaz)
        Ship(3, 1, 2, 3, "Delivered");      // teslim edildi: sayılmaz
        Ship(4, 2, 7, 10, "InTransit");     // başka firma
        db.CargoHubs.AddRange(
            new CargoHub { CargoHubId = 1, Code = "A", HubName = "Ankara şube", Kind = "Branch", District = "x", AddressLine = "x", City = "Ankara" },
            new CargoHub { CargoHubId = 2, Code = "B", HubName = "Bursa şube", Kind = "Branch", District = "x", AddressLine = "x", City = "Bursa" });
        db.MerchantCargoHubs.AddRange(new MerchantCargoHub { MerchantId = 1, CargoHubId = 1 }, new MerchantCargoHub { MerchantId = 1, CargoHubId = 2 });
        await db.SaveChangesAsync();

        var cities = await resolver.ResolveAsync(1, default);
        Assert.Equal(["İstanbul", "Rotterdam", "Mersin", "Ankara"], cities.Select(c => c.Name));
        Assert.True(cities[0].Port);
        Assert.False(cities[3].Port);
        Assert.Equal(39.93m, cities[3].Lat);                       // şubede koordinat yok: il listesinden
        Assert.Equal("İstanbul", WeatherCityResolver.CityOf("Sabiha Gökçen"));
        Assert.Equal("İzmir", WeatherCityResolver.CityOf("İzmir Adnan Menderes"));
    }

    private static CityWeather W(bool port, double wind, int code, double precip = 0) =>
        new(new WeatherCity("X", 1, 1, port), new WeatherNow(10, code, wind, precip, FreightTestDb.Now), false);

    [Fact]
    public void Operation_notes_only_when_condition_and_mode_match()
    {
        Assert.Equal(["Rüzgâr 45 km/s. Deniz operasyonlarında gecikme olabilir."], WeatherStripViewComponent.Notes([W(true, 45, 0)], ["sea"], Tr));
        Assert.Empty(WeatherStripViewComponent.Notes([W(false, 45, 0)], ["sea"], Tr));
        Assert.Empty(WeatherStripViewComponent.Notes([W(true, 45, 0)], ["courier"], Tr));
        Assert.Empty(WeatherStripViewComponent.Notes([W(true, 39, 0)], ["sea"], Tr));
        Assert.Equal(["Yağış yoğun. Kurye teslimatlarında gecikme olabilir."], WeatherStripViewComponent.Notes([W(false, 5, 65)], ["courier"], Tr));
        Assert.Equal(["Yağış yoğun. Kurye teslimatlarında gecikme olabilir."], WeatherStripViewComponent.Notes([W(false, 5, 73)], ["courier"], Tr));
        Assert.Empty(WeatherStripViewComponent.Notes([W(false, 5, 61)], ["courier"], Tr));
        Assert.Equal(["Fırtına uyarısı. Uçuşlarda gecikme olabilir."], WeatherStripViewComponent.Notes([W(false, 5, 95)], ["air"], Tr));
        Assert.Empty(WeatherStripViewComponent.Notes([W(false, 5, 95)], ["courier"], Tr));
    }

    [Fact]
    public async Task Panel_shows_strip_and_unavailable_line()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (status, html, _) = await host.GetAsync("/Panel", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Hava verisi şu an alınamadı.", html);
        Assert.Contains("Veri: Open-Meteo.com", html);

        var stub = (StubWeather)host.Services<IWeatherService>();
        stub.Data = new WeatherNow(9.4, 3, 22, 0, FreightTestDb.Now);
        (_, html, _) = await host.GetAsync("/Panel", Roles.MerchantStaff, 1);
        Assert.Contains("data-city=\"İstanbul\"", html);
        Assert.Contains("Kapalı, rüzgâr 22 km/s", html);
        Assert.Contains("9°", html);
        Assert.DoesNotContain("data-weather-note", html);
        Assert.DoesNotContain("api.open-meteo.com", html);       // tarayıcı dış servise istek atmaz
    }
}
