using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// OpenSky Network ADS-B durum vektörleri (araştırma / ticari olmayan kullanım; ders projesi bu kapsamda).
/// <c>GET /api/states/all?lamin&amp;lomin&amp;lamax&amp;lomax</c>, en az 15 sn aralıkla. OAuth2 client-credentials varsa jetonla,
/// yoksa anonim. 429'da sunucunun bekleme süresine uyulur (FeedBackoffException) ve akış simülasyona düşer.
/// Alanlar: [0] icao24, [1] çağrı adı, [5] boylam, [6] enlem, [7] barometrik irtifa (m), [8] yerde, [9] hız (m/s), [10] rota.
/// </summary>
public sealed class OpenSkyFeed(HttpClient http, OpenSkyOptions options, TimeProvider clock) : IPositionFeed
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(15);
    private const double MetersToFeet = 3.28084;

    private string? token;
    private DateTimeOffset tokenExpires;

    public string Name => "OpenSky";
    public FeedKind Kind => FeedKind.Live;
    public string Mode => TransportModes.Air;

    public static string StatesUrl(BoundingBox b) => string.Create(CultureInfo.InvariantCulture,
        $"https://opensky-network.org/api/states/all?lamin={b.South}&lomin={b.West}&lamax={b.North}&lomax={b.East}");

    public static List<PositionUpdate> Parse(string json, DateTime nowUtc)
    {
        var list = new List<PositionUpdate>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("states", out var states) || states.ValueKind != JsonValueKind.Array) return list;
        foreach (var s in states.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Array || s.GetArrayLength() < 11) continue;
            var lon = Num(s[5]);
            var lat = Num(s[6]);
            if (lat is null || lon is null || !Geo.IsValid(lat.Value, lon.Value)) continue;
            var icao = s[0].GetString();
            if (string.IsNullOrEmpty(icao)) continue;
            var callsign = s[1].ValueKind == JsonValueKind.String ? s[1].GetString()?.Trim() : null;
            var onGround = s[8].ValueKind == JsonValueKind.True;
            var altM = Num(s[7]) ?? 0;
            list.Add(new PositionUpdate(icao, TransportModes.Air, lat.Value, lon.Value,
                Math.Round((Num(s[9]) ?? 0) * 3.6, 1), Num(s[10]) ?? 0,
                onGround ? 0 : (int)Math.Round(altM * MetersToFeet / 100) * 100,
                string.IsNullOrEmpty(callsign) ? icao : callsign, nowUtc, FeedKind.Live, null,
                AircraftTypes.IsCargoCallsign(callsign) ? "cargo" : null));
        }
        return list;
    }

    private static double? Num(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;

    public async IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, [EnumeratorCancellation] CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(MinInterval.TotalSeconds, options.IntervalSeconds));
        var url = StatesUrl(LiveFeedFactory.Box(options.Box));
        while (!ct.IsCancellationRequested)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (await TokenAsync(ct) is { } t) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", t);
            using var res = await http.SendAsync(req, ct);
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
                throw new FeedBackoffException("istek sınırı aşıldı (429)", RetryAfter(res) ?? FeedSupervisor.RetryLive);
            res.EnsureSuccessStatusCode();
            var body = await res.Content.ReadAsStringAsync(ct);
            foreach (var p in Parse(body, clock.GetUtcNow().UtcDateTime))
                if (filter.Box is null || filter.Box.Contains(p.Lat, p.Lon)) yield return p;
            try { await Task.Delay(interval, clock, ct); }
            catch (OperationCanceledException) { yield break; }
        }
    }

    /// <summary>OpenSky kendi başlığını (X-Rate-Limit-Retry-After-Seconds) kullanır; standart Retry-After da kabul edilir.</summary>
    private static TimeSpan? RetryAfter(HttpResponseMessage res)
    {
        if (res.Headers.TryGetValues("X-Rate-Limit-Retry-After-Seconds", out var v) &&
            double.TryParse(v.FirstOrDefault(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sec) && sec > 0)
            return TimeSpan.FromSeconds(sec);
        return res.Headers.RetryAfter?.Delta;
    }

    private async Task<string?> TokenAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.ClientSecret)) return null;   // anonim
        if (token is not null && clock.GetUtcNow() < tokenExpires) return token;
        using var res = await http.PostAsync(options.TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = options.ClientId!, ["client_secret"] = options.ClientSecret!
        }), ct);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        token = doc.RootElement.GetProperty("access_token").GetString();
        var life = doc.RootElement.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 1800;
        tokenExpires = clock.GetUtcNow().AddSeconds(Math.Max(60, life - 60));
        return token;
    }
}
