namespace KuryeOps.DemoStore.Services;

/// <summary>Ok ise OrderNo ve TrackingUrl dolu; değilse Error müşteriye gösterilebilecek Türkçe mesajdır.</summary>
public sealed record ClientResult(bool Ok, string? OrderNo, string? TrackingUrl, string? Error);

public interface IKuryeOpsClient
{
    Task<ClientResult> CreateOrderAsync(StoreOrder order, string idempotencyKey, CancellationToken ct = default);
}
