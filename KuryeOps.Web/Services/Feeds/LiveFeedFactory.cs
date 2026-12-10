using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Canlı kaynak ayarları (<c>Feeds:AisStream</c>, <c>Feeds:OpenSky</c>, <c>Feeds:Digitraffic</c>). Anahtarlar yalnızca user-secrets /
/// ortam değişkeninde; repoda boş. Kutular [güney, batı, kuzey, doğu].
/// </summary>
public sealed class LiveFeedOptions
{
    public AisStreamOptions AisStream { get; set; } = new();
    public OpenSkyOptions OpenSky { get; set; } = new();
    public DigitrafficOptions Digitraffic { get; set; } = new();
}

public sealed class AisStreamOptions
{
    public string? ApiKey { get; set; }
    public string Url { get; set; } = "wss://stream.aisstream.io/v0/stream";
    /// <summary>Varsayılan: Doğu Akdeniz + Ege + Marmara.</summary>
    public double[][] Boxes { get; set; } = [[30, 22, 42, 37]];
}

public sealed class OpenSkyOptions
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string TokenUrl { get; set; } = "https://auth.opensky-network.org/auth/realms/opensky-network/protocol/openid-connect/token";
    /// <summary>Varsayılan: Türkiye + Balkanlar (kutu büyüdükçe istek başına kredi artar).</summary>
    public double[] Box { get; set; } = [34, 18, 46, 45];
    /// <summary>İki istek arası (en az 15 sn; anonim kotada daha uzun tutun).</summary>
    public int IntervalSeconds { get; set; } = 60;
}

public sealed class DigitrafficOptions
{
    public string Url { get; set; } = "https://rata.digitraffic.fi/api/v1/train-locations/latest/";
    public int IntervalSeconds { get; set; } = 15;
}

/// <summary>
/// Feeds:{Mod}=Live seçilince kullanılan kaynak: deniz AISStream (anahtar şart), hava OpenSky (anahtar yoksa anonim),
/// demiryolu Digitraffic (Finlandiya; yalnızca "gerçek tren" gösterimi — Türkiye demiryolu her zaman simülasyon).
/// Kaynak kurulamıyorsa null → FeedSupervisor simülasyona düşer.
/// </summary>
public sealed class LiveFeedFactory(LiveFeedOptions options, IHttpClientFactory http, TimeProvider clock, ILoggerFactory logs) : ILiveFeedFactory
{
    public const string HttpClientName = "feeds";

    public IPositionFeed? Create(string mode) => mode switch
    {
        TransportModes.Sea when !string.IsNullOrWhiteSpace(options.AisStream.ApiKey) =>
            new AisStreamFeed(options.AisStream, clock, logs.CreateLogger<AisStreamFeed>()),
        TransportModes.Air => new OpenSkyFeed(http.CreateClient(HttpClientName), options.OpenSky, clock),
        TransportModes.Rail => new DigitrafficTrainFeed(http.CreateClient(HttpClientName), clock, options.Digitraffic),
        _ => null
    };

    internal static BoundingBox Box(double[] b) => b is [var s, var w, var n, var e] ? BoundingBox.Sanitize(s, w, n, e) : BoundingBox.World;
}
