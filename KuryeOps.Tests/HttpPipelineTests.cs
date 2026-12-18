using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuryeOps.Tests;

/// <summary>Gerçek controller'lar ve Program.cs'in kullandığı aynı uzantılarla küçük bir test sunucusu.</summary>
public class HttpPipelineTests
{
    private sealed class FakeRatings : IRatingService
    {
        public Task<RatingState?> StateAsync(string token, CancellationToken ct) => Task.FromResult<RatingState?>(null);
        public Task<RatingOutcome> RateAsync(string token, int score, string? comment, CancellationToken ct) => Task.FromResult(RatingOutcome.NotFound);
    }

    private sealed class NoShipments : KuryeOps.Web.Services.Freight.IShipmentTracking
    {
        public Task<KuryeOps.Web.Services.Freight.ShipmentTrackingView?> GetAsync(string token, CancellationToken ct) =>
            Task.FromResult<KuryeOps.Web.Services.Freight.ShipmentTrackingView?>(null);
    }

    private sealed class NoCargo : KuryeOps.Web.Services.Cargo.ICargoService
    {
        public Task<KuryeOps.Web.Services.Cargo.CargoTrackingView?> TrackAsync(string token, CancellationToken ct = default) =>
            Task.FromResult<KuryeOps.Web.Services.Cargo.CargoTrackingView?>(null);
        public Task<KuryeOps.Web.Services.Cargo.CargoCreated> CreateAsync(KuryeOps.Web.Services.Cargo.CreateCargoRequest r, int m, string? a, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<KuryeOps.Web.Services.Cargo.CargoListItem>> ListAsync(KuryeOps.Web.Services.Cargo.CargoScope s, KuryeOps.Web.Services.Cargo.CargoFilter f, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KuryeOps.Web.Services.Cargo.CargoDetail?> GetAsync(int id, KuryeOps.Web.Services.Cargo.CargoScope s, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KuryeOps.Web.Services.Cargo.CargoAdvance> AdvanceAsync(int id, string st, KuryeOps.Web.Services.Cargo.CargoScope s, string? a, string? n, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KuryeOps.Web.Services.Cargo.CargoMap> MapAsync(KuryeOps.Web.Services.Cargo.CargoScope s, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<KuryeOps.Web.Services.Cargo.CargoRouteStop>> CourierRouteAsync(KuryeOps.Web.Services.Cargo.CargoScope s, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<(int Id, string Name)>> ZonesAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<(string Code, string Name)>> BranchesAsync(KuryeOps.Web.Services.Cargo.CargoScope scope, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<KuryeOps.Web.Services.Cargo.CargoVehicleRow>> VehiclesAsync(KuryeOps.Web.Services.Cargo.CargoScope scope, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KuryeOps.Web.Services.Cargo.CargoVehicleRow?> VehicleAsync(int id, KuryeOps.Web.Services.Cargo.CargoScope scope, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<(string District, string Neighbourhood)>> AreasAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class FakeTracking : ITrackingService
    {
        public Task<TrackingViewModel?> GetAsync(string token, CancellationToken ct, bool includeRoute = false) =>
            Task.FromResult<TrackingViewModel?>(null);
    }

    /// <summary>Kurye işleri: yalnızca "u1" kullanıcısının kurye kaydı var.</summary>
    private sealed class FakeWork : ICourierWorkService
    {
        public readonly List<(double Lat, double Lng)> Reported = [];
        public Task<IReadOnlyList<CourierDeliveryVm>> ListMineAsync(string userId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<CourierDeliveryDetailVm?> GetMineAsync(string userId, int deliveryId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<TransitionResult> AdvanceAsync(string userId, int deliveryId, string toStatusCode, string? failureReasonCode, string? note, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> ReportLocationAsync(string userId, double lat, double lng, CancellationToken ct = default)
        {
            if (userId != "u1") return Task.FromResult(false);
            lock (Reported) Reported.Add((lat, lng));
            return Task.FromResult(true);
        }
    }

    /// <summary>"X-Test-User: kullanıcı|rol" başlığıyla oturum açmış sayılır; başlık yoksa cookie şemasına düşer.</summary>
    private sealed class HeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var parts = Request.Headers["X-Test-User"].ToString().Split('|');
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, parts[0]), new Claim(ClaimTypes.Role, parts[1])], "hdr");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "hdr")));
        }
    }

    private readonly FakeWork Work = new();

    /// <summary>Takip sayfası yeniden planlama durumunu sorar; bu testlerde talep yok.</summary>
    private sealed class NoReschedules : KuryeOps.Web.Services.Reschedule.IRescheduleService
    {
        public Task<KuryeOps.Web.Services.Reschedule.RescheduleLookup> FindAsync(string? number, CancellationToken ct = default) =>
            Task.FromResult(KuryeOps.Web.Services.Reschedule.RescheduleLookup.NotFound);
        public Task<(KuryeOps.Web.Services.Reschedule.RescheduleLookup Result, KuryeOps.Web.Services.Reschedule.RescheduleTicket? Ticket)> VerifyAsync(
            string? number, string? last4, CancellationToken ct = default) =>
            Task.FromResult<(KuryeOps.Web.Services.Reschedule.RescheduleLookup, KuryeOps.Web.Services.Reschedule.RescheduleTicket?)>((KuryeOps.Web.Services.Reschedule.RescheduleLookup.Mismatch, null));
        public Task<KuryeOps.Web.Services.Reschedule.RescheduleCreateResult> CreateAsync(int orderId, DateOnly date, string? window, string? reason, string? note, CancellationToken ct = default) =>
            Task.FromResult(KuryeOps.Web.Services.Reschedule.RescheduleCreateResult.NotEligible);
        public Task<KuryeOps.Web.Services.Reschedule.RescheduleDecision> DecideAsync(int requestId, bool approve, string? rejectReason, KuryeOps.Web.Services.Reschedule.RescheduleActor actor, CancellationToken ct = default) =>
            Task.FromResult(KuryeOps.Web.Services.Reschedule.RescheduleDecision.NotFound);
        public Task<IReadOnlyList<KuryeOps.Web.Services.Reschedule.RescheduleRow>> ListAsync(KuryeOps.Web.Services.Reschedule.RescheduleActor actor, string? status, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<KuryeOps.Web.Services.Reschedule.RescheduleRow>>([]);
        public Task<KuryeOps.Web.Services.Reschedule.RescheduleRow?> LatestForOrderAsync(int orderId, CancellationToken ct = default) => Task.FromResult<KuryeOps.Web.Services.Reschedule.RescheduleRow?>(null);
        public Task<KuryeOps.Web.Services.Reschedule.RescheduleRow?> LatestForTokenAsync(string token, CancellationToken ct = default) => Task.FromResult<KuryeOps.Web.Services.Reschedule.RescheduleRow?>(null);
        public Task<IReadOnlyList<KuryeOps.Web.Services.Reschedule.RescheduleRow>> ForOrderAsync(int orderId, KuryeOps.Web.Services.Reschedule.RescheduleActor actor, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<KuryeOps.Web.Services.Reschedule.RescheduleRow>>([]);
        public Task<string?> TrackingTokenAsync(int orderId, CancellationToken ct = default) => Task.FromResult<string?>(null);
    }

    private async Task<HttpClient> Client(int trackingLimit = 60, int courierLimit = 30)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(TrackingController).Assembly);
        builder.Services.AddSingleton<ITrackingService, FakeTracking>();
        builder.Services.AddSingleton<IRatingService, FakeRatings>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Freight.IShipmentTracking, NoShipments>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Cargo.ICargoService, NoCargo>();
        builder.Services.AddSingleton<ICourierWorkService>(Work);
        builder.Services.AddSingleton<KuryeOps.Web.Services.Reschedule.IRescheduleService, NoReschedules>();
        builder.Services.AddKuryeOpsRateLimits(trackingLimit, courierLimit);
        builder.Services.AddAuthentication("smart")
            .AddPolicyScheme("smart", null, o => o.ForwardDefaultSelector = http =>
                http.Request.Headers.ContainsKey("X-Test-User") ? "hdr" : CookieAuthenticationDefaults.AuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuth>("hdr", null)
            .AddCookie(); // .NET 10: [ApiController] uç noktasında giriş sayfasına yönlendirmez, 401/403 döner
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseKuryeOpsStatusPages();
        app.UseKuryeOpsApiBodyLimit();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapControllers();
        await app.StartAsync();
        return app.GetTestClient();
    }

    [Fact]
    public async Task Tracking_Data_Is_Rate_Limited()
    {
        var client = await Client(trackingLimit: 3);
        var token = new string('a', 64);

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/t/{token}/data")).StatusCode);

        var limited = await client.GetAsync($"/t/{token}/data");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        var body = await limited.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Çok fazla istek", body.GetProperty("title").GetString());
        Assert.True(limited.Headers.RetryAfter is not null);

        // Sınır token başına: başka bir takip bağlantısı etkilenmez.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/t/{new string('b', 64)}/data")).StatusCode);
    }

    [Fact]
    public async Task Api_405_Returns_Problem_Json()
    {
        var client = await Client();

        var response = await client.DeleteAsync("/api/v1/orders");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(405, body.GetProperty("status").GetInt32());
        Assert.Equal("Bu adres bu HTTP yöntemini desteklemiyor", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Api_Unknown_Path_Returns_Problem_Json_404()
    {
        var client = await Client();

        var response = await client.GetAsync("/api/v1/yok");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Kaynak bulunamadı", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Api_Body_Over_1MB_Gets_Turkish_413()
    {
        var client = await Client();
        var big = "{\"lat\":40.99,\"lng\":29.03,\"pad\":\"" + new string('a', HttpPipeline.MaxApiBodyBytes) + "\"}";

        var response = await client.SendAsync(Location(big, "u1|Courier"));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("İstek gövdesi çok büyük", body.GetProperty("title").GetString());
        Assert.Contains("1 MB", body.GetProperty("detail").GetString());
        Assert.Empty(Work.Reported);
    }

    private static HttpRequestMessage Location(string json, string? user)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/courier/location")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };
        if (user is not null) request.Headers.Add("X-Test-User", user);
        return request;
    }

    private const string Valid = @"{""lat"":40.99,""lng"":29.03}";

    [Fact]
    public async Task Courier_Location_Requires_Login_401_Not_Redirect()
    {
        var client = await Client();

        var response = await client.SendAsync(Location(Valid, user: null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Kimlik doğrulanamadı", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Courier_Location_Other_Role_Gets_403()
    {
        var client = await Client();

        var response = await client.SendAsync(Location(Valid, "u1|" + Roles.Dispatcher));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(@"{""lat"":91,""lng"":29}")]
    [InlineData(@"{""lat"":41,""lng"":-181}")]
    [InlineData(@"{""lng"":29}")]
    [InlineData(@"{""lat"":""kırk"",""lng"":29}")]
    public async Task Courier_Location_Invalid_Coordinates_400(string json)
    {
        var client = await Client();

        var response = await client.SendAsync(Location(json, "u1|" + Roles.Courier));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(Work.Reported);
    }

    [Fact]
    public async Task Courier_Location_Accepted_And_Unlinked_Account_404()
    {
        var client = await Client();

        var ok = await client.SendAsync(Location(Valid, "u1|" + Roles.Courier));
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Contains((40.99, 29.03), Work.Reported);

        var unlinked = await client.SendAsync(Location(Valid, "u9|" + Roles.Courier));
        Assert.Equal(HttpStatusCode.NotFound, unlinked.StatusCode);
        Assert.Equal("Bu hesaba bağlı kurye kaydı yok.", (await unlinked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Courier_Location_Is_Rate_Limited_Per_Courier()
    {
        var client = await Client(courierLimit: 2);

        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Location(Valid, "u1|" + Roles.Courier))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Location(Valid, "u1|" + Roles.Courier))).StatusCode);
        var limited = await client.SendAsync(Location(Valid, "u1|" + Roles.Courier));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.Equal(2, Work.Reported.Count);

        // Başka kurye kendi kotasını kullanır (aynı IP'den bile).
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Location(Valid, "u9|" + Roles.Courier))).StatusCode);
    }
}
