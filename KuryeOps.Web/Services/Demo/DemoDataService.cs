using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Demo;

/// <summary>
/// Sunum için örnek veriyi "şimdi"ye göre tazeler: örnek siparişlerin zamanları ve durumları,
/// kuryelerin bugünkü vardiyası ve konumu, son 6 günün karışık (zamanında/geç) teslim geçmişi.
/// Yalnızca Development ortamında çalıştırılır (açılışta ve Admin düğmesiyle).
/// Not: Bu bir sıfırlama işlemidir; durumları bilinçli olarak durum makinesini atlayarak yazar.
/// </summary>
public sealed class DemoDataService(KuryeOpsDbContext db, TimeProvider clock, ILogger<DemoDataService> logger)
{
    /// <summary>Geçmiş teslimat siparişlerinin numara öneki (yeniden üretilirken bu önekle silinir).</summary>
    public const string HistoryPrefix = "KO-H";

    private const int HistoryDays = 6;
    private const int HistoryPerDay = 4;

    /// <summary>scripts.sql'deki örnek siparişlerin sunumdaki hâli: biri normal, biri riskli, biri gecikmiş, biri yeni.</summary>
    private static readonly DemoOrder[] SeedOrders =
    [
        new("KO-20418", DeliveryStatuses.OnTheWay, CourierId: 1, CreatedAgo: 8, PromisedIn: 22),    // normal
        new("KO-20415", DeliveryStatuses.OnTheWay, CourierId: 3, CreatedAgo: 18, PromisedIn: 12),   // riskli
        // Gecikmiş. Doğrudan Yolda: PickedUp kurulsaydı simülasyon her açılışta durum makinesiyle Yolda'ya geçirip bildirim/webhook üretirdi.
        new("KO-20417", DeliveryStatuses.OnTheWay, CourierId: 2, CreatedAgo: 95, PromisedIn: -5),
        new("KO-20416", DeliveryStatuses.Created, CourierId: null, CreatedAgo: 1, PromisedIn: 89),  // yeni
        new("KO-20411", DeliveryStatuses.Delivered, CourierId: 5, CreatedAgo: 300, PromisedIn: -210),
        new("KO-20413", DeliveryStatuses.Failed, CourierId: 6, CreatedAgo: 180, PromisedIn: -150)
    ];

    /// <summary>Teslimata kadar olağan aşama sırası.</summary>
    private static readonly string[] Chain =
    [
        DeliveryStatuses.Created, DeliveryStatuses.Preparing, DeliveryStatuses.Packed, DeliveryStatuses.Assigned,
        DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay, DeliveryStatuses.Delivered
    ];

    private sealed record DemoOrder(string OrderNo, string Status, int? CourierId, int CreatedAgo, int PromisedIn);

    public async Task RefreshAsync(CancellationToken ct)
    {
        var now = TrTime.Now(clock);
        var statusIds = await db.OrderStatuses.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.OrderStatusId, ct);

