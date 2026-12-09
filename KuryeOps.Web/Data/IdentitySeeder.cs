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

        await SeedDemoUsersAsync(userManager, config, logger);
    }

    /// <summary>
    /// Sunum kullanıcıları: mağaza personeli (bir mağazaya bağlı, merchant_id claim'i) ve kargo operasyonu (Dispatcher).
    /// Ortak parola "SeedDemo:Password" (user-secrets); tanımlı değilse oluşturulmaz.
    /// </summary>
    private static async Task SeedDemoUsersAsync(UserManager<ApplicationUser> userManager, IConfiguration config, ILogger logger)
    {
        var password = config["SeedDemo:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("SeedDemo:Password tanımlı değil; demo kullanıcıları (magaza@, kargo@) oluşturulmadı.");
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
