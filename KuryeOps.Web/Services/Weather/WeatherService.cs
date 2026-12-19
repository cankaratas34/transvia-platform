using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Web.Services.Weather;

/// <summary>Hava durumu istenen şehir. Port: limanı olan şehir (Deniz notu yalnızca bunlarda).</summary>
public sealed record WeatherCity(string Name, decimal Lat, decimal Lon, bool Port);

/// <summary>Open-Meteo "current" yanıtı: sıcaklık °C, WMO kodu, rüzgâr km/s, yağış mm.</summary>
public sealed record WeatherNow(double TempC, int Code, double WindKmh, double PrecipMm, DateTime FetchedUtc);

/// <summary>Now null: hiç veri yok. Stale: servis yanıt vermedi, önceki değer gösteriliyor.</summary>
public sealed record CityWeather(WeatherCity City, WeatherNow? Now, bool Stale);

public interface IWeatherService
{
    Task<IReadOnlyList<CityWeather>> GetAsync(IReadOnlyList<WeatherCity> cities, CancellationToken ct);
}

/// <summary>
/// Open-Meteo istemcisi (TUR3 madde 16). Yalnızca sunucu çağırır; anahtar gerekmez. Taban adres <c>Weather:BaseUrl</c>.
/// Şehir başına 30 dakika bellek önbelleği; aynı şehir için aynı anda gelen isteklerde tek çağrı. Hata ya da 3 sn zaman aşımında
/// sayfa hata vermez: son iyi değer varsa o (Stale), yoksa Now = null.
/// </summary>
public sealed class WeatherService(IHttpClientFactory http, IMemoryCache cache, IConfiguration config, TimeProvider clock, ILogger<WeatherService> log)
    : IWeatherService
{
    public const string HttpClientName = "weather";
    public const string ConfigKey = "Weather:BaseUrl";
    public const string DefaultBaseUrl = "https://api.open-meteo.com/v1/forecast";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, Lazy<Task<WeatherNow?>>> inFlight = new();
    private readonly ConcurrentDictionary<string, WeatherNow> lastGood = new();

    public async Task<IReadOnlyList<CityWeather>> GetAsync(IReadOnlyList<WeatherCity> cities, CancellationToken ct) =>
        await Task.WhenAll(cities.Select(c => OneAsync(c, ct)));

    private static string Key(WeatherCity c) => FormattableString.Invariant($"wx:{c.Lat:0.00},{c.Lon:0.00}");

    private async Task<CityWeather> OneAsync(WeatherCity city, CancellationToken ct)
    {
        var key = Key(city);
        if (cache.TryGetValue(key, out WeatherNow? cached) && cached is not null) return new(city, cached, false);
        var lazy = inFlight.GetOrAdd(key, _ => new Lazy<Task<WeatherNow?>>(() => FetchAsync(city)));
        WeatherNow? now;
        try { now = await lazy.Value.WaitAsync(ct); }
        finally { inFlight.TryRemove(new KeyValuePair<string, Lazy<Task<WeatherNow?>>>(key, lazy)); }
        if (now is not null) return new(city, now, false);
        return lastGood.TryGetValue(key, out var old) ? new(city, old, true) : new(city, null, false);
    }

    private async Task<WeatherNow?> FetchAsync(WeatherCity city)
    {
        var key = Key(city);
        var baseUrl = config[ConfigKey] is { Length: > 0 } b ? b : DefaultBaseUrl;
        var url = FormattableString.Invariant(
            $"{baseUrl}?latitude={city.Lat:0.####}&longitude={city.Lon:0.####}&current=temperature_2m,weather_code,wind_speed_10m,precipitation&timezone=Europe%2FIstanbul");
        try
        {
            using var cts = new CancellationTokenSource(Timeout);
            var client = http.CreateClient(HttpClientName);
            using var resp = await client.GetAsync(url, cts.Token);
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
            var now = Parse(await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token), clock.GetUtcNow().UtcDateTime);
            cache.Set(key, now, CacheFor);
            lastGood[key] = now;
            return now;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            log.LogWarning("Hava verisi alınamadı ({City}): {Error}", city.Name, ex.GetType().Name);
            return null;
        }
    }

    public static WeatherNow Parse(JsonDocument doc, DateTime fetchedUtc)
    {
        var c = doc.RootElement.GetProperty("current");
        return new WeatherNow(c.GetProperty("temperature_2m").GetDouble(), c.GetProperty("weather_code").GetInt32(),
            c.GetProperty("wind_speed_10m").GetDouble(), c.TryGetProperty("precipitation", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : 0,
            fetchedUtc);
    }
}

