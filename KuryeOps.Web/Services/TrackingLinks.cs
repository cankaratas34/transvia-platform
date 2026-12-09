namespace KuryeOps.Web.Services;

/// <summary>
/// Herkese açık takip linki: {taban}/t/{token}. Taban "App:PublicBaseUrl" ayarından, yoksa
/// isteğin kendi adresinden alınır (mağaza ve müşteri aynı adresi görür).
/// </summary>
public interface ITrackingLinks
{
    string For(string token);
}

public sealed class TrackingLinks(IConfiguration config, IHttpContextAccessor http) : ITrackingLinks
{
    public string For(string token)
    {
        var configured = config["App:PublicBaseUrl"];
        var request = http.HttpContext?.Request;
        var baseUrl = !string.IsNullOrWhiteSpace(configured) ? configured
            : request is not null ? $"{request.Scheme}://{request.Host}{request.PathBase}"
            : "http://localhost";
        return baseUrl.TrimEnd('/') + "/t/" + token;
    }
}
