using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests.Screens;

/// <summary>
/// Yük ekranları için TestServer: gerçek controller ve Razor görünümleri, InMemory veritabanı, başlıkla kimlik
/// (X-Test-Role, X-Test-Merchant). Çerezler (antiforgery) istemci başına elle taşınır.
/// </summary>
public sealed class FreightWebHost
{
    private sealed class HeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.Name, "test@kuryeops.local"), new(ClaimTypes.Role, role.ToString()) };
            if (Request.Headers.TryGetValue("X-Test-Merchant", out var m)) claims.Add(new Claim(AppClaims.MerchantId, m.ToString()));
            if (Request.Headers.TryGetValue("X-Test-User", out var u)) claims.Add(new Claim(ClaimTypes.NameIdentifier, u.ToString()));
            if (Request.Headers.TryGetValue("X-Test-Restaurant", out var rest)) claims.Add(new Claim(AppClaims.RestaurantId, rest.ToString()));
            if (Request.Headers.ContainsKey("X-Test-Manager")) claims.Add(new Claim(AppClaims.CompanyManager, "true"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")), "Test")));
        }
    }

    /// <summary>Sipariş takibi yok: /t/{token} yalnızca sevkiyat tarafını sınar.</summary>
    private sealed class NoOrders : KuryeOps.Web.Services.Tracking.ITrackingService
    {
        public Task<KuryeOps.Web.Services.Tracking.TrackingViewModel?> GetAsync(string token, CancellationToken ct, bool includeRoute = false, string lang = "tr") =>
            Task.FromResult<KuryeOps.Web.Services.Tracking.TrackingViewModel?>(null);
    }

    /// <summary>/Hesap'ın Identity işlemleri için sahte kayıt (Identity tabloları testte yok).</summary>
    public sealed class FakeProfiles : KuryeOps.Web.Services.Account.IAccountProfiles
    {
        public Dictionary<string, KuryeOps.Web.Services.Account.AccountProfile> Users { get; } = [];
        public List<(string User, string Current, string New)> PasswordChanges { get; } = [];

        public Task<KuryeOps.Web.Services.Account.AccountProfile?> GetAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Users.GetValueOrDefault(userId));

        public Task<bool> UpdateAsync(string userId, string fullName, string? phoneNumber, CancellationToken ct = default)
        {
            if (!Users.TryGetValue(userId, out var u)) return Task.FromResult(false);
            Users[userId] = u with { FullName = fullName, PhoneNumber = phoneNumber };
            return Task.FromResult(true);
        }

        public Task<string?> ChangePasswordAsync(string userId, string currentPassword, string newPassword, CancellationToken ct = default)
        {
            PasswordChanges.Add((userId, currentPassword, newPassword));
            return Task.FromResult<string?>(null);
        }
    }

    public FakeProfiles Profiles => profilesField!;
    public KuryeOpsDbContext Db { get; }
    public HttpClient Client { get; }
    public PositionCache Cache { get; }
    public UtcFixedTime Clock { get; }
    /// <summary>İsteklerde NameIdentifier (X-Test-User) olarak gönderilir; kargocu kapsamı için.</summary>
    public string? User { get; set; }
    private readonly Dictionary<string, string> cookies = [];

    private FreightWebHost(KuryeOpsDbContext db, HttpClient client, PositionCache cache, UtcFixedTime clock)
    {
        Db = db; Client = client; Cache = cache; Clock = clock;
    }

    private IServiceProvider root = null!;

    private FreightWebHost WithProfiles(FakeProfiles p) { profilesField = p; return this; }
    private FakeProfiles? profilesField;

    /// <summary>Uygulamanın kayıtlı bir servisini yeni bir kapsamda çözer (servis düzeyi testler için).</summary>
    public T Services<T>() where T : notnull =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(root.CreateScope().ServiceProvider);

    public static async Task<FreightWebHost> StartAsync(string plan = "scale", Action<IServiceCollection>? configure = null)
    {
        var db = FreightTestDb.Create(plan);
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var cache = new PositionCache(clock);
        var profiles = new FakeProfiles();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderAuth>("Test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(FreightController).Assembly);
        builder.Services.AddSingleton<KuryeOpsDbContext>(db);
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddSingleton<IPlanService>(FreightTestDb.Plans(db));
        builder.Services.AddScoped<IFeatureGate, FeatureGate>();
        builder.Services.AddScoped<IQuotaService, QuotaService>();
        builder.Services.AddSingleton<IWebhookDispatcher, NullWebhookDispatcher>();
        builder.Services.AddScoped<IShipmentService, ShipmentService>();
        builder.Services.AddScoped<IShipmentQueries, ShipmentQueries>();
        builder.Services.AddScoped<DbPositionLookup>();
        builder.Services.AddScoped<IPositionLookup, CachedPositionLookup>();
        KuryeOps.Web.Services.Modes.ModeAccessServiceCollectionExtensions.AddModeAccess(builder.Services);
        builder.Services.AddScoped<IFreightModeAccess, FreightModeAccess>();
        builder.Services.AddScoped<FreightPanelService>();
        builder.Services.AddScoped<PortOpsService>();
        builder.Services.AddScoped<AirportOpsService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Tracking.ITrackingService, NoOrders>();
        builder.Services.AddScoped<IShipmentTracking, ShipmentTracking>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Cargo.ICargoService, KuryeOps.Web.Services.Cargo.CargoService>();
        KuryeOps.Web.Services.Admin.AdminServices.AddAdminScreens(builder.Services, Path.Combine(Path.GetTempPath(), "ko-test-docs"));
        builder.Services.AddSingleton<IPositionCache>(cache);
        builder.Services.AddSingleton<FeedStatus>();
        builder.Services.AddScoped<SectorContext>();
        builder.Services.AddScoped<ISectorContext>(sp => sp.GetRequiredService<SectorContext>());
        builder.Services.AddScoped<ITermService, TermService>();
        // Asistan: model yapılandırılmamış (kural tabanlı); erişim gerçek ek paket kapısıyla.
        builder.Services.AddMemoryCache();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Ai.ILlmClient>(new KuryeOps.Tests.ScriptedLlm(KuryeOps.Tests.ScriptedLlm.Final("x")) { IsConfigured = false });
        builder.Services.AddScoped<KuryeOps.Web.Services.ITrafficService, KuryeOps.Web.Services.TrafficService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Ai.FreightTools>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Ai.AssistantTools>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Ai.RuleBasedExplainer>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Ai.IOperationsAssistant, KuryeOps.Web.Services.Ai.OperationsAssistant>();
        builder.Services.Configure<KuryeOps.Web.Services.Ai.AiOptions>(_ => { });
        builder.Services.AddSingleton<KuryeOps.Web.Services.Site.ISiteText, KuryeOps.Web.Services.Site.SiteText>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Site.IPanelText, KuryeOps.Web.Services.Site.PanelText>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Home.PanelHomeService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Food.IFoodAccess, KuryeOps.Web.Services.Food.FoodAccess>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Site.ISitePages, KuryeOps.Web.Services.Site.SitePages>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Notifications.IUserDirectory, KuryeOps.Tests.Site.FakeUserDirectory>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Site.ITrackingLookup, KuryeOps.Web.Services.Site.TrackingLookup>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Site.IQuoteService, KuryeOps.Web.Services.Site.QuoteService>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Account.IAccountProfiles>(profiles);
        builder.Services.AddSingleton<KuryeOps.Web.Services.Status.StatusSnapshot>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Status.ServiceStatusQuery>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Status.ServiceStatusRecorder>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Reschedule.RescheduleLockout>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Realtime.IRealtimePublisher, KuryeOps.Tests.Reschedule.RecordingRealtime>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Reschedule.IRescheduleNotifier, KuryeOps.Web.Services.Reschedule.RescheduleNotifier>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Reschedule.IRescheduleClaim, KuryeOps.Tests.Reschedule.InMemoryRescheduleClaim>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Reschedule.IRescheduleService, KuryeOps.Web.Services.Reschedule.RescheduleService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Reports.IReportService, KuryeOps.Web.Services.Reports.ReportService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Notifications.IInbox, KuryeOps.Web.Services.Notifications.Inbox>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Reports.IModeReportService, KuryeOps.Web.Services.Reports.ModeReportService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Reports.IReportEngine, KuryeOps.Web.Services.Reports.ReportEngine>();
        // Hava durumu: testte ağ yok; varsayılan sahte servis veri döndürmez ("Hava verisi şu an alınamadı.").
        builder.Services.AddSingleton<KuryeOps.Web.Services.Weather.IWeatherService>(new StubWeather());
        builder.Services.AddScoped<KuryeOps.Web.Services.Weather.WeatherCityResolver>();
        // Madde 5: panelden kurye siparişi (API ile aynı servis) ve sipariş detayı.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<KuryeOps.Web.Services.ITrackingLinks, KuryeOps.Web.Services.TrackingLinks>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Notifications.INotificationService, KuryeOps.Web.Services.Notifications.NotificationService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Orders.ICourierAssignmentService, KuryeOps.Web.Services.Orders.CourierAssignmentService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Orders.IOrderStateMachine, KuryeOps.Web.Services.Orders.OrderStateMachine>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Orders.IOrderIntakeService, KuryeOps.Web.Services.Orders.OrderIntakeService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Orders.OrderPanelService>();
        // Madde 6: Admin firma ekleme (kullanıcı deposu bellek içi).
        builder.Services.AddScoped<KuryeOps.Web.Services.Api.IApiKeyService, KuryeOps.Web.Services.Api.ApiKeyService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IBillingService, KuryeOps.Web.Services.Billing.BillingService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Billing.CompanyService>();
        builder.Services.AddScoped<KuryeOps.Web.Services.Billing.CompanyOnboardingService>();
        builder.Services.AddSingleton<KuryeOps.Web.Services.Demo.Seed.ISeedUsers>(new KuryeOps.Tests.Seed.DemoSeedLoaderTests.FakeUsers());
        builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IPlanDenialFactory, KuryeOps.Web.Services.Billing.PlanDenialFactory>();
        KuryeOps.Web.Infrastructure.HttpPipeline.AddKuryeOpsRateLimits(builder.Services);
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        KuryeOps.Web.Infrastructure.TurkishRequestCulture.UseKuryeOpsRequestCulture(app);   // Program.cs ile aynı
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapControllers();
        await app.StartAsync();
        var host = new FreightWebHost(db, app.GetTestClient(), cache, clock) { root = app.Services };
        return host.WithProfiles(profiles);
    }

    /// <summary>Her isteğe eklenen ek başlıklar (ör. bozuk Referer denemesi).</summary>
    public Dictionary<string, string> ExtraHeaders { get; } = new();

    public async Task<(HttpStatusCode Status, string Html, HttpResponseMessage Response)> SendAsync(
        HttpMethod method, string path, string role, int? merchant = null, IDictionary<string, string>? form = null)
    {
        var req = new HttpRequestMessage(method, path);
        if (role.Length > 0) req.Headers.Add("X-Test-Role", role);
        if (merchant is { } m) req.Headers.Add("X-Test-Merchant", m.ToString());
        if (User is { } u && role.Length > 0) req.Headers.Add("X-Test-User", u);
        if (cookies.Count > 0) req.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => $"{c.Key}={c.Value}")));
        foreach (var (k, v) in ExtraHeaders) req.Headers.TryAddWithoutValidation(k, v);
        if (form is not null) req.Content = new FormUrlEncodedContent(form);
        var res = await Client.SendAsync(req);
        if (res.Headers.TryGetValues("Set-Cookie", out var set))
            foreach (var c in set)
            {
                var kv = c.Split(';')[0].Split('=', 2);
                cookies[kv[0]] = kv[1];
            }
        return (res.StatusCode, WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()), res);
    }

    public Task<(HttpStatusCode Status, string Html, HttpResponseMessage Response)> GetAsync(string path, string role, int? merchant = null) =>
        SendAsync(HttpMethod.Get, path, role, merchant);

    /// <summary>Sayfayı açar, antiforgery belirtecini alır ve formu gönderir.</summary>
    public async Task<(HttpStatusCode Status, string Html, HttpResponseMessage Response)> PostFormAsync(
        string pagePath, string postPath, string role, int? merchant, Dictionary<string, string> form)
    {
        var (_, page, _) = await GetAsync(pagePath, role, merchant);
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(token), "Sayfada antiforgery belirteci yok: " + pagePath);
        form["__RequestVerificationToken"] = token;
        return await SendAsync(HttpMethod.Post, postPath, role, merchant, form);
    }
}

/// <summary>Ağsız hava durumu: <see cref="Data"/> doluysa her şehre aynı değer, boşsa veri yok.</summary>
public sealed class StubWeather : KuryeOps.Web.Services.Weather.IWeatherService
{
    public KuryeOps.Web.Services.Weather.WeatherNow? Data { get; set; }

    public Task<IReadOnlyList<KuryeOps.Web.Services.Weather.CityWeather>> GetAsync(IReadOnlyList<KuryeOps.Web.Services.Weather.WeatherCity> cities, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<KuryeOps.Web.Services.Weather.CityWeather>>(cities.Select(c => new KuryeOps.Web.Services.Weather.CityWeather(c, Data, false)).ToList());
}
