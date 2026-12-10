using System.Globalization;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// AISStream.io (beta, ücretsiz, garantisiz) WebSocket akışı. Bağlantı yalnızca sunucudan kurulur (tarayıcıdan bağlanma desteklenmiyor,
/// anahtar istemciye gitmez). Bağlanınca 3 sn içinde abonelik iletisi gönderilir: anahtar + kutular + yalnızca PositionReport.
/// Kopmada üstel geri çekilme (1, 2, 4, 8 sn); art arda 4 başarısız bağlantıda FeedBackoffException → simülasyona düşülür.
/// </summary>
public sealed class AisStreamFeed(AisStreamOptions options, TimeProvider clock, ILogger<AisStreamFeed> logger) : IPositionFeed
{
    public const int MaxConsecutiveFailures = 4;
    private const double KnotToKmh = 1.852;

    public string Name => "AISStream";
    public FeedKind Kind => FeedKind.Live;
    public string Mode => TransportModes.Sea;

    public static string SubscriptionMessage(string apiKey, IEnumerable<BoundingBox> boxes) =>
        JsonSerializer.Serialize(new
        {
            APIKey = apiKey,
            BoundingBoxes = boxes.Select(b => new[] { new[] { b.South, b.West }, new[] { b.North, b.East } }).ToArray(),
            FilterMessageTypes = new[] { "PositionReport" }
        });

    /// <summary>Tek AISStream iletisini ayrıştırır; PositionReport değilse, konum geçersizse ya da JSON bozuksa false.</summary>
    public static bool TryParse(string json, DateTime nowUtc, out PositionUpdate update)
    {
        update = null!;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("MessageType", out var type) || type.GetString() != "PositionReport") return false;
            if (!root.TryGetProperty("Message", out var msg) || !msg.TryGetProperty("PositionReport", out var r)) return false;
            var lat = r.GetProperty("Latitude").GetDouble();
            var lon = r.GetProperty("Longitude").GetDouble();
            if (!Geo.IsValid(lat, lon)) return false;                     // AIS: 91 / 181 = bilinmiyor
            var mmsi = r.GetProperty("UserID").GetInt64().ToString(CultureInfo.InvariantCulture);
            var sog = r.TryGetProperty("Sog", out var s) ? s.GetDouble() : 0;
            if (sog >= 102.3) sog = 0;                                    // 102,3 = bilinmiyor
            var heading = r.TryGetProperty("TrueHeading", out var h) ? h.GetDouble() : 511;
            if (heading is < 0 or >= 360) heading = r.TryGetProperty("Cog", out var c) && c.GetDouble() < 360 ? c.GetDouble() : 0;
            string? name = null;
            if (root.TryGetProperty("MetaData", out var meta) && meta.TryGetProperty("ShipName", out var n)) name = n.GetString()?.Trim();
            update = new PositionUpdate(mmsi, TransportModes.Sea, lat, lon, Math.Round(sog * KnotToKmh, 2), heading,
                null, string.IsNullOrEmpty(name) ? $"MMSI {mmsi}" : name, nowUtc, FeedKind.Live);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return false;
        }
    }

    public async IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, [EnumeratorCancellation] CancellationToken ct)
    {
        var failures = 0;
        var buffer = new byte[64 * 1024];
        while (!ct.IsCancellationRequested)
        {
            using var socket = new ClientWebSocket();
            var connected = false;
            try
            {
                await socket.ConnectAsync(new Uri(options.Url), ct);
                var sub = Encoding.UTF8.GetBytes(SubscriptionMessage(options.ApiKey!, options.Boxes.Select(LiveFeedFactory.Box)));
                await socket.SendAsync(sub, WebSocketMessageType.Text, true, ct);
                connected = true;
            }
            catch (Exception ex) when (ex is WebSocketException or HttpRequestException or IOException)
            {
                logger.LogWarning("AISStream bağlantısı kurulamadı ({Count}. deneme): {Message}", failures + 1, ex.Message);
            }

            if (connected)
            {
                while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    string? text;
                    try { text = await ReceiveAsync(socket, buffer, ct); }
                    catch (Exception ex) when (ex is WebSocketException or IOException) { logger.LogWarning("AISStream koptu: {Message}", ex.Message); break; }
                    if (text is null) break;
                    if (TryParse(text, clock.GetUtcNow().UtcDateTime, out var p) && (filter.Box is null || filter.Box.Contains(p.Lat, p.Lon)))
                    {
                        failures = 0;                                     // veri geldi: geri çekilme sıfırlanır
                        yield return p;
                    }
                }
            }

            failures++;
            if (failures >= MaxConsecutiveFailures)
                throw new FeedBackoffException($"{failures} kez art arda bağlanılamadı", FeedSupervisor.RetryLive);
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, failures - 1)), clock, ct); }
            catch (OperationCanceledException) { yield break; }
        }
    }

    private static async Task<string?> ReceiveAsync(ClientWebSocket socket, byte[] buffer, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await socket.ReceiveAsync(buffer, ct);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, r.Count);
            if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            if (ms.Length > 1024 * 1024) throw new IOException("AISStream iletisi çok büyük");
        }
    }
}
