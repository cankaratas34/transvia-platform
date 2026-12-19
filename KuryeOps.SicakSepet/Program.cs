using KuryeOps.SicakSepet;
using KuryeOps.SicakSepet.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true);
// Türkçe harfler HTML'de olduğu gibi yazılsın (&#x131; yerine ı).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.Cookie.Name = "SicakSepet.Oturum";
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.IdleTimeout = TimeSpan.FromHours(2);
});

// Transvia bağlantısı: BaseUrl ve ApiKey yalnızca user-secrets'ta (Transvia'da: dotnet run --project KuryeOps.Web -- provision-sicak-sepet).
builder.Services.Configure<TransviaOptions>(builder.Configuration.GetSection(TransviaOptions.Section));
builder.Services.AddHttpClient<ITransviaFood, TransviaFoodClient>(c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<DemoLogin>();

var app = builder.Build();

if (!(builder.Configuration.GetSection(TransviaOptions.Section).Get<TransviaOptions>()?.Ready ?? false))
    app.Logger.LogWarning("Transvia bağlantısı yok. Transvia klasöründe: dotnet run --project KuryeOps.Web -- provision-sicak-sepet");

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/hata");
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    await next();
});
app.UseStatusCodePagesWithReExecute("/hata/{0}");
app.UseRouting();
app.UseSession();
app.MapProbes(() => app.Configuration["Transvia:BaseUrl"]);
app.MapStaticAssets();
app.MapControllers().WithStaticAssets();

app.Run();
