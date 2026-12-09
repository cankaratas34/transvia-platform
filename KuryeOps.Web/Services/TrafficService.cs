using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Web.Services;

/// <summary>Trafik yoğunluğu sınıfı; haritada yeşil / sarı / kırmızı olarak çizilir.</summary>
public enum TrafficLevel
{
    Free,
    Busy,
    Jammed
}

/// <summary>Bir yolculuk için trafik hesabının sonucu.</summary>
public sealed record TrafficEstimate(
    double DistanceKm,
    double SpeedKmh,
    decimal Factor,
    int BaseMinutes,
    int TotalMinutes)
{
    public int DelayMinutes => TotalMinutes - BaseMinutes;
    public TrafficLevel Level => TrafficService.LevelOf(Factor);
}

/// <summary>
/// Trafik katsayısı ve tahmini süre. Şu anki uygulama TrafficSnapshots tablosundaki
/// saatlik simülasyonu kullanır; gerçek bir servis (TomTom, HERE) bu arayüzün
/// başka bir uygulaması olarak bağlanabilir.
/// </summary>
public interface ITrafficService
{
    /// <summary>Bölgenin verilen saatteki katsayısı (1 = akıcı). Saat 0–24 arası, küsuratlı olabilir.</summary>
    Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default);

    /// <summary>Tüm bölgelerin verilen saatteki katsayıları.</summary>
    Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default);

    /// <summary>Tahmini süre = mesafe / hız × trafik katsayısı.</summary>
    TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor);
}

public sealed class TrafficService(KuryeOpsDbContext db, IMemoryCache cache) : ITrafficService
{
    private const string CacheKey = "traffic-snapshots";

    /// <summary>Araç tipi hızı bilinmiyorsa kullanılan ortalama şehir içi hız.</summary>
    public const double DefaultSpeedKmh = 30;

    public async Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default)
    {
        var table = await LoadAsync(ct);
        return table.TryGetValue(zoneId, out var hours) ? Interpolate(hours, hour) : 1m;
    }

    public async Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default)
    {
        var table = await LoadAsync(ct);
        return table.ToDictionary(kv => kv.Key, kv => Interpolate(kv.Value, hour));
    }

    public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor)
    {
        if (speedKmh <= 0) speedKmh = DefaultSpeedKmh;
        if (factor <= 0) factor = 1m;
        var baseMinutes = distanceKm / speedKmh * 60.0;
        var total = baseMinutes * (double)factor;
        return new TrafficEstimate(distanceKm, speedKmh, factor,
            (int)Math.Ceiling(baseMinutes), (int)Math.Ceiling(total));
    }

    public static TrafficLevel LevelOf(decimal factor) => factor switch
    {
        < 1.30m => TrafficLevel.Free,
        < 1.70m => TrafficLevel.Busy,
        _ => TrafficLevel.Jammed
    };

    /// <summary>Saat aralarında doğrusal geçiş (ör. 8,5 → 08:00 ile 09:00 ortası). 23,5 gece yarısına doğru gider.</summary>
    private static decimal Interpolate(decimal?[] hours, double hour)
    {
        hour = ((hour % 24) + 24) % 24;
        var h0 = (int)Math.Floor(hour);
        var h1 = (h0 + 1) % 24;
        var f0 = hours[h0] ?? 1m;
        var f1 = hours[h1] ?? f0;
        var t = (decimal)(hour - h0);
        return Math.Round(f0 + (f1 - f0) * t, 2);
    }

    private async Task<Dictionary<int, decimal?[]>> LoadAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out Dictionary<int, decimal?[]>? cached) && cached is not null)
            return cached;

        var rows = await db.TrafficSnapshots.AsNoTracking()
            .Select(t => new { t.ZoneId, t.HourOfDay, t.TrafficFactor })
            .ToListAsync(ct);

        var table = new Dictionary<int, decimal?[]>();
        foreach (var r in rows)
        {
            if (!table.TryGetValue(r.ZoneId, out var hours)) table[r.ZoneId] = hours = new decimal?[24];
            if (r.HourOfDay < 24) hours[r.HourOfDay] = r.TrafficFactor;
        }

        cache.Set(CacheKey, table, TimeSpan.FromMinutes(10));
        return table;
    }
}
