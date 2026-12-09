using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Couriers;

public sealed record PlannedStop(int StopOrder, int DeliveryId, string OrderNo, string ZoneName, double LegKm, DateTime PlannedArrival);

public sealed record RoutePlanResult(int RoutePlanId, decimal TotalDistanceKm, int EstimatedMinutes, IReadOnlyList<PlannedStop> Stops);

/// <summary>Kuryenin birden fazla aktif teslimatı varsa durak sırası (RoutePlans + RouteStops).</summary>
public interface IRoutePlanner
{
    /// <summary>≥2 aktif teslimatta en yakın komşu sırasıyla bugünün planını yazar; aksi halde açık planı kapatır ve null döner.</summary>
    Task<RoutePlanResult?> PlanAsync(int courierId, CancellationToken ct);
    /// <summary>Bugünün açık planı (yeniden hesaplamadan).</summary>
    Task<RoutePlanResult?> CurrentAsync(int courierId, CancellationToken ct);
    /// <summary>Giriş yapmış kuryenin (Couriers.UserId) planını yeniler; kurye kaydı yoksa null.</summary>
    Task<RoutePlanResult?> PlanForUserAsync(string userId, CancellationToken ct);
}

/// <summary>
/// En yakın komşu sezgiseli: kuryenin son konumundan (yoksa merkezinden) başlayıp her adımda en yakın teslimat adresine gider.
/// Yol mesafesi kuş uçuşu × 1,3; süre araç tipinin ortalama hızı (yoksa 25 km/sa) + durak başına 3 dk.
/// Optimal değildir (gezgin satıcı problemi), ama 2-6 durakta hızlı ve açıklanabilir.
/// </summary>
public sealed class RoutePlanner(KuryeOpsDbContext db, TimeProvider clock) : IRoutePlanner
{
    private const double RoadFactor = 1.3;
    private const double DefaultSpeedKmh = 25;
    private const int MinutesPerStop = 3;

    public async Task<RoutePlanResult?> PlanAsync(int courierId, CancellationToken ct)
    {
        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var open = await db.RoutePlans.Include(p => p.RouteStops)
            .Where(p => p.CourierId == courierId && p.PlanDate == today && p.Status != "Completed")
            .OrderByDescending(p => p.RoutePlanId).ToListAsync(ct);

        var targets = await db.Deliveries.AsNoTracking()
            .Where(d => d.CourierId == courierId && DeliveryStatuses.Active.Contains(d.Status))
            .Select(d => new { d.DeliveryId, d.Order.OrderNo, Zone = d.Order.DeliveryAddress.Zone.ZoneName, d.Order.DeliveryAddress.Lat, d.Order.DeliveryAddress.Lng })
            .ToListAsync(ct);

        if (targets.Count < 2)
        {
            foreach (var p in open) p.Status = "Completed";
            if (open.Count > 0) await db.SaveChangesAsync(ct);
            return null;
        }

        var courier = await db.Couriers.AsNoTracking().Where(c => c.CourierId == courierId)
            .Select(c => new
            {
                Speed = c.Vehicle == null ? (decimal?)null : c.Vehicle.VehicleType.AvgSpeedKmh,
                Hub = c.Hub == null ? null : new { c.Hub.Lat, c.Hub.Lng },
                Last = c.CourierLocations.OrderByDescending(l => l.RecordedAt).Select(l => new { l.Lat, l.Lng }).FirstOrDefault()
            }).SingleAsync(ct);
        var speed = courier.Speed is > 0 ? (double)courier.Speed.Value : DefaultSpeedKmh;

        var located = targets.Where(t => t.Lat is not null && t.Lng is not null)
            .Select(t => (t.DeliveryId, t.OrderNo, t.Zone, Point: new GeoPoint((double)t.Lat!.Value, (double)t.Lng!.Value))).ToList();
        var unlocated = targets.Where(t => t.Lat is null || t.Lng is null).OrderBy(t => t.DeliveryId).ToList();

        GeoPoint? position = courier.Last is { } l ? new GeoPoint((double)l.Lat, (double)l.Lng)
            : courier.Hub is { } h ? new GeoPoint((double)h.Lat, (double)h.Lng)
            : null;

        var stops = new List<PlannedStop>();
        double total = 0, minutes = 0;
        while (located.Count > 0)
        {
            var from = position ?? located[0].Point;
            var next = located.MinBy(t => GeoPoint.DistanceKm(from, t.Point));
            var leg = GeoPoint.DistanceKm(from, next.Point) * RoadFactor;
            total += leg;
            minutes += leg / speed * 60 + MinutesPerStop;
            stops.Add(new PlannedStop(stops.Count + 1, next.DeliveryId, next.OrderNo, next.Zone, Math.Round(leg, 2), now.AddMinutes(Math.Round(minutes))));
            position = next.Point;
            located.Remove(next);
        }
        foreach (var t in unlocated)
        {
            minutes += MinutesPerStop;
            stops.Add(new PlannedStop(stops.Count + 1, t.DeliveryId, t.OrderNo, t.Zone, 0, now.AddMinutes(Math.Round(minutes))));
        }

        var plan = open.FirstOrDefault();
        foreach (var extra in open.Skip(1)) extra.Status = "Completed";
        if (plan is null)
        {
            plan = new RoutePlan { CourierId = courierId, PlanDate = today };
            db.RoutePlans.Add(plan);
        }
        else
        {
            db.RouteStops.RemoveRange(plan.RouteStops);
            plan.RouteStops.Clear();
        }
        plan.Status = "Active";
        plan.TotalDistanceKm = Math.Round((decimal)total, 2);
        plan.EstimatedMinutes = (int)Math.Ceiling(minutes);
        foreach (var s in stops)
            plan.RouteStops.Add(new RouteStop { DeliveryId = s.DeliveryId, StopOrder = s.StopOrder, PlannedArrival = s.PlannedArrival });
        await db.SaveChangesAsync(ct);

        return new RoutePlanResult(plan.RoutePlanId, plan.TotalDistanceKm.Value, plan.EstimatedMinutes.Value, stops);
    }

    public async Task<RoutePlanResult?> PlanForUserAsync(string userId, CancellationToken ct)
    {
        var id = await db.Couriers.AsNoTracking().Where(c => c.UserId == userId && c.IsActive).Select(c => (int?)c.CourierId).FirstOrDefaultAsync(ct);
        return id is int c ? await PlanAsync(c, ct) : null;
    }

    public async Task<RoutePlanResult?> CurrentAsync(int courierId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var plan = await db.RoutePlans.AsNoTracking()
            .Where(p => p.CourierId == courierId && p.PlanDate == today && p.Status == "Active")
            .OrderByDescending(p => p.RoutePlanId)
            .Select(p => new
            {
                p.RoutePlanId, p.TotalDistanceKm, p.EstimatedMinutes,
                Stops = p.RouteStops.OrderBy(s => s.StopOrder).Select(s => new
                {
                    s.StopOrder, s.DeliveryId, s.Delivery.Order.OrderNo, Zone = s.Delivery.Order.DeliveryAddress.Zone.ZoneName, s.PlannedArrival
                }).ToList()
            }).FirstOrDefaultAsync(ct);
        return plan is null ? null : new RoutePlanResult(plan.RoutePlanId, plan.TotalDistanceKm ?? 0, plan.EstimatedMinutes ?? 0,
            plan.Stops.Select(s => new PlannedStop(s.StopOrder, s.DeliveryId, s.OrderNo, s.Zone, 0, s.PlannedArrival ?? DateTime.MinValue)).ToList());
    }
}
