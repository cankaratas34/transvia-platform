using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.MerchantPortal;

/// <summary>
/// Mağazanın girdiği webhook adresi. Development'ta yerel adresler (DemoStore: localhost:5100) serbest;
/// diğer ortamlarda yalnızca https ve özel/yerel ağ adresleri yasak (sunucudan iç ağa istek atılmasın: SSRF).
/// </summary>
public static class WebhookUrlPolicy
{
    public static string? Validate(string? url, bool isDevelopment)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "Geçerli bir http(s) adresi girin.";
        if (IsLinkLocalOrMetadata(uri.Host)) return "Bu adres webhook için kullanılamaz.";
        if (isDevelopment) return null;
        if (uri.Scheme != Uri.UriSchemeHttps) return "Webhook adresi https:// ile başlamalı.";
        if (uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IsPrivate(uri.Host))
            return "Yerel ya da özel ağ adresi webhook için kullanılamaz.";
        return null;
    }

    private static bool IsLinkLocalOrMetadata(string host) =>
        IPAddress.TryParse(host, out var ip) && ip.GetAddressBytes() is [169, 254, ..];

    private static bool IsPrivate(string host)
    {
        if (!IPAddress.TryParse(host, out var ip)) return false;
        if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal) return true;
        return ip.GetAddressBytes() switch
        {
            [10, ..] => true,
            [172, var b, ..] when b is >= 16 and <= 31 => true,
            [192, 168, ..] => true,
            [127, ..] => true,
            [0, ..] => true,
            _ => false
        };
    }
}