/// <summary>WMO hava kodu → metin anahtarı (wx.{grup}) ve ikon. Yoğun yağış ve fırtına operasyon notları için.</summary>
public static class Wmo
{
    public static string Group(int code) => code switch
    {
        0 => "clear",
        1 or 2 => "partly",
        3 => "overcast",
        45 or 48 => "fog",
        >= 51 and <= 57 => "drizzle",
        61 or 63 or 80 or 81 => "rain",
        65 or 82 => "heavyrain",
        66 or 67 => "freezing",
        >= 71 and <= 77 or 85 or 86 => "snow",
        >= 95 and <= 99 => "storm",
        _ => "overcast"
    };

    public static bool HeavyPrecip(WeatherNow w) => Group(w.Code) is "heavyrain" or "freezing" or "snow" || w.PrecipMm >= 5;
    public static bool Storm(WeatherNow w) => Group(w.Code) == "storm";
    public const double WindLimitKmh = 40;

    /// <summary>Tasarımdaki çizgi stilinde SVG yolları (24×24).</summary>
    public static string Icon(string group) => group switch
    {
        "clear" => "M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8z M12 2v2 M12 20v2 M4.9 4.9l1.4 1.4 M17.7 17.7l1.4 1.4 M2 12h2 M20 12h2 M4.9 19.1l1.4-1.4 M17.7 6.3l1.4-1.4",
        "drizzle" or "rain" or "heavyrain" or "freezing" => "M7 15a4 4 0 0 1-.5-7.97A5.5 5.5 0 0 1 17 6.5 4.25 4.25 0 0 1 17.5 15z M8 21l1-2.2 M12 21l1-2.2 M16 21l1-2.2",
        "snow" => "M7 15a4 4 0 0 1-.5-7.97A5.5 5.5 0 0 1 17 6.5 4.25 4.25 0 0 1 17.5 15z M8 19h.01 M12 21h.01 M16 19h.01 M10 22h.01 M14 18h.01",
        "storm" => "M7 15a4 4 0 0 1-.5-7.97A5.5 5.5 0 0 1 17 6.5 4.25 4.25 0 0 1 17.5 15z M13 15l-2.5 4h3L11 23",
        "fog" => "M7 12a4 4 0 0 1-.5-7.97A5.5 5.5 0 0 1 17 3.5 4.25 4.25 0 0 1 17.5 12z M4 16h16 M6 20h12",
        _ => "M7 18a4 4 0 0 1-.5-7.97A5.5 5.5 0 0 1 17 9.5 4.25 4.25 0 0 1 17.5 18z"
    };
}

/// <summary>
/// Şeritte gösterilecek şehirler: firmanın aktif yük ve kargo gönderilerinin çıkış ve varış şehirleri, sonra sözleşmeli şube şehirleri.
/// Hiçbiri yoksa İstanbul. En çok 4. Koordinat konum/şube tablosundan, yoksa <see cref="Known"/> listesinden.
/// </summary>
public sealed class WeatherCityResolver(KuryeOpsDbContext db)
{
    public const int Max = 4;

