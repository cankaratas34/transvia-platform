using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Orders;

public sealed class OrderStateMachine(
    KuryeOpsDbContext db,
    ICourierAssignmentService assignment,
    INotificationService notifications,
    IWebhookDispatcher webhooks,
    TimeProvider clock,
    ILogger<OrderStateMachine> logger,
    KuryeOps.Web.Services.Realtime.IRealtimePublisher? realtime = null,
    IEnumerable<IOrderTransitionObserver>? observers = null) : IOrderStateMachine
{
    public const string StatusChangedEvent = "order.status_changed";
    private const string DefaultProfileCode = "courier";

    internal const string NotFound = "Sipariş bulunamadı.";
    internal const string Forbidden = "Bu işlem için yetkiniz yok.";
    internal const string ConcurrentUpdate = "Sipariş bu sırada başka biri tarafından güncellendi. Sayfayı yenileyip tekrar deneyin.";

    public async Task<TransitionResult> TransitionAsync(
        int orderId, string toStatusCode, string actorRole, string? actorUserId, string? note, CancellationToken ct = default)
    {
        var order = await db.Orders.Include(o => o.Merchant).FirstOrDefaultAsync(o => o.OrderId == orderId, ct);
        if (order is null) return TransitionResult.Fail(NotFound);

        var statuses = await db.OrderStatuses.AsNoTracking().ToListAsync(ct);
        var from = statuses.Single(s => s.OrderStatusId == order.OrderStatusId);
        var to = statuses.FirstOrDefault(s => string.Equals(s.Code, toStatusCode, StringComparison.OrdinalIgnoreCase));
        if (to is null) return TransitionResult.Fail("Geçersiz hedef durum.");

        // Aynı geçişi iki kişi art arda gönderdiyse ikincisi çakışma olarak döner (API'de 409).
        if (from.OrderStatusId == to.OrderStatusId)
            return TransitionResult.Fail($"Sipariş zaten \"{to.StatusName}\" durumunda.", conflict: true);

        var profileId = await ProfileIdAsync(order, ct);
        var roles = await db.OrderStatusTransitions.AsNoTracking()
            .Where(t => t.SectorProfileId == profileId && t.FromStatusId == from.OrderStatusId && t.ToStatusId == to.OrderStatusId)
            .Select(t => t.AllowedRole)
            .ToListAsync(ct);
        if (roles.Count == 0)
            return TransitionResult.Fail($"\"{from.StatusName}\" durumundaki sipariş \"{to.StatusName}\" durumuna geçirilemez.");
        if (!roles.Contains(actorRole, StringComparer.OrdinalIgnoreCase))
            return TransitionResult.Fail(Forbidden);

        var delivery = await db.Deliveries.Where(d => d.OrderId == orderId)
            .OrderByDescending(d => d.DeliveryId).FirstOrDefaultAsync(ct);
        if (to.Code == DeliveryStatuses.Assigned && delivery?.CourierId is null)
            return TransitionResult.Fail("Önce bir kurye atanmalı.");

        var now = TrTime.Now(clock);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // 1) Önce yalnızca sipariş durumu: "WHERE OrderStatusId = <okunan>" koşuluyla güncellenir.
            //    Başkası araya girdiyse burada çakışma alınır ve hiçbir şey yazılmamış olur.
            order.OrderStatusId = to.OrderStatusId;
            await db.SaveChangesAsync(ct);

            // 2) Teslimat satırı (yoksa açılır) ve olay kaydı. İkisi de aynı işlem içinde.
            if (delivery is null)
            {
                delivery = new Delivery { OrderId = orderId, Status = from.Code };
                db.Deliveries.Add(delivery);
            }
            delivery.Status = to.Code;
            switch (to.Code)
            {
                case DeliveryStatuses.Assigned: delivery.AssignedAt = now; break;
                case DeliveryStatuses.PickedUp: delivery.PickedUpAt = now; break;
                case DeliveryStatuses.Delivered: delivery.DeliveredAt = now; break;
            }
            // Teslim edilemeyen sipariş iadeye dönünce iade talebi otomatik açılır (sipariş başına tek talep).
            if (to.Code == DeliveryStatuses.Returned && !await db.ReturnRequests.AnyAsync(r => r.OrderId == orderId, ct))
            {
                var reasonName = delivery.FailureReasonId is int reasonId
                    ? await db.FailureReasons.Where(r => r.FailureReasonId == reasonId).Select(r => r.ReasonName).FirstOrDefaultAsync(ct)
                    : null;
                var reason = "Teslim edilemedi" + (reasonName is null ? "" : ": " + reasonName)
                    + (string.IsNullOrWhiteSpace(delivery.Note) ? "" : $" ({delivery.Note})");
                db.ReturnRequests.Add(new ReturnRequest
                {
                    OrderId = orderId, CustomerId = order.CustomerId, Reason = Truncate(reason, 300)!, Status = "Pending", CreatedAt = now
                });
            }
            delivery.DeliveryEvents.Add(new DeliveryEvent
            {
                OldStatus = from.Code,
                NewStatus = to.Code,
                Note = Truncate(note, 300),
                CreatedAt = now,
                CreatedBy = Truncate(actorUserId ?? actorRole, 100)
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return TransitionResult.Fail(ConcurrentUpdate, conflict: true);
        }

        logger.LogInformation("Sipariş {OrderId}: {From} → {To} ({Role})", orderId, from.Code, to.Code, actorRole);
        await SideEffectsAsync(orderId, to.Code, ct);
        if (realtime is not null)
            await realtime.OrderChangedAsync(order.MerchantId, order.OrderNo, to.Code, order.TrackingToken, ct);
        foreach (var observer in observers ?? [])
        {
            try { await observer.OnTransitionAsync(orderId, from.Code, to.Code, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sipariş {OrderId} geçiş gözlemcisi başarısız ({Observer}).", orderId, observer.GetType().Name);
            }
        }

        if (to.Code == DeliveryStatuses.Packed)
        {
            var auto = await TryAutoAssignAsync(orderId, ct);
            if (auto is { Ok: true }) return auto;
        }

        return TransitionResult.Success(to.Code);
    }

    public async Task<IReadOnlyList<string>> AllowedNextAsync(int orderId, string actorRole, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Merchant).FirstOrDefaultAsync(o => o.OrderId == orderId, ct);
        if (order is null) return [];

        var profileId = await ProfileIdAsync(order, ct);
        return await db.OrderStatusTransitions.AsNoTracking()
            .Where(t => t.SectorProfileId == profileId && t.FromStatusId == order.OrderStatusId && t.AllowedRole == actorRole)
            .Join(db.OrderStatuses, t => t.ToStatusId, s => s.OrderStatusId, (t, s) => new { s.Code, s.SortOrder })
            .OrderBy(x => x.SortOrder)
            .Select(x => x.Code)
            .Distinct()
            .ToListAsync(ct);
    }

    /// <summary>Paketlenen sipariş için kurye arar; bulunursa sistem rolüyle "Assigned"a geçirir.</summary>
    private async Task<TransitionResult?> TryAutoAssignAsync(int orderId, CancellationToken ct)
    {
        try
        {
            var courierId = await assignment.AssignAsync(orderId, ct);
            if (courierId is null)
            {
                logger.LogInformation("Sipariş {OrderId} için uygun kurye yok; atama bekliyor.", orderId);
                return null;
            }
            return await TransitionAsync(orderId, DeliveryStatuses.Assigned, Roles.System, null, "Otomatik atama", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Atama hatası paketleme geçişini geri almaz; UnassignedRetryService tekrar dener.
            logger.LogError(ex, "Sipariş {OrderId} için otomatik atama başarısız.", orderId);
            return null;
        }
    }

    /// <summary>Bildirim ve webhook kuyruğa yazılır. Bunların hatası durum değişimini geri almaz.</summary>
    private async Task SideEffectsAsync(int orderId, string statusCode, CancellationToken ct)
    {
        try { await notifications.EnqueueStatusAsync(orderId, statusCode, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sipariş {OrderId} için bildirim kuyruğa yazılamadı.", orderId);
        }

        try { await webhooks.EnqueueAsync(orderId, StatusChangedEvent, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sipariş {OrderId} için webhook kuyruğa yazılamadı.", orderId);
        }
    }

    private async Task<int> ProfileIdAsync(Order order, CancellationToken ct)
    {
        if (order.Merchant?.SectorProfileId is { } id) return id;
        var profiles = await db.SectorProfiles.AsNoTracking()
            .OrderBy(p => p.Code == DefaultProfileCode ? 0 : 1).ThenBy(p => p.SectorProfileId)
            .Select(p => p.SectorProfileId).ToListAsync(ct);
        return profiles.FirstOrDefault();
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
