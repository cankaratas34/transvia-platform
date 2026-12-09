namespace KuryeOps.Web.Services.Notifications;

/// <summary>Durum değişince müşteriye gidecek e-posta/SMS satırlarını Notifications tablosuna yazar (simülasyon).</summary>
public interface INotificationService
{
    Task EnqueueStatusAsync(int orderId, string statusCode, CancellationToken ct);

    /// <summary>Teslimatın kuryesi değişti (ör. araç arızası). Varsayılan: bildirim yok.</summary>
    Task EnqueueCourierChangedAsync(int orderId, string courierName, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Bildirim üretmeyen uygulama (testler ve gerçek uygulama bağlanana kadar).</summary>
public sealed class NullNotificationService : INotificationService
{
    public Task EnqueueStatusAsync(int orderId, string statusCode, CancellationToken ct) => Task.CompletedTask;
}
