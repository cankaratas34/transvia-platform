using System.Text.Encodings.Web;
using System.Text.Json;
using KuryeOps.Web.Api;
using KuryeOps.Web.Services.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

public class ApiKeyAuthenticationTests
{
    private sealed class Monitor : IOptionsMonitor<AuthenticationSchemeOptions>
    {
        public AuthenticationSchemeOptions CurrentValue { get; } = new();
        public AuthenticationSchemeOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<AuthenticationSchemeOptions, string?> listener) => null;
    }

    private static async Task<(ApiKeyAuthenticationHandler Handler, DefaultHttpContext Http)> Handler(IApiKeyService keys, string? header)
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        if (header is not null) http.Request.Headers[ApiKeyAuthenticationHandler.HeaderName] = header;
        var handler = new ApiKeyAuthenticationHandler(new Monitor(), NullLoggerFactory.Instance, UrlEncoder.Default, keys);
        await handler.InitializeAsync(new AuthenticationScheme(ApiKeyAuthenticationHandler.SchemeName, null, typeof(ApiKeyAuthenticationHandler)), http);
        return (handler, http);
    }

    [Fact]
    public async Task Valid_Key_Authenticates_With_MerchantId_Claim()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var keys = new ApiKeyService(db, TimeProvider.System);
        var (_, raw) = await keys.CreateAsync(1, "Demo");
        var (handler, _) = await Handler(keys, raw);

        var result = await handler.AuthenticateAsync();

        Assert.True(result.Succeeded);
        Assert.Equal("1", result.Principal!.FindFirst("merchant_id")!.Value);
    }

    [Fact]
    public async Task Missing_Header_Challenge_Returns_Turkish_401_Problem()
    {
        using var db = TestDb.Create();
        var (handler, http) = await Handler(new ApiKeyService(db, TimeProvider.System), header: null);

        Assert.True((await handler.AuthenticateAsync()).None);
        await handler.ChallengeAsync(null);

        Assert.Equal(401, http.Response.StatusCode);
        http.Response.Body.Position = 0;
        var problem = await JsonDocument.ParseAsync(http.Response.Body);
        Assert.Equal("X-Api-Key başlığı eksik.", problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Wrong_Key_Fails()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var (handler, _) = await Handler(new ApiKeyService(db, TimeProvider.System), "ko_live_" + new string('z', 32));

        var result = await handler.AuthenticateAsync();

        Assert.False(result.Succeeded);
        Assert.False(result.None);
    }
}
