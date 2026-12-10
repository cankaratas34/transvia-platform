namespace KuryeOps.Web.Services.Webhooks;

/// <summary>Mağazanın webhook adreslerine gidecek olayları WebhookDeliveries kuyruğuna yazar.</summary>
public interface IWebhookDispatcher
{
    Task EnqueueAsync(int orderId, string eventType, CancellationToken ct);

    /// <summary>Yük sevkiyatı olayı (ör. shipment.milestone.recorded). Varsayılan: webhook yok.</summary>
    Task EnqueueShipmentAsync(int shipmentId, string eventType, string? milestoneCode, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Webhook üretmeyen uygulama (testler ve gerçek uygulama bağlanana kadar).</summary>
public sealed class NullWebhookDispatcher : IWebhookDispatcher
{
    public Task EnqueueAsync(int orderId, string eventType, CancellationToken ct) => Task.CompletedTask;
}
