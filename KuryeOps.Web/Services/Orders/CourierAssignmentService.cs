using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Orders;

/// <summary>
/// Aday: aktif, siparişin bölgesini kapsayan (CourierZones), şu an vardiyada (CourierShifts),
/// kapasitesi dolmamış kurye. Sıralama: en düşük yük, sonra son konumu alım noktasına en yakın olan.
/// </summary>
public sealed class CourierAssignmentService(KuryeOpsDbContext db, TimeProvider clock) : ICourierAssignmentService
{
    /// <summary>Atanamaz durumdaki kuryeler (Couriers.Status).</summary>
    private static readonly string[] Unavailable = ["Offline", "OnBreak"];

    public async Task<int?> AssignAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.OrderId == orderId)
            .Select(o => new
            {
                o.OrderId,
                StatusCode = o.OrderStatus.Code,
                o.DeliveryAddress.ZoneId,
                DestLat = o.DeliveryAddress.Lat ?? o.DeliveryAddress.Zone.CenterLat,
                DestLng = o.DeliveryAddress.Lng ?? o.DeliveryAddress.Zone.CenterLng,
                HubLat = o.Hub != null ? (decimal?)o.Hub.Lat : null,
                HubLng = o.Hub != null ? (decimal?)o.Hub.Lng : null
            })
            .FirstOrDefaultAsync(ct);
        if (order is null) return null;

        var delivery = await db.Deliveries.Where(d => d.OrderId == orderId)
            .OrderByDescending(d => d.DeliveryId).FirstOrDefaultAsync(ct);
        if (delivery?.CourierId is { } already) return already;

        var now = TrTime.Now(clock);
        var today = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);

        // Bölgeyi kapsayan, bugün vardiyası olan aktif kuryeler. Vardiya saati kontrolü bellekte
        // yapılır (gece yarısını geçen vardiya: başlangıç > bitiş).
        var candidates = await db.Couriers.AsNoTracking()
            .Where(c => c.IsActive && !Unavailable.Contains(c.Status) && c.Zones.Any(z => z.ZoneId == order.ZoneId))
            .Select(c => new
            {
                c.CourierId,
                c.MaxActiveOrders,
                Shifts = c.CourierShifts.Where(s => s.ShiftDate == today)
                    .Select(s => new { s.Shift.StartTime, s.Shift.EndTime }).ToList(),
                // vw_CourierLoad ile aynı tanım: Assigned, PickedUp, OnTheWay durumundaki teslimatlar.
                Load = c.Deliveries.Count(d => DeliveryStatuses.Active.Contains(d.Status))
            })
            .ToListAsync(ct);

        var onShift = candidates
            .Where(c => c.Load < c.MaxActiveOrders && c.Shifts.Any(s => InShift(time, s.StartTime, s.EndTime)))
            .ToList();
        if (onShift.Count == 0) return null;

        var ids = onShift.Select(c => c.CourierId).ToList();
        var locations = await db.CourierLocations.AsNoTracking()
            .Where(l => ids.Contains(l.CourierId))
            .GroupBy(l => l.CourierId)
            .Select(g => g.OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId).First())
            .ToListAsync(ct);
        var lastSeen = locations.ToDictionary(l => l.CourierId, l => new GeoPoint((double)l.Lat, (double)l.Lng));

        // Kurye önce paketi almaya gider: alım noktası dağıtım merkezi, yoksa teslimat adresi.
        var pickup = order is { HubLat: { } hl, HubLng: { } hg }
            ? new GeoPoint((double)hl, (double)hg)
            : new GeoPoint((double)order.DestLat, (double)order.DestLng);

        var best = onShift
            .OrderBy(c => c.Load)
            .ThenBy(c => lastSeen.TryGetValue(c.CourierId, out var p) ? GeoPoint.DistanceKm(p, pickup) : double.MaxValue)
            .ThenBy(c => c.CourierId)
            .First();

        if (delivery is null)
        {
            delivery = new Delivery { OrderId = orderId, Status = order.StatusCode };
            db.Deliveries.Add(delivery);
        }
        delivery.CourierId = best.CourierId;

        var courier = await db.Couriers.FindAsync([best.CourierId], ct);
        if (courier is { Status: "Available" }) courier.Status = "Busy";

        await db.SaveChangesAsync(ct);
        return best.CourierId;
    }

    internal static bool InShift(TimeOnly now, TimeOnly start, TimeOnly end) =>
        start <= end ? now >= start && now < end : now >= start || now < end;
}
