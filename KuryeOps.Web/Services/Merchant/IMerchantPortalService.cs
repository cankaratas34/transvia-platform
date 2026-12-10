using KuryeOps.Web.Services.Billing;

// Klasör Services/Merchant; ad alanı MerchantPortal: "Services.Merchant" ad alanı, Services altındaki kodda Merchant varlığını gölgelerdi.
namespace KuryeOps.Web.Services.MerchantPortal;

public sealed record PortalKey(int Id, string Name, string Prefix, bool IsActive, DateTime CreatedAt, DateTime? LastUsedAt, IReadOnlyList<string> Scopes);

public sealed record PortalEndpoint(int Id, string Url, bool IsActive, DateTime CreatedAt);

/// <summary>Bir webhook gönderimi. Ham gövde ve imza sırrı ekrana gelmez; yalnızca olay kimliği.</summary>
public sealed record PortalDelivery(long Id, string Url, string EventType, string? OrderNo, string? EventId, bool Success,
    int Attempts, int? LastStatusCode, string? LastError, DateTime CreatedAt, DateTime? NextAttemptAt)
{
    public string State => Success ? "ok" : NextAttemptAt is null ? "failed" : Attempts == 0 ? "queued" : "retrying";
}

public sealed record MerchantPortalOverview(
    int MerchantId, string MerchantName, PlanInfo? Plan, int OrdersThisMonth, int OverageOrders, int ApiCalls,
    bool WebhooksAllowed, IReadOnlyList<PortalKey> Keys, IReadOnlyList<PortalEndpoint> Endpoints, IReadOnlyList<PortalDelivery> Deliveries)
{
    public int Quota => Plan?.MonthlyOrderQuota ?? 0;
    public int UsagePercent => Quota <= 0 ? 0 : (int)Math.Min(100, Math.Round(OrdersThisMonth * 100.0 / Quota));
}

public sealed record WebhookAddResult(bool Ok, string? Error, string? Secret);

/// <summary>
/// Mağaza personelinin kendi entegrasyonu: paket ve kullanım, API anahtarları, webhook adresleri ve gönderim geçmişi.
/// Her işlem mağaza kimliğiyle sınırlıdır: başka mağazanın kaydı "bulunamadı" (false/null) döner.
/// </summary>
public interface IMerchantPortalService
{
    Task<MerchantPortalOverview?> OverviewAsync(int merchantId, CancellationToken ct = default);
    Task<(int Id, string RawKey)> CreateKeyAsync(int merchantId, string name, CancellationToken ct = default, string? userId = null);

    /// <summary>Seçili kapsamlarla anahtar (bkz. ApiScopes). Boş liste kabul edilmez: tüm kapsamlar verilir.</summary>
    Task<(int Id, string RawKey)> CreateKeyAsync(int merchantId, string name, IReadOnlyCollection<string> scopes, CancellationToken ct = default, string? userId = null);
    Task<bool> DeactivateKeyAsync(int merchantId, int apiKeyId, CancellationToken ct = default, string? userId = null);
    Task<WebhookAddResult> AddWebhookAsync(int merchantId, string url, CancellationToken ct = default, bool isDevelopment = true, string? userId = null);
    Task<bool> DeactivateWebhookAsync(int merchantId, int endpointId, CancellationToken ct = default, string? userId = null);
    /// <summary>Gönderimi aynı gövdeyle (aynı eventId) yeni bir deneme olarak kuyruğa koyar; eski kayıt geçmişte kalır.</summary>
    Task<bool> ResendAsync(int merchantId, long deliveryId, CancellationToken ct = default, string? userId = null);
    /// <summary>Her aktif adrese imzalı "order.test" olayı kuyruğa koyar; kuyruğa giren adres sayısını döner.</summary>
    Task<int> SendTestEventAsync(int merchantId, CancellationToken ct = default, string? userId = null);
}
