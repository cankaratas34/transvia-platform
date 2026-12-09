namespace KuryeOps.DemoStore.Services;

/// <summary>Mağazanın kendi sipariş modeli (KuryeOps API'sinin biçiminden bağımsız).</summary>
public sealed record StoreOrder(
    string ExternalRef,
    string CustomerName,
    string Phone,
    string? Email,
    string Address,
    decimal Lat,
    decimal Lng,
    IReadOnlyList<StoreOrderLine> Lines,
    string ServiceLevel);

public sealed record StoreOrderLine(string Sku, string Name, int Quantity, decimal UnitPrice);

public sealed class KuryeOpsOptions
{
    public const string Section = "KuryeOps";
    public string BaseUrl { get; set; } = "http://localhost:5005/";
    public string? ApiKey { get; set; }
    public string? WebhookSecret { get; set; }
}
