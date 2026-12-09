using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Web.Services;

/// <summary>Haritada çizilecek rota. Source: "osrm" (gerçek yol) ya da "fallback" (düz çizgi).</summary>
public sealed record RouteResult(IReadOnlyList<GeoPoint> Points, double DistanceKm, string Source);

public interface IRouteService
{
    /// <summary>Noktalar arasından geçen yol geometrisi. Servis yanıt vermezse düz çizgi döner, hata fırlatmaz.</summary>
    Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default);
}

/// <summary>
/// OSRM'nin herkese açık sunucusundan (anahtar gerektirmez) rota alır.
/// Genel sunucunun kullanım sınırı düşük olduğu için sonuçlar önbelleğe alınır.
/// </summary>
public sealed class OsrmRouteService(HttpClient http, IMemoryCache cache, ILogger<OsrmRouteService> logger) : IRouteService
{
    public const string SourceOsrm = "osrm";
    public const string SourceFallback = "fallback";

    public async Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default)
    {
        if (waypoints.Count < 2)
            return new RouteResult(waypoints, 0, SourceFallback);

        var coords = string.Join(';', waypoints.Select(p =>
            string.Create(CultureInfo.InvariantCulture, $"{p.Lng:F5},{p.Lat:F5}")));
        var key = "osrm:" + coords;

        if (cache.TryGetValue(key, out RouteResult? cached) && cached is not null)
            return cached;

        RouteResult result;
        try
        {
            result = await FetchAsync(coords, ct) ?? Fallback(waypoints);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogWarning("OSRM rotası alınamadı, düz çizgi kullanılıyor: {Message}", ex.Message);
            result = Fallback(waypoints);
        }

        // Başarılı rota uzun, düz çizgi kısa süre tutulur (servis düzelince yeniden denensin).
        cache.Set(key, result, result.Source == SourceOsrm ? TimeSpan.FromMinutes(30) : TimeSpan.FromMinutes(1));
        return result;
    }

    private async Task<RouteResult?> FetchAsync(string coords, CancellationToken ct)
    {
        using var response = await http.GetAsync(
            $"route/v1/driving/{coords}?overview=full&geometries=geojson&steps=false", ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("OSRM {Status} döndü.", (int)response.StatusCode);
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;
        if (root.GetProperty("code").GetString() != "Ok") return null;

        var route = root.GetProperty("routes")[0];
        var points = route.GetProperty("geometry").GetProperty("coordinates").EnumerateArray()
            .Select(c => new GeoPoint(c[1].GetDouble(), c[0].GetDouble()))
            .ToList();
        if (points.Count < 2) return null;

        return new RouteResult(points, route.GetProperty("distance").GetDouble() / 1000.0, SourceOsrm);
    }

    private static RouteResult Fallback(IReadOnlyList<GeoPoint> waypoints) =>
        new(waypoints, GeoPoint.PathKm(waypoints), SourceFallback);
}
