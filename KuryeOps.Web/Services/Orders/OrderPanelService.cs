using KuryeOps.Web.Services.Sla;
using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Orders;

/// <summary>
/// Panelde işlem yapan kişinin rolü ve (mağaza personeliyse) mağazası. MerchantId null ise tüm siparişler görünür.
/// </summary>
public sealed record PanelScope(string ActorRole, int? MerchantId)
{
    /// <summary>Birden fazla rolde en yetkilisi seçilir. Mağazası tanımsız personel hiçbir siparişi görmez (MerchantId = 0).</summary>
    public static PanelScope? For(ClaimsPrincipal user)
    {
        if (user.IsInRole(Roles.Admin)) return new(Roles.Admin, null);
        if (user.IsInRole(Roles.Dispatcher)) return new(Roles.Dispatcher, null);
        // Yük ve kargo operatörleri platform düzeyinde (firmaya bağlı değilse) tüm firmaların kayıtlarını görür; mod ayrımı ModeAccess'te.
        foreach (var op in new[] { Roles.SeaOperator, Roles.AirOperator, Roles.RailOperator, Roles.CargoOperator })
            if (user.IsInRole(op))
                return new(op, int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var mid) ? mid : null);
        if (user.IsInRole(Roles.MerchantStaff))
            return new(Roles.MerchantStaff, int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var id) ? id : 0);
        return null;
    }

    public bool CanAssign => ActorRole is Roles.Admin or Roles.Dispatcher;
}

public sealed record OrderListItem(int OrderId, string OrderNo, string? ExternalRef, string? MerchantName, string ZoneName, string Status, string StatusLabel,
    bool WaitingAssignment, string? CourierName, DateTime CreatedAt, DateTime? PromisedAt, bool Late, string? FoodNo = null)
{
    /// <summary>Yemek siparişi (Sıcak Sepet): ekranda YM- numarası ve yemek dili kullanılır.</summary>
    public bool IsFood => FoodNo is not null;
    public string DisplayNo => Food.OrderNumbers.DisplayOrderNumber(OrderNo, FoodNo);
}

public sealed record StatusOption(string Code, string Label);

public sealed record CourierOption(int CourierId, string Name, string Status, int ActiveLoad, int MaxActiveOrders);

public sealed record OrderEventRow(DateTime At, string? OldStatus, string NewStatus, string Label, string? Note, string? CreatedBy);

public sealed record OrderDetail(OrderListItem Order, string CustomerName, string AddressLine, string? ServiceLevel, string TrackingToken,
    IReadOnlyList<OrderEventRow> Events, IReadOnlyList<StatusOption> NextStatuses, bool CanAssign, IReadOnlyList<CourierOption> Couriers, int? CourierId,
    IReadOnlyList<OrderItemRow> Items, string? Phone = null, string? Email = null);

public sealed record OrderItemRow(string Name, int Quantity, decimal UnitPrice, decimal LineTotal);

