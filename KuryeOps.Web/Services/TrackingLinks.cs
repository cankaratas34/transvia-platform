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

public sealed class TrackingLinks(IConfiguration config, IHttpContextAccessor http, IServer server) : ITrackingLinks
{
    public string For(string token)
    {
        var configured = config["App:PublicBaseUrl"];
        var request = http.HttpContext?.Request;
        var baseUrl = !string.IsNullOrWhiteSpace(configured) ? configured
            : request is not null ? $"{request.Scheme}://{request.Host}{request.PathBase}"
            : ServerAddress() ?? "http://localhost";
        return baseUrl.TrimEnd('/') + "/t/" + token;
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
