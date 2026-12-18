using System.Collections.Concurrent;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Demo;

/// <summary>
/// Demo olay simülatörünün geçici trafik sıkışıklıkları (bellekte, tekil). Süresi dolan kayıt kendiliğinden etkisizdir;
/// uygulama yeniden başlayınca hepsi silinir. Veritabanındaki saatlik katsayılar (TrafficSnapshots) değişmez.
/// </summary>
public sealed class TrafficCongestions(TimeProvider clock)
{
    public const decimal DefaultMultiplier = 1.8m;
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromMinutes(10);

    /// <summary>İstenen saat "şimdi"ye bu kadar yakınsa sıkışıklık uygulanır (saat kaydırıcısı başka saate bakıyorsa uygulanmaz).</summary>
    private const double NowToleranceHours = 0.25;

    public sealed record Congestion(int ZoneId, decimal Multiplier, DateTime StartedAt, DateTime ExpiresAt);

    private readonly ConcurrentDictionary<int, Congestion> active = new();

    private DateTime Now => TrTime.Now(clock);

    public Congestion Start(int zoneId, decimal multiplier, TimeSpan duration)
    {
        var now = Now;
        var c = new Congestion(zoneId, multiplier, now, now + duration);
        active[zoneId] = c;   // aynı bölgede yeniden başlatmak süreyi tazeler
        return c;
    }

    public IReadOnlyList<Congestion> Active()
    {
        var now = Now;
        foreach (var (zoneId, c) in active)
            if (c.ExpiresAt <= now) active.TryRemove(new KeyValuePair<int, Congestion>(zoneId, c));
        return active.Values.OrderBy(c => c.ExpiresAt).ToList();
    }

    public IEnumerable<int> ActiveZoneIds() => Active().Select(c => c.ZoneId);

    public decimal? MultiplierFor(int zoneId, double hour)
    {
        if (!active.TryGetValue(zoneId, out var c)) return null;
        var now = Now;
        if (c.ExpiresAt <= now) return null;
        var diff = Math.Abs(((hour - now.TimeOfDay.TotalHours) % 24 + 36) % 24 - 12);   // saat farkı, gece yarısı sarmalı
        return diff <= NowToleranceHours ? c.Multiplier : null;
    }

    public void Clear() => active.Clear();
}
