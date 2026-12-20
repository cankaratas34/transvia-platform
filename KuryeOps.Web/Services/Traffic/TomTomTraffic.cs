using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Services.Traffic;

/// <summary>
/// Trafik ayarları ("Traffic" bölümü). Anahtar (Traffic:TomTom:ApiKey) yalnızca user-secrets ya da ortam değişkeninde
/// (Traffic__TomTom__ApiKey) tutulur; repodaki json'larda yoktur.
/// </summary>
public sealed class TrafficOptions
{
    public const string Section = "Traffic";
    public const string Simulated = "Simulated";
    public const string TomTomProvider = "TomTom";

    /// <summary>"Simulated" (varsayılan) ya da "TomTom".</summary>
    public string Provider { get; set; } = Simulated;
    public TomTomOptions TomTom { get; set; } = new();

    /// <summary>TomTom seçili ve anahtar tanımlı mı. Ekran metni ve DI seçimi tek bu kurala bakar; anahtarın değeri hiçbir yerde gösterilmez.</summary>
    public bool LiveEnabled => UseTomTom && !string.IsNullOrWhiteSpace(TomTom.ApiKey);

    public bool UseTomTom => string.Equals(Provider, TomTomProvider, StringComparison.OrdinalIgnoreCase);
}

public sealed class TomTomOptions
{
    public string? ApiKey { get; set; }
    /// <summary>Flow Segment Data (absolute, zoom 10). Testte sahte adres verilir.</summary>
    public string BaseUrl { get; set; } = "https://api.tomtom.com/traffic/services/4/flowSegmentData/absolute/10/json";
    public int TimeoutSeconds { get; set; } = 3;
    /// <summary>Izgara hücresi başına önbellek süresi; 5 dakikanın altına inmez (ücretsiz kota günde 2500 istek).</summary>
    public int CacheMinutes { get; set; } = 10;
    /// <summary>Hata ya da zaman aşımından sonra aynı hücre için yeniden denemeden önce beklenen süre.</summary>
    public int FailureCacheMinutes { get; set; } = 2;
    /// <summary>Izgara büyüklüğü (derece); 0,02 ≈ 2 km. Yakın koordinatlar aynı hücreyi paylaşır.</summary>
    public double GridDegrees { get; set; } = 0.02;
    /// <summary>Aynı anda en fazla bu kadar dış istek.</summary>
    public int MaxConcurrency { get; set; } = 2;
    /// <summary>Günlük (UTC) istek bütçesi; kotanın (2500) altında tutulur, dolunca simülasyona düşülür.</summary>
    public int DailyBudget { get; set; } = 2300;
}

/// <summary>Bir noktadaki canlı trafik katsayısı: serbest akış hızı / güncel hız (1 = akıcı). Alınamazsa null.</summary>
public interface ITomTomFlowClient
{
    bool IsConfigured { get; }
    Task<decimal?> GetFactorAsync(double lat, double lon, CancellationToken ct = default);
}

/// <summary>
/// TomTom Traffic Flow Segment Data istemcisi (ham HTTP). Yanıtlar ızgara hücresi başına en az 5 dk önbellekte; aynı hücre için
/// eşzamanlı istekler tek çağrıya iner; en fazla <see cref="TomTomOptions.MaxConcurrency"/> eşzamanlı dış istek.
/// Anahtar yok, HTTP hatası, zaman aşımı, bozuk yanıt ya da bütçe dolması: istisna değil null (çağıran simülasyona düşer).
/// Anahtar sorgu dizesinde gittiği için adres hiçbir yerde günlüğe yazılmaz (istemci için HTTP günlükleri kapalı).
/// </summary>
public sealed class TomTomFlowClient(HttpClient http, IOptions<TrafficOptions> options, TimeProvider clock, ILogger<TomTomFlowClient>? log = null) : ITomTomFlowClient
{
    private readonly TomTomOptions opt = options.Value.TomTom;
    private readonly SemaphoreSlim gate = new(Math.Clamp(options.Value.TomTom.MaxConcurrency, 1, 8));
    private readonly ConcurrentDictionary<(int, int), Entry> cache = new();
    private readonly ConcurrentDictionary<(int, int), SemaphoreSlim> cellLocks = new();
    private readonly object budgetLock = new();
    private DateOnly budgetDay;
    private int used;

    private sealed record Entry(decimal? Factor, DateTimeOffset ExpiresAt);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(opt.ApiKey);

    /// <summary>Bugün (UTC) yapılan dış istek sayısı; testler ve tanılama için.</summary>
    public int UsedToday { get { lock (budgetLock) return budgetDay == Today ? used : 0; } }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    private TimeSpan Ttl => TimeSpan.FromMinutes(Math.Max(5, opt.CacheMinutes));