        await EnsureShiftsAsync(DateOnly.FromDateTime(now), ct);
        await ResetSeedOrdersAsync(now, statusIds, ct);
        await ClearSeedSlaIncidentsAsync(ct);
        await RebuildHistoryAsync(now, statusIds, ct);
        await db.SaveChangesAsync(ct);
        await PlaceCouriersAsync(now, ct);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Örnek veri {Now:HH:mm} saatine göre yenilendi.", now);
    }

    /// <summary>Örnek siparişlerin zamanı "şimdi"ye kaydığı için eski SLA olayları anlamsızlaşır; tazminat bağlanmamış olanlar silinir.</summary>
    private async Task ClearSeedSlaIncidentsAsync(CancellationToken ct)
    {
        var seedNumbers = SeedOrders.Select(o => o.OrderNo).ToList();
        db.Incidents.RemoveRange(await db.Incidents
            .Where(i => seedNumbers.Contains(i.Order.OrderNo) && (i.IncidentType.Code == "SLA_RISK" || i.IncidentType.Code == "SLA_LATE") && !i.Compensations.Any())
            .ToListAsync(ct));
    }

    /// <summary>Çevrimdışı olmayan her aktif kurye bugün tüm vardiyalarda: demo günün her saatinde atama yapabilsin.</summary>
    private async Task EnsureShiftsAsync(DateOnly today, CancellationToken ct)
    {
        var couriers = await db.Couriers.Where(c => c.IsActive && c.Status != "Offline").Select(c => c.CourierId).ToListAsync(ct);
        var shifts = await db.Shifts.Select(s => s.ShiftId).ToListAsync(ct);
        var existing = (await db.CourierShifts.Where(s => s.ShiftDate == today).Select(s => new { s.CourierId, s.ShiftId }).ToListAsync(ct))
            .Select(s => (s.CourierId, s.ShiftId)).ToHashSet();

        foreach (var c in couriers)
            foreach (var s in shifts)
                if (existing.Add((c, s)))
                    db.CourierShifts.Add(new CourierShift { CourierId = c, ShiftId = s, ShiftDate = today });
    }

    private async Task ResetSeedOrdersAsync(DateTime now, IReadOnlyDictionary<string, int> statusIds, CancellationToken ct)
    {
        var numbers = SeedOrders.Select(o => o.OrderNo).ToList();
        var orders = await db.Orders.Where(o => numbers.Contains(o.OrderNo)).ToListAsync(ct);
        var courierIds = await db.Couriers.Select(c => c.CourierId).ToListAsync(ct);

        foreach (var spec in SeedOrders)
        {
            var order = orders.FirstOrDefault(o => o.OrderNo == spec.OrderNo);
            if (order is null) continue;
            var courierId = spec.CourierId is { } id && courierIds.Contains(id) ? id : (int?)null;
            var status = courierId is null && spec.Status != DeliveryStatuses.Created ? DeliveryStatuses.Created : spec.Status;

            order.OrderStatusId = statusIds[status];
            order.CreatedAt = now.AddMinutes(-spec.CreatedAgo);
            order.PromisedAt = now.AddMinutes(spec.PromisedIn);

            var delivery = await db.Deliveries.Include(d => d.DeliveryEvents)
                .Where(d => d.OrderId == order.OrderId).OrderByDescending(d => d.DeliveryId).FirstOrDefaultAsync(ct);
            if (delivery is null)
            {
                delivery = new Delivery { OrderId = order.OrderId, Status = status };
                db.Deliveries.Add(delivery);
            }

            // Biten siparişlerde son olay "şimdi"den önce olsun.
            var end = status is DeliveryStatuses.Delivered or DeliveryStatuses.Failed
                ? order.CreatedAt.AddMinutes(spec.CreatedAgo * 0.8)
                : now;
            WriteChain(delivery, status, courierId, order.CreatedAt, end);
        }
    }

    /// <summary>
    /// Teslimatın aşama zamanlarını ve olaylarını Created'dan hedef duruma kadar yazar. Mevcut olay zinciri aynı aşamalardan
    /// oluşuyorsa satırlar korunup yalnızca saatleri kaydırılır (yenileme tekrarlanabilir, yeni olay doğmaz); değilse baştan yazılır.
    /// Bu yol durum makinesini bilerek atlar: bildirim ve webhook üretmez.
    /// </summary>
    private void WriteChain(Delivery delivery, string status, int? courierId, DateTime start, DateTime end)
    {
        var steps = status == DeliveryStatuses.Failed
            ? Chain.TakeWhile(s => s != DeliveryStatuses.Delivered).Append(DeliveryStatuses.Failed).ToList()
            : Chain.Take(Array.IndexOf(Chain, status) + 1).ToList();
        var hasCourier = Array.IndexOf(Chain, DeliveryStatuses.Assigned) < steps.Count;

        var existing = delivery.DeliveryEvents.OrderBy(e => e.CreatedAt).ThenBy(e => e.DeliveryEventId).ToList();
        var reuse = existing.Select(e => e.NewStatus).SequenceEqual(steps);
        if (!reuse)
        {
            db.DeliveryEvents.RemoveRange(existing);
            delivery.DeliveryEvents.Clear();
        }

        delivery.Status = status;
        delivery.CourierId = hasCourier ? courierId : null;
        delivery.AssignedAt = delivery.PickedUpAt = delivery.DeliveredAt = null;

        var span = (end - start).TotalMinutes;
        for (var i = 0; i < steps.Count; i++)
        {
            var at = start.AddMinutes(steps.Count == 1 ? 0 : span * i / (steps.Count - 1));
            at = at.AddTicks(-(at.Ticks % TimeSpan.TicksPerSecond)); // datetime2(0)
            switch (steps[i])
            {
                case DeliveryStatuses.Assigned: delivery.AssignedAt = at; break;
                case DeliveryStatuses.PickedUp: delivery.PickedUpAt = at; break;
                case DeliveryStatuses.Delivered: delivery.DeliveredAt = at; break;
            }
            if (reuse)
            {
                existing[i].CreatedAt = at;
                continue;
            }
            delivery.DeliveryEvents.Add(new DeliveryEvent
            {
                OldStatus = i == 0 ? null : steps[i - 1],
                NewStatus = steps[i],
                CreatedAt = at,
                CreatedBy = steps[i] == DeliveryStatuses.Assigned ? Roles.System : "Örnek veri",
                Note = steps[i] == DeliveryStatuses.Failed ? "Müşteri adreste yok" : null
            });
        }
    }

    /// <summary>Son 6 gün, günde 4 teslim edilmiş sipariş; her dördüncüsü geç (zamanında oranı %75 civarı).</summary>
    private async Task RebuildHistoryAsync(DateTime now, IReadOnlyDictionary<string, int> statusIds, CancellationToken ct)
    {
        var old = await db.Orders.Where(o => o.OrderNo.StartsWith(HistoryPrefix)).Select(o => o.OrderId).ToListAsync(ct);
        if (old.Count > 0)
        {
            var oldDeliveries = await db.Deliveries.Include(d => d.DeliveryEvents).Where(d => old.Contains(d.OrderId)).ToListAsync(ct);
            var deliveryIds = oldDeliveries.Select(d => d.DeliveryId).ToList();
            // Geçmiş siparişlere sonradan bağlanmış satırlar (puan, rota durağı, SLA olayı, iade, bildirim...) önce silinir;
            // aksi halde veritabanı yabancı anahtar yüzünden siparişi silmez ve açılış yenilemesi düşer.
            db.Ratings.RemoveRange(await db.Ratings.Where(r => deliveryIds.Contains(r.DeliveryId)).ToListAsync(ct));
            db.RouteStops.RemoveRange(await db.RouteStops.Where(r => deliveryIds.Contains(r.DeliveryId)).ToListAsync(ct));
            db.Compensations.RemoveRange(await db.Compensations.Where(c => old.Contains(c.Incident.OrderId)).ToListAsync(ct));
            db.Incidents.RemoveRange(await db.Incidents.Where(i => old.Contains(i.OrderId)).ToListAsync(ct));
            db.ReturnRequests.RemoveRange(await db.ReturnRequests.Where(r => old.Contains(r.OrderId)).ToListAsync(ct));
            db.OrderItems.RemoveRange(await db.OrderItems.Where(r => old.Contains(r.OrderId)).ToListAsync(ct));
            db.Notifications.RemoveRange(await db.Notifications.Where(n => n.OrderId != null && old.Contains(n.OrderId.Value)).ToListAsync(ct));
            db.Payments.RemoveRange(await db.Payments.Where(r => old.Contains(r.OrderId)).ToListAsync(ct));
            db.Invoices.RemoveRange(await db.Invoices.Where(r => r.OrderId != null && old.Contains(r.OrderId.Value)).ToListAsync(ct));
            db.WebhookDeliveries.RemoveRange(await db.WebhookDeliveries.Where(w => w.OrderId != null && old.Contains(w.OrderId.Value)).ToListAsync(ct));
            db.DeliveryEvents.RemoveRange(oldDeliveries.SelectMany(d => d.DeliveryEvents));
            db.Deliveries.RemoveRange(oldDeliveries);
            db.Orders.RemoveRange(await db.Orders.Where(o => old.Contains(o.OrderId)).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
        }

        // Geçmiş yalnızca örnek siparişlerin müşterileriyle üretilir; API'den gelen gerçek müşterilere sahte geçmiş yazılmaz.
        var seedNumbers = SeedOrders.Select(o => o.OrderNo).ToList();
        var seedCustomers = await db.Orders.Where(o => seedNumbers.Contains(o.OrderNo)).Select(o => o.CustomerId).Distinct().ToListAsync(ct);
        var addresses = await db.CustomerAddresses.AsNoTracking()
            .Where(a => seedCustomers.Count == 0 || seedCustomers.Contains(a.CustomerId))
            .OrderBy(a => a.AddressId).ToListAsync(ct);
        var policies = await db.SlaPolicies.AsNoTracking().OrderBy(p => p.TargetMinutes).ToListAsync(ct);
        var package = await db.PackageTypes.AsNoTracking().OrderBy(p => p.PackageTypeId).FirstOrDefaultAsync(ct);
        var merchant = await db.Merchants.AsNoTracking().OrderBy(m => m.MerchantId).FirstOrDefaultAsync(ct);
        var couriers = await db.Couriers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.CourierId).Select(c => c.CourierId).ToListAsync(ct);
        if (addresses.Count == 0 || policies.Count == 0 || package is null || couriers.Count == 0)
        {
            logger.LogWarning("Geçmiş teslimat üretilemedi: adres, SLA, paket tipi veya kurye eksik.");
            return;
        }

        var n = 0;
        for (var day = HistoryDays; day >= 1; day--)
        {
            for (var i = 0; i < HistoryPerDay; i++, n++)
            {
                var address = addresses[n % addresses.Count];
                var policy = policies[n % policies.Count];
                var created = now.Date.AddDays(-day).AddHours(9 + i * 3);
                var promised = created.AddMinutes(policy.TargetMinutes);
                var late = n % 4 == 3;
                var delivered = late ? promised.AddMinutes(15) : created.AddMinutes(policy.TargetMinutes * 0.7);

                var order = new Order
                {
                    OrderNo = $"{HistoryPrefix}{created:MMdd}{i + 1}",
                    CustomerId = address.CustomerId,
                    MerchantId = merchant?.MerchantId,
                    DeliveryAddressId = address.AddressId,
                    PackageTypeId = package.PackageTypeId,
                    SlaPolicyId = policy.SlaPolicyId,
                    OrderStatusId = statusIds[DeliveryStatuses.Delivered],
                    WeightKg = 1.2m,
                    DistanceKm = 5m,
                    DeliveryFee = 60m,
                    TotalAmount = 260m,
                    CreatedAt = created,
                    PromisedAt = promised,
                    TrackingToken = TrackingTokens.New(),
                    RowVersion = []
                };
                var delivery = new Delivery { Order = order, Status = DeliveryStatuses.Delivered };
                db.Orders.Add(order);
                db.Deliveries.Add(delivery);
                WriteChain(delivery, DeliveryStatuses.Delivered, couriers[n % couriers.Count], created, delivered);
            }
        }
    }

    /// <summary>
    /// Yoldaki kuryeler varış adresinden 3-8 km uzağa (karada kalsın diye bir bölge merkezinin yanına),
    /// boştaki kuryeler dağıtım merkezlerine konur. Kurye durumları yüke göre güncellenir.
    /// </summary>
    private async Task PlaceCouriersAsync(DateTime now, CancellationToken ct)
    {
        var zones = await db.Zones.AsNoTracking().Where(z => z.IsActive)
            .Select(z => new { z.ZoneId, z.CenterLat, z.CenterLng }).ToListAsync(ct);
        var active = await db.Deliveries.AsNoTracking()
            .Where(d => d.CourierId != null && DeliveryStatuses.Active.Contains(d.Status))
            .Select(d => new
            {
                CourierId = d.CourierId!.Value,
                Lat = d.Order.DeliveryAddress.Lat ?? d.Order.DeliveryAddress.Zone.CenterLat,
                Lng = d.Order.DeliveryAddress.Lng ?? d.Order.DeliveryAddress.Zone.CenterLng
            })
            .ToListAsync(ct);
        var couriers = await db.Couriers.Include(c => c.Hub).Where(c => c.IsActive).ToListAsync(ct);

        foreach (var courier in couriers)
        {
            var job = active.FirstOrDefault(a => a.CourierId == courier.CourierId);
            GeoPoint? spot = null;
            if (job is not null)
            {
                var dest = new GeoPoint((double)job.Lat, (double)job.Lng);
                var start = zones
                    .Select(z => new GeoPoint((double)z.CenterLat + 0.002, (double)z.CenterLng + 0.002))
                    .Select(p => (Point: p, Km: GeoPoint.DistanceKm(p, dest)))
                    .Where(x => x.Km is >= 3 and <= 8)
                    .OrderBy(x => Math.Abs(x.Km - 5))
                    .Select(x => (GeoPoint?)x.Point)
                    .FirstOrDefault();
                spot = start ?? new GeoPoint(dest.Lat + 0.04, dest.Lng);
                if (courier.Status is not ("Offline" or "OnBreak")) courier.Status = "Busy";
            }
            else
            {
                if (courier.Hub is { } hub) spot = new GeoPoint((double)hub.Lat + 0.001 * courier.CourierId, (double)hub.Lng);
                if (courier.Status == "Busy") courier.Status = "Available";
            }

            if (spot is { } p)
            {
                db.CourierLocations.Add(new CourierLocation
                {
                    CourierId = courier.CourierId,
                    Lat = Math.Round((decimal)p.Lat, 6),
                    Lng = Math.Round((decimal)p.Lng, 6),
                    SpeedKmh = job is null ? 0 : 25,
                    RecordedAt = now
                });
            }
        }
    }
}
