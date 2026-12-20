using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Api;
using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models;
using KuryeOps.Web.Models.Identity;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Tracking;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using System.Text.Encodings.Web;
using System.Text.Unicode;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("KuryeOpsDb")
    ?? throw new InvalidOperationException("'KuryeOpsDb' bağlantı dizesi bulunamadı.");

// Alan şeması (Database-First, scaffold edilmiş)
builder.Services.AddHttpContextAccessor();
builder.Services.AddKuryeOpsDbDiagnostics(builder.Configuration);
builder.Services.AddKuryeOpsHealthChecks(builder.Configuration);
builder.Services.AddDbContext<KuryeOpsDbContext>((sp, options) =>
    options.UseSqlServer(connectionString).AddInterceptors(sp.GetRequiredService<SlowQueryInterceptor>()));

// Identity (Code-First, migration ile; aynı veritabanı, "auth" şeması)
builder.Services.AddDbContext<ApplicationIdentityDbContext>(options =>
    options.UseSqlServer(connectionString, sql =>
    {
        sql.MigrationsHistoryTable("__EFMigrationsHistory", ApplicationIdentityDbContext.Schema);
        sql.MigrationsAssembly(typeof(ApplicationIdentityDbContext).Assembly.FullName);
    }));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequiredLength = 8;

        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.AllowedForNewUsers = true;

        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationIdentityDbContext>()
    .AddErrorDescriber<TurkishIdentityErrorDescriber>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();

// Dış mağaza API'si: X-Api-Key ile kimlik doğrulama (çerez şemasının yanında ikinci şema)
builder.Services.AddScoped<IApiKeyService, ApiKeyService>();
builder.Services.AddAuthentication()
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthenticationHandler.SchemeName, null);

builder.Services.AddKuryeOpsCookiePolicy(builder.Environment);
// Mağaza API belgesi: /openapi/v1.json (yalnızca /api/v1), arayüz /docs/api.
builder.Services.AddKuryeOpsOpenApi();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = CookieNames.Auth;
    options.Cookie.HttpOnly = true;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    options.SlidingExpiration = true;
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

builder.Services.AddKuryeOpsDevelopmentOnly(builder.Environment);
builder.Services.AddControllersWithViews(options =>
{
    // Nullable bağlamın örtük [Required]'ı İngilizce mesaj üretiyordu; zorunluluk açıkça (Türkçe) belirtilir.
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    // Ondalık alanlar hem virgül hem nokta kabul eder ("1.30" Türkçe kültürde 130 okunmasın).
    options.ModelBinderProviders.Insert(0, new DecimalInputBinderProvider());
    // Model bağlama sırasında oluşan (DataAnnotations dışı) hataların Türkçe karşılıkları.
    var m = options.ModelBindingMessageProvider;
    m.SetValueIsInvalidAccessor(v => $"'{v}' değeri geçersiz.");
    m.SetValueMustBeANumberAccessor(f => $"{f} alanı sayı olmalı.");
    m.SetValueMustNotBeNullAccessor(f => $"{f} alanı boş bırakılamaz.");
    m.SetMissingBindRequiredValueAccessor(f => $"{f} alanı için değer girilmedi.");
    m.SetMissingKeyOrValueAccessor(() => "Değer girilmedi.");
    m.SetMissingRequestBodyRequiredValueAccessor(() => "İstek gövdesi boş olamaz.");
    m.SetNonPropertyAttemptedValueIsInvalidAccessor(v => $"'{v}' değeri geçersiz.");
    m.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Girilen değer geçersiz.");
    m.SetNonPropertyValueMustBeANumberAccessor(() => "Bu alan sayı olmalı.");
    m.SetUnknownValueIsInvalidAccessor(f => $"{f} alanına girilen değer geçersiz.");
    m.SetAttemptedValueIsInvalidAccessor((v, f) => $"'{v}' değeri {f} alanı için geçersiz.");
})
.ConfigureApiBehaviorOptions(options =>
{
    // [ApiController]'ın ürettiği hata gövdelerinde (404, 415 ...) Türkçe başlık.
    foreach (var (status, mapping) in options.ClientErrorMapping) mapping.Title = HttpPipeline.Title(status);
    // API'nin otomatik 400 yanıtı (ör. bozuk JSON, eksik alan) Türkçe başlıklı ProblemDetails olsun.
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new Microsoft.AspNetCore.Mvc.ValidationProblemDetails(context.ModelState)
        {
            Title = "İstek doğrulanamadı",
            Status = StatusCodes.Status400BadRequest,
            Instance = context.HttpContext.Request.Path
        };
        // System.Text.Json hataları "$.alan" anahtarıyla ve İngilizce gelir; Türkçe tek mesaja çevrilir.
        foreach (var key in problem.Errors.Keys.Where(k => k.StartsWith('$')).ToList())
            problem.Errors[key] = ["JSON gövdesi okunamadı veya alan türü hatalı."];
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    };
});
builder.Services.AddProblemDetails();
builder.Services.AddKuryeOpsRateLimits();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITrackingLinks, TrackingLinks>();

