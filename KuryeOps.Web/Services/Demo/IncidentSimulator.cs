using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Realtime;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Demo;

public sealed class IncidentSimulator(
    KuryeOpsDbContext db,
    ICourierAssignmentService assignment,
    INotificationService notifications,
    TrafficCongestions congestions,
    SimulatedBreakdowns breakdowns,
    CourierSimulationOptions options,
    DemoDataService demo,
    TimeProvider clock,
    ILogger<IncidentSimulator> logger,
    IRealtimePublisher? realtime = null) : IIncidentSimulator
{
    public const string BreakdownCode = "BREAKDOWN";
    public const string BreakdownTypeName = "Araç arızası";
    public static readonly double[] Speeds = [1, 4, 8];

    private DateTime Now()
    {
        var now = TrTime.Now(clock);
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    public async Task<DemoControlOverview> OverviewAsync(CancellationToken ct = default)
    {
        var zones = await db.Zones.AsNoTracking().Where(z => z.IsActive).OrderBy(z => z.ZoneName)
            .Select(z => new DemoZone(z.ZoneId, z.ZoneName)).ToListAsync(ct);
        var couriers = await db.Couriers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.FullName)
            .Select(c => new DemoCourier(c.CourierId, c.FullName, c.Status,
                c.Deliveries.Count(d => DeliveryStatuses.Active.Contains(d.Status)), false)).ToListAsync(ct);
        couriers = couriers.Select(c => c with { Broken = breakdowns.Contains(c.CourierId) && c.Status == "Offline" }).ToList();
        var names = zones.ToDictionary(z => z.ZoneId, z => z.Name);
        var active = congestions.Active()
            .Select(c => new DemoCongestion(c.ZoneId, names.GetValueOrDefault(c.ZoneId, $"Bölge {c.ZoneId}"), c.Multiplier, c.ExpiresAt))
            .ToList();
        return new DemoControlOverview(zones, couriers, active, options.SpeedFactor, options.LiveSimulation);
    }

    public async Task<TrafficCongestions.Congestion?> StartCongestionAsync(int zoneId, CancellationToken ct = default)
    {
        if (!await db.Zones.AnyAsync(z => z.ZoneId == zoneId && z.IsActive, ct)) return null;
        var c = congestions.Start(zoneId, TrafficCongestions.DefaultMultiplier, TrafficCongestions.DefaultDuration);
        logger.LogInformation("Demo: bölge {ZoneId} için trafik sıkışıklığı ({Multiplier}×, {Until:HH:mm}'e kadar).", zoneId, c.Multiplier, c.ExpiresAt);
        if (realtime is not null) await realtime.SlaChangedAsync(ct);   // harita hemen yeniden çizilsin
        return c;
    }

    public async Task<BreakdownResult?> BreakdownAsync(int courierId, string actor, CancellationToken ct = default)
    {
        var courier = await db.Couriers.FirstOrDefaultAsync(c => c.CourierId == courierId && c.IsActive, ct);
        if (courier is null) return null;

        // Hepsi ya da hiçbiri: yarıda kalan arıza kuryeyi çevrimdışı bırakıp teslimatı onda tutmasın.
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Önce çevrimdışı: atama servisi bu kuryeyi aday saymaz. Zaten çevrimdışı değilse "Demoyu sıfırla" geri getirsin diye not edilir.
        if (courier.Status != "Offline") breakdowns.Add(courierId);
        courier.Status = "Offline";
        await db.SaveChangesAsync(ct);

        var deliveries = await db.Deliveries
            .Where(d => d.CourierId == courierId && DeliveryStatuses.Active.Contains(d.Status))
            .OrderBy(d => d.DeliveryId)
            .ToListAsync(ct);
        var packedId = await db.OrderStatuses.Where(s => s.Code == DeliveryStatuses.Packed).Select(s => s.OrderStatusId).SingleAsync(ct);
        var actorName = actor.Length > 100 ? actor[..100] : actor;
        var moves = new List<BreakdownMove>();
        var changed = new List<(int? MerchantId, string OrderNo, string Status, string Token)>();

        foreach (var delivery in deliveries)
        {
            var order = await db.Orders.SingleAsync(o => o.OrderId == delivery.OrderId, ct);
            // Kurye yalnızca bellekte boşaltılır (kaydedilmez): atama servisi aynı izlenen nesneyi okuyup "zaten atanmış" demez.
            // Veritabanına kuryesiz yazılırsa CK_Deliveries_Courier (aktif teslimat kuryesiz olamaz) reddeder.
            delivery.CourierId = null;

            var newId = await assignment.AssignAsync(order.OrderId, ct);
            var now = Now();
            if (newId is { } id)
            {
                var name = await db.Couriers.Where(c => c.CourierId == id).Select(c => c.FullName).SingleAsync(ct);
                delivery.CourierId = id;
                // Paket henüz alınmadıysa atama zamanı yenilenir; alınmışsa (yolda) dokunulmaz: CK_Deliveries_Times teslim almanın
                // atamadan önce olmasına izin vermez. Yeni kurye paketi arızalı araçtan devralır, aşama aynı kalır.
                if (delivery.Status == DeliveryStatuses.Assigned) delivery.AssignedAt = now;
                db.DeliveryEvents.Add(new DeliveryEvent
                {
                    DeliveryId = delivery.DeliveryId, OldStatus = delivery.Status, NewStatus = delivery.Status, CreatedAt = now, CreatedBy = actorName,
                    Note = $"Kurye değişti (araç arızası): {courier.FullName} → {name}"
                });
                await db.SaveChangesAsync(ct);
                await SafeAsync(() => notifications.EnqueueCourierChangedAsync(order.OrderId, name, ct), order.OrderNo);
                moves.Add(new BreakdownMove(order.OrderNo, name));
            }
            else
            {
                // Aday yok: sipariş kaybolmaz. "Paketlendi"ye döner (UnassignedRetryService 30 sn'de bir yeniden dener)
                // ve operasyonun göreceği bir olay açılır.
                var old = delivery.Status;
                order.OrderStatusId = packedId;
                delivery.Status = DeliveryStatuses.Packed;
                delivery.AssignedAt = null;
                delivery.PickedUpAt = null;            // yeniden atanınca paket yeniden teslim alınır
                db.DeliveryEvents.Add(new DeliveryEvent
                {
                    DeliveryId = delivery.DeliveryId, OldStatus = old, NewStatus = DeliveryStatuses.Packed, CreatedAt = now, CreatedBy = actorName,
                    Note = $"Kurye arızası ({courier.FullName}): uygun kurye yok, atama bekliyor"
                });
                db.Incidents.Add(new Incident
                {
                    OrderId = order.OrderId, DeliveryId = delivery.DeliveryId, CourierId = courierId,
                    IncidentTypeId = await BreakdownTypeIdAsync(ct), Severity = "High", Status = "Open", CreatedAt = now,
                    Description = $"{order.OrderNo}: {courier.FullName} aracı arızalandı, devralacak kurye bulunamadı. Sipariş atama bekliyor."
                });
                await db.SaveChangesAsync(ct);
                moves.Add(new BreakdownMove(order.OrderNo, null));
            }
            changed.Add((order.MerchantId, order.OrderNo, delivery.Status, order.TrackingToken));
        }

        await tx.CommitAsync(ct);
        // Canlı güncelleme işlem kesinleştikten sonra: istemci yeniden çektiğinde yeni kuryeyi görsün.
        if (realtime is not null)
            foreach (var c in changed) await realtime.OrderChangedAsync(c.MerchantId, c.OrderNo, c.Status, c.Token, ct);
        if (realtime is not null && moves.Any(m => m.NewCourier is null)) await realtime.SlaChangedAsync(ct);
        logger.LogInformation("Demo: {Courier} arızalandı; {Moved} teslimat devredildi, {Stranded} atama bekliyor.",
            courier.FullName, moves.Count(m => m.NewCourier is not null), moves.Count(m => m.NewCourier is null));
        return new BreakdownResult(courier.FullName, moves);
    }

    public bool SetSpeed(double factor)
    {
        if (!Speeds.Contains(factor)) return false;
        options.SpeedFactor = factor;
        return true;
    }

    public async Task ResetAsync(CancellationToken ct = default)
    {
        congestions.Clear();
        await demo.RefreshAsync(ct);

        // Arızayla çevrimdışı olan kuryeler döner (örnek veride zaten çevrimdışı olanlara dokunulmaz).
        var ids = breakdowns.Snapshot();
        var broken = await db.Couriers.Where(c => ids.Contains(c.CourierId) && c.Status == "Offline").ToListAsync(ct);
        foreach (var c in broken)
            c.Status = await db.Deliveries.AnyAsync(d => d.CourierId == c.CourierId && DeliveryStatuses.Active.Contains(d.Status), ct) ? "Busy" : "Available";
        await db.SaveChangesAsync(ct);
        breakdowns.Clear();
    }

    /// <summary>"Araç arızası" olay türü; yoksa eklenir (sabit liste, scripts_v4 gerekmez).</summary>
    private async Task<int> BreakdownTypeIdAsync(CancellationToken ct)
    {
        var id = await db.IncidentTypes.Where(t => t.Code == BreakdownCode).Select(t => (int?)t.IncidentTypeId).FirstOrDefaultAsync(ct);
        if (id is { } found) return found;
        var type = new IncidentType { Code = BreakdownCode, TypeName = BreakdownTypeName };
        db.IncidentTypes.Add(type);
        await db.SaveChangesAsync(ct);
        return type.IncidentTypeId;
    }

    private async Task SafeAsync(Func<Task> send, string orderNo)
    {
        try { await send(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "{OrderNo} için kurye değişikliği bildirimi yazılamadı.", orderNo);
        }
    }
}
