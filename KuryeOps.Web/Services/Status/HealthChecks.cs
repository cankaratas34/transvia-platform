using System.Diagnostics;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Services.Status;

/// <summary>/Durum'daki altı hizmet (sırası sayfadaki sıradır).</summary>
public static class StatusServiceCodes
{
    public const string Panel = "panel";
    public const string Tracking = "tracking";
    public const string Api = "api";
    public const string Webhook = "webhook";
    public const string Realtime = "realtime";
    public const string Maps = "maps";
    public static readonly string[] All = [Panel, Tracking, Api, Webhook, Realtime, Maps];
}

public static class HealthLevel
{
    public const string Operational = "Operational";
    public const string Degraded = "Degraded";
    public const string Outage = "Outage";

    public static int Rank(string status) => status switch { Outage => 2, Degraded => 1, _ => 0 };

    public static string Worst(IEnumerable<string> statuses) =>
        statuses.DefaultIfEmpty(Operational).MaxBy(Rank) ?? Operational;
}

public sealed class StatusOptions
{
    public const string Section = "Status";
    /// <summary>Bu süreyi aşan yanıt "Performans düşüşü".</summary>
    public int SlowMs { get; set; } = 1000;
    /// <summary>Son 1 saatte başarısız webhook teslimi oranı bunu aşarsa "Performans düşüşü".</summary>
    public double WebhookFailRatio { get; set; } = 0.2;
    /// <summary>Tek kontrolün süresi; aşılırsa hizmet "Kesinti".</summary>
    public int ProbeTimeoutMs { get; set; } = 8000;
    public int IntervalSeconds { get; set; } = 60;
    /// <summary>Kendi uç noktalarına istek için taban adres; boşsa App:PublicBaseUrl, o da yoksa sunucunun ilk adresi.</summary>
    public string? SelfBaseUrl { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed record ProbeResult(string Status, int? ResponseMs = null);

public sealed record ServiceCheck(string Service, string Status, int? ResponseMs);

/// <summary>Bir hizmetin tek ölçümü.</summary>
public interface IServiceProbe
{
    string Service { get; }
    Task<ProbeResult> RunAsync(CancellationToken ct);
}

public interface IDatabasePing
{
    Task<bool> CanConnectAsync(CancellationToken ct);
}

public sealed class EfDatabasePing(KuryeOpsDbContext db) : IDatabasePing
{
    public Task<bool> CanConnectAsync(CancellationToken ct) => db.Database.CanConnectAsync(ct);
}

/// <summary>Uygulamanın kendi adresine istek; yalnızca durum kodu döner.</summary>
public interface IStatusHttp
{
    Task<int> SendAsync(HttpMethod method, string path, CancellationToken ct);
}

/// <summary>
/// Altı kontrolü sırayla (DbContext paylaşıldığı için koşut değil) çalıştırır. Kontrol istisna atar ya da süreyi aşarsa
/// yalnızca o hizmet "Kesinti" olur; diğerleri etkilenmez. Çalışıyor görünen ama eşikten yavaş yanıt "Performans düşüşü".
/// </summary>
public sealed class ServiceHealthChecker(IEnumerable<IServiceProbe> probes, IOptions<StatusOptions> options, ILogger<ServiceHealthChecker> logger)
{
    public async Task<IReadOnlyList<ServiceCheck>> CheckAllAsync(CancellationToken ct)
    {
        var o = options.Value;
        var byService = probes.GroupBy(p => p.Service).ToDictionary(g => g.Key, g => g.Last());
        var results = new List<ServiceCheck>();
        foreach (var service in StatusServiceCodes.All)
        {
            if (!byService.TryGetValue(service, out var probe)) continue;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(o.ProbeTimeoutMs);
            try
            {
                var r = await probe.RunAsync(timeout.Token).WaitAsync(timeout.Token);
                var status = r.Status == HealthLevel.Operational && r.ResponseMs > o.SlowMs ? HealthLevel.Degraded : r.Status;
                results.Add(new ServiceCheck(service, status, r.ResponseMs));
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Servis durumu: {Service} kontrolü {Ms} ms içinde bitmedi.", service, o.ProbeTimeoutMs);
                results.Add(new ServiceCheck(service, HealthLevel.Outage, null));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Servis durumu: {Service} kontrolü hata verdi.", service);
                results.Add(new ServiceCheck(service, HealthLevel.Outage, null));
            }
        }
        return results;
    }
}

/// <summary>Panel (/Account/Login, ayrıca veritabanı), takip (/t/health), API (/api/v1/health), canlı takip (SignalR negotiate).</summary>
public sealed class SelfHttpProbe(string service, string path, IStatusHttp http, IDatabasePing? database = null, HttpMethod? method = null) : IServiceProbe
{
    public string Service => service;

    public async Task<ProbeResult> RunAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (database is not null && !await database.CanConnectAsync(ct)) return new ProbeResult(HealthLevel.Outage);
        var code = await http.SendAsync(method ?? HttpMethod.Get, path, ct);
        var ms = (int)sw.ElapsedMilliseconds;
        return new ProbeResult(code is >= 200 and < 300 ? HealthLevel.Operational : HealthLevel.Outage, ms);
    }
}

/// <summary>Son 1 saatte en az bir kez denenmiş teslimlerin başarısız oranı. Trafik yoksa çalışıyor sayılır; yanıt süresi yok.</summary>
public sealed class WebhookProbe(KuryeOpsDbContext db, TimeProvider clock, IOptions<StatusOptions> options) : IServiceProbe
{
    public string Service => StatusServiceCodes.Webhook;

