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

public sealed class TrafficService(KuryeOpsDbContext db, IMemoryCache cache, Demo.TrafficCongestions? congestions = null) : ITrafficService
{
    /// <summary>Katsayı tablosu 10 dk önbellekte; bölge katsayısı değişince yönetim ekranı bu anahtarı siler.</summary>
    public const string CacheKey = "traffic-snapshots";

    /// <summary>Araç tipi hızı bilinmiyorsa kullanılan ortalama şehir içi hız.</summary>
    public const double DefaultSpeedKmh = 30;

    public async Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default)
    {
        var table = await LoadAsync(ct);
        var factor = table.TryGetValue(zoneId, out var zone) ? Interpolate(zone, hour) : 1m;
        return Congested(zoneId, hour, factor);
    }

    public async Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default)
    {
        var table = await LoadAsync(ct);
        var factors = table.ToDictionary(kv => kv.Key, kv => Interpolate(kv.Value, hour));
        // Tabloda kaydı olmayan bölgede de demo sıkışıklığı görünsün.
        foreach (var zoneId in congestions?.ActiveZoneIds() ?? []) factors.TryAdd(zoneId, 1m);
        return factors.ToDictionary(kv => kv.Key, kv => Congested(kv.Key, hour, kv.Value));
    }

    /// <summary>Demo olay simülatörünün geçici sıkışıklığı (yalnızca "şimdi" için; saat kaydırıcısıyla bakılan başka saatlere yansımaz).</summary>
    private decimal Congested(int zoneId, double hour, decimal factor) =>
        congestions?.MultiplierFor(zoneId, hour) is { } m ? Math.Round(factor * m, 2) : factor;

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

    /// <summary>Bir bölgenin saatlik katsayıları; kaydı olmayan saatte bölgenin genel katsayısı (Zones.TrafficFactor) kullanılır.</summary>
    private sealed record ZoneTraffic(decimal Fallback, decimal?[] Hours);

    /// <summary>Saat aralarında doğrusal geçiş (ör. 8,5 → 08:00 ile 09:00 ortası). 23,5 gece yarısına doğru gider.</summary>
    private static decimal Interpolate(ZoneTraffic zone, double hour)
    {
        if (!double.IsFinite(hour)) hour = 0;
        hour = ((hour % 24) + 24) % 24;
        var h0 = (int)Math.Floor(hour);
        var h1 = (h0 + 1) % 24;
        var f0 = zone.Hours[h0] ?? zone.Fallback;
        var f1 = zone.Hours[h1] ?? zone.Fallback;
        var t = (decimal)(hour - h0);
        return Math.Round(f0 + (f1 - f0) * t, 2);
    }

    private async Task<Dictionary<int, ZoneTraffic>> LoadAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out Dictionary<int, ZoneTraffic>? cached) && cached is not null)
            return cached;

        var zones = await db.Zones.AsNoTracking().Select(z => new { z.ZoneId, z.TrafficFactor }).ToListAsync(ct);
        var rows = await db.TrafficSnapshots.AsNoTracking()
            .Select(t => new { t.ZoneId, t.HourOfDay, t.TrafficFactor })
            .ToListAsync(ct);

        var table = zones.ToDictionary(z => z.ZoneId, z => new ZoneTraffic(z.TrafficFactor > 0 ? z.TrafficFactor : 1m, new decimal?[24]));
        foreach (var r in rows)
        {
            if (!table.TryGetValue(r.ZoneId, out var zone)) table[r.ZoneId] = zone = new ZoneTraffic(1m, new decimal?[24]);
            if (r.HourOfDay < 24) zone.Hours[r.HourOfDay] = r.TrafficFactor;
        }

        cache.Set(CacheKey, table, TimeSpan.FromMinutes(10));
        return table;
    }
}
