namespace KuryeOps.Web.Services.Demo;

/// <summary>
/// Sunum için olay simülatörü (yalnızca Development ve Admin). Trafik sıkışıklığı, kurye arızası, simülasyon hızı ve
/// örnek veriyi sıfırlama. Gerçek işleyişi taklit eder: durum değişiklikleri ve atama mevcut servislerden geçer.
/// </summary>
public interface IIncidentSimulator
{
    Task<DemoControlOverview> OverviewAsync(CancellationToken ct = default);

    /// <summary>Bölgenin trafik katsayısını <see cref="TrafficCongestions.DefaultDuration"/> boyunca 1,8 ile çarpar. Bölge yoksa null.</summary>
    Task<TrafficCongestions.Congestion?> StartCongestionAsync(int zoneId, CancellationToken ct = default);

    /// <summary>Kurye çevrimdışı olur, aktif teslimatları başka kuryeye geçer; aday yoksa sipariş "Paketlendi"ye döner ve olay açılır.</summary>
    Task<BreakdownResult?> BreakdownAsync(int courierId, string actor, CancellationToken ct = default);

    /// <summary>Simülasyon hızı (1, 4 ya da 8). Geçersiz değer reddedilir.</summary>
    bool SetSpeed(double factor);

    /// <summary>Örnek veriyi "şimdi"ye göre yeniler; sıkışıklıkları siler. Bildirim ya da webhook üretmez.</summary>
    Task ResetAsync(CancellationToken ct = default);
}

public sealed record DemoZone(int ZoneId, string Name);
/// <summary>Broken: simülatörün arızayla çevrimdışı yaptığı kurye ("Demoyu sıfırla" geri getirir).</summary>
public sealed record DemoCourier(int CourierId, string Name, string Status, int ActiveDeliveries, bool Broken = false);

/// <summary>Simülatörün arızayla çevrimdışı yaptığı kuryeler (bellekte, tekil). Örnek veride zaten çevrimdışı olanlar buraya girmez.</summary>
public sealed class SimulatedBreakdowns
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> ids = new();
    public void Add(int courierId) => ids[courierId] = 0;
    public bool Contains(int courierId) => ids.ContainsKey(courierId);
    public IReadOnlyList<int> Snapshot() => ids.Keys.ToList();
    public void Clear() => ids.Clear();
}
public sealed record DemoCongestion(int ZoneId, string ZoneName, decimal Multiplier, DateTime ExpiresAt);

public sealed record DemoControlOverview(
    IReadOnlyList<DemoZone> Zones,
    IReadOnlyList<DemoCourier> Couriers,
    IReadOnlyList<DemoCongestion> Congestions,
    double Speed,
    bool LiveSimulation);

public sealed record BreakdownMove(string OrderNo, string? NewCourier);

/// <summary>Arıza sonucu: hangi sipariş kime geçti; NewCourier null ise aday bulunamadı (Paketlendi + olay).</summary>
public sealed record BreakdownResult(string CourierName, IReadOnlyList<BreakdownMove> Moves)
{
    public int Reassigned => Moves.Count(m => m.NewCourier is not null);
    public int Stranded => Moves.Count(m => m.NewCourier is null);
}
