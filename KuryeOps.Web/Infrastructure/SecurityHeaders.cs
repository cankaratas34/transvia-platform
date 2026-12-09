using Microsoft.AspNetCore.CookiePolicy;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Her yanıta (HTML, API, hata sayfası) eklenen güvenlik başlıkları ve çerez politikası. Ayrıntı: docs/GUVENLIK.md §5.
/// CSP şimdilik yalnızca rapor kipinde (Content-Security-Policy-Report-Only): satır içi betikler ve dış kaynaklar
/// kırılmadan ihlaller tarayıcı konsolunda görülür.
/// </summary>
public static class SecurityHeaders
{
    /// <summary>Tarayıcının konum iznine yalnızca kurye ekranlarında izin verilir.</summary>
    private static readonly string[] GeolocationPaths = ["/Courier", "/api/courier"];

    public static string ContentSecurityPolicy(IEnumerable<string?> tileUrls)
    {
        var tileHosts = tileUrls
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Select(u => Uri.TryCreate(u!.Replace("{s}", "a").Replace("{z}", "0").Replace("{x}", "0").Replace("{y}", "0").Replace("{r}", ""),
                UriKind.Absolute, out var uri) ? $"{uri.Scheme}://{(u.Contains("{s}") ? "*." + string.Join('.', uri.Host.Split('.').Skip(1)) : uri.Host)}" : null)
            .Where(h => h is not null).Distinct();
        return string.Join("; ",
            "default-src 'self'",
            // Leaflet unpkg'den; sayfalarda küçük satır içi betikler (sayfa verisi) var.
            "script-src 'self' 'unsafe-inline' https://unpkg.com",
            "style-src 'self' 'unsafe-inline' https://unpkg.com https://fonts.googleapis.com",
            "font-src 'self' https://fonts.gstatic.com",
            $"img-src 'self' data: https://unpkg.com {string.Join(' ', tileHosts)}".TrimEnd(),
            // SignalR WebSocket aynı kökene bağlanır ('self' ws/wss'yi de kapsar).
            "connect-src 'self'",
            "frame-ancestors 'none'",
            "base-uri 'self'",
            "form-action 'self'",
            "object-src 'none'");
    }

    public static IApplicationBuilder UseKuryeOpsSecurityHeaders(this IApplicationBuilder app, IEnumerable<string?> tileUrls)
    {
        var csp = ContentSecurityPolicy(tileUrls);
        return app.Use(async (http, next) =>
        {
            http.Response.OnStarting(() =>
            {
                var h = http.Response.Headers;
                h["X-Content-Type-Options"] = "nosniff";
                h["Referrer-Policy"] = "strict-origin-when-cross-origin";
                h["X-Frame-Options"] = "DENY";
                var geo = GeolocationPaths.Any(p => http.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)) ? "(self)" : "()";
                h["Permissions-Policy"] = $"geolocation={geo}, camera=(), microphone=(), payment=(), usb=()";
                h["Content-Security-Policy-Report-Only"] = csp;
                return Task.CompletedTask;
            });
            await next(http);
        });
    }

    /// <summary>Tüm çerezler HttpOnly ve SameSite=Lax; Production'da yalnızca HTTPS (Secure).</summary>
    public static IServiceCollection AddKuryeOpsCookiePolicy(this IServiceCollection services, IHostEnvironment env) =>
        services.Configure<CookiePolicyOptions>(o =>
        {
            o.HttpOnly = HttpOnlyPolicy.Always;
            o.MinimumSameSitePolicy = SameSiteMode.Lax;
            o.Secure = env.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        });
}
