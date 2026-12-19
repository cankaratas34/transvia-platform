using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Kapsayıcı sağlık uçları. /healthz veritabanına dokunmaz (süreç ayakta mı); /healthz/ready veritabanını dener.
/// Yanıtta yalnızca durum ve sürüm var: sürüm imaj derlenirken APP_VERSION ile verilen git kısa özetidir.
/// </summary>
public static class ProbeEndpoints
{
    public static string Version => Environment.GetEnvironmentVariable("APP_VERSION") is { Length: > 0 } v ? v : "dev";

    public static void MapTransviaProbes(this IEndpointRouteBuilder app)
    {
        app.MapGet("/healthz", () => Results.Json(new { status = "ok", version = Version }))
            .AllowAnonymous().DisableHttpMetrics();
        app.MapGet("/healthz/ready", async ([Microsoft.AspNetCore.Mvc.FromServices] KuryeOpsDbContext db, ILogger<KuryeOpsDbContext> log, CancellationToken ct) =>
        {
            try
            {
                if (await db.Database.CanConnectAsync(ct)) return Results.Json(new { status = "ready", version = Version });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Hazır denetimi: veritabanı hatası.");
            }
            return Results.Json(new { status = "database_unavailable", version = Version }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }).AllowAnonymous().DisableHttpMetrics();
    }
}
