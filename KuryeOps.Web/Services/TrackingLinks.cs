using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace KuryeOps.Web.Services;

/// <summary>
/// Herkese açık takip linki: {taban}/t/{token}. Taban sırasıyla: "App:PublicBaseUrl" ayarı, isteğin kendi adresi,
/// istek yoksa (arka plan servisleri: simülasyon, otomatik atama) sunucunun dinlediği adres.
/// </summary>
public interface ITrackingLinks
{
    string For(string token);
}

/// <summary>
/// Herkese açık adresin tek kaynağı. "App:PublicBaseUrl" doluysa o, boşsa isteğin kendi adresi; ikisi de yoksa null.
/// Uygulamada dışarıya giden bağlantı (takip, API belgesi, demo mağaza ayarı) yalnızca buradan kurulur.
/// </summary>
public static class PublicUrl
{
    public const string ConfigKey = "App:PublicBaseUrl";

    public static string? Base(IConfiguration config, HttpRequest? request)
    {
        var configured = config[ConfigKey];
        if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim().TrimEnd('/');
        return request is null ? null : $"{request.Scheme}://{request.Host}{request.PathBase}".TrimEnd('/');
    }

    /// <summary>Taban ile göreli yolu birleştirir: "https://ornek.test" + "/t/abc".</summary>
    public static string Combine(string baseUrl, string path) => baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
}

public sealed class TrackingLinks(IConfiguration config, IHttpContextAccessor http, IServer server) : ITrackingLinks
{
    public string For(string token)
    {
        var baseUrl = PublicUrl.Base(config, http.HttpContext?.Request) ?? ServerAddress() ?? "http://localhost";
        return PublicUrl.Combine(baseUrl, "/t/" + token);
    }

    /// <summary>Dinlenen adreslerden http olanı (geliştirme sertifikası başka cihazda güvenilir değil), yoksa ilki.</summary>
    private string? ServerAddress()
    {
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is null || addresses.Count == 0) return null;
        var chosen = addresses.FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? addresses.First();
        // "http://+:5005" ya da "http://[::]:5005" gibi joker adresler tarayıcıda açılmaz.
        return chosen.Replace("://+", "://localhost").Replace("://*", "://localhost").Replace("://[::]", "://localhost").Replace("://0.0.0.0", "://localhost");
    }
}
