using System.Security.Cryptography;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Api;

public sealed record ApiKeyRow(int ApiKeyId, string MerchantName, string Name, string KeyPrefix, bool IsActive, DateTime CreatedAt, DateTime? LastUsedAt);

public sealed record WebhookRow(int WebhookEndpointId, string MerchantName, string Url, bool IsActive, DateTime CreatedAt, int Pending, int Failed, DateTime? LastSuccessAt);

public sealed record IntegrationOverview(IReadOnlyList<ApiKeyRow> Keys, IReadOnlyList<WebhookRow> Webhooks);

/// <summary>Admin'in mağaza entegrasyonu ekranı: API anahtarları ve webhook adresleri.</summary>
public sealed class IntegrationService(KuryeOpsDbContext db, TimeProvider clock)
{
    public async Task<IntegrationOverview> OverviewAsync(CancellationToken ct)
    {
        var keys = await db.ApiKeys.AsNoTracking()
            .OrderByDescending(k => k.IsActive).ThenByDescending(k => k.CreatedAt)
            .Select(k => new ApiKeyRow(k.ApiKeyId, k.Merchant.MerchantName, k.Name, k.KeyPrefix, k.IsActive, k.CreatedAt, k.LastUsedAt))
            .ToListAsync(ct);

        var hooks = await db.WebhookEndpoints.AsNoTracking()
            .OrderByDescending(e => e.IsActive).ThenByDescending(e => e.CreatedAt)
            .Select(e => new WebhookRow(
                e.WebhookEndpointId, e.Merchant.MerchantName, e.Url, e.IsActive, e.CreatedAt,
                e.WebhookDeliveries.Count(d => !d.Success && d.NextAttemptAt != null),
                e.WebhookDeliveries.Count(d => !d.Success && d.NextAttemptAt == null),
                e.WebhookDeliveries.Where(d => d.Success).Max(d => (DateTime?)d.CreatedAt)))
            .ToListAsync(ct);

        return new IntegrationOverview(keys, hooks);
    }

    public async Task<bool> DeactivateKeyAsync(int apiKeyId, CancellationToken ct)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.ApiKeyId == apiKeyId, ct);
        if (key is null) return false;
        key.IsActive = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Sır boş bırakılırsa "whsec_" + 32 rastgele bayt (hex) üretilir. Sır mağazaya bir kez gösterilir.</summary>
    public async Task<(int Id, string Secret)> CreateWebhookAsync(int merchantId, string url, string? secret, CancellationToken ct)
    {
        secret = string.IsNullOrWhiteSpace(secret) ? "whsec_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24)) : secret.Trim();
        var now = TrTime.Now(clock);
        var endpoint = new WebhookEndpoint
        {
            MerchantId = merchantId,
            Url = url.Trim(),
            Secret = secret,
            IsActive = true,
            CreatedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond))
        };
        db.WebhookEndpoints.Add(endpoint);
        await db.SaveChangesAsync(ct);
        return (endpoint.WebhookEndpointId, secret);
    }

    public async Task<bool> DeactivateWebhookAsync(int id, CancellationToken ct)
    {
        var endpoint = await db.WebhookEndpoints.FirstOrDefaultAsync(e => e.WebhookEndpointId == id, ct);
        if (endpoint is null) return false;
        endpoint.IsActive = false;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
