using System.Collections.Concurrent;

namespace KuryeOps.Web.Services.Couriers;

/// <summary>
/// Gerçek cihazdan (tarayıcı konumu) konum gönderen kuryeler. Bellekte tutulur: simülasyon aynı süreçte çalışır,
/// uygulama yeniden başlayınca kurye 10 sn içinde yeniden işaretlenir.
/// </summary>
public interface ICourierPresence
{
    void MarkRealDevice(int courierId, DateTime at);

    /// <summary>Son <see cref="CourierPresence.Window"/> içinde gerçek konum geldiyse true.</summary>
    bool HasRecentRealDevice(int courierId, DateTime now);
}

public sealed class CourierPresence : ICourierPresence
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<int, DateTime> lastSeen = new();

    public void MarkRealDevice(int courierId, DateTime at) => lastSeen[courierId] = at;

    public bool HasRecentRealDevice(int courierId, DateTime now) =>
        lastSeen.TryGetValue(courierId, out var at) && now - at <= Window;
}
