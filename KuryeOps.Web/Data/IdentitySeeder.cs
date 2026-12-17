using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Identity;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Data;

/// <summary>
/// Uygulama açılışında Identity migration'larını uygular, rolleri ve admin kullanıcısını oluşturur.
/// Admin parolası repoda tutulmaz: "SeedAdmin:Password" user-secrets veya ortam değişkeninden okunur.
/// </summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(IdentitySeeder));
        var config = sp.GetRequiredService<IConfiguration>();

        await sp.GetRequiredService<ApplicationIdentityDbContext>().Database.MigrateAsync();

        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                EnsureSucceeded(await roleManager.CreateAsync(new IdentityRole(role)), $"'{role}' rolü");
        }

        var email = config["SeedAdmin:Email"];
        var password = config["SeedAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("SeedAdmin:Email veya SeedAdmin:Password tanımlı değil; admin kullanıcısı oluşturulmadı. " +
                              "Örnek: dotnet user-secrets set \"SeedAdmin:Password\" \"<parola>\"");
            return;
        }

        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = config["SeedAdmin:FullName"] ?? "Admin"
            };
            EnsureSucceeded(await userManager.CreateAsync(admin, password), "Admin kullanıcısı");
            logger.LogInformation("Admin kullanıcısı oluşturuldu: {Email}", email);
        }

        if (!await userManager.IsInRoleAsync(admin, Roles.Admin))
            EnsureSucceeded(await userManager.AddToRoleAsync(admin, Roles.Admin), "Admin rol ataması");

        await SeedDemoUsersAsync(userManager, sp.GetRequiredService<KuryeOpsDbContext>(), config, logger);
    }

    /// <summary>
    /// Sunum kullanıcıları: mağaza personeli (bir mağazaya bağlı, merchant_id claim'i), kargo operasyonu (Dispatcher)
    /// ve iki kurye (Couriers.UserId ile kurye kaydına bağlı).
    /// Ortak parola "SeedDemo:Password" (user-secrets); tanımlı değilse oluşturulmaz.
    /// </summary>
    private static async Task SeedDemoUsersAsync(UserManager<ApplicationUser> userManager, KuryeOpsDbContext db, IConfiguration config, ILogger logger)
    {
        var password = config["SeedDemo:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("SeedDemo:Password tanımlı değil; demo kullanıcıları (magaza@, kargo@, kurye1@, kurye2@, sube@, kargocu1@, kargocu2@, deniz@, hava@, demiryolu@) oluşturulmadı.");
            return;
        }
        var merchantId = config["SeedDemo:MerchantId"] ?? "1";

        var shop = await EnsureUserAsync(userManager, "magaza@kuryeops.local", "Mağaza Personeli", password, Roles.MerchantStaff, logger);
        var claims = await userManager.GetClaimsAsync(shop);
        foreach (var stale in claims.Where(c => c.Type == AppClaims.MerchantId && c.Value != merchantId))
            EnsureSucceeded(await userManager.RemoveClaimAsync(shop, stale), "Eski mağaza claim'i");
        if (!claims.Any(c => c.Type == AppClaims.MerchantId && c.Value == merchantId))
            EnsureSucceeded(await userManager.AddClaimAsync(shop, new Claim(AppClaims.MerchantId, merchantId)), "Mağaza claim'i");

        await EnsureUserAsync(userManager, "kargo@kuryeops.local", "Kargo Operasyon", password, Roles.Dispatcher, logger);

        // Mod operatörleri: her biri yalnızca kendi taşıma modunu görür (Services/Modes/ModeRoles).
        foreach (var (email, name, role) in new[]
                 {
                     ("sube@kuryeops.local", "Kargo Şube Operatörü", Roles.CargoOperator),
                     ("kargocu1@kuryeops.local", "Murat Aydın", Roles.CargoCourier),
                     ("kargocu2@kuryeops.local", "Elif Şahin", Roles.CargoCourier),
                     ("deniz@kuryeops.local", "Deniz Operasyon", Roles.SeaOperator),
                     ("hava@kuryeops.local", "Hava Kargo Operasyon", Roles.AirOperator),
                     ("demiryolu@kuryeops.local", "Demiryolu Operasyon", Roles.RailOperator),
                 })
            await EnsureUserAsync(userManager, email, name, password, role, logger);

        // Kurye telefon ekranı için iki hesap; aynı adlı kurye kaydına bağlanır.
        foreach (var (email, name) in new[] { ("kurye1@kuryeops.local", "Emre Kaya"), ("kurye2@kuryeops.local", "Seda Tunç") })
        {
            var courier = await EnsureUserAsync(userManager, email, name, password, Roles.Courier, logger);
            await LinkCourierAsync(db, courier.Id, name, logger);
        }
    }

    /// <summary>Demo kurye hesabını aynı adlı kurye kaydına (Couriers.UserId) bağlar. Kayıt yoksa false.</summary>
    public static async Task<bool> LinkCourierAsync(KuryeOpsDbContext db, string userId, string courierName, ILogger logger)
    {
        var courier = await db.Couriers.OrderBy(c => c.CourierId).FirstOrDefaultAsync(c => c.FullName == courierName);
        if (courier is null)
        {
            logger.LogWarning("Demo kurye kaydı bulunamadı: {Name}; hesap bağlanmadı.", courierName);
            return false;
        }
        if (courier.UserId == userId) return true;

        // Hesap başka bir kayda bağlıysa çözülür: bir kullanıcı = bir kurye.
        foreach (var other in await db.Couriers.Where(c => c.UserId == userId).ToListAsync())
            other.UserId = null;
        courier.UserId = userId;
        await db.SaveChangesAsync();
        logger.LogInformation("Demo kurye hesabı bağlandı: {Name}", courierName);
        return true;
    }

    private static async Task<ApplicationUser> EnsureUserAsync(UserManager<ApplicationUser> userManager, string email, string fullName,
        string password, string role, ILogger logger)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = fullName };
            EnsureSucceeded(await userManager.CreateAsync(user, password), email);
            logger.LogInformation("Demo kullanıcısı oluşturuldu: {Email} ({Role})", email, role);
        }
        if (!await userManager.IsInRoleAsync(user, role))
            EnsureSucceeded(await userManager.AddToRoleAsync(user, role), $"{email} rol ataması");
        return user;
    }

    private static void EnsureSucceeded(IdentityResult result, string what)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"{what} oluşturulamadı: {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
