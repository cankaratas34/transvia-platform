using KuryeOps.Tests.Seed;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Demo.Seed;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KuryeOps.Tests.Food;

/// <summary>
/// Yemek testleri: bellek içi veritabanında gerçek sipariş alma, durum makinesi, bildirim ve gözlemci zinciri.
/// Saat 19 Aralık 2026 13:00 (İstanbul). Seed dosyası depodaki docs/seed/yemek-seed.json (salt okunur).
/// </summary>
internal sealed class FoodFixture : IDisposable
{
    public static readonly DateTime Now = new(2026, 12, 19, 13, 0, 0);
    private const string Password = "Test-Yemek-Parola-9!";

    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    private readonly ServiceProvider root;
    private readonly IServiceScope scope;
    public FixedTime Clock { get; } = new(Now);
    public KuryeOpsDbContext Db { get; }
    public DemoSeedLoaderTests.FakeUsers Users { get; } = new();
    public IServiceProvider Services => scope.ServiceProvider;
    public FoodOrderService Food => Services.GetRequiredService<FoodOrderService>();
    public IOrderStateMachine Machine => Services.GetRequiredService<IOrderStateMachine>();

    public string DbName { get; }

    public FoodFixture()
    {
        DbName = Guid.NewGuid().ToString("N");
        var db = TestDb.Create(DbName);
        TestDb.SeedOrderScenario(db);
        db.Plans.Add(new Plan { PlanId = 2, Code = "growth", PlanName = "Growth", MonthlyPriceUsd = 199, MonthlyOrderQuota = 10000, RequestsPerMinute = 120, OverageUsdPerOrder = 0.05m, FeaturesJson = "{}", IsActive = true });
        db.SaveChanges();
        Db = db;

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(db);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<ITrackingLinks, Links>();
        services.AddSingleton<ISeedUsers>(Users);
        AddFood(services);
        services.AddScoped<FoodSeedLoader>();
        root = services.BuildServiceProvider();
        scope = root.CreateScope();
    }

    /// <summary>Yemek akışının servisleri (TimeProvider, ITrackingLinks ve veritabanı çağıranda).</summary>
    public static void AddFood(IServiceCollection services)
    {
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IWebhookDispatcher, WebhookDispatcher>();
        services.AddScoped<ICourierAssignmentService, CourierAssignmentService>();
        services.AddScoped<IOrderStateMachine, OrderStateMachine>();
        services.AddScoped<IOrderIntakeService, OrderIntakeService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<FoodOrderService>();
        services.AddScoped<FoodQueries>();
        services.AddScoped<IOrderTransitionObserver, FoodOrderSync>();
    }

    public static string SeedPath() => FoodSeed.DefaultPath(Site.SiteFiles.Root);

    /// <summary>
    /// docs/seed/yemek-seed.json teslim paketinden gelir ve depoya eklenmez (TUR3 kuralı 3). Dosya yoksa (temiz klon, CI)
    /// seed'e bağlı testler hiçbir şey sınamadan döner; bu GECE_RAPORU_9 "Bilinen sınırlamalar"da yazılı.
    /// </summary>
    public static bool SeedAvailable => File.Exists(SeedPath());

    public static FoodSeed LoadSeed() => FoodSeed.Load(SeedPath());

    public Task<FoodSeedReport> SeedAsync(FoodSeed? seed = null) =>
        Services.GetRequiredService<FoodSeedLoader>().LoadAsync(seed ?? LoadSeed(), Password);

    public FoodScope Admin => new(true, null, null, KuryeOps.Web.Constants.Roles.Admin);

    public FoodScope RestaurantScope(string code)
    {
        var r = Db.Restaurants.Single(x => x.Code == code);
        return new FoodScope(false, r.MerchantId, r.RestaurantId, KuryeOps.Web.Constants.Roles.RestaurantStaff);
    }