    /// <summary>Büyük iller ve şubelerde geçen şehirler (il merkezi koordinatı, liman şehri mi).</summary>
    public static readonly IReadOnlyDictionary<string, (decimal Lat, decimal Lon, bool Port)> Known = new Dictionary<string, (decimal, decimal, bool)>(StringComparer.Create(new CultureInfo("tr-TR"), true))
    {
        ["İstanbul"] = (41.01m, 28.98m, true), ["Ankara"] = (39.93m, 32.86m, false), ["İzmir"] = (38.42m, 27.14m, true),
        ["Bursa"] = (40.19m, 29.06m, false), ["Kocaeli"] = (40.77m, 29.92m, true), ["Antalya"] = (36.90m, 30.70m, true),
        ["Mersin"] = (36.80m, 34.63m, true), ["Adana"] = (37.00m, 35.32m, false), ["Konya"] = (37.87m, 32.48m, false),
        ["Gaziantep"] = (37.07m, 37.38m, false), ["Kayseri"] = (38.73m, 35.48m, false), ["Samsun"] = (41.29m, 36.33m, true),
        ["Trabzon"] = (41.00m, 39.72m, true), ["Eskişehir"] = (39.78m, 30.52m, false), ["Tekirdağ"] = (40.98m, 27.51m, true),
        ["Sivas"] = (39.75m, 37.02m, false), ["Erzurum"] = (39.90m, 41.27m, false), ["Malatya"] = (38.35m, 38.31m, false),
        ["Kars"] = (40.60m, 43.10m, false),
    };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase) { ["Sabiha Gökçen"] = "İstanbul" };

    /// <summary>"İstanbul / Ambarlı" → İstanbul, "Mersin Limanı" → Mersin, "Sabiha Gökçen" → İstanbul. Sınır noktası şehir sayılmaz.</summary>
    public static string CityOf(string locationName) =>
        Aliases.TryGetValue(locationName.Trim(), out var a) ? a : locationName.Split([' ', '/'], StringSplitOptions.RemoveEmptyEntries)[0];

    public async Task<IReadOnlyList<WeatherCity>> ResolveAsync(int? merchantId, CancellationToken ct)
    {
        var found = new List<WeatherCity>();
        void Add(string? name, decimal lat, decimal lon, bool port)
        {
            if (string.IsNullOrWhiteSpace(name) || found.Count >= Max) return;
            var existing = found.FindIndex(c => string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase));
            if (existing >= 0) { if (port && !found[existing].Port) found[existing] = found[existing] with { Port = true }; return; }
            if ((lat == 0 && lon == 0) && Known.TryGetValue(name, out var k)) (lat, lon) = (k.Lat, k.Lon);
            if (lat == 0 && lon == 0) return;
            found.Add(new WeatherCity(name, lat, lon, port || (Known.TryGetValue(name, out var kk) && kk.Port)));
        }

        string[] active = [ShipmentStatuses.Booked, ShipmentStatuses.InTransit, ShipmentStatuses.Arrived];
        var legs = await db.Shipments.AsNoTracking()
            .Where(s => active.Contains(s.Status) && (merchantId == null || s.MerchantId == merchantId))
            .OrderByDescending(s => s.CreatedAt).Take(20)
            .Select(s => new
            {
                O = new { s.OriginLocation.LocationName, s.OriginLocation.Kind, s.OriginLocation.Lat, s.OriginLocation.Lon },
                D = new { s.DestinationLocation.LocationName, s.DestinationLocation.Kind, s.DestinationLocation.Lat, s.DestinationLocation.Lon }
            }).ToListAsync(ct);
        foreach (var l in legs)
            foreach (var p in new[] { l.O, l.D }.Where(p => p.Kind != "Border"))
                Add(CityOf(p.LocationName), p.Lat, p.Lon, p.Kind == "Port");

        var cargo = await db.CargoShipments.AsNoTracking()
            .Where(c => c.Status != CargoStatuses.Delivered && (merchantId == null || c.MerchantId == merchantId))
            .OrderByDescending(c => c.CreatedAt).Take(20)
            .Select(c => new { O = c.OriginHub.City, OLat = c.OriginHub.Lat, OLon = c.OriginHub.Lon,
                D = c.DestinationHub == null ? null : c.DestinationHub.City, DLat = c.DestinationHub == null ? 0 : c.DestinationHub.Lat, DLon = c.DestinationHub == null ? 0 : c.DestinationHub.Lon })
            .ToListAsync(ct);
        foreach (var c in cargo) { Add(c.O, c.OLat, c.OLon, false); Add(c.D, c.DLat, c.DLon, false); }

        var hubs = await db.MerchantCargoHubs.AsNoTracking()
            .Where(m => merchantId == null || m.MerchantId == merchantId)
            .OrderBy(m => m.ContractedAt).ThenBy(m => m.CargoHubId)
            .Select(m => new { m.CargoHub.City, m.CargoHub.Lat, m.CargoHub.Lon }).ToListAsync(ct);
        foreach (var h in hubs) Add(h.City, h.Lat, h.Lon, false);

        if (found.Count == 0)
        {
            var ist = Known["İstanbul"];
            found.Add(new WeatherCity("İstanbul", ist.Lat, ist.Lon, ist.Port));
        }
        return found;
    }
}
