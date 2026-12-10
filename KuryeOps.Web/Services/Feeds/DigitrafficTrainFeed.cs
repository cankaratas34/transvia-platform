using System.Runtime.CompilerServices;
using System.Text.Json;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Fintraffic / Digitraffic Finlandiya tren konumları (CC BY 4.0; ekranda atıf). Yalnızca "gerçek tren" gösterimi içindir:
/// Türkiye demiryolu sevkiyatlarının taşıtları her zaman simülasyondur. İstekte Digitraffic-User başlığı zorunlu kimlik.
/// GeoJSON koordinatı [boylam, enlem]; yön verilmediği için bir önceki konumdan hesaplanır.
/// </summary>
public sealed class DigitrafficTrainFeed(HttpClient http, TimeProvider clock, DigitrafficOptions? options = null) : IPositionFeed
{
    public const string UserHeader = "KuryeOps-Okul-Projesi";
    private readonly DigitrafficOptions opts = options ?? new();
    private readonly Dictionary<string, (double Lat, double Lon)> last = [];

    public string Name => "Digitraffic";
    public FeedKind Kind => FeedKind.Live;
    public string Mode => TransportModes.Rail;

    public static List<PositionUpdate> Parse(string json, DateTime nowUtc, IReadOnlyDictionary<string, (double Lat, double Lon)>? previous)
    {
        var list = new List<PositionUpdate>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var t in doc.RootElement.EnumerateArray())
        {
            if (!t.TryGetProperty("trainNumber", out var no) || !t.TryGetProperty("location", out var loc)
                || !loc.TryGetProperty("coordinates", out var c) || c.GetArrayLength() < 2) continue;
            double lon = c[0].GetDouble(), lat = c[1].GetDouble();
            if (!Geo.IsValid(lat, lon)) continue;
            var id = "fi:" + no.GetRawText();
            var heading = previous is not null && previous.TryGetValue(id, out var p) && (p.Lat != lat || p.Lon != lon)
                ? Geo.BearingDeg(p.Lat, p.Lon, lat, lon) : 0;
            var speed = t.TryGetProperty("speed", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : 0;
            list.Add(new PositionUpdate(id, TransportModes.Rail, lat, lon, speed, heading, null, "Tren " + no.GetRawText(), nowUtc, FeedKind.Live));
        }
        return list;
    }

    public async IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, [EnumeratorCancellation] CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, opts.IntervalSeconds));
        while (!ct.IsCancellationRequested)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, opts.Url);
            req.Headers.Add("Digitraffic-User", UserHeader);
            using var res = await http.SendAsync(req, ct);
            if (res.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                throw new FeedBackoffException("istek sınırı aşıldı (429)", res.Headers.RetryAfter?.Delta ?? FeedSupervisor.RetryLive);
            res.EnsureSuccessStatusCode();
            var list = Parse(await res.Content.ReadAsStringAsync(ct), clock.GetUtcNow().UtcDateTime, last);
            foreach (var p in list)
            {
                last[p.TrackId] = (p.Lat, p.Lon);
                if (filter.Box is null || filter.Box.Contains(p.Lat, p.Lon)) yield return p;
            }
            try { await Task.Delay(interval, clock, ct); }
            catch (OperationCanceledException) { yield break; }
        }
    }
}
