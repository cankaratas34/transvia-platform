using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KuryeOps.Web.Infrastructure;

/// <summary>Program.cs ve testlerin paylaştığı HTTP hattı parçaları: hız sınırı ve gövdesiz hata yanıtları.</summary>
public static class HttpPipeline
{
    public const string TrackingPolicy = "tracking";
    public const string CourierLocationPolicy = "courier-location";
    /// <summary>Açılış sitesindeki takip kutusu (/t?no=): numara tahminini zorlaştırmak için IP başına dakikada 20.</summary>
    public const string LookupPolicy = "tracking-lookup";
    /// <summary>Kurumsal teklif formu: IP başına 10 dakikada 5 gönderim.</summary>
    public const string QuotePolicy = "quote";
    /// <summary>Teslimatı yeniden planla adımları: IP başına dakikada 10 istek (sipariş başına kilit ayrıca servis içinde).</summary>
    public const string ReschedulePolicy = "reschedule";
    public const string ProblemJson = "application/problem+json";

    /// <summary>/api altındaki isteklerde en büyük gövde (1 MB). Sipariş gövdesi pratikte birkaç KB'dir.</summary>
    public const int MaxApiBodyBytes = 1024 * 1024;

    /// <summary>Durum kodunun Türkçe ProblemDetails başlığı.</summary>
    public static string Title(int status) => status switch
    {
        400 => "İstek hatalı",
        401 => "Kimlik doğrulanamadı",
        403 => "Bu işlem için yetkiniz yok",
        404 => "Kaynak bulunamadı",
        405 => "Bu adres bu HTTP yöntemini desteklemiyor",
        406 => "İstenen yanıt biçimi desteklenmiyor",
        409 => "İşlem mevcut durumla çakışıyor",
        413 => "İstek gövdesi çok büyük",
        415 => "Desteklenmeyen içerik türü",
        422 => "İstek işlenemedi",
        429 => "Çok fazla istek",
        _ => status >= 500 ? "Sunucu hatası" : "İstek tamamlanamadı"
    };

    /// <summary>
    /// Herkese açık takip verisi (/t/{token}/data): IP + token başına dakikada <paramref name="trackingPermitsPerMinute"/> istek.
    /// Her istek konum sorgusu, rota istendiğinde OSRM çağrısı doğurduğu için sınırsız bırakılmaz.
    /// </summary>
    public static IServiceCollection AddKuryeOpsRateLimits(this IServiceCollection services, int trackingPermitsPerMinute = 60, int courierLocationPermitsPerMinute = 30) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                var http = context.HttpContext;
                http.Response.Headers.RetryAfter = "60";
                if (http.Request.Path.StartsWithSegments("/Teklif") || string.Equals(http.Request.Path.Value, "/t", StringComparison.OrdinalIgnoreCase))
                {
                    // Site formları: tarayıcıda okunur Türkçe/İngilizce sayfa.
                    var en = KuryeOps.Web.Services.Site.SiteLanguage.Current(http) == "en";
                    http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    http.Response.ContentType = "text/html; charset=utf-8";
                    var msg = en ? "Too many attempts. Please try again in a few minutes." : "Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.";
                    await http.Response.WriteAsync($"<!DOCTYPE html><html lang=\"{(en ? "en" : "tr")}\"><meta charset=\"utf-8\"><title>Transvia</title><p>{msg}</p><p><a href=\"/\">Transvia</a></p></html>", ct);
                    return;
                }
                var detail = http.Request.Path.StartsWithSegments("/api/courier")
                    ? "Konum çok sık gönderildi. Bir dakika içinde en fazla " + courierLocationPermitsPerMinute + " konum kabul edilir."
                    : "Takip bilgisi çok sık istendi. Lütfen bir dakika sonra tekrar deneyin.";
                await WriteProblemAsync(http, StatusCodes.Status429TooManyRequests, detail, ct);
            };
            options.AddPolicy(TrackingPolicy, http =>
            {
                var ip = http.Connection.RemoteIpAddress?.ToString() ?? "?";
                var token = http.Request.RouteValues["token"]?.ToString() ?? "";
                return RateLimitPartition.GetFixedWindowLimiter($"{ip}|{token}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = trackingPermitsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });
            options.AddPolicy(LookupPolicy, http => RateLimitPartition.GetFixedWindowLimiter("lookup|" + http.Connection.RemoteIpAddress,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy(QuotePolicy, http => RateLimitPartition.GetFixedWindowLimiter("quote|" + http.Connection.RemoteIpAddress,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
            options.AddPolicy(ReschedulePolicy, http => RateLimitPartition.GetFixedWindowLimiter("reschedule|" + http.Connection.RemoteIpAddress,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            // Kurye konumu: oturumdaki kullanıcı başına (IP değil). Kimlik doğrulamadan sonra çalışır; girişsiz istek 401 alır.
            options.AddPolicy(CourierLocationPolicy, http =>
            {
                var user = http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? "anon|" + http.Connection.RemoteIpAddress;
                return RateLimitPartition.GetFixedWindowLimiter(user, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = courierLocationPermitsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });
        });

    /// <summary>
    /// Gövdesiz hata yanıtları: /api altında Türkçe ProblemDetails (application/problem+json), diğer yollarda Türkçe durum sayfası.
    /// Gövdesi olan yanıtlar (ör. controller'ın ProblemDetails'i) etkilenmez.
    /// </summary>
    public static IApplicationBuilder UseKuryeOpsStatusPages(this IApplicationBuilder app)
    {
        app.UseWhen(IsApi, api => api.UseStatusCodePages(context =>
            WriteProblemAsync(context.HttpContext, context.HttpContext.Response.StatusCode, null, context.HttpContext.RequestAborted)));
        app.UseWhen(http => !IsApi(http), web => web.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}"));
        return app;
    }

    /// <summary>
    /// /api altında gövde sınırı (<see cref="MaxApiBodyBytes"/>). Content-Length büyükse gövde hiç okunmadan Türkçe 413;
    /// uzunluk bildirmeyen (chunked) istekte sunucu sınırı okuma sırasında devreye girer ve aynı yanıt yazılır.
    /// </summary>
    public static IApplicationBuilder UseKuryeOpsApiBodyLimit(this IApplicationBuilder app) =>
        app.UseWhen(IsApi, api => api.Use(async (http, next) =>
        {
            const string detail = "İstek gövdesi en fazla 1 MB olabilir.";
            if (http.Request.ContentLength > MaxApiBodyBytes)
            {
                await WriteProblemAsync(http, StatusCodes.Status413PayloadTooLarge, detail, http.RequestAborted);
                return;
            }
            var feature = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = MaxApiBodyBytes;
            try
            {
                await next(http);
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge && !http.Response.HasStarted)
            {
                await WriteProblemAsync(http, StatusCodes.Status413PayloadTooLarge, detail, http.RequestAborted);
            }
        }));

    private static bool IsApi(HttpContext http) => http.Request.Path.StartsWithSegments("/api");

    private static Task WriteProblemAsync(HttpContext http, int status, string? detail, CancellationToken ct)
    {
        var problem = new ProblemDetails { Status = status, Title = Title(status), Detail = detail, Instance = http.Request.Path };
        http.Response.StatusCode = status;
        return http.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, ProblemJson, ct);
    }
}
