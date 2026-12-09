using System.Diagnostics;
using System.Text.Json;
using KuryeOps.Web.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KuryeOps.Web.Infrastructure;

/// <summary>Veritabanına bağlanılabiliyor mu. Hata metni (sunucu adı içerebilir) yanıta yazılmaz, yalnızca günlüğe.</summary>
public sealed class DatabaseHealthCheck(KuryeOpsDbContext db, ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(ct)
                ? HealthCheckResult.Healthy("Veritabanı erişilebilir.")
                : HealthCheckResult.Unhealthy("Veritabanına bağlanılamadı.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Sağlık denetimi: veritabanı hatası.");
            return HealthCheckResult.Unhealthy("Veritabanına bağlanılamadı.");
        }
    }
}

/// <summary>
/// OSRM rota servisi. Erişilemezse uygulama düz çizgi yedeğiyle çalışmayı sürdürdüğü için "Degraded" (200), "Unhealthy" değil.
/// Herkese açık OSRM sunucusunu yormamak için sonuç 60 sn önbellekte tutulur.
/// </summary>
public sealed class OsrmHealthCheck(IHttpClientFactory factory, IMemoryCache cache, ILogger<OsrmHealthCheck> logger) : IHealthCheck
{
    public const string ClientName = "osrm-health";
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);
    private const string CacheKey = "health:osrm";
    private const string ProbePath = "route/v1/driving/29.0256,40.9874;29.0300,40.9900?overview=false";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out HealthCheckResult cached)) return cached;
        HealthCheckResult result;
        try
        {
            using var response = await factory.CreateClient(ClientName).GetAsync(ProbePath, ct);
            result = response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("Rota servisi erişilebilir.")
                : HealthCheckResult.Degraded($"Rota servisi {(int)response.StatusCode} döndü; düz çizgi yedeği kullanılıyor.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogInformation("Sağlık denetimi: OSRM erişilemedi ({Type}).", ex.GetType().Name);
            result = HealthCheckResult.Degraded("Rota servisine ulaşılamadı; düz çizgi yedeği kullanılıyor.");
        }
        cache.Set(CacheKey, result, CacheFor);
        return result;
    }
}

public static class HealthEndpointExtensions
{
    public const string Path = "/health";

    public static IServiceCollection AddKuryeOpsHealthChecks(this IServiceCollection services, IConfiguration config)
    {
        services.AddMemoryCache();
        services.AddHttpClient(OsrmHealthCheck.ClientName, c =>
        {
            c.BaseAddress = new Uri(config["Routing:OsrmBaseUrl"] ?? "https://router.project-osrm.org/");
            c.Timeout = TimeSpan.FromSeconds(3);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("KuryeOps/1.0 (saglik)");
        });
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("veritabani", tags: ["db"])
            .AddCheck<OsrmHealthCheck>("osrm", tags: ["dis-servis"]);
        return services;
    }

    /// <summary>
    /// Girişsiz. Development'ta her denetimin durumu, süresi ve Türkçe açıklaması (JSON); diğer ortamlarda yalnızca genel durum
    /// (Healthy / Degraded / Unhealthy, düz metin). Unhealthy 503, diğerleri 200. Hiçbir yanıtta sır, bağlantı dizesi ya da hata metni yok.
    /// </summary>
    public static IEndpointConventionBuilder MapKuryeOpsHealth(this IEndpointRouteBuilder app, bool detailed) =>
        app.MapHealthChecks(Path, new HealthCheckOptions
        {
            ResponseWriter = detailed ? WriteDetailedAsync : WriteStatusAsync,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
            }
        }).AllowAnonymous().DisableHttpMetrics();

    /// <summary>Türkçe karakterler kaçışsız yazılsın (HTML'e duyarlı karakterler yine kaçışlı: güvenli kodlayıcı).</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(
            System.Text.Unicode.UnicodeRanges.BasicLatin, System.Text.Unicode.UnicodeRanges.Latin1Supplement, System.Text.Unicode.UnicodeRanges.LatinExtendedA)
    };

    private static Task WriteStatusAsync(HttpContext http, HealthReport report)
    {
        http.Response.ContentType = "text/plain; charset=utf-8";
        http.Response.Headers.CacheControl = "no-store";
        return http.Response.WriteAsync(report.Status.ToString());
    }

    private static Task WriteDetailedAsync(HttpContext http, HealthReport report)
    {
        http.Response.ContentType = "application/json; charset=utf-8";
        http.Response.Headers.CacheControl = "no-store";
        var body = new
        {
            status = report.Status.ToString(),
            totalMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                ms = Math.Round(e.Value.Duration.TotalMilliseconds, 1),
                description = e.Value.Description
            })
        };
        return http.Response.WriteAsync(JsonSerializer.Serialize(body, Json));
    }
}