    public async Task<decimal?> GetFactorAsync(double lat, double lon, CancellationToken ct = default)
    {
        if (!IsConfigured || !double.IsFinite(lat) || !double.IsFinite(lon)) return null;
        var cell = Cell(lat, lon);
        if (TryCached(cell, out var hit)) return hit;

        var cellLock = cellLocks.GetOrAdd(cell, _ => new SemaphoreSlim(1, 1));
        await cellLock.WaitAsync(ct);
        try
        {
            if (TryCached(cell, out hit)) return hit;   // bekleyen başka istek zaten getirdi
            var factor = await FetchAsync(CellCenter(cell), ct);
            var ttl = factor is null ? TimeSpan.FromMinutes(Math.Max(1, opt.FailureCacheMinutes)) : Ttl;
            cache[cell] = new Entry(factor, clock.GetUtcNow() + ttl);
            return factor;
        }
        finally { cellLock.Release(); }
    }

    private (int, int) Cell(double lat, double lon)
    {
        var g = opt.GridDegrees > 0 ? opt.GridDegrees : 0.02;
        return ((int)Math.Floor(lat / g), (int)Math.Floor(lon / g));
    }

    private (double Lat, double Lon) CellCenter((int, int) cell)
    {
        var g = opt.GridDegrees > 0 ? opt.GridDegrees : 0.02;
        return ((cell.Item1 + 0.5) * g, (cell.Item2 + 0.5) * g);
    }

    private bool TryCached((int, int) cell, out decimal? factor)
    {
        if (cache.TryGetValue(cell, out var e) && e.ExpiresAt > clock.GetUtcNow()) { factor = e.Factor; return true; }
        factor = null;
        return false;
    }

    private bool TakeBudget()
    {
        lock (budgetLock)
        {
            if (budgetDay != Today) { budgetDay = Today; used = 0; }
            if (used >= opt.DailyBudget) return false;
            used++;
            return true;
        }
    }

    private async Task<decimal?> FetchAsync((double Lat, double Lon) point, CancellationToken ct)
    {
        if (!TakeBudget()) { log?.LogWarning("TomTom trafik çağrısı atlandı: günlük istek bütçesi doldu; simülasyona düşülüyor."); return null; }
        await gate.WaitAsync(ct);
        try
        {
            var url = $"{opt.BaseUrl}?point={point.Lat.ToString("0.#####", CultureInfo.InvariantCulture)},{point.Lon.ToString("0.#####", CultureInfo.InvariantCulture)}&unit=KMPH&key={Uri.EscapeDataString(opt.ApiKey!)}";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, opt.TimeoutSeconds)));
            using var response = await http.GetAsync(url, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                log?.LogWarning("TomTom trafik çağrısı başarısız: HTTP {Status}; simülasyona düşülüyor.", (int)response.StatusCode);
                return null;
            }
            var json = await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);
            var factor = Parse(json);
            if (factor is null) log?.LogWarning("TomTom trafik çağrısı kullanılamadı: yanıtta hız verisi yok ya da yol kapalı; simülasyona düşülüyor.");
            // Adres (anahtar sorgu dizesinde) yazılmaz; yalnızca hücre merkezi ve sonuç.
            else log?.LogInformation("TomTom trafik çağrısı: hücre {Lat} / {Lon} katsayı {Factor}",
                point.Lat.ToString("0.####", CultureInfo.InvariantCulture), point.Lon.ToString("0.####", CultureInfo.InvariantCulture), factor);
            return factor;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log?.LogWarning("TomTom trafik çağrısı başarısız: {Seconds} sn içinde yanıt yok (zaman aşımı); simülasyona düşülüyor.", Math.Max(1, opt.TimeoutSeconds));
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException)
        {
            // İstisna metni değil yalnızca türü: ileti adres içerebilir.
            log?.LogWarning("TomTom trafik çağrısı başarısız: {Type}; simülasyona düşülüyor.", ex.GetType().Name);
            return null;
        }
        finally { gate.Release(); }
    }

    /// <summary>flowSegmentData: freeFlowSpeed / currentSpeed; yol kapalıysa (roadClosure) ya da hız yoksa null. Katsayı 1 ile 4 arasında.</summary>
    public static decimal? Parse(JsonNode? json)
    {
        var flow = json?["flowSegmentData"];
        if (flow is null || (bool?)flow["roadClosure"] == true) return null;
        var free = (double?)flow["freeFlowSpeed"];
        var current = (double?)flow["currentSpeed"];
        if (free is not > 0 || current is not > 0) return null;
        return Math.Round((decimal)Math.Clamp(free.Value / current.Value, 1.0, 4.0), 2);
    }
}

