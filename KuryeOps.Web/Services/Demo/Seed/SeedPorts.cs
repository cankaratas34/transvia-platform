using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Demo.Seed;

/// <summary>Seed yükleyicinin kullanıcı deposu: yalnızca bulma ve ekleme (var olan kullanıcı değiştirilmez).</summary>
public interface ISeedUsers
{
    Task<string?> IdOfAsync(string email, CancellationToken ct = default);
    Task<string> CreateAsync(string email, string fullName, string password, IReadOnlyList<string> roles,
        IReadOnlyDictionary<string, string> claims, CancellationToken ct = default);
    Task<IReadOnlyList<string>> IdsForMerchantAsync(int merchantId, CancellationToken ct = default);
    Task<IReadOnlyList<string>> IdsInRoleAsync(string role, CancellationToken ct = default);
}

/// <summary>Şifre uygulamanın kendi Identity hash yöntemiyle oluşur (UserManager).</summary>
public sealed class IdentitySeedUsers(UserManager<ApplicationUser> users) : ISeedUsers
{
    public async Task<string?> IdOfAsync(string email, CancellationToken ct = default) => (await users.FindByEmailAsync(email))?.Id;

    public async Task<string> CreateAsync(string email, string fullName, string password, IReadOnlyList<string> roles,
        IReadOnlyDictionary<string, string> claims, CancellationToken ct = default)
    {
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = fullName };
        Ensure(await users.CreateAsync(user, password), email);
        foreach (var role in roles) Ensure(await users.AddToRoleAsync(user, role), email);
        foreach (var (type, value) in claims) Ensure(await users.AddClaimAsync(user, new Claim(type, value)), email);
        return user.Id;
    }

    public async Task<IReadOnlyList<string>> IdsForMerchantAsync(int merchantId, CancellationToken ct = default) =>
        (await users.GetUsersForClaimAsync(new Claim(AppClaims.MerchantId, merchantId.ToString()))).Select(u => u.Id).ToList();

    public async Task<IReadOnlyList<string>> IdsInRoleAsync(string role, CancellationToken ct = default) =>
        (await users.GetUsersInRoleAsync(role)).Select(u => u.Id).ToList();

    // Hata iletisinde yalnızca e-posta ve Identity hata kodları; şifre yok.
    private static void Ensure(IdentityResult r, string email)
    {
        if (!r.Succeeded) throw new InvalidOperationException($"{email}: " + string.Join(", ", r.Errors.Select(e => e.Code)));
    }
}

/// <summary>Tablo/sütun var mı? Seed bölümü şema yoksa atlanır.</summary>
public interface ISchemaProbe
{
    Task<bool> HasTableAsync(string table, CancellationToken ct = default);
    Task<bool> HasColumnAsync(string table, string column, CancellationToken ct = default);
}

/// <summary>INFORMATION_SCHEMA ile denetim; ilişkisel olmayan sağlayıcıda (testlerdeki InMemory) EF modeli esas alınır.</summary>
public sealed class SqlSchemaProbe(KuryeOpsDbContext db) : ISchemaProbe
{
    public async Task<bool> HasTableAsync(string table, CancellationToken ct = default) => !db.Database.IsRelational() ||
        await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = {table}").SingleAsync(ct) > 0;

    public async Task<bool> HasColumnAsync(string table, string column, CancellationToken ct = default) => !db.Database.IsRelational() ||
        await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = {table} AND COLUMN_NAME = {column}").SingleAsync(ct) > 0;
}
