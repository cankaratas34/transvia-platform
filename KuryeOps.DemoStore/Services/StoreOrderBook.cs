using System.Collections.Concurrent;

namespace KuryeOps.DemoStore.Services;

/// <summary>Mağazanın verdiği bir sipariş ve KuryeOps'tan gelen son durumu.</summary>
public sealed class StoreOrderRecord
{
    public required string OrderNo { get; init; }
    public required string ExternalRef { get; init; }
    public required string SessionId { get; init; }
    public required string CustomerName { get; init; }
    public required IReadOnlyList<StoreOrderLine> Lines { get; init; }
    public decimal Total => Lines.Sum(l => l.UnitPrice * l.Quantity);
    public required DateTimeOffset CreatedAt { get; init; }
    public string? TrackingUrl { get; set; }
    public string Status { get; set; } = "Created";
    public string StatusLabel { get; set; } = "Alındı";
    public DateTimeOffset? LastEventAt { get; set; }
    public HashSet<string> SeenEventIds { get; } = [];
}

/// <summary>
/// Bellekteki sipariş defteri (taslak mağazanın veritabanı yok; uygulama kapanınca silinir).
/// Webhook'lar sırasız gelebilir: olay zamanı son işlenenden eskiyse durum geri alınmaz.
/// </summary>
public sealed class StoreOrderBook
{
    private readonly ConcurrentDictionary<string, StoreOrderRecord> orders = new(StringComparer.OrdinalIgnoreCase);

    public void Add(StoreOrderRecord record) => orders[record.OrderNo] = record;

    public IReadOnlyList<StoreOrderRecord> ForSession(string sessionId) =>
        orders.Values.Where(o => o.SessionId == sessionId).OrderByDescending(o => o.CreatedAt).ToList();

    public StoreOrderRecord? Find(string orderNo) => orders.GetValueOrDefault(orderNo);

    /// <summary>Durumu yazar; sipariş bu mağazada yoksa ya da olay son işlenenden eskiyse false.</summary>
    public bool ApplyEvent(string orderNo, string status, string statusLabel, DateTimeOffset occurredAt, string? eventId = null)
    {
        if (!orders.TryGetValue(orderNo, out var record)) return false;
        lock (record)
        {
            // Aynı olay (eventId) ikinci kez gelirse yok sayılır: imzalı gövdenin tekrar gönderilmesi durumu değiştirmez.
            if (eventId is not null && !record.SeenEventIds.Add(eventId)) return false;
            if (record.LastEventAt is { } last && occurredAt < last) return false;
            record.Status = status;
            record.StatusLabel = statusLabel;
            record.LastEventAt = occurredAt;
            return true;
        }
    }
}
