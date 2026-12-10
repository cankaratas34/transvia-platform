using System.Runtime.CompilerServices;
using System.Text.Json;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>Simülasyon akışı: paylaşılan dünyayı bu modda saniyede bir ilerletir ve anlık görüntüyü yayınlar.</summary>
public sealed class SimulatedFeed(SimulatedWorld world, string mode, TimeProvider clock, TimeSpan? interval = null) : IPositionFeed
{
    public string Name => "Simülasyon";
    public FeedKind Kind => FeedKind.Sim;
    public string Mode => mode;

    public async IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, [EnumeratorCancellation] CancellationToken ct)
    {
        var period = interval ?? TimeSpan.FromSeconds(1);
        var last = clock.GetUtcNow();
        while (!ct.IsCancellationRequested)
        {
            var now = clock.GetUtcNow();
            world.Step(mode, Math.Min(5, (now - last).TotalSeconds));
            last = now;
            foreach (var p in world.Snapshot([mode], now.UtcDateTime))
                if (filter.Box is null || filter.Box.Contains(p.Lat, p.Lon)) yield return p;
            try { await Task.Delay(period, clock, ct); }
            catch (OperationCanceledException) { yield break; }
        }
    }
}

/// <summary>
/// Kayıttan oynatma: data/replay/&lt;mod&gt;.json (FeedRecorder'ın yazdığı kareler) döngüsel oynatılır; zaman damgası "şimdi"ye çekilir.
/// Dosya yoksa ya da bozuksa akış hemen biter ve FeedHost simülasyona düşer.
/// </summary>
public sealed class ReplayFeed(string path, string mode, TimeProvider clock) : IPositionFeed
{
    public string Name => "Kayıt (yeniden oynatma)";
    public FeedKind Kind => FeedKind.Live;   // gerçek (kaydedilmiş) veri; FeedStatus etkin akış adını "Kayıt" olarak gösterir
    public string Mode => mode;

    public sealed record Frame(double T, List<PositionUpdate> Positions);

    public static List<Frame>? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var frames = JsonSerializer.Deserialize<List<Frame>>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return frames is { Count: > 0 } ? frames.OrderBy(f => f.T).ToList() : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    public async IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, [EnumeratorCancellation] CancellationToken ct)
    {
        var frames = Load(path);
        if (frames is null) yield break;
        while (!ct.IsCancellationRequested)
        {
            double previous = 0;
            foreach (var f in frames)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, f.T - previous)), clock, ct); }
                catch (OperationCanceledException) { yield break; }
                previous = f.T;
                var now = clock.GetUtcNow().UtcDateTime;
                foreach (var p in f.Positions.Where(p => p.Mode == mode && Geo.IsValid(p.Lat, p.Lon)))
                    if (filter.Box is null || filter.Box.Contains(p.Lat, p.Lon))
                        yield return p with { AtUtc = now, Source = FeedKind.Live };
            }
        }
    }
}

/// <summary>Mod başına etkin akışın durumu (ekrandaki rozet ve /health).</summary>
public sealed class FeedStatus
{
    public sealed record ModeState(string Mode, string Configured, string Active, FeedKind Kind, string? Degraded, DateTime? SinceUtc);

    private readonly Dictionary<string, ModeState> states = TransportModes.All.ToDictionary(m => m, m => new ModeState(m, "Simulated", "Simülasyon", FeedKind.Sim, null, null));
    private readonly object gate = new();

    public void Set(string mode, string configured, string active, FeedKind kind, string? degraded, DateTime nowUtc)
    {
        lock (gate) states[mode] = new ModeState(mode, configured, active, kind, degraded, nowUtc);
    }

    public ModeState Get(string mode)
    {
        lock (gate) return states.TryGetValue(mode, out var s) ? s : new ModeState(mode, "Simulated", "Simülasyon", FeedKind.Sim, null, null);
    }

    /// <summary>Simülasyon hız çarpanı (FeedHost günceller): deniz 1800×, hava 120×, demiryolu 900× × Demo:SpeedFactor/8.</summary>
    public double Scale { get; set; } = 1;

    public double SpeedFactor(string mode) => SimulatedWorld.TimeFactor.TryGetValue(mode, out var f) ? f * Scale : Scale;

    /// <summary>Canlı (ya da kayıttan) veri gösterilirken ekranda zorunlu kaynak atfı; simülasyonda null.</summary>
    public string? Attribution(string mode)
    {
        var s = Get(mode);
        if (s.Kind != FeedKind.Live) return null;
        var source = s.Active switch
        {
            "AISStream" => "Gemi konumları: AISStream.io (beta, garantisiz)",
            "OpenSky" => "Uçak konumları: The OpenSky Network (ticari olmayan kullanım)",
            "Digitraffic" => "Tren konumları: Fintraffic / digitraffic.fi, CC BY 4.0",
            _ => "Konumlar: kaydedilmiş canlı veri"
        };
        return s.Configured == "Replay" ? source + " (kayıt)" : source;
    }

    /// <summary>Ekrandaki rozet: canlı akış çalışıyorsa "CANLI · AIS" / "CANLI · ADS-B", değilse "SİMÜLASYON".</summary>
    public string Badge(string mode)
    {
        var s = Get(mode);
        var badge = FreightBadges.For(s.Kind == FeedKind.Live ? "Live" : "Sim", mode);
        // Kayıttan oynatma gerçek veridir ama canlı değildir: "KAYIT · AIS" olarak etiketlenir.
        return s.Configured == "Replay" && s.Kind == FeedKind.Live ? badge.Replace("CANLI", "KAYIT") : badge;
    }
}
