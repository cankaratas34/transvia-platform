namespace KuryeOps.SicakSepet;

/// <summary>Kapsayıcı sağlık uçları: /healthz süreç ayakta mı, /healthz/ready Transvia'ya ulaşılıyor mu. Sürüm APP_VERSION'dan.</summary>
public static class Probes
{
    public static string Version => Environment.GetEnvironmentVariable("APP_VERSION") is { Length: > 0 } v ? v : "dev";

    public static void MapProbes(this IEndpointRouteBuilder app, Func<string?> upstreamBaseUrl)
    {
        app.MapGet("/healthz", () => Results.Json(new { status = "ok", version = Version }));
        app.MapGet("/healthz/ready", async (IHttpClientFactory factory, CancellationToken ct) =>
        {
            var baseUrl = upstreamBaseUrl();
            try
            {
                if (!string.IsNullOrWhiteSpace(baseUrl))
                {
                    using var http = factory.CreateClient();
                    http.Timeout = TimeSpan.FromSeconds(5);
                    using var r = await http.GetAsync(baseUrl.TrimEnd('/') + "/healthz", ct);
                    if (r.IsSuccessStatusCode) return Results.Json(new { status = "ready", version = Version });
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException) { }
            return Results.Json(new { status = "transvia_unavailable", version = Version }, statusCode: StatusCodes.Status503ServiceUnavailable);
        });
    }
}