public sealed class MerchantPortalService(
    KuryeOpsDbContext db, IApiKeyService keys, IFeatureGate features, IPlanService plans, IAuditService audit, TimeProvider clock)
    : IMerchantPortalService
{
    public const string TestEvent = "order.test";
    private const int HistoryLimit = 50;

    public async Task<MerchantPortalOverview?> OverviewAsync(int merchantId, CancellationToken ct = default)
    {
        var name = await db.Merchants.AsNoTracking().Where(m => m.MerchantId == merchantId).Select(m => m.MerchantName).FirstOrDefaultAsync(ct);
        if (name is null) return null;

        var now = TrTime.Now(clock);
        var period = new DateOnly(now.Year, now.Month, 1);
        var usage = await db.UsageCounters.AsNoTracking().FirstOrDefaultAsync(u => u.MerchantId == merchantId && u.PeriodStart == period, ct);

        var keyRows = await db.ApiKeys.AsNoTracking().Where(k => k.MerchantId == merchantId)
            .OrderByDescending(k => k.IsActive).ThenByDescending(k => k.CreatedAt)
            .Select(k => new { k.ApiKeyId, k.Name, k.KeyPrefix, k.IsActive, k.CreatedAt, k.LastUsedAt, k.Scopes })
            .ToListAsync(ct);
        var endpoints = await db.WebhookEndpoints.AsNoTracking().Where(e => e.MerchantId == merchantId)
            .OrderByDescending(e => e.IsActive).ThenByDescending(e => e.CreatedAt)
            .Select(e => new PortalEndpoint(e.WebhookEndpointId, e.Url, e.IsActive, e.CreatedAt))
            .ToListAsync(ct);
        // Kapsam siparişten değil adresin mağazasından: siparişsiz test olayları da görünür, başka mağazanınki asla.
        var deliveries = (await db.WebhookDeliveries.AsNoTracking()
            .Where(d => d.WebhookEndpoint.MerchantId == merchantId)
            .OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.WebhookDeliveryId)
            .Take(HistoryLimit)
            .Select(d => new
            {
                d.WebhookDeliveryId, d.WebhookEndpoint.Url, d.EventType, OrderNo = d.Order != null ? d.Order.OrderNo : null, d.Payload,
                d.Success, d.Attempts, d.LastStatusCode, d.LastError, d.CreatedAt, d.NextAttemptAt
            })
            .ToListAsync(ct))
            .Select(d => new PortalDelivery(d.WebhookDeliveryId, d.Url, d.EventType, d.OrderNo, EventIdOf(d.Payload), d.Success,
                d.Attempts, d.LastStatusCode, d.LastError, d.CreatedAt, d.NextAttemptAt))
            .ToList();

        return new MerchantPortalOverview(merchantId, name, await plans.GetPlanAsync(merchantId, ct),
            usage?.OrderCount ?? 0, usage?.OverageOrders ?? 0, usage?.ApiCalls ?? 0,
            await features.IsEnabledAsync(merchantId, Features.Webhooks, ct),
            keyRows.Select(k => new PortalKey(k.ApiKeyId, k.Name, k.KeyPrefix, k.IsActive, k.CreatedAt, k.LastUsedAt, ApiScopes.Effective(k.Scopes))).ToList(),
            endpoints, deliveries);
    }

    public Task<(int Id, string RawKey)> CreateKeyAsync(int merchantId, string name, CancellationToken ct = default, string? userId = null) =>
        CreateKeyAsync(merchantId, name, ApiScopes.All, ct, userId);

    public async Task<(int Id, string RawKey)> CreateKeyAsync(int merchantId, string name, IReadOnlyCollection<string> scopes, CancellationToken ct = default, string? userId = null)
    {
        var chosen = scopes.Where(ApiScopes.All.Contains).Distinct().ToList();
        var created = await keys.CreateAsync(merchantId, name, chosen.Count == 0 ? ApiScopes.All : chosen, ct);
        await audit.LogAsync(userId, "Create", "ApiKey", created.Id.ToString(), $"Mağaza kendi API anahtarını üretti: {name.Trim()}", ct);
        return created;
    }

    public async Task<bool> DeactivateKeyAsync(int merchantId, int apiKeyId, CancellationToken ct = default, string? userId = null)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.ApiKeyId == apiKeyId && k.MerchantId == merchantId, ct);
        if (key is null) return false;
        if (!key.IsActive) return true;
        key.IsActive = false;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, "Deactivate", "ApiKey", key.ApiKeyId.ToString(), $"Mağaza API anahtarını iptal etti: {key.Name}", ct);
        return true;
    }

    public async Task<WebhookAddResult> AddWebhookAsync(int merchantId, string url, CancellationToken ct = default, bool isDevelopment = true, string? userId = null)
    {
        if (!await features.IsEnabledAsync(merchantId, Features.Webhooks, ct))
            return new(false, FeatureGate.UpgradeMessage(Features.Webhooks), null);
        if (WebhookUrlPolicy.Validate(url, isDevelopment) is { } error)
            return new(false, error, null);
        url = url.Trim();
        if (await db.WebhookEndpoints.AnyAsync(e => e.MerchantId == merchantId && e.IsActive && e.Url == url, ct))
            return new(false, "Bu adres zaten kayıtlı.", null);

        var secret = "whsec_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var endpoint = new WebhookEndpoint { MerchantId = merchantId, Url = url, Secret = secret, IsActive = true, CreatedAt = Second() };
        db.WebhookEndpoints.Add(endpoint);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, "Create", "WebhookEndpoint", endpoint.WebhookEndpointId.ToString(), $"Mağaza webhook adresi ekledi: {url}", ct);
        return new(true, null, secret);
    }

    public async Task<bool> DeactivateWebhookAsync(int merchantId, int endpointId, CancellationToken ct = default, string? userId = null)
    {
        var endpoint = await db.WebhookEndpoints.FirstOrDefaultAsync(e => e.WebhookEndpointId == endpointId && e.MerchantId == merchantId, ct);
        if (endpoint is null) return false;
        if (!endpoint.IsActive) return true;
        endpoint.IsActive = false;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, "Deactivate", "WebhookEndpoint", endpoint.WebhookEndpointId.ToString(), $"Mağaza webhook adresini kapattı: {endpoint.Url}", ct);
        return true;
    }

    public async Task<bool> ResendAsync(int merchantId, long deliveryId, CancellationToken ct = default, string? userId = null)
    {
        var original = await db.WebhookDeliveries.AsNoTracking()
            .Where(d => d.WebhookDeliveryId == deliveryId && d.WebhookEndpoint.MerchantId == merchantId && d.WebhookEndpoint.IsActive)
            .FirstOrDefaultAsync(ct);
        if (original is null) return false;

        var now = Second();
        var copy = new WebhookDelivery
        {
            WebhookEndpointId = original.WebhookEndpointId,
            OrderId = original.OrderId,
            EventType = original.EventType,
            Payload = original.Payload,       // aynı eventId: mağaza tekrarı tanıyıp yok sayabilir
            Attempts = 0,
            NextAttemptAt = now,
            CreatedAt = now
        };
        db.WebhookDeliveries.Add(copy);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, "Resend", "WebhookDelivery", original.WebhookDeliveryId.ToString(),
            $"Webhook yeniden gönderildi ({original.EventType}, olay {EventIdOf(original.Payload)}); yeni gönderim #{copy.WebhookDeliveryId}", ct);
        return true;
    }

    public async Task<int> SendTestEventAsync(int merchantId, CancellationToken ct = default, string? userId = null)
    {
        var endpoints = await db.WebhookEndpoints.AsNoTracking().Where(e => e.MerchantId == merchantId && e.IsActive)
            .Select(e => e.WebhookEndpointId).ToListAsync(ct);
        if (endpoints.Count == 0) return 0;

        var now = Second();
        var payload = JsonSerializer.Serialize(new
        {
            eventId = Guid.NewGuid(),
            @event = TestEvent,
            orderNo = (string?)null,
            status = (string?)null,
            message = "Transvia test olayı: imza doğrulamanız ve adresiniz çalışıyor.",
            occurredAt = clock.GetUtcNow().ToOffset(clock.LocalTimeZone.GetUtcOffset(now))
        }, WebhookDispatcher.Json);

        foreach (var id in endpoints)
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                WebhookEndpointId = id, OrderId = null, EventType = TestEvent, Payload = payload, Attempts = 0, NextAttemptAt = now, CreatedAt = now
            });
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, "Test", "WebhookEndpoint", merchantId.ToString(), $"Test olayı kuyruğa alındı ({endpoints.Count} adres)", ct);
        return endpoints.Count;
    }

    private DateTime Second()
    {
        var now = TrTime.Now(clock);
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    private static string? EventIdOf(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("eventId", out var id) ? id.ToString() : null;
        }
        catch (JsonException) { return null; }
    }
}
