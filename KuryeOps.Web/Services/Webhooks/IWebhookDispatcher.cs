namespace KuryeOps.Web.Services.Webhooks;

/// <summary>Mağazanın webhook adreslerine gidecek olayları WebhookDeliveries kuyruğuna yazar.</summary>
public interface IWebhookDispatcher
{
    Task EnqueueAsync(int orderId, string eventType, CancellationToken ct);
}

/// <summary>Webhook üretmeyen uygulama (testler ve gerçek uygulama bağlanana kadar).</summary>
public sealed class NullWebhookDispatcher : IWebhookDispatcher
{
    public Task EnqueueAsync(int orderId, string eventType, CancellationToken ct) => Task.CompletedTask;
}
