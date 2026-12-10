using System.Security.Claims;
using System.Text.Encodings.Web;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Api;

/// <summary>
/// "ApiKey" kimlik doğrulama şeması: X-Api-Key başlığındaki anahtar doğrulanır, istek
/// anahtarın mağazası adına (merchant_id claim'i) çalışır. Hata yanıtları Türkçe ProblemDetails'tir.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyService keys)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var values) || string.IsNullOrWhiteSpace(values.ToString()))
            return AuthenticateResult.NoResult();

        var key = await keys.ResolveAsync(values.ToString().Trim(), Context.RequestAborted);
        if (key is null)
            return AuthenticateResult.Fail("API anahtarı geçersiz veya devre dışı.");

        var identity = new ClaimsIdentity(
        [
            new Claim(AppClaims.MerchantId, key.MerchantId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, "merchant:" + key.MerchantId),
            new Claim(ClaimTypes.Name, "Mağaza " + key.MerchantId),
            .. key.Scopes.Select(s => new Claim(ApiScopes.ClaimType, s))
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var missing = !Request.Headers.ContainsKey(HeaderName);
        await WriteProblemAsync(StatusCodes.Status401Unauthorized, "Kimlik doğrulanamadı",
            missing ? $"{HeaderName} başlığı eksik." : "API anahtarı geçersiz veya devre dışı.");
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status403Forbidden, "Yetki yok", "Bu API anahtarı bu işlem için yetkili değil.");

    private Task WriteProblemAsync(int status, string title, string detail)
    {
        Response.StatusCode = status;
        if (status == StatusCodes.Status401Unauthorized)
            Response.Headers.WWWAuthenticate = SchemeName;
        return Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = Request.Path
        }, options: null, contentType: "application/problem+json");
    }
}
