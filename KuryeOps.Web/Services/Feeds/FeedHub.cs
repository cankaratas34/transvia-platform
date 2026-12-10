using System.Collections.Concurrent;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Harita konum yayını (/hubs/feed). İstemci tek yöntem çağırır: Subscribe(mod, güney, batı, kuzey, doğu).
/// Sunucu saniyede en çok bir kez, yalnızca abone olunan moddaki ve kutudaki taşıtları "positions" iletisiyle gönderir.
/// Mağaza personeli paketinde olmayan moda abone olamaz. Konumlar kamuya açık türdendir (gemi/uçak/tren);
/// sevkiyat ayrıntısı bu kanaldan gitmez, sayfa onu yetkili uç noktadan çeker.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
public sealed class FeedHub(FeedSubscriptions subscriptions, IFeatureGate features) : Hub
{
    public const string Path = "/hubs/feed";
    public const string PositionsMessage = "positions";

    public async Task<bool> Subscribe(string mode, double south, double west, double north, double east)
    {
        if (!FeedModes.IsValid(mode)) return false;
        var user = Context.User!;
        if (!user.IsInRole(Roles.Admin) && !user.IsInRole(Roles.Dispatcher))
        {
            if (!int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var merchantId)
                || !await features.IsEnabledAsync(merchantId, Features.ForMode(mode), Context.ConnectionAborted))
                return false;
        }
        subscriptions.Set(Context.ConnectionId, mode, BoundingBox.Sanitize(south, west, north, east));
        return true;
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        subscriptions.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}

/// <summary>Bağlantı başına abonelik (mod + kutu) ve son gönderim zamanı.</summary>
public sealed class FeedSubscriptions
{
    public sealed class Subscription(string mode, BoundingBox box)
    {
        public string Mode { get; } = mode;
        public BoundingBox Box { get; } = box;
        public DateTime LastSentUtc { get; set; } = DateTime.MinValue;
    }

    private readonly ConcurrentDictionary<string, Subscription> items = new();

    public void Set(string connectionId, string mode, BoundingBox box)
    {
        var last = items.TryGetValue(connectionId, out var old) ? old.LastSentUtc : DateTime.MinValue;
        items[connectionId] = new Subscription(mode, box) { LastSentUtc = last };
    }

    public void Remove(string connectionId) => items.TryRemove(connectionId, out _);

    public IReadOnlyList<KeyValuePair<string, Subscription>> All() => items.ToList();

    public int Count => items.Count;
}

public interface IFeedSender
{
    Task SendPositionsAsync(string connectionId, IReadOnlyList<PositionDto> batch, CancellationToken ct);
}

public sealed class SignalRFeedSender(IHubContext<FeedHub> hub) : IFeedSender
{
    public Task SendPositionsAsync(string connectionId, IReadOnlyList<PositionDto> batch, CancellationToken ct) =>
        hub.Clients.Client(connectionId).SendAsync(FeedHub.PositionsMessage, batch, ct);
}

/// <summary>
/// Abonelere toplu konum gönderir. Bağlantı başına saniyede en çok 1 toplu ileti, ileti başına en çok MaxPerBatch taşıt:
/// yüzlerce taşıtta tarayıcı ve ağ boğulmaz (Review Focus 8). Bizim taşıtlarımız sınıra takılmaz, önce eklenir.
/// </summary>
public sealed class FeedBroadcaster(FeedSubscriptions subscriptions, IPositionCache cache, IFeedSender sender, TimeProvider clock)
{
    public const int MaxPerBatch = 400;
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);

    public async Task PumpAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var (conn, sub) in subscriptions.All())
        {
            if (now - sub.LastSentUtc < MinInterval) continue;
            sub.LastSentUtc = now;
            var batch = cache.Latest(sub.Mode, sub.Box)
                .OrderByDescending(p => p.UnitId is not null)
                .Take(MaxPerBatch)
                .Select(ToDto)
                .ToList();
            try { await sender.SendPositionsAsync(conn, batch, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { subscriptions.Remove(conn); }
        }
    }

    public static PositionDto ToDto(PositionUpdate p) => new(p.TrackId, p.Mode, Math.Round(p.Lat, 5), Math.Round(p.Lon, 5),
        Math.Round(p.Heading), Math.Round(p.SpeedKmh), p.AltitudeFt, p.Label, p.UnitId, p.Source == FeedKind.Live ? "live" : "sim");
}