// Razor çıktısında Türkçe karakterler "&#x15F;" yerine olduğu gibi yazılsın (HTML kodlaması yine yapılır).
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.Configure<MapTileOptions>(builder.Configuration.GetSection(MapTileOptions.Section));

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);

// Sektör profili ve terimler (istek başına)
builder.Services.AddScoped<ISectorProfileService, SectorProfileService>();
builder.Services.AddScoped<SectorContext>();
builder.Services.AddScoped<ISectorContext>(sp => sp.GetRequiredService<SectorContext>());
builder.Services.AddScoped<ITermService, TermService>();

// Operasyon paneli: trafik simülasyonu, OSRM rotası, panel verisi
// Trafik: Traffic:Provider = Simulated (varsayılan) | TomTom; anahtar Traffic:TomTom:ApiKey yalnızca user-secrets / ortam değişkeni.
builder.Services.Configure<KuryeOps.Web.Services.Traffic.TrafficOptions>(builder.Configuration.GetSection(KuryeOps.Web.Services.Traffic.TrafficOptions.Section));
KuryeOps.Web.Services.Traffic.TrafficServiceCollectionExtensions.AddKuryeOpsTraffic(builder.Services);
builder.Services.AddScoped<IDashboardService, DashboardService>();
// Sipariş durum makinesi ve yan etkileri (bildirim ve webhook kuyruğu)
builder.Services.AddScoped<IOrderStateMachine, OrderStateMachine>();
builder.Services.AddScoped<ICourierAssignmentService, CourierAssignmentService>();
builder.Services.AddScoped<IOrderIntakeService, OrderIntakeService>();
builder.Services.AddScoped<ITrackingService, TrackingService>();
builder.Services.AddSingleton<ICourierPresence, CourierPresence>();
builder.Services.AddScoped<ICourierWorkService, CourierWorkService>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<KuryeOps.Web.Services.Realtime.IRealtimePublisher, KuryeOps.Web.Services.Realtime.RealtimePublisher>();
builder.Services.AddScoped<KuryeOps.Web.Services.Realtime.ITrackingTokenCheck, KuryeOps.Web.Services.Realtime.TrackingTokenCheck>();
builder.Services.AddScoped<KuryeOps.Web.Services.MerchantPortal.IMerchantPortalService, KuryeOps.Web.Services.MerchantPortal.MerchantPortalService>();
builder.Services.AddScoped<IRoutePlanner, RoutePlanner>();
// Paketler ve abonelik: özellik kapısı, aylık kota (sipariş reddetmez), aylık fatura, paket bazlı API hız sınırı.
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IPlanService, KuryeOps.Web.Services.Billing.PlanService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IFeatureGate, KuryeOps.Web.Services.Billing.FeatureGate>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IQuotaService, KuryeOps.Web.Services.Billing.QuotaService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IBillingService, KuryeOps.Web.Services.Billing.BillingService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.PlanLimitFilter>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Billing.MerchantRateLimiter>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.CompanyService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.CompanyOnboardingService>();
// Yapay zeka: anahtar (Ai:ApiKey) yalnızca user-secrets'ta; yoksa istemci ağa çıkmaz, asistan kural tabanlı çalışır.
builder.Services.Configure<KuryeOps.Web.Services.Ai.AiOptions>(builder.Configuration.GetSection(KuryeOps.Web.Services.Ai.AiOptions.Section));
// Zaman aşımını istemci kendisi uygular (Ai:TimeoutSeconds); HttpClient'ınki onu kesmesin.
KuryeOps.Web.Services.Ai.AiServiceCollectionExtensions.AddKuryeOpsLlm(builder.Services);
builder.Services.AddScoped<KuryeOps.Web.Services.Ai.FreightTools>();
builder.Services.AddScoped<KuryeOps.Web.Services.Ai.AssistantTools>();
builder.Services.AddScoped<KuryeOps.Web.Services.Ai.RuleBasedExplainer>();
builder.Services.AddScoped<KuryeOps.Web.Services.Ai.IOperationsAssistant, KuryeOps.Web.Services.Ai.OperationsAssistant>();
builder.Services.AddScoped<KuryeOps.Web.Services.Reports.IReportService, KuryeOps.Web.Services.Reports.ReportService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Reports.IModeReportService, KuryeOps.Web.Services.Reports.ModeReportService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Reports.IReportEngine, KuryeOps.Web.Services.Reports.ReportEngine>();
builder.Services.AddHttpClient(KuryeOps.Web.Services.Weather.WeatherService.HttpClientName, c => c.Timeout = KuryeOps.Web.Services.Weather.WeatherService.Timeout);
builder.Services.AddSingleton<KuryeOps.Web.Services.Weather.IWeatherService, KuryeOps.Web.Services.Weather.WeatherService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Weather.WeatherCityResolver>();
builder.Services.AddScoped<OrderPanelService>();
builder.Services.AddScoped<IntegrationService>();
builder.Services.AddScoped<DemoStoreProvisioner>();

