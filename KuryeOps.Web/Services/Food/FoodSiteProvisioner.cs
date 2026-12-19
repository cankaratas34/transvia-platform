using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Api;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

/// <summary>
/// Sıcak Sepet sitesi için platform firmasına API anahtarı üretir (yalnızca Development CLI komutu).
/// Tekrar çalıştırılınca yalnızca kendi ürettiği önceki anahtarı iptal eder; başka anahtara dokunmaz.
/// </summary>
public sealed class FoodSiteProvisioner(KuryeOpsDbContext db, IApiKeyService keys)
{
    public const string KeyName = "Sıcak Sepet sitesi (otomatik)";
    /// <summary>Dağıtım için ayrı anahtar adı: yerel user-secrets anahtarını iptal etmez.</summary>
    public const string DeployKeyName = "Sıcak Sepet sitesi (dağıtım)";
    public const string Slug = "sicak-sepet";

    public async Task<(int MerchantId, string ApiKey)> ProvisionAsync(CancellationToken ct = default, string keyName = KeyName)
    {
        var merchantId = await db.Merchants.AsNoTracking().Where(m => m.Slug == Slug && m.IsActive && m.FoodModuleEnabled == true)
            .Select(m => (int?)m.MerchantId).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("Sıcak Sepet firması yok ya da yemek modülü kapalı. Önce seed-yemek komutunu çalıştırın.");
        foreach (var old in await db.ApiKeys.Where(k => k.MerchantId == merchantId && k.Name == keyName && k.IsActive).ToListAsync(ct))
            old.IsActive = false;
        await db.SaveChangesAsync(ct);
        var (_, raw) = await keys.CreateAsync(merchantId, keyName, ct);
        return (merchantId, raw);
    }
}
