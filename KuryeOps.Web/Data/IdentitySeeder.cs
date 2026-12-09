using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Identity;
using Microsoft.AspNetCore.Identity;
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
    }

    private static void EnsureSucceeded(IdentityResult result, string what)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"{what} oluşturulamadı: {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