// Yönetim ekranları: Services/Admin/Resources altındaki her kaynak; kurye belgeleri wwwroot dışında saklanır.
builder.Services.AddAdminScreens(builder.Configuration["Documents:Path"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "kurye-belgeleri"));
builder.Services.AddHostedService<UnassignedRetryService>();
// Yemek kuryesi modülü (Sıcak Sepet): bağlı kurye siparişi, en yakın kurye, durum yansıtma, 30 sn yeniden atama.
// Yemek kuryesinin hızı (Yemek:CourierSpeedKmh, varsayılan 25): konum, kalan süre ve söz verilen saat tek yerden (FoodLiveService).
builder.Services.AddSingleton(builder.Configuration.GetSection(KuryeOps.Web.Services.Food.FoodOptions.Section).Get<KuryeOps.Web.Services.Food.FoodOptions>() ?? new());
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodLiveService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodOrderService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodOnBehalfService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodQueries>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodBoardService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodSiteProvisioner>();
builder.Services.AddScoped<KuryeOps.Web.Services.Orders.IOrderTransitionObserver, KuryeOps.Web.Services.Food.FoodOrderSync>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.IFoodAccess, KuryeOps.Web.Services.Food.FoodAccess>();
builder.Services.AddScoped<KuryeOps.Web.Services.Food.FoodSeedLoader>();
builder.Services.AddHostedService<KuryeOps.Web.Services.Food.FoodAssignmentRetryService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Sla.SlaMonitor>();
builder.Services.AddHostedService<KuryeOps.Web.Services.Sla.SlaMonitorService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Notifications.IUserDirectory, KuryeOps.Web.Services.Notifications.IdentityUserDirectory>();
builder.Services.AddScoped<KuryeOps.Web.Services.Notifications.IInbox, KuryeOps.Web.Services.Notifications.Inbox>();
builder.Services.AddScoped<KuryeOps.Web.Services.Demo.Seed.ISeedUsers, KuryeOps.Web.Services.Demo.Seed.IdentitySeedUsers>();
builder.Services.AddScoped<KuryeOps.Web.Services.Demo.Seed.ISchemaProbe, KuryeOps.Web.Services.Demo.Seed.SqlSchemaProbe>();
builder.Services.AddScoped<KuryeOps.Web.Services.Demo.Seed.IDemoSeedLoader, KuryeOps.Web.Services.Demo.Seed.DemoSeedLoader>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Reschedule.RescheduleLockout>();
builder.Services.AddScoped<KuryeOps.Web.Services.Reschedule.IRescheduleNotifier, KuryeOps.Web.Services.Reschedule.RescheduleNotifier>();
builder.Services.AddScoped<KuryeOps.Web.Services.Reschedule.IRescheduleClaim, KuryeOps.Web.Services.Reschedule.SqlRescheduleClaim>();
builder.Services.AddScoped<KuryeOps.Web.Services.Reschedule.IRescheduleService, KuryeOps.Web.Services.Reschedule.RescheduleService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Billing.IPlanDenialFactory, KuryeOps.Web.Services.Billing.PlanDenialFactory>();
builder.Services.AddScoped<IWebhookDispatcher, WebhookDispatcher>();
// Yük taşımacılığı (deniz, hava, demiryolu)
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.IShipmentService, KuryeOps.Web.Services.Freight.ShipmentService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.IShipmentQueries, KuryeOps.Web.Services.Freight.ShipmentQueries>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.DbPositionLookup>();
// Kargo modülü (şube, aktarma, mahalle bazlı dağıtım)
builder.Services.AddScoped<KuryeOps.Web.Services.Cargo.ICargoService, KuryeOps.Web.Services.Cargo.CargoService>();
// Açılış sitesi (Transvia): metinler, takip kutusu, teklif formu; /Hesap'ın Identity işlemleri.
builder.Services.AddSingleton<KuryeOps.Web.Services.Site.ISiteText, KuryeOps.Web.Services.Site.SiteText>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Site.IPanelText, KuryeOps.Web.Services.Site.PanelText>();
builder.Services.AddScoped<KuryeOps.Web.Services.Home.PanelHomeService>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Site.ISitePages, KuryeOps.Web.Services.Site.SitePages>();
builder.Services.AddScoped<KuryeOps.Web.Services.Site.ITrackingLookup, KuryeOps.Web.Services.Site.TrackingLookup>();
builder.Services.AddScoped<KuryeOps.Web.Services.Site.IQuoteService, KuryeOps.Web.Services.Site.QuoteService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Account.IAccountProfiles, KuryeOps.Web.Services.Account.IdentityAccountProfiles>();
// Mod izolasyonu: "Mode:{mod}" politikaları ve kullanıcının izinli modları (rol ∩ firma paketi).
KuryeOps.Web.Services.Modes.ModeAccessServiceCollectionExtensions.AddModeAccess(builder.Services);
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.IFreightModeAccess, KuryeOps.Web.Services.Freight.FreightModeAccess>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.FreightPanelService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.PortOpsService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.AirportOpsService>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.IShipmentTracking, KuryeOps.Web.Services.Freight.ShipmentTracking>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.IPositionLookup, KuryeOps.Web.Services.Feeds.CachedPositionLookup>();
builder.Services.AddScoped<KuryeOps.Web.Services.Freight.IShipmentEvents, KuryeOps.Web.Services.Realtime.RealtimeShipmentEvents>();
// Konum akışları: simülasyon (varsayılan), kayıttan oynatma ya da canlı (AIS, ADS-B, Digitraffic); SignalR /hubs/feed
builder.Services.AddSingleton(builder.Configuration.GetSection(KuryeOps.Web.Services.Feeds.FeedOptions.Section).Get<KuryeOps.Web.Services.Feeds.FeedOptions>() ?? new());
builder.Services.AddSingleton(_ => new KuryeOps.Web.Services.Feeds.SimulatedWorld(seed: 42, background: true));
builder.Services.AddSingleton<KuryeOps.Web.Services.Feeds.IPositionCache, KuryeOps.Web.Services.Feeds.PositionCache>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Feeds.FeedSubscriptions>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Feeds.IFeedSender, KuryeOps.Web.Services.Feeds.SignalRFeedSender>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Feeds.FeedBroadcaster>();
builder.Services.AddSingleton<KuryeOps.Web.Services.Feeds.FeedStatus>();
// Canlı kaynaklar yalnızca Feeds:{Sea|Air|Rail}=Live seçilince kurulur; anahtarlar user-secrets'ta (docs/KANAL_KURULUMU.md).
builder.Services.AddSingleton(builder.Configuration.GetSection(KuryeOps.Web.Services.Feeds.FeedOptions.Section).Get<KuryeOps.Web.Services.Feeds.LiveFeedOptions>() ?? new());
builder.Services.AddHttpClient(KuryeOps.Web.Services.Feeds.LiveFeedFactory.HttpClientName, c =>
    {
        c.Timeout = TimeSpan.FromSeconds(20);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("KuryeOps-Okul-Projesi/1.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
builder.Services.AddSingleton<KuryeOps.Web.Services.Feeds.ILiveFeedFactory, KuryeOps.Web.Services.Feeds.LiveFeedFactory>();
builder.Services.AddScoped<KuryeOps.Web.Services.Feeds.MilestoneAutoEvaluator>();
builder.Services.AddHostedService<KuryeOps.Web.Services.Feeds.FeedHost>();
builder.Services.AddHostedService<KuryeOps.Web.Services.Feeds.MilestoneAutoService>();
builder.Services.AddHttpClient(WebhookSenderService.HttpClientName, c => c.Timeout = WebhookSenderService.Timeout)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHostedService<WebhookSenderService>();

// Servis Durumu (/Durum): 60 sn'de bir altı hizmet ölçülür (docs/GECE_RAPORU_4.md).
builder.Services.Configure<KuryeOps.Web.Services.Status.StatusOptions>(builder.Configuration.GetSection(KuryeOps.Web.Services.Status.StatusOptions.Section));
builder.Services.AddSingleton<KuryeOps.Web.Services.Status.StatusSnapshot>();
builder.Services.AddScoped<KuryeOps.Web.Services.Status.ServiceStatusQuery>();
builder.Services.AddScoped<KuryeOps.Web.Services.Status.ServiceStatusRecorder>();
builder.Services.AddScoped<KuryeOps.Web.Services.Status.ServiceHealthChecker>();
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IDatabasePing, KuryeOps.Web.Services.Status.EfDatabasePing>();
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IStatusHttp, KuryeOps.Web.Services.Status.SelfStatusHttp>();
builder.Services.AddHttpClient(KuryeOps.Web.Services.Status.SelfStatusHttp.ClientName, c => c.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient(KuryeOps.Web.Services.Status.MapsProbe.ClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Transvia-Okul-Projesi/1.0 (servis-durumu)");
});
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IServiceProbe>(sp => new KuryeOps.Web.Services.Status.SelfHttpProbe(
    KuryeOps.Web.Services.Status.StatusServiceCodes.Panel, "/Account/Login", sp.GetRequiredService<KuryeOps.Web.Services.Status.IStatusHttp>(),
    sp.GetRequiredService<KuryeOps.Web.Services.Status.IDatabasePing>()));
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IServiceProbe>(sp => new KuryeOps.Web.Services.Status.SelfHttpProbe(
    KuryeOps.Web.Services.Status.StatusServiceCodes.Tracking, "/t/health", sp.GetRequiredService<KuryeOps.Web.Services.Status.IStatusHttp>()));
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IServiceProbe>(sp => new KuryeOps.Web.Services.Status.SelfHttpProbe(
    KuryeOps.Web.Services.Status.StatusServiceCodes.Api, "/api/v1/health", sp.GetRequiredService<KuryeOps.Web.Services.Status.IStatusHttp>()));
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IServiceProbe, KuryeOps.Web.Services.Status.WebhookProbe>();
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IServiceProbe>(sp => new KuryeOps.Web.Services.Status.SelfHttpProbe(
    KuryeOps.Web.Services.Status.StatusServiceCodes.Realtime, KuryeOps.Web.Services.Realtime.TrackHub.Path + "/negotiate?negotiateVersion=1",
    sp.GetRequiredService<KuryeOps.Web.Services.Status.IStatusHttp>(), method: HttpMethod.Post));
builder.Services.AddScoped<KuryeOps.Web.Services.Status.IServiceProbe, KuryeOps.Web.Services.Status.MapsProbe>();
if (builder.Configuration.GetValue("Status:Enabled", true))
    builder.Services.AddHostedService<KuryeOps.Web.Services.Status.ServiceHealthSampler>();

// Demo: örnek veriyi yenileme ve canlı kurye hareketi (yalnızca Development)
var demoOptions = builder.Configuration.GetSection(CourierSimulationOptions.Section).Get<CourierSimulationOptions>() ?? new();
if (!builder.Environment.IsDevelopment()) demoOptions.LiveSimulation = false; // simülasyon yoksa ETA da ölçeklenmez
{
    // Seed vitrin siparişleri simülasyonla bitmesin (bkz. CourierSimulationOptions.FrozenOrderNos).
    var seedPath = KuryeOps.Web.Services.Demo.Seed.DemoSeedFile.DefaultPath(builder.Environment.ContentRootPath);
    if (File.Exists(seedPath))
        demoOptions.FrozenOrderNos.UnionWith(CourierSimulationOptions.ShowcaseNumbers(KuryeOps.Web.Services.Demo.Seed.DemoSeedFile.Load(seedPath)));
    var foodSeedPath = KuryeOps.Web.Services.Food.FoodSeed.DefaultPath(builder.Environment.ContentRootPath);
    if (File.Exists(foodSeedPath))
        demoOptions.FrozenOrderNos.UnionWith(CourierSimulationOptions.ShowcaseNumbers(KuryeOps.Web.Services.Food.FoodSeed.Load(foodSeedPath)));
}
builder.Services.AddSingleton(demoOptions);
builder.Services.AddScoped<DemoDataService>();
builder.Services.AddSingleton<TrafficCongestions>();
builder.Services.AddSingleton<SimulatedBreakdowns>();
builder.Services.AddScoped<IIncidentSimulator, IncidentSimulator>();
if (builder.Environment.IsDevelopment() && demoOptions.LiveSimulation)
    builder.Services.AddHostedService<CourierSimulationService>();

builder.Services.AddHttpClient<IRouteService, OsrmRouteService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Routing:OsrmBaseUrl"] ?? "https://router.project-osrm.org/");
    client.Timeout = TimeSpan.FromSeconds(4);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("KuryeOps/1.0");
});

var app = builder.Build();

await IdentitySeeder.SeedAsync(app.Services);

// Development komutları (provision-demo-store, generate-er): çalışırsa sunucu başlamaz.
if (await DevCommands.TryRunAsync(app, args)) return;

if (app.Environment.IsDevelopment() && demoOptions.RefreshOnStartup)
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DemoDataService>().RefreshAsync(CancellationToken.None);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Güvenlik başlıkları her yanıta (hata sayfaları dahil); CSP rapor kipinde, karo sunucusu yapılandırmadan.
var tileOptions = builder.Configuration.GetSection(MapTileOptions.Section).Get<MapTileOptions>() ?? new MapTileOptions();
app.UseKuryeOpsSecurityHeaders([tileOptions.Url, tileOptions.LabelsUrl, .. KuryeOps.Web.Services.Freight.FreightBasemaps.All]);
if (app.Environment.IsDevelopment()) app.UseKuryeOpsDbHeaders();

// Gövdesiz 404/405 gibi yanıtlar: /api altında Türkçe ProblemDetails, diğer yollarda Türkçe sayfa.
app.UseKuryeOpsStatusPages();
app.UseKuryeOpsApiBodyLimit();
app.UseHttpsRedirection();
app.UseKuryeOpsRequestCulture();
app.UseCookiePolicy();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
// Hız sınırı kimlikten sonra: kurye konumu kullanıcı başına sayılır, girişsiz istek önce 401 alır.
app.UseRateLimiter();

app.UseMiddleware<SectorProfileMiddleware>();

app.MapStaticAssets();

app.MapOpenApi("/openapi/{documentName}.json");
app.MapKuryeOpsHealth(detailed: app.Environment.IsDevelopment());
app.MapTransviaProbes();
// Servis Durumu ölçümü için iç kontroller (girişsiz, gövde yalnızca "ok"/"down"; veri yok). Sabit yol {token}'dan önce eşleşir.
app.MapGet("/t/health", KuryeOps.Web.Services.Status.StatusEndpoints.DatabaseAsync).AllowAnonymous().DisableHttpMetrics();
app.MapGet("/api/v1/health", KuryeOps.Web.Services.Status.StatusEndpoints.DatabaseAsync).AllowAnonymous().DisableHttpMetrics();
app.MapHub<KuryeOps.Web.Services.Realtime.OpsHub>(KuryeOps.Web.Services.Realtime.OpsHub.Path);
app.MapHub<KuryeOps.Web.Services.Realtime.TrackHub>(KuryeOps.Web.Services.Realtime.TrackHub.Path);
app.MapHub<KuryeOps.Web.Services.Feeds.FeedHub>(KuryeOps.Web.Services.Feeds.FeedHub.Path);

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