/// <summary>
/// Firma paneli (/Orders) sorguları ve işlemleri. Mağaza kapsamı burada uygulanır: başka mağazanın
/// siparişi için her işlem null döner (controller 404 verir). Durum değişiklikleri yalnızca durum makinesiyle yapılır.
/// </summary>
public sealed class OrderPanelService(KuryeOpsDbContext db, IOrderStateMachine machine, TimeProvider clock,
    KuryeOps.Web.Services.Realtime.IRealtimePublisher? realtime = null)
{
    public const string WaitingFilter = "waiting";
    private const int ListLimit = 200;

    private static readonly string[] OpenStatuses =
    [
        DeliveryStatuses.Created, DeliveryStatuses.Preparing, DeliveryStatuses.Packed,
        DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay
    ];

    private IQueryable<Order> Visible(PanelScope scope) =>
        scope.MerchantId is { } m ? db.Orders.Where(o => o.MerchantId == m) : db.Orders;

    public async Task<IReadOnlyList<OrderListItem>> ListAsync(PanelScope scope, string? status, CancellationToken ct)
    {
        var query = Visible(scope).AsNoTracking();
        if (status == WaitingFilter)
            query = query.Where(o => o.OrderStatus.Code == DeliveryStatuses.Packed);
        else if (!string.IsNullOrEmpty(status))
            query = query.Where(o => o.OrderStatus.Code == status);

        var rows = await Project(query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.OrderId).Take(ListLimit)).ToListAsync(ct);
        var now = TrTime.Now(clock);
        return rows.Select(r => ToItem(r, now)).ToList();
    }

    public async Task<OrderDetail?> DetailAsync(PanelScope scope, int orderId, CancellationToken ct)
    {
        var row = await Project(Visible(scope).AsNoTracking().Where(o => o.OrderId == orderId)).FirstOrDefaultAsync(ct);
        if (row is null) return null;

        var extra = await db.Orders.AsNoTracking().Where(o => o.OrderId == orderId)
            .Select(o => new { o.Customer.FullName, o.DeliveryAddress.AddressLine, Sla = o.SlaPolicy.PolicyName, o.TrackingToken,
                // Firma kendi müşterisinin iletişim bilgisini açık görür (kapsam Visible ile yukarıda sınandı); maske yalnızca herkese açık takipte.
                Phone = o.RecipientPhone ?? o.Customer.Phone, o.Customer.Email })
            .SingleAsync(ct);

        var events = await db.DeliveryEvents.AsNoTracking()
            .Where(e => e.Delivery.OrderId == orderId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.DeliveryEventId)
            .Select(e => new { e.CreatedAt, e.OldStatus, e.NewStatus, e.Note, e.CreatedBy })
            .ToListAsync(ct);

        var items = await db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId).OrderBy(i => i.OrderItemId)
            .Select(i => new OrderItemRow(i.ItemName, i.Quantity, i.UnitPrice, i.UnitPrice * i.Quantity)).ToListAsync(ct);

        // Atama ayrı formla yapılır (kurye seçimi gerekir); aşama düğmelerinde gösterilmez.
        var next = (await machine.AllowedNextAsync(orderId, scope.ActorRole, ct))
            .Where(c => c != DeliveryStatuses.Assigned)
            .Select(c => new StatusOption(c, DeliveryStatuses.DisplayName(c)))
            .ToList();

        var canAssign = scope.CanAssign && row.Status is DeliveryStatuses.Packed or DeliveryStatuses.Assigned;
        var couriers = canAssign ? await CourierOptionsAsync(ct) : [];

        return new OrderDetail(
            ToItem(row, TrTime.Now(clock)),
            extra.FullName, extra.AddressLine, extra.Sla, extra.TrackingToken,
            events.Select(e => new OrderEventRow(e.CreatedAt, e.OldStatus, e.NewStatus, DeliveryStatuses.DisplayName(e.NewStatus), e.Note, e.CreatedBy)).ToList(),
            next, canAssign, couriers, row.CourierId, items, extra.Phone, extra.Email);
    }

    /// <summary>Aşama düğmesi. Sipariş görünmüyorsa null; geçiş kuralları durum makinesindedir.</summary>
    public async Task<TransitionResult?> AdvanceAsync(PanelScope scope, int orderId, string toStatus, string userId, CancellationToken ct)
    {
        if (!await Visible(scope).AnyAsync(o => o.OrderId == orderId, ct)) return null;
        if (toStatus == DeliveryStatuses.Assigned)
            return TransitionResult.Fail("Kurye atamak için atama formunu kullanın.");

        var result = await machine.TransitionAsync(orderId, toStatus, scope.ActorRole, userId, null, ct);
        if (result.Ok && toStatus is DeliveryStatuses.Delivered or DeliveryStatuses.Failed or DeliveryStatuses.Cancelled)
        {
            var courierId = await db.Deliveries.Where(d => d.OrderId == orderId).OrderByDescending(d => d.DeliveryId)
                .Select(d => d.CourierId).FirstOrDefaultAsync(ct);
            if (courierId is { } c) await FreeIfIdleAsync(c, ct);
        }
        return result;
    }

    /// <summary>
    /// Elle kurye atama (Admin/Dispatcher). "Paketlendi"deki sipariş seçilen kuryeyle "Kuryeye atandı"ya geçer;
    /// "Kuryeye atandı"daki siparişin kuryesi değiştirilir ve bu bir olay olarak yazılır.
    /// </summary>
    public async Task<TransitionResult?> AssignAsync(PanelScope scope, int orderId, int courierId, string userId, CancellationToken ct)
    {
        if (!await Visible(scope).AnyAsync(o => o.OrderId == orderId, ct)) return null;
        if (!scope.CanAssign) return TransitionResult.Fail(OrderStateMachine.Forbidden);

        var courier = await db.Couriers.FirstOrDefaultAsync(c => c.CourierId == courierId, ct);
        if (courier is null || !courier.IsActive || courier.Status == "Offline")
            return TransitionResult.Fail("Bu kurye şu an atanamaz.");

        var status = await db.Orders.Where(o => o.OrderId == orderId).Select(o => o.OrderStatus.Code).SingleAsync(ct);
        var delivery = await db.Deliveries.Where(d => d.OrderId == orderId).OrderByDescending(d => d.DeliveryId).FirstOrDefaultAsync(ct);
        var actor = userId.Length > 100 ? userId[..100] : userId;

        if (status == DeliveryStatuses.Packed)
        {
            if (delivery is null)
            {
                delivery = new Delivery { OrderId = orderId, Status = DeliveryStatuses.Packed };
                db.Deliveries.Add(delivery);
            }
            delivery.CourierId = courierId;
            await db.SaveChangesAsync(ct);

            var result = await machine.TransitionAsync(orderId, DeliveryStatuses.Assigned, scope.ActorRole, userId, $"Elle atama: {courier.FullName}", ct);
            if (!result.Ok)
            {
                // Geçiş olmadıysa kurye bağlantısı geri alınır (ör. sipariş bu arada iptal edildi).
                db.ChangeTracker.Clear();
                var d = await db.Deliveries.SingleAsync(x => x.DeliveryId == delivery.DeliveryId, ct);
                if (d.Status == DeliveryStatuses.Packed) { d.CourierId = null; await db.SaveChangesAsync(ct); }
                return result;
            }
            await MarkBusyAsync(courierId, ct);
            return result;
        }

        if (status == DeliveryStatuses.Assigned && delivery is not null)
        {
            if (delivery.CourierId == courierId)
                return TransitionResult.Fail($"Sipariş zaten {courier.FullName} kuryesinde.", conflict: true);

            var previousId = delivery.CourierId;
            var previousName = previousId is null ? "—"
                : await db.Couriers.Where(c => c.CourierId == previousId).Select(c => c.FullName).SingleAsync(ct);
            delivery.CourierId = courierId;
            delivery.AssignedAt = Now();
            db.DeliveryEvents.Add(new DeliveryEvent
            {
                DeliveryId = delivery.DeliveryId,
                OldStatus = DeliveryStatuses.Assigned,
                NewStatus = DeliveryStatuses.Assigned,
                Note = $"Kurye değiştirildi: {previousName} → {courier.FullName}",
                CreatedAt = Now(),
                CreatedBy = actor
            });
            await db.SaveChangesAsync(ct);

            if (previousId is { } p) await FreeIfIdleAsync(p, ct);
            await MarkBusyAsync(courierId, ct);
            if (realtime is not null)
            {
                var o = await db.Orders.AsNoTracking().Where(x => x.OrderId == orderId)
                    .Select(x => new { x.MerchantId, x.OrderNo, x.TrackingToken }).SingleAsync(ct);
                await realtime.OrderChangedAsync(o.MerchantId, o.OrderNo, DeliveryStatuses.Assigned, o.TrackingToken, ct);
            }
            return TransitionResult.Success(DeliveryStatuses.Assigned);
        }

        return TransitionResult.Fail("Kurye yalnızca \"Paketlendi\" ya da \"Kuryeye atandı\" aşamasında atanabilir.", conflict: true);
    }

    // ---------------------------------------------------------------- yardımcılar

    private DateTime Now()
    {
        var now = TrTime.Now(clock);
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    private sealed class Row
    {
        public int OrderId { get; init; }
        public string OrderNo { get; init; } = "";
        public string? ExternalRef { get; init; }
        public string? MerchantName { get; init; }
        public string ZoneName { get; init; } = "";
        public string Status { get; init; } = "";
        public bool IsFinal { get; init; }
        public int? CourierId { get; init; }
        public string? CourierName { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? PromisedAt { get; init; }
        public string? FoodNo { get; init; }
    }

    private static IQueryable<Row> Project(IQueryable<Order> query) => query.Select(o => new Row
    {
        OrderId = o.OrderId,
        OrderNo = o.OrderNo,
        ExternalRef = o.ExternalRef,
        MerchantName = o.Merchant != null ? o.Merchant.MerchantName : null,
        ZoneName = o.DeliveryAddress.Zone.ZoneName,
        Status = o.OrderStatus.Code,
        IsFinal = o.OrderStatus.IsFinal,
        CourierId = o.Deliveries.OrderByDescending(d => d.DeliveryId).Select(d => d.CourierId).FirstOrDefault(),
        CourierName = o.Deliveries.OrderByDescending(d => d.DeliveryId).Select(d => d.Courier != null ? d.Courier.FullName : null).FirstOrDefault(),
        CreatedAt = o.CreatedAt,
        PromisedAt = o.PromisedAt,
        FoodNo = o.FoodOrder != null ? o.FoodOrder.TrackingNo : null
    });

    private static OrderListItem ToItem(Row r, DateTime now) => new(
        r.OrderId, r.OrderNo, r.ExternalRef, r.MerchantName, r.ZoneName, r.Status, DeliveryStatuses.DisplayName(r.Status),
        WaitingAssignment: r.Status == DeliveryStatuses.Packed && r.CourierId is null,
        r.CourierName, r.CreatedAt, r.PromisedAt,
        Late: OpenStatuses.Contains(r.Status) && r.PromisedAt is { } p && SlaEvaluator.IsOverdue(now, p),
        FoodNo: r.FoodNo);

    private async Task<IReadOnlyList<CourierOption>> CourierOptionsAsync(CancellationToken ct)
    {
        var couriers = await db.Couriers.AsNoTracking()
            .Where(c => c.IsActive && c.Status != "Offline")
            .Select(c => new { c.CourierId, c.FullName, c.Status, c.MaxActiveOrders })
            .ToListAsync(ct);
        var loads = await db.Deliveries.AsNoTracking()
            .Where(d => d.CourierId != null && DeliveryStatuses.Active.Contains(d.Status))
            .GroupBy(d => d.CourierId!.Value)
            .Select(g => new { CourierId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CourierId, x => x.Count, ct);
        return couriers
            .Select(c => new CourierOption(c.CourierId, c.FullName, c.Status, loads.GetValueOrDefault(c.CourierId), c.MaxActiveOrders))
            .OrderBy(c => c.ActiveLoad).ThenBy(c => c.Name)
            .ToList();
    }

    private async Task MarkBusyAsync(int courierId, CancellationToken ct)
    {
        var c = await db.Couriers.FirstAsync(x => x.CourierId == courierId, ct);
        if (c.Status == "Available") { c.Status = "Busy"; await db.SaveChangesAsync(ct); }
    }

    private async Task FreeIfIdleAsync(int courierId, CancellationToken ct)
    {
        if (await db.Deliveries.AnyAsync(d => d.CourierId == courierId && DeliveryStatuses.Active.Contains(d.Status), ct)) return;
        var c = await db.Couriers.FirstAsync(x => x.CourierId == courierId, ct);
        if (c.Status == "Busy") { c.Status = "Available"; await db.SaveChangesAsync(ct); }
    }
}
