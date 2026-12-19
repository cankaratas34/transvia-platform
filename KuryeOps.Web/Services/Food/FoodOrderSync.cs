using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

/// <summary>
/// Bağlı kurye siparişinin geçişlerini yemek siparişine yansıtır: kurye ekranındaki "Siparişi aldım", "Yola çıktım",
/// "Teslim ettim" ve iptaller aynı durum makinesinden geçer, yemek durumu buradan izler. Kurye bir teslimatı
/// bitirince kurye bekleyen yemek siparişleri için atama hemen yeniden denenir.
/// </summary>
public sealed class FoodOrderSync(KuryeOpsDbContext db, IServiceProvider services, TimeProvider clock, ILogger<FoodOrderSync> logger)
    : IOrderTransitionObserver
{
    public async Task OnTransitionAsync(int orderId, string fromStatus, string toStatus, CancellationToken ct = default)
    {
        var order = await db.FoodOrders.FirstOrDefaultAsync(f => f.OrderId == orderId, ct);
        if (order is null) return;
        var now = TrTime.Now(clock);
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));

        var changed = true;
        switch (toStatus)
        {
            case DeliveryStatuses.Assigned when order.Status is FoodStatuses.Received or FoodStatuses.Preparing:
                // Panelden elle atama: kuryeyi teslimattan al.
                var courierId = await db.Deliveries.Where(d => d.OrderId == orderId).OrderByDescending(d => d.DeliveryId)
                    .Select(d => d.CourierId).FirstOrDefaultAsync(ct);
                order.FoodCourierId ??= await db.FoodCouriers.Where(c => c.CourierId == courierId).Select(c => (int?)c.FoodCourierId).FirstOrDefaultAsync(ct);
                order.Status = FoodStatuses.CourierAssigned;
                break;
            case DeliveryStatuses.PickedUp when FoodStatuses.Open.Contains(order.Status):
                order.Status = FoodStatuses.PickedUp;
                order.PickedUpAt ??= now;
                break;
            case DeliveryStatuses.OnTheWay when FoodStatuses.Open.Contains(order.Status):
                order.Status = FoodStatuses.OnTheWay;
                order.PickedUpAt ??= now;
                break;
            case DeliveryStatuses.Delivered when order.Status != FoodStatuses.Delivered:
                order.Status = FoodStatuses.Delivered;
                order.DeliveredAt ??= now;
                break;
            case DeliveryStatuses.Cancelled or DeliveryStatuses.Failed or DeliveryStatuses.Returned when order.Status != FoodStatuses.Cancelled && order.Status != FoodStatuses.Delivered:
                order.Status = FoodStatuses.Cancelled;
                order.CancelledAt ??= now;
                order.CancelReason ??= toStatus == DeliveryStatuses.Cancelled ? "İptal edildi" : "Teslim edilemedi";
                break;
            default:
                changed = false;
                break;
        }
        // Elle ilerletmede (kurye düğmesi ya da "kurye adına") konum yeni bacağın başına oturur: siparişi alan kurye restoranda,
        // teslim eden kurye müşteri adresindedir. Sunumda gerçek yol süresi beklenmez; atama da bu konumu görür.
        if (changed && toStatus is DeliveryStatuses.PickedUp or DeliveryStatuses.Delivered && order.FoodCourierId is { } fcId)
        {
            var cid = await db.FoodCouriers.Where(c => c.FoodCourierId == fcId).Select(c => c.CourierId).FirstAsync(ct);
            var point = toStatus == DeliveryStatuses.PickedUp
                ? await db.Restaurants.Where(r => r.RestaurantId == order.RestaurantId).Select(r => new { r.Lat, r.Lng }).FirstAsync(ct)
                : new { order.Lat, order.Lng };
            db.CourierLocations.Add(new Models.Entities.CourierLocation { CourierId = cid, Lat = point.Lat, Lng = point.Lng, RecordedAt = now });
        }
        if (changed) await db.SaveChangesAsync(ct);

        if (toStatus is DeliveryStatuses.Delivered or DeliveryStatuses.Failed or DeliveryStatuses.Cancelled)
        {
            try { await services.GetRequiredService<FoodOrderService>().RetryPendingAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Teslimat sonrası yemek ataması denemesi başarısız.");
            }
        }
    }
}

/// <summary>Kurye bekleyen yemek siparişleri için 30 saniyede bir atama dener.</summary>
public sealed class FoodAssignmentRetryService(IServiceScopeFactory scopes, ILogger<FoodAssignmentRetryService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var n = await scope.ServiceProvider.GetRequiredService<FoodOrderService>().RetryPendingAsync(stoppingToken);
                if (n > 0) logger.LogInformation("Kurye bekleyen {Count} yemek siparişi atandı.", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Yemek ataması turu başarısız.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
