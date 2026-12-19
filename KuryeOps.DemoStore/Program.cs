using KuryeOps.DemoStore;
using KuryeOps.DemoStore.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true);
builder.Services.AddProblemDetails();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.Cookie.Name = "ModaKitabevi.Sepet";
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.IdleTimeout = TimeSpan.FromHours(2);
});

// KuryeOps bağlantısı: BaseUrl appsettings'te, ApiKey ve WebhookSecret user-secrets'ta (repoda yok).
builder.Services.Configure<KuryeOpsOptions>(builder.Configuration.GetSection(KuryeOpsOptions.Section));
var kuryeOps = builder.Configuration.GetSection(KuryeOpsOptions.Section).Get<KuryeOpsOptions>() ?? new();
builder.Services.AddHttpClient<IKuryeOpsClient, KuryeOpsClient>(c =>
{
    c.BaseAddress = new Uri(kuryeOps.BaseUrl.EndsWith('/') ? kuryeOps.BaseUrl : kuryeOps.BaseUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<StoreOrderBook>();
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

if (string.IsNullOrWhiteSpace(kuryeOps.ApiKey))
    app.Logger.LogWarning("KuryeOps:ApiKey tanımlı değil: dotnet user-secrets set \"KuryeOps:ApiKey\" \"ko_growth_...\"");
if (string.IsNullOrWhiteSpace(kuryeOps.WebhookSecret))
    app.Logger.LogWarning("KuryeOps:WebhookSecret tanımlı değil: gelen webhook'lar reddedilir.");

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error");
app.UseStatusCodePages();
app.UseRouting();
app.UseSession();
app.UseAuthorization();
app.MapProbes(() => app.Configuration["KuryeOps:BaseUrl"]);
app.MapStaticAssets();
app.MapControllers().WithStaticAssets();
app.Map("/Error", () => Results.Problem(title: "Beklenmeyen bir hata oluştu", statusCode: 500));

app.Run();