    public void Dispose()
    {
        scope.Dispose();
        root.Dispose();
    }
}

/// <summary>Seed dosyasından bağımsız küçük veri: her yakada bir ilçe, iki restoran, iki kurye; iki müşteri.</summary>
internal static class MiniFoodSeed
{
    public static FoodSeed Create(int couriersPerSide = 2) => new()
    {
        Platform = new FoodSeedPlatform
        {
            Slug = "sicak-sepet", Name = "Sıcak Sepet Yemek Platformu", TaxNumber = "9990000008", Plan = "Growth",
            FoodModuleEnabled = true, ManagerEmail = "yonetici@sicak-sepet.example", ManagerName = "Yönetici"
        },
        Districts =
        [
            new() { Side = "Anadolu", Name = "Kadıköy", Lat = 40.99m, Lon = 29.03m, Neighborhoods = [new() { Name = "Moda", Lat = 40.984m, Lon = 29.026m }, new() { Name = "Göztepe", Lat = 40.978m, Lon = 29.061m }] },
            new() { Side = "Avrupa", Name = "Beşiktaş", Lat = 41.043m, Lon = 29.007m, Neighborhoods = [new() { Name = "Levent", Lat = 41.081m, Lon = 29.011m }] }
        ],
        Restaurants =
        [
            new() { Code = "YR-A01", Name = "Közcü", Side = "Anadolu", District = "Kadıköy", Neighborhood = "Göztepe", Lat = 40.985m, Lon = 29.024m, Cuisine = "kebap", PrepMinutes = 20, MinBasket = 250,
                Menu = [new() { Name = "Adana kebap", Price = 420 }, new() { Name = "Ayran", Price = 55 }] },
            new() { Code = "YR-A02", Name = "Pideci", Side = "Anadolu", District = "Kadıköy", Neighborhood = "Moda", Lat = 40.987m, Lon = 29.027m, Cuisine = "pide", PrepMinutes = 15, MinBasket = 100,
                Menu = [new() { Name = "Kıymalı pide", Price = 240 }] },
            new() { Code = "YR-E01", Name = "Ocakbaşı", Side = "Avrupa", District = "Beşiktaş", Neighborhood = "Levent", Lat = 41.080m, Lon = 29.012m, Cuisine = "kebap", PrepMinutes = 25, MinBasket = 200,
                Menu = [new() { Name = "Urfa kebap", Price = 400 }] }
        ],
        RestaurantUsers =
        [
            new() { Email = "a01@sicak-sepet.example", Name = "Ali", Restaurant = "YR-A01" },
            new() { Email = "e01@sicak-sepet.example", Name = "Hülya", Restaurant = "YR-E01" }
        ],
        Couriers =
        [
            .. Enumerable.Range(1, couriersPerSide).Select(i => new FoodSeedCourier { Code = $"YK-A0{i}", Name = $"Anadolu Kurye {i}", Side = "Anadolu", StartLat = 40.985m + i * 0.01m, StartLon = 29.024m }),
            .. Enumerable.Range(1, couriersPerSide).Select(i => new FoodSeedCourier { Code = $"YK-E0{i}", Name = $"Avrupa Kurye {i}", Side = "Avrupa", StartLat = 41.080m + i * 0.01m, StartLon = 29.012m })
        ],
        Customers =
        [
            new() { Email = "elif@sicak-sepet.example", Name = "Elif Akın", Phone = "+905320000101", Side = "Anadolu", District = "Kadıköy", Neighborhood = "Moda", AddressLine = "Moda Cd. No: 18" },
            new() { Email = "mert@sicak-sepet.example", Name = "Mert Sönmez", Phone = "+905320000102", Side = "Avrupa", District = "Beşiktaş", Neighborhood = "Levent", AddressLine = "Büyükdere Cd. No: 120" }
        ],
        OrderProfile = new FoodSeedProfile { RngSeed = 1, Days = 0 }
    };
}
