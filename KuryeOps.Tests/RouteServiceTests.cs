using System.Net;
using KuryeOps.Web.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

/// <summary>OSRM'e ulaşılamadığında harita ve ETA bozulmaz: düz çizgi döner, hata fırlatılmaz.</summary>
public class RouteServiceTests
{
    private static readonly GeoPoint[] Points = [new(40.99, 29.02), new(41.01, 29.05)];

    private static OsrmRouteService Service(HttpMessageHandler handler, TimeSpan? timeout = null) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://osrm.test/"), Timeout = timeout ?? TimeSpan.FromSeconds(5) },
            new MemoryCache(new MemoryCacheOptions()), NullLogger<OsrmRouteService>.Instance);

    public static TheoryData<string> Failures => ["baglanti", "503", "bozuk-json", "kod-hatali"];

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Osrm_Failure_Falls_Back_To_Straight_Line(string kind)
    {
        var handler = new FakeHttpHandler((_, _) => kind switch
        {
            "baglanti" => throw new HttpRequestException("Ağa ulaşılamıyor"),
            "503" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
            "bozuk-json" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") }),
            _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"code\":\"NoRoute\"}") })
        });

        var route = await Service(handler).GetRouteAsync(Points);

        Assert.Equal(OsrmRouteService.SourceFallback, route.Source);
        Assert.Equal(Points, route.Points);
        Assert.True(route.DistanceKm > 2 && route.DistanceKm < 5);
    }

    [Fact]
    public async Task Osrm_Timeout_Falls_Back_Without_Throwing()
    {
        var handler = new FakeHttpHandler(async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(10), ct); return new HttpResponseMessage(HttpStatusCode.OK); });

        var route = await Service(handler, TimeSpan.FromMilliseconds(100)).GetRouteAsync(Points);

        Assert.Equal(OsrmRouteService.SourceFallback, route.Source);
    }

    [Fact]
    public async Task Caller_Cancellation_Is_Not_Swallowed()
    {
        var handler = new FakeHttpHandler(async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(10), ct); return new HttpResponseMessage(HttpStatusCode.OK); });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(handler).GetRouteAsync(Points, cts.Token));
    }
}
