namespace KuryeOps.Web.Services.Orders;

/// <summary>
/// Başarılı bir durum geçişinden (işlem kaydedildikten) sonra çağrılır. Hatası geçişi geri almaz.
/// Yemek modülü bağlı yemek siparişinin durumunu buradan günceller.
/// </summary>
public interface IOrderTransitionObserver
{
    Task OnTransitionAsync(int orderId, string fromStatus, string toStatus, CancellationToken ct = default);
}
