using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Demo.Seed;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Billing;

/// <summary>Admin "Firma ekle" formu (TUR3 madde 6).</summary>
public sealed class NewCompanyInput
{
    public string? Name { get; set; }
    public string? TaxNumber { get; set; }
    public string? PlanCode { get; set; }
    public List<int> HubIds { get; set; } = [];
    public string? ManagerName { get; set; }
    public string? ManagerEmail { get; set; }
    public bool CreateApiKey { get; set; }
}

/// <summary>Sonuç: hata anahtarları (alan → panel metni anahtarı) ya da bir kez gösterilecek geçici şifre ve API anahtarı.</summary>
public sealed record NewCompanyResult(IReadOnlyDictionary<string, string> Errors, int MerchantId = 0, string? TempPassword = null, string? ApiKey = null)
{
    public bool Ok => Errors.Count == 0;
}

/// <summary>
/// Yeni firma, ilk paketi, sözleşmeli kargo şubeleri, ilk yönetici kullanıcısı (MerchantStaff + firma yöneticisi) ve isteğe bağlı API anahtarı.
/// Geçici şifre ve ham anahtar yalnızca dönüş değerinde bulunur: veritabanına özetleri, denetim kaydına yalnızca adlar yazılır.
/// Aynı VKN ya da aynı yönetici e-postası ikinci kez eklenemez.
/// </summary>
public sealed class CompanyOnboardingService(KuryeOpsDbContext db, ISeedUsers users, IApiKeyService keys, IPlanService plans, IAuditService audit, TimeProvider clock)
{
    public async Task<NewCompanyResult> CreateAsync(NewCompanyInput input, string actorUserId, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? "";
        var tax = input.TaxNumber?.Trim() ?? "";
        var email = input.ManagerEmail?.Trim() ?? "";
        var manager = input.ManagerName?.Trim() ?? "";
        if (name.Length is < 2 or > 100) errors["Name"] = "co.err.name";
        if (tax.Length != 10 || !tax.All(char.IsAsciiDigit)) errors["TaxNumber"] = "co.err.tax";
        else if (await db.Merchants.AnyAsync(m => m.TaxNumber == tax, ct)) errors["TaxNumber"] = "co.err.tax_taken";
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == input.PlanCode && p.IsActive, ct);
        if (plan is null) errors["PlanCode"] = "co.err.plan";
        if (manager.Length is < 2 or > 100) errors["ManagerName"] = "co.err.manager";
        if (!IsEmail(email)) errors["ManagerEmail"] = "co.err.email";
        else if (await users.IdOfAsync(email, ct) is not null || await db.Merchants.AnyAsync(m => m.Email == email, ct)) errors["ManagerEmail"] = "co.err.email_taken";
        var hubIds = input.HubIds.Distinct().ToList();
        var hubs = await db.CargoHubs.Where(h => hubIds.Contains(h.CargoHubId) && h.IsActive).Select(h => h.CargoHubId).ToListAsync(ct);
        if (hubs.Count != hubIds.Count) errors["HubIds"] = "co.err.hub";
        var zone = await db.Zones.Where(z => z.IsActive).OrderBy(z => z.ZoneId).Select(z => (int?)z.ZoneId).FirstOrDefaultAsync(ct);
        if (zone is null) errors["Name"] = "co.err.zone";
        if (errors.Count > 0) return new NewCompanyResult(errors);

        var utc = clock.GetUtcNow().UtcDateTime;
        var merchant = new Merchant
        {
            MerchantName = name, TaxNumber = tax, Email = email, ZoneId = zone!.Value, IsActive = true,
            SectorProfileId = await db.SectorProfiles.Where(s => s.Code == "courier").Select(s => (int?)s.SectorProfileId).FirstOrDefaultAsync(ct),
            Slug = await UniqueSlugAsync(name, ct)
        };
        db.Merchants.Add(merchant);
        await db.SaveChangesAsync(ct);
        db.Subscriptions.Add(new Subscription { MerchantId = merchant.MerchantId, PlanId = plan!.PlanId, StartedAt = TrTime.Now(clock), Status = "Active" });
        foreach (var h in hubs) db.MerchantCargoHubs.Add(new MerchantCargoHub { MerchantId = merchant.MerchantId, CargoHubId = h, ContractedAt = utc });
        await db.SaveChangesAsync(ct);
        plans.Invalidate(merchant.MerchantId);

        var password = TempPassword();
        await users.CreateAsync(email, manager, password, [Roles.MerchantStaff],
            new Dictionary<string, string> { [AppClaims.MerchantId] = merchant.MerchantId.ToString(CultureInfo.InvariantCulture), [AppClaims.CompanyManager] = "true" }, ct);
        string? raw = null;
        if (input.CreateApiKey) (_, raw) = await keys.CreateAsync(merchant.MerchantId, "İlk anahtar", ct);

        await audit.LogAsync(actorUserId, "Ekle", "Merchant", merchant.MerchantId.ToString(CultureInfo.InvariantCulture),
            $"Firma: {name}, paket: {plan.PlanName}, şube: {hubs.Count}, yönetici: {email}{(raw is null ? "" : ", API anahtarı oluşturuldu")}", ct);
        return new NewCompanyResult(new Dictionary<string, string>(), merchant.MerchantId, password, raw);
    }

    private static bool IsEmail(string s) =>
        s.Length is >= 5 and <= 256 && System.Net.Mail.MailAddress.TryCreate(s, out var a) && a.Address.Equals(s, StringComparison.OrdinalIgnoreCase) && s.Contains('.');

    /// <summary>Identity parola kuralına uyar: büyük, küçük, rakam, özel karakter; 14 karakter, kriptografik rastgele.</summary>
    public static string TempPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnpqrstuvwxyz", digits = "23456789", special = "!@#$%*?-";
        const string all = upper + lower + digits + special;
        var chars = new List<char> { Pick(upper), Pick(lower), Pick(digits), Pick(special) };
        while (chars.Count < 14) chars.Add(Pick(all));
        return new string(chars.OrderBy(_ => RandomNumberGenerator.GetInt32(int.MaxValue)).ToArray());
        static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
    }

    private async Task<string> UniqueSlugAsync(string name, CancellationToken ct)
    {
        var map = new Dictionary<char, char> { ['ç'] = 'c', ['ğ'] = 'g', ['ı'] = 'i', ['ö'] = 'o', ['ş'] = 's', ['ü'] = 'u', ['â'] = 'a', ['î'] = 'i', ['û'] = 'u' };
        var sb = new StringBuilder();
        foreach (var c in name.ToLower(CultureInfo.GetCultureInfo("tr-TR")))
        {
            var ch = map.GetValueOrDefault(c, c);
            if (char.IsAsciiLetterOrDigit(ch)) sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var baseSlug = sb.ToString().Trim('-');
        if (baseSlug.Length == 0) baseSlug = "firma";
        if (baseSlug.Length > 50) baseSlug = baseSlug[..50].Trim('-');
        var slug = baseSlug;
        for (var i = 2; await db.Merchants.AnyAsync(m => m.Slug == slug, ct); i++) slug = $"{baseSlug}-{i}";
        return slug;
    }
}
