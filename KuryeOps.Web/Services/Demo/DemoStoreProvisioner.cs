using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Api;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Demo;

public sealed record DemoStoreCredentials(int MerchantId, string MerchantName, string ApiKey, string WebhookSecret, string WebhookUrl);

/// <summary>
/// Demo mağaza (DemoStore) için API anahtarı + webhook adresi üretir. Yalnızca Development CLI komutu kullanır.
/// Tekrar çalıştırılınca yalnızca kendi ürettiği anahtarı ve aynı adresteki webhook'u iptal eder; başka anahtarlara dokunmaz.
/// </summary>
public sealed class DemoStoreProvisioner(KuryeOpsDbContext db, IApiKeyService keys, IntegrationService integration)
{
    public const string KeyName = "Demo mağaza sitesi (otomatik)";
    /// <summary>Dağıtım (Azure ve yerel compose) için ayrı anahtar adı: yerel user-secrets anahtarına dokunmaz.</summary>
    public const string DeployKeyName = "Moda Kitabevi (dağıtım)";
    public const string DefaultWebhookUrl = "http://localhost:5100/webhooks/kuryeops";

    public async Task<DemoStoreCredentials> ProvisionAsync(string merchantName, string webhookUrl, CancellationToken ct = default, string keyName = KeyName)
    {
        var merchant = await db.Merchants.AsNoTracking().Where(m => m.MerchantName == merchantName && m.IsActive)
            .Select(m => new { m.MerchantId, m.MerchantName }).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"'{merchantName}' adlı etkin mağaza bulunamadı.");

        foreach (var old in await db.ApiKeys.Where(k => k.MerchantId == merchant.MerchantId && k.Name == keyName && k.IsActive).ToListAsync(ct))
            old.IsActive = false;
        foreach (var hook in await db.WebhookEndpoints.Where(w => w.MerchantId == merchant.MerchantId && w.Url == webhookUrl && w.IsActive).ToListAsync(ct))
            hook.IsActive = false;
        await db.SaveChangesAsync(ct);

        var (_, rawKey) = await keys.CreateAsync(merchant.MerchantId, keyName, ct);
        var (_, secret) = await integration.CreateWebhookAsync(merchant.MerchantId, webhookUrl, null, ct);
        return new DemoStoreCredentials(merchant.MerchantId, merchant.MerchantName, rawKey, secret, webhookUrl);
    }
}
