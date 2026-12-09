using KuryeOps.Web.Api.V1;

namespace KuryeOps.Web.Services.Orders;

public sealed record IntakeResult(string OrderNo, string TrackingUrl, string Status, DateTime PromisedAt, bool Duplicate);

/// <summary>İstek içeriği doğrulanamadı; Errors alan adı → Türkçe mesajlar.</summary>
public sealed class OrderValidationException(IDictionary<string, string[]> errors)
    : Exception("Sipariş isteği doğrulanamadı.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}

/// <summary>Mağaza API'sinden gelen siparişi alır. Tüm işlemler mağaza kapsamındadır.</summary>
public interface IOrderIntakeService
{
    Task<IntakeResult> CreateAsync(int merchantId, CreateOrderRequest req, string? idempotencyKey, CancellationToken ct = default);

    /// <summary>Mağazanın kendi siparişi; başka mağazanınki ya da yoksa null (varlığı sızdırılmaz).</summary>
    Task<OrderStatusResponse?> GetAsync(int merchantId, string orderNo, CancellationToken ct = default);

    /// <summary>İptal; sipariş yoksa null, geçiş reddedilirse Ok=false.</summary>
    Task<TransitionResult?> CancelAsync(int merchantId, string orderNo, string? reason, CancellationToken ct = default);
}
