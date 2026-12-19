using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Couriers;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

/// <summary>
/// Madde 6: "Kurye adına" ilerletme. Sunumda kurye telefonu olmadan siparişi ilerletmek için. Yalnızca Admin, Dispatcher ve
/// platform yöneticisi (yemek modülü açık firmanın company_manager kullanıcısı) kullanır; restoran personeli ve diğerleri 404 alır.
/// Kuryenin kendi düğmesiyle aynı yol (<see cref="ICourierWorkService.AdvanceAsync"/>): durum makinesi, olay, bildirim, simülasyon.
/// Yalnızca ileri ve sırayla: Kurye atandı → Siparişi aldı → Yolda → Teslim edildi.
/// </summary>
public sealed class FoodOnBehalfService(KuryeOpsDbContext db, ICourierWorkService work, IAuditService audit, FoodOrderService food)
{
    public const string AuditAction = "FoodOnBehalf";

    /// <summary>Hangi durumdan hangisine: başka her geçiş reddedilir.</summary>
    private static readonly Dictionary<string, string> Next = new()
    {
        [FoodStatuses.CourierAssigned] = DeliveryStatuses.PickedUp,
        [FoodStatuses.PickedUp] = DeliveryStatuses.OnTheWay,
        [FoodStatuses.OnTheWay] = DeliveryStatuses.Delivered
    };

    /// <summary>Yemek siparişinin bir sonraki "kurye adına" adımı (teslimat durum kodu); yoksa null.</summary>
    public static string? NextStep(string foodStatus) => Next.GetValueOrDefault(foodStatus);

    /// <summary>Admin, Dispatcher ve platform yöneticisi. Restoran personeli ve firmanın diğer kullanıcıları değil.</summary>
    public static bool CanUse(ClaimsPrincipal user) =>
        user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Dispatcher)
        || (user.IsInRole(Roles.MerchantStaff) && !user.IsInRole(Roles.RestaurantStaff)
            && string.Equals(user.FindFirst(AppClaims.CompanyManager)?.Value, "true", StringComparison.OrdinalIgnoreCase));

    public async Task<FoodResult> AdvanceAsync(string trackingNo, string toStatus, FoodScope scope, string? userId, string userName,
        CancellationToken ct = default)
    {
        var order = await food.FindAsync(trackingNo, scope, ct);
        if (order is null || order.OrderId is not { } orderId) return FoodResult.Fail(FoodError.NotFound, "food.err.not_found");
        if (NextStep(order.Status) is not { } expected || !string.Equals(expected, toStatus, StringComparison.Ordinal))
            return FoodResult.Fail(FoodError.Conflict, "food.err.order");

        var courier = await db.FoodCouriers.AsNoTracking().Where(c => c.FoodCourierId == order.FoodCourierId)
            .Select(c => new { c.Courier.UserId, c.Courier.FullName, c.Courier.CourierId }).FirstOrDefaultAsync(ct);
        var deliveryId = await db.Deliveries.AsNoTracking().Where(d => d.OrderId == orderId && d.CourierId == courier!.CourierId)
            .OrderByDescending(d => d.DeliveryId).Select(d => (int?)d.DeliveryId).FirstOrDefaultAsync(ct);
        if (courier?.UserId is not { } courierUser || deliveryId is not { } did) return FoodResult.Fail(FoodError.Conflict, "food.err.order");

        var result = await work.AdvanceAsync(courierUser, did, toStatus, null, null, ct);
        if (!result.Ok) return FoodResult.Fail(FoodError.Conflict, "food.err.order");

        await audit.LogAsync(userId, AuditAction, "FoodOrder", order.FoodOrderId.ToString(),
            $"{order.TrackingNo}: kurye adına {FoodDisplay.StatusLabel(FoodDisplay.Notes, toStatus)}. Kullanıcı: {userName}. Kurye: {courier.FullName}.", ct);
        var fresh = await db.FoodOrders.AsNoTracking().FirstAsync(f => f.FoodOrderId == order.FoodOrderId, ct);
        return new FoodResult(FoodError.None, null, fresh);
    }
}
