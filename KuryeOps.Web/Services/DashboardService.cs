using KuryeOps.Web.Services.Sla;
using System.Globalization;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Dashboard;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Demo;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services;

/// <summary>Operasyon panelinin (/Dashboard) okuduğu verileri hazırlar.</summary>
public interface IDashboardService
{
    Task<OverviewDto> GetOverviewAsync(double hour, CancellationToken ct = default);
    Task<DeliveryDetailDto?> GetDeliveryAsync(int deliveryId, double hour, CancellationToken ct = default);
    Task<RouteDto?> GetRouteAsync(int deliveryId, CancellationToken ct = default);
    Task<IReadOnlyList<TimelineEventDto>> GetTimelineAsync(CancellationToken ct = default);

    /// <summary>Sunucu saatine göre günün saati (ör. 14:30 → 14,5).</summary>
    double CurrentHour();
}

public sealed class DashboardService(
    KuryeOpsDbContext db,
    ITrafficService traffic,
    IRouteService routes,
    TimeProvider clock,
    CourierSimulationOptions demo) : IDashboardService
{
    /// <summary>Kuş uçuşu mesafeyi yol mesafesine yaklaştıran katsayı (şehir içi ortalama sapma).</summary>
    public const double RoadDetourFactor = 1.3;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // Veritabanındaki tarihler SysDateTime() ile (sunucunun yerel saati) yazıldığı için burada da yerel saat kullanılır.
    private DateTime Now => TrTime.Now(clock);

    public double CurrentHour() => Now.Hour + Now.Minute / 60.0;

    public async Task<OverviewDto> GetOverviewAsync(double hour, CancellationToken ct = default)
    {
        var now = Now;
        var factors = await traffic.GetFactorsAsync(hour, ct);
        var loads = await LoadsAsync(ct);
        var locations = await LatestLocationsAsync(ct);
        var rows = await ActiveRows().OrderBy(r => r.PromisedAt ?? r.CreatedAt).ToListAsync(ct);

        var deliveries = rows.Select(r => BuildItem(r, loads, locations, factors, now)).ToList();

        var couriers = loads.Values
            .OrderBy(l => l.FullName, StringComparer.Create(Tr, false))
            .Select(l =>
            {
                locations.TryGetValue(l.CourierId, out var loc);
                return new CourierMarkerDto(l.CourierId, l.FullName, Initials(l.FullName), l.Status,
                    l.ActiveDeliveries ?? 0, l.MaxActiveOrders,
                    loc is null ? null : new LatLngDto((double)loc.Lat, (double)loc.Lng),
                    loc?.SpeedKmh is { } s ? (double)s : null, loc?.RecordedAt);
            })
            .ToList();

        var hubs = await db.Hubs.AsNoTracking().Where(h => h.IsActive).OrderBy(h => h.HubId)
            .Select(h => new HubDto(h.HubId, h.HubName, new LatLngDto((double)h.Lat, (double)h.Lng)))
            .ToListAsync(ct);

        var zones = (await db.Zones.AsNoTracking().Where(z => z.IsActive).OrderBy(z => z.ZoneId)
                .Select(z => new { z.ZoneId, z.ZoneName, z.CenterLat, z.CenterLng })
                .ToListAsync(ct))
            .Select(z =>
            {
                var f = factors.GetValueOrDefault(z.ZoneId, 1m);
                return new ZoneTrafficDto(z.ZoneId, z.ZoneName, new LatLngDto((double)z.CenterLat, (double)z.CenterLng),
                    f, TrafficService.LevelOf(f).ToString());
            })
            .ToList();

        var since = DateOnly.FromDateTime(now).AddDays(-6);
        var stats = await db.VwDailyDeliveryStats.AsNoTracking()
            .Where(s => s.StatDate >= since)
            .Select(s => new { s.DeliveredCount, s.OnTimeCount })
            .ToListAsync(ct);
        var delivered = stats.Sum(s => s.DeliveredCount ?? 0);
        var onTime = stats.Sum(s => s.OnTimeCount ?? 0);

        var summary = new SummaryDto(
            deliveries.Count,
            deliveries.Count(d => d.Sla.State != SlaStates.OnTime),
            loads.Values.Count(l => l.Status == "Available"),
            delivered == 0 ? null : Math.Round(onTime * 100m / delivered, 1),
            delivered);

        return new OverviewDto(hour, now, summary, deliveries, couriers, hubs, zones);
    }

    public async Task<DeliveryDetailDto?> GetDeliveryAsync(int deliveryId, double hour, CancellationToken ct = default)
    {
        var row = await ActiveRows().FirstOrDefaultAsync(r => r.DeliveryId == deliveryId, ct);
        if (row is null) return null;

        var factors = new Dictionary<int, decimal> { [row.ZoneId] = await traffic.GetFactorAsync(row.ZoneId, hour, ct) };
        var loads = await LoadsAsync(ct);
        var locations = await LatestLocationsAsync(ct);
        var item = BuildItem(row, loads, locations, factors, Now);

        var events = await db.DeliveryEvents.AsNoTracking()
            .Where(e => e.DeliveryId == deliveryId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.DeliveryEventId)
            .Select(e => new { e.CreatedAt, e.OldStatus, e.NewStatus, e.Note, e.CreatedBy })
            .ToListAsync(ct);

        var rowsOut = new List<DetailRowDto>
        {
            new("Kalan mesafe", item.Eta.DistanceKm.ToString("0.0", Tr) + " km"),
            new("Araç", row.VehicleName ?? "Atanmamış"),
            new("Yük", row.WeightKg.ToString("0.##", Tr) + " kg · " + row.SlaName),
            new("Müşteri", row.CustomerName),
            new("Bölge", row.ZoneName),
            new("Söz verilen", item.Sla.PromisedAt.ToString("HH:mm", Tr)),
            new("Trafik katsayısı", "×" + item.Eta.TrafficFactor.ToString("0.00", Tr))
        };

        return new DeliveryDetailDto(item, row.AddressLine, row.VehicleName, rowsOut,
            events.Select(e => new DeliveryEventDto(e.CreatedAt, e.OldStatus, e.NewStatus,
                DeliveryStatuses.DisplayName(e.NewStatus), e.Note, e.CreatedBy)).ToList());
    }

    public async Task<RouteDto?> GetRouteAsync(int deliveryId, CancellationToken ct = default)
    {
        var row = await ActiveRows().FirstOrDefaultAsync(r => r.DeliveryId == deliveryId, ct);
        if (row is null) return null;

        var locations = await LatestLocationsAsync(ct);
        var waypoints = Waypoints(row, locations);
        if (waypoints.Count < 2) return new RouteDto(deliveryId, OsrmRouteService.SourceFallback, 0, []);

        var route = await routes.GetRouteAsync(waypoints, ct);
        return new RouteDto(deliveryId, route.Source, Math.Round(route.DistanceKm, 2),
            route.Points.Select(p => new[] { Math.Round(p.Lat, 6), Math.Round(p.Lng, 6) }).ToList());
    }

    public async Task<IReadOnlyList<TimelineEventDto>> GetTimelineAsync(CancellationToken ct = default)
    {
        var today = Now.Date;
        var events = await db.DeliveryEvents.AsNoTracking()
            .Where(e => e.CreatedAt >= today)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.DeliveryEventId)
            // Yemek siparişi YM- numarası ve yemek diliyle; "Paketlendi" ara satırı yemekte gösterilmez.
            .Select(e => new { e.DeliveryId, OrderNo = e.Delivery.Order.FoodOrder != null ? e.Delivery.Order.FoodOrder.TrackingNo : e.Delivery.Order.OrderNo,
                Food = e.Delivery.Order.FoodOrder != null, e.CreatedAt, e.NewStatus })
            .ToListAsync(ct);

        return events.Where(e => !(e.Food && e.NewStatus == DeliveryStatuses.Packed)).Select(e => new TimelineEventDto(
                e.DeliveryId, e.OrderNo, e.CreatedAt,
                Math.Round(e.CreatedAt.TimeOfDay.TotalHours, 3),
                e.NewStatus,
                e.OrderNo + " · " + (e.Food ? Food.FoodDisplay.StatusLabel(Food.FoodDisplay.Notes, e.NewStatus) : DeliveryStatuses.DisplayName(e.NewStatus)).ToLower(Tr),
                e.NewStatus is DeliveryStatuses.Failed or DeliveryStatuses.Cancelled))
            .ToList();
    }

    // ---------------------------------------------------------------- yardımcılar

    // Üye atamalı sınıf: EF, Select'ten sonra gelen Where/OrderBy'ı bu biçimde SQL'e çevirebilir.
    private sealed class ActiveRow
    {
        public int DeliveryId { get; init; }
        public string Status { get; init; } = "";
        public int CourierId { get; init; }
        public string CourierName { get; init; } = "";
        public decimal? SpeedKmh { get; init; }
        public string? VehicleName { get; init; }
        public string OrderNo { get; init; } = "";
        public bool IsFood { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? PromisedAt { get; init; }
        public decimal WeightKg { get; init; }
        public decimal OrderDistanceKm { get; init; }
        public int SlaTarget { get; init; }
        public int SlaWarn { get; init; }
        public string SlaName { get; init; } = "";
        public string CustomerName { get; init; } = "";
        public int ZoneId { get; init; }
        public string ZoneName { get; init; } = "";
        public string AddressLine { get; init; } = "";
        public decimal? DestLat { get; init; }
        public decimal? DestLng { get; init; }
        public decimal ZoneLat { get; init; }
        public decimal ZoneLng { get; init; }
        public decimal? HubLat { get; init; }
        public decimal? HubLng { get; init; }
    }

    private IQueryable<ActiveRow> ActiveRows() =>
        db.Deliveries.AsNoTracking()
            // Aktif aşamalarda kurye zorunludur (CK_Deliveries_Courier); yine de null'lar süzülür.
            .Where(d => DeliveryStatuses.Active.Contains(d.Status) && d.CourierId != null)
            .Select(d => new ActiveRow
            {
                DeliveryId = d.DeliveryId,
                Status = d.Status,
                CourierId = d.CourierId!.Value,
                CourierName = d.Courier!.FullName,
                SpeedKmh = d.Courier.Vehicle != null ? (decimal?)d.Courier.Vehicle.VehicleType.AvgSpeedKmh : null,
                VehicleName = d.Courier.Vehicle != null ? d.Courier.Vehicle.VehicleType.TypeName + " · " + d.Courier.Vehicle.PlateNo : null,
                OrderNo = d.Order.FoodOrder != null ? d.Order.FoodOrder.TrackingNo : d.Order.OrderNo,
                IsFood = d.Order.FoodOrder != null,
                CreatedAt = d.Order.CreatedAt,
                PromisedAt = d.Order.PromisedAt,
                WeightKg = d.Order.WeightKg,
                OrderDistanceKm = d.Order.DistanceKm,
                SlaTarget = d.Order.SlaPolicy.TargetMinutes,
                SlaWarn = d.Order.SlaPolicy.WarnMinutes,
                SlaName = d.Order.SlaPolicy.PolicyName,
                CustomerName = d.Order.Customer.FullName,
                ZoneId = d.Order.DeliveryAddress.ZoneId,
                ZoneName = d.Order.DeliveryAddress.Zone.ZoneName,
                AddressLine = d.Order.DeliveryAddress.AddressLine,
                DestLat = d.Order.DeliveryAddress.Lat,
                DestLng = d.Order.DeliveryAddress.Lng,
                ZoneLat = d.Order.DeliveryAddress.Zone.CenterLat,
                ZoneLng = d.Order.DeliveryAddress.Zone.CenterLng,
                HubLat = d.Order.Hub != null ? (decimal?)d.Order.Hub.Lat : null,
                HubLng = d.Order.Hub != null ? (decimal?)d.Order.Hub.Lng : null
            });

    private async Task<Dictionary<int, VwCourierLoad>> LoadsAsync(CancellationToken ct) =>
        (await db.VwCourierLoads.AsNoTracking().ToListAsync(ct)).ToDictionary(l => l.CourierId);

    private async Task<Dictionary<int, CourierLocation>> LatestLocationsAsync(CancellationToken ct) =>
        (await db.CourierLocations.AsNoTracking()
            .GroupBy(l => l.CourierId)
            .Select(g => g.OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId).First())
            .ToListAsync(ct))
        .ToDictionary(l => l.CourierId);

    private static GeoPoint Destination(ActiveRow r) =>
        r is { DestLat: { } lat, DestLng: { } lng }
            ? new GeoPoint((double)lat, (double)lng)
            : new GeoPoint((double)r.ZoneLat, (double)r.ZoneLng);

    /// <summary>Henüz paketi almamış kurye önce dağıtım merkezine uğrar; sonra teslimat adresine gider.</summary>
    private static GeoPoint? Pickup(ActiveRow r) =>
        r.Status == DeliveryStatuses.Assigned && r is { HubLat: { } lat, HubLng: { } lng }
            ? new GeoPoint((double)lat, (double)lng)
            : null;

    private static List<GeoPoint> Waypoints(ActiveRow r, IReadOnlyDictionary<int, CourierLocation> locations)
    {
        var points = new List<GeoPoint>(3);
        if (locations.TryGetValue(r.CourierId, out var loc)) points.Add(new GeoPoint((double)loc.Lat, (double)loc.Lng));
        if (Pickup(r) is { } pickup) points.Add(pickup);
        points.Add(Destination(r));
        return points;
    }

    private DeliveryItemDto BuildItem(
        ActiveRow r,
        IReadOnlyDictionary<int, VwCourierLoad> loads,
        IReadOnlyDictionary<int, CourierLocation> locations,
        IReadOnlyDictionary<int, decimal> factors,
        DateTime now)
    {
        var waypoints = Waypoints(r, locations);
        // Kuryenin konumu bilinmiyorsa siparişte kayıtlı mesafe kullanılır.
        var distanceKm = waypoints.Count >= 2
            ? GeoPoint.PathKm(waypoints) * RoadDetourFactor
            : (double)r.OrderDistanceKm;

        var factor = factors.GetValueOrDefault(r.ZoneId, 1m);
        var est = traffic.Estimate(distanceKm, (double)(r.SpeedKmh ?? (decimal)TrafficService.DefaultSpeedKmh), factor);
        // Canlı simülasyon kuryeyi hızlandırdığı için ekrandaki süreler aynı katsayıyla kısaltılır (takip sayfasıyla tutarlı).
        var baseMinutes = demo.ScaleEta(est.BaseMinutes);
        var totalMinutes = demo.ScaleEta(est.TotalMinutes);
        var arrival = now.AddMinutes(totalMinutes);

        var promised = r.PromisedAt ?? r.CreatedAt.AddMinutes(r.SlaTarget);
        var state = SlaEvaluator.ToState(SlaEvaluator.Evaluate(now, r.CreatedAt, promised, arrival, r.SlaWarn));

        loads.TryGetValue(r.CourierId, out var load);
        locations.TryGetValue(r.CourierId, out var loc);
        var pickup = Pickup(r);
        var dest = Destination(r);

        return new DeliveryItemDto(
            r.DeliveryId, r.OrderNo, r.Status, r.IsFood ? Food.FoodDisplay.StatusLabel(Food.FoodDisplay.Notes, r.Status) : DeliveryStatuses.DisplayName(r.Status),
            r.CourierId, r.CourierName, Initials(r.CourierName),
            load?.ActiveDeliveries ?? 0, load?.MaxActiveOrders ?? 0,
            r.ZoneName, r.CustomerName,
            loc is null ? null : new LatLngDto((double)loc.Lat, (double)loc.Lng),
            pickup is { } p ? new LatLngDto(p.Lat, p.Lng) : null,
            new LatLngDto(dest.Lat, dest.Lng),
            new EtaDto(Math.Round(est.DistanceKm, 1), est.SpeedKmh, est.Factor, est.Level.ToString(),
                baseMinutes, totalMinutes, Math.Max(0, totalMinutes - baseMinutes), arrival),
            new SlaDto(state, r.SlaName, promised, (int)Math.Round((promised - now).TotalMinutes)));
    }

    private static string Initials(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpper(Tr),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpper(Tr)
        };
    }
}