/// <summary>
/// Gerçek trafik (TomTom) ile simülasyonun birleşimi. "Şimdi" için (istenen saat ±30 dk) bölge merkezindeki canlı katsayı kullanılır;
/// başka saat (saat kaydırıcısı), bölge koordinatı yok, anahtar yok ya da canlı veri alınamadıysa saatlik simülasyon (<see cref="TrafficService"/>)
/// aynen kullanılır. Hiçbir hata uygulamaya yansımaz; ETA, risk ve harita aynı arayüzden okur.
/// </summary>
public sealed class TomTomTrafficService(TrafficService simulated, ITomTomFlowClient flow, KuryeOpsDbContext db, IMemoryCache cache, TimeProvider clock,
    Demo.TrafficCongestions? congestions = null, ILogger<TomTomTrafficService>? log = null) : ITrafficService
{
    private const string CentersKey = "traffic-zone-centers";
    private const double NowToleranceHours = 0.5;

    public async Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default)
    {
        var fallback = await simulated.GetFactorAsync(zoneId, hour, ct);
        if (!IsNow(hour)) return fallback;
        try
        {
            var centers = await CentersAsync(ct);
            if (!centers.TryGetValue(zoneId, out var c)) return fallback;
            return await LiveAsync(zoneId, c, hour, fallback, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log?.LogWarning("Canlı trafik işlenemedi: {Type}; simülasyona düşülüyor.", ex.GetType().Name);
            return fallback;
        }
    }

    public async Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default)
    {
        var baseline = await simulated.GetFactorsAsync(hour, ct);
        if (!IsNow(hour)) return baseline;
        try
        {
            var centers = await CentersAsync(ct);
            var live = await Task.WhenAll(baseline.Select(async kv =>
                (kv.Key, Factor: centers.TryGetValue(kv.Key, out var c) ? await LiveAsync(kv.Key, c, hour, kv.Value, ct) : kv.Value)));
            return live.ToDictionary(x => x.Key, x => x.Factor);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log?.LogWarning("Canlı trafik işlenemedi: {Type}; simülasyona düşülüyor.", ex.GetType().Name);
            return baseline;
        }
    }

    public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) => simulated.Estimate(distanceKm, speedKmh, factor);

    private async Task<decimal> LiveAsync(int zoneId, (double Lat, double Lon) c, double hour, decimal fallback, CancellationToken ct)
    {
        var live = await flow.GetFactorAsync(c.Lat, c.Lon, ct);
        if (live is not { } factor) return fallback;
        // Demo olay simülatörünün geçici sıkışıklığı canlı katsayının da üstüne biner (yalnızca Development'ta kullanılır).
        return congestions?.MultiplierFor(zoneId, hour) is { } m ? Math.Round(factor * m, 2) : factor;
    }

    private bool IsNow(double hour)
    {
        if (!flow.IsConfigured || !double.IsFinite(hour)) return false;
        var now = TrTime.Now(clock).TimeOfDay.TotalHours;
        var diff = Math.Abs(((hour - now) % 24 + 36) % 24 - 12);
        return diff <= NowToleranceHours;
    }

    private async Task<Dictionary<int, (double Lat, double Lon)>> CentersAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CentersKey, out Dictionary<int, (double, double)>? cached) && cached is not null) return cached;
        var rows = await db.Zones.AsNoTracking().Where(z => z.IsActive).Select(z => new { z.ZoneId, z.CenterLat, z.CenterLng }).ToListAsync(ct);
        var map = rows.ToDictionary(z => z.ZoneId, z => ((double)z.CenterLat, (double)z.CenterLng));
        cache.Set(CentersKey, map, TimeSpan.FromMinutes(30));
        return map;
    }
}

public static class TrafficServiceCollectionExtensions
{
    /// <summary>
    /// Traffic:Provider = "TomTom" ve anahtar varsa canlı trafik (simülasyon yedekli), aksi halde simülasyon.
    /// İstemci tekildir: önbellek ve günlük bütçe süreç boyunca ortaktır.
    /// </summary>
    public static IServiceCollection AddKuryeOpsTraffic(this IServiceCollection services)
    {
        services.AddScoped<TrafficService>();
        // Tekil istemci: önbellek ve günlük bütçe süreç boyunca ortak. Fabrika kullanılmaz, böylece anahtarı taşıyan adresi
        // yazabilecek HTTP istemci günlükleri de olmaz; bağlantılar DNS değişimine karşı 2 dakikada yenilenir.
        services.AddSingleton<ITomTomFlowClient>(sp => ActivatorUtilities.CreateInstance<TomTomFlowClient>(sp,
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) }) { Timeout = TimeSpan.FromSeconds(30) }));
        services.AddScoped<TomTomTrafficService>();
        services.AddScoped<ITrafficService>(sp =>
        {
            var opt = sp.GetRequiredService<IOptions<TrafficOptions>>().Value;
            return opt.LiveEnabled
                ? sp.GetRequiredService<TomTomTrafficService>()
                : sp.GetRequiredService<TrafficService>();
        });
        return services;
    }
}