    public async Task<ProbeResult> RunAsync(CancellationToken ct)
    {
        var since = clock.GetUtcNow().UtcDateTime.AddHours(-1);
        var recent = db.WebhookDeliveries.AsNoTracking().Where(d => d.CreatedAt >= since && d.Attempts > 0);
        var total = await recent.CountAsync(ct);
        if (total == 0) return new ProbeResult(HealthLevel.Operational);
        var failed = await recent.CountAsync(d => !d.Success, ct);
        return new ProbeResult((double)failed / total > options.Value.WebhookFailRatio ? HealthLevel.Degraded : HealthLevel.Operational);
    }
}

/// <summary>
/// Harita altlıkları (OSM ve Esri karo adresine HEAD). Dış sağlayıcı olduğu için en kötü "Performans düşüşü";
/// sağlayıcıları yormamak için sonuç 60 sn önbellekte.
/// </summary>
public sealed class MapsProbe(IHttpClientFactory factory, IMemoryCache cache) : IServiceProbe
{
    public const string ClientName = "status-maps";
    public static readonly string[] TileUrls =
    [
        "https://tile.openstreetmap.org/0/0/0.png",
        "https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Base/MapServer/tile/0/0/0"
    ];
    private const string CacheKey = "status:maps";

    public string Service => StatusServiceCodes.Maps;

    public async Task<ProbeResult> RunAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out ProbeResult? cached) && cached is not null) return cached;
        var client = factory.CreateClient(ClientName);
        var ok = true;
        var slowest = 0;
        foreach (var url in TileUrls)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url), ct);
                ok &= response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                ok = false;
            }
            slowest = Math.Max(slowest, (int)sw.ElapsedMilliseconds);
        }
        var result = new ProbeResult(ok ? HealthLevel.Operational : HealthLevel.Degraded, slowest);
        cache.Set(CacheKey, result, TimeSpan.FromSeconds(60));
        return result;
    }
}

/// <summary>Kendi adresine istek (taban adres yapılandırmadan ya da sunucunun dinlediği adresten).</summary>
public sealed class SelfStatusHttp(IHttpClientFactory factory, IOptions<StatusOptions> options, IConfiguration config,
    Microsoft.AspNetCore.Hosting.Server.IServer server) : IStatusHttp
{
    public const string ClientName = "status-self";

    public async Task<int> SendAsync(HttpMethod method, string path, CancellationToken ct)
    {
        var client = factory.CreateClient(ClientName);
        using var request = new HttpRequestMessage(method, new Uri(new Uri(BaseUrl()), path));
        using var response = await client.SendAsync(request, ct);
        return (int)response.StatusCode;
    }

    private string BaseUrl()
    {
        var configured = !string.IsNullOrWhiteSpace(options.Value.SelfBaseUrl) ? options.Value.SelfBaseUrl : KuryeOps.Web.Services.PublicUrl.Base(config, null);
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var addresses = server.Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()?.Addresses;
        var address = addresses?.FirstOrDefault(a => a.StartsWith("http://", StringComparison.Ordinal)) ?? addresses?.FirstOrDefault()
            ?? throw new InvalidOperationException("Sunucu adresi bilinmiyor.");
        return address.Replace("://+", "://localhost").Replace("://*", "://localhost").Replace("://0.0.0.0", "://localhost").Replace("://[::]", "://localhost");
    }
}

/// <summary>/t/health ve /api/v1/health: veritabanına bağlanılabiliyorsa 200 "ok", değilse 503 "down".</summary>
public static class StatusEndpoints
{
    public static async Task<IResult> DatabaseAsync(KuryeOpsDbContext db, CancellationToken ct)
    {
        try
        {
            return await db.Database.CanConnectAsync(ct) ? Results.Text("ok") : Results.Text("down", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Results.Text("down", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
