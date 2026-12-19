using KuryeOps.Web.Services.Sla;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Tracking;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Couriers;

public sealed class CourierWorkService(
    KuryeOpsDbContext db,
    IOrderStateMachine machine,
    ICourierPresence presence,
    ITrafficService traffic,
    IRouteService routes,
    TimeProvider clock,
    CourierSimulationOptions demo,
    KuryeOps.Web.Services.Realtime.IRealtimePublisher? realtime = null,
    KuryeOps.Web.Services.Food.FoodOptions? foodOptions = null) : ICourierWorkService
{
    private KuryeOps.Web.Services.Food.FoodLiveService Live => new(db, clock, foodOptions, demo);

    internal const string NotFound = "Teslimat bulunamadı.";
    internal const string ReasonRequired = "Teslim edilemedi için bir neden seçin.";

    /// <summary>Kurye düğmelerinin etiketleri (birinci tekil şahıs, tek dokunuş).</summary>
    private static readonly Dictionary<string, string> ActionLabels = new()
    {
        [DeliveryStatuses.PickedUp] = "Teslim aldım",
        [DeliveryStatuses.OnTheWay] = "Yola çıktım",
        [DeliveryStatuses.Delivered] = "Teslim ettim"
    };

    private DateTime Now()
    {
        var now = TrTime.Now(clock);
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    public async Task<IReadOnlyList<CourierDeliveryVm>> ListMineAsync(string userId, CancellationToken ct = default)
    {
        var courier = await CourierAsync(userId, ct);
        if (courier is null) return [];

        var rows = await Rows(courier.CourierId).OrderBy(r => r.PromisedAt).ThenBy(r => r.DeliveryId).ToListAsync(ct);
        var position = await PositionAsync(courier.CourierId, ct);
        var list = new List<CourierDeliveryVm>(rows.Count);
        foreach (var r in rows) list.Add(await SummaryAsync(r, position, ct));
        return list;
    }

    public async Task<CourierDeliveryDetailVm?> GetMineAsync(string userId, int deliveryId, CancellationToken ct = default)
    {
        var courier = await CourierAsync(userId, ct);
        if (courier is null) return null;

        var row = await Rows(courier.CourierId).FirstOrDefaultAsync(r => r.DeliveryId == deliveryId, ct);
        if (row is null) return null;

        var position = await PositionAsync(courier.CourierId, ct);
        var summary = await SummaryAsync(row, position, ct);
        var destination = Destination(row);
        var pickup = Pickup(row);

        // Yemek: takip sayfasıyla aynı işaretler (restoran, teslimat adresi, kurye) ve yalnızca geçerli bacak, düz çizgi.
        var foodLive = row.FoodNo is null ? null : await Live.ForOrderAsync(row.OrderId, ct);
        if (foodLive is not null)
        {
            double[] P(GeoPoint g) => [Math.Round(g.Lat, 5), Math.Round(g.Lng, 5)];
            var (foodNext, foodFail, foodReasons, foodEvents) = await ActionsAsync(row, deliveryId, ct);
            return new CourierDeliveryDetailVm(
                summary, row.MerchantName, row.RestaurantName, P(foodLive.Restaurant), P(foodLive.Customer),
                foodLive.Courier is { } fc ? P(fc) : null,
                foodLive.Leg?.Select(P).ToList() ?? [], foodNext, foodFail, foodReasons, foodEvents, IsFood: true);
        }

        // Rota: teslim almadan önce depo üzerinden, sonra doğrudan adrese.
        var waypoints = new List<GeoPoint>();
        if (position is { } p) waypoints.Add(p);
        if (pickup is { } h) waypoints.Add(h);
        waypoints.Add(destination);
        IReadOnlyList<double[]> route = [];
        if (waypoints.Count >= 2)
        {
            var r = await routes.GetRouteAsync(waypoints, ct);
            route = r.Points.Select(x => new[] { Math.Round(x.Lat, 5), Math.Round(x.Lng, 5) }).ToList();
        }

        var (next, canFail, reasons, events) = await ActionsAsync(row, deliveryId, ct);
        return new CourierDeliveryDetailVm(
            summary, row.MerchantName, pickup is null ? null : row.HubName,
            pickup is { } pk ? [pk.Lat, pk.Lng] : null,
            [destination.Lat, destination.Lng],
            position is { } pos ? [pos.Lat, pos.Lng] : null,
            route, next, canFail, reasons, events);
    }

    private async Task<(CourierAction? Next, bool CanFail, IReadOnlyList<FailureReasonOption> Reasons, IReadOnlyList<CourierEventVm> Events)> ActionsAsync(
        Row row, int deliveryId, CancellationToken ct)
    {
        var allowed = await machine.AllowedNextAsync(row.OrderId, Roles.Courier, ct);
        var next = allowed.Where(ActionLabels.ContainsKey).Select(c => new CourierAction(c, ActionLabels[c])).FirstOrDefault();
        var canFail = allowed.Contains(DeliveryStatuses.Failed);
        IReadOnlyList<FailureReasonOption> reasons = canFail
            ? await db.FailureReasons.AsNoTracking().OrderBy(f => f.ReasonName).Select(f => new FailureReasonOption(f.FailureReasonId, f.ReasonName)).ToListAsync(ct)
            : [];
        var events = await db.DeliveryEvents.AsNoTracking()
            .Where(e => e.DeliveryId == deliveryId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.DeliveryEventId)
            .Select(e => new { e.CreatedAt, e.NewStatus, e.OldStatus, e.Note })
            .ToListAsync(ct);
        return (next, canFail, reasons,
            events.Select(e => new CourierEventVm(e.CreatedAt, DeliveryStatuses.DisplayName(e.NewStatus), e.Note, e.NewStatus, e.OldStatus)).ToList());
    }

    public async Task<TransitionResult> AdvanceAsync(string userId, int deliveryId, string toStatusCode, string? failureReasonCode, string? note,
        CancellationToken ct = default)
    {
        var courier = await CourierAsync(userId, ct);
        var delivery = courier is null ? null : await db.Deliveries.AsNoTracking()
            .Where(d => d.DeliveryId == deliveryId && d.CourierId == courier.CourierId && DeliveryStatuses.Active.Contains(d.Status))
            .Select(d => new { d.DeliveryId, d.OrderId })
            .FirstOrDefaultAsync(ct);
        if (courier is null || delivery is null) return TransitionResult.Fail(NotFound);

        var failing = string.Equals(toStatusCode, DeliveryStatuses.Failed, StringComparison.OrdinalIgnoreCase);
        string? reasonName = null;
        int reasonId = 0;
        if (failing)
        {
            if (!int.TryParse(failureReasonCode, out reasonId)) return TransitionResult.Fail(ReasonRequired);
            reasonName = await db.FailureReasons.Where(f => f.FailureReasonId == reasonId).Select(f => f.ReasonName).FirstOrDefaultAsync(ct);
            if (reasonName is null) return TransitionResult.Fail(ReasonRequired);
        }

        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var eventNote = failing ? (text is null ? reasonName : $"{reasonName}: {text}") : text;
        var result = await machine.TransitionAsync(delivery.OrderId, toStatusCode, Roles.Courier, $"{courier.FullName} (kurye)", eventNote, ct);
        if (!result.Ok) return result;

        if (failing)
        {
            var row = await db.Deliveries.FirstAsync(d => d.DeliveryId == delivery.DeliveryId, ct);
            row.FailureReasonId = reasonId;
            row.Note = text is null ? null : text[..Math.Min(text.Length, 300)];
            await db.SaveChangesAsync(ct);
        }
        if (result.NewStatusCode is DeliveryStatuses.Delivered or DeliveryStatuses.Failed)
            await FreeIfIdleAsync(courier.CourierId, ct);
        return result;
    }

    public async Task<bool> IsFoodCourierAsync(string userId, CancellationToken ct = default) =>
        await CourierAsync(userId, ct) is { } c && await db.FoodCouriers.AnyAsync(f => f.CourierId == c.CourierId, ct);

    public async Task<bool> ReportLocationAsync(string userId, double lat, double lng, CancellationToken ct = default)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lng) || lat is < -90 or > 90 || lng is < -180 or > 180) return false;
        var courier = await CourierAsync(userId, ct);
        if (courier is null) return false;
        // Yemek kuryesinin konumu duruma göre hesaplanır (FoodLiveService); cihazdan gelen konum kaydedilmez, yok sayılır.
        if (await db.FoodCouriers.AnyAsync(f => f.CourierId == courier.CourierId, ct)) return true;

        var now = Now();
        db.CourierLocations.Add(new Models.Entities.CourierLocation
        {
            CourierId = courier.CourierId,
            Lat = Math.Round((decimal)lat, 6),
            Lng = Math.Round((decimal)lng, 6),
            RecordedAt = now
        });
        await db.SaveChangesAsync(ct);
        presence.MarkRealDevice(courier.CourierId, now);
        if (realtime is not null)
        {
            var tokens = await db.Deliveries.AsNoTracking()
                .Where(d => d.CourierId == courier.CourierId && (d.Status == DeliveryStatuses.PickedUp || d.Status == DeliveryStatuses.OnTheWay))
                .Select(d => d.Order.TrackingToken).ToListAsync(ct);
            await realtime.CourierMovedAsync(courier.CourierId, tokens, ct);
        }
        return true;
    }

    // ---------------------------------------------------------------- yardımcılar

    private sealed record CourierRef(int CourierId, string FullName);

    private Task<CourierRef?> CourierAsync(string userId, CancellationToken ct) =>
        db.Couriers.AsNoTracking()
            .Where(c => c.UserId == userId && c.IsActive)
            .Select(c => new CourierRef(c.CourierId, c.FullName))
            .FirstOrDefaultAsync(ct);

    private sealed class Row
    {
        public int DeliveryId { get; init; }
        public int OrderId { get; init; }
        public string OrderNo { get; init; } = "";
        public string Status { get; init; } = "";
        public string CustomerName { get; init; } = "";
        public int ZoneId { get; init; }
        public string ZoneName { get; init; } = "";
        public string AddressLine { get; init; } = "";
        public decimal Lat { get; init; }
        public decimal Lng { get; init; }
        public string? MerchantName { get; init; }
        public string? HubName { get; init; }
        public decimal? HubLat { get; init; }
        public decimal? HubLng { get; init; }
        public decimal? SpeedKmh { get; init; }
        public DateTime? PromisedAt { get; init; }
        public string? FoodNo { get; init; }
        public string? RestaurantName { get; init; }
        public string? RestaurantAddress { get; init; }
        public decimal? RestLat { get; init; }
        public decimal? RestLng { get; init; }
        public int? PrepMinutes { get; init; }
        public string? FoodPhone { get; init; }
    }

    private IQueryable<Row> Rows(int courierId) => db.Deliveries.AsNoTracking()
        .Where(d => d.CourierId == courierId && DeliveryStatuses.Active.Contains(d.Status))
        .Select(d => new Row
        {
            DeliveryId = d.DeliveryId,
            OrderId = d.OrderId,
            OrderNo = d.Order.OrderNo,
            Status = d.Status,
            CustomerName = d.Order.Customer.FullName,
            ZoneId = d.Order.DeliveryAddress.ZoneId,
            ZoneName = d.Order.DeliveryAddress.Zone.ZoneName,
            AddressLine = d.Order.DeliveryAddress.AddressLine,
            Lat = d.Order.DeliveryAddress.Lat ?? d.Order.DeliveryAddress.Zone.CenterLat,
            Lng = d.Order.DeliveryAddress.Lng ?? d.Order.DeliveryAddress.Zone.CenterLng,
            MerchantName = d.Order.Merchant != null ? d.Order.Merchant.MerchantName : null,
            HubName = d.Order.Hub != null ? d.Order.Hub.HubName : null,
            HubLat = d.Order.Hub != null ? (decimal?)d.Order.Hub.Lat : null,
            HubLng = d.Order.Hub != null ? (decimal?)d.Order.Hub.Lng : null,
            SpeedKmh = d.Courier!.Vehicle != null ? (decimal?)d.Courier.Vehicle.VehicleType.AvgSpeedKmh : null,
            PromisedAt = d.Order.PromisedAt,
            FoodNo = d.Order.FoodOrder != null ? d.Order.FoodOrder.TrackingNo : null,
            RestaurantName = d.Order.FoodOrder != null ? d.Order.FoodOrder.Restaurant.RestaurantName : null,
            RestaurantAddress = d.Order.FoodOrder != null
                ? d.Order.FoodOrder.Restaurant.FoodNeighborhood.NeighborhoodName + ", " + d.Order.FoodOrder.Restaurant.FoodNeighborhood.FoodDistrict.DistrictName : null,
            RestLat = d.Order.FoodOrder != null ? (decimal?)d.Order.FoodOrder.Restaurant.Lat : null,
            RestLng = d.Order.FoodOrder != null ? (decimal?)d.Order.FoodOrder.Restaurant.Lng : null,
            PrepMinutes = d.Order.FoodOrder != null ? d.Order.FoodOrder.PrepMinutes : null,
            // Yemek siparişinde kurye müşteriyi arayabilir (madde 19); kargo kartında telefon yok.
            FoodPhone = d.Order.FoodOrder != null ? d.Order.FoodOrder.FoodCustomer.Phone : null
        });

    private static GeoPoint Destination(Row r) => new((double)r.Lat, (double)r.Lng);

    /// <summary>Teslim almadan önce (Assigned) önce alış noktasına gidilir: yemek siparişinde restoran, diğerlerinde depo.</summary>
    private static GeoPoint? Pickup(Row r) =>
        r.Status != DeliveryStatuses.Assigned ? null
        : r is { FoodNo: not null, RestLat: { } flat, RestLng: { } flng } ? new GeoPoint((double)flat, (double)flng)
        : r is { HubLat: { } lat, HubLng: { } lng } ? new GeoPoint((double)lat, (double)lng) : null;

    private async Task<GeoPoint?> PositionAsync(int courierId, CancellationToken ct)
    {
        var loc = await db.CourierLocations.AsNoTracking()
            .Where(l => l.CourierId == courierId)
            .OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId)
            .Select(l => new { l.Lat, l.Lng })
            .FirstOrDefaultAsync(ct);
        return loc is null ? null : new GeoPoint((double)loc.Lat, (double)loc.Lng);
    }

    private async Task<CourierDeliveryVm> SummaryAsync(Row r, GeoPoint? position, CancellationToken ct)
    {
        double? km = null;
        int? eta = null;
        var now = Now();
        // Yemek: kalan yol ve süre takip sayfasıyla aynı hesap (FoodLiveService), trafik ve demo hız çarpanı yok.
        if (r.FoodNo is not null && await Live.ForOrderAsync(r.OrderId, ct) is { } food)
        {
            km = food.RemainingKm is { } rk ? Math.Round(rk, 1) : null;
            eta = food.EtaMinutes;
        }
        else if (position is { } from)
        {
            var points = new List<GeoPoint> { from };
            if (Pickup(r) is { } pickup) points.Add(pickup);
            points.Add(Destination(r));
            km = Math.Round(GeoPoint.PathKm(points) * DashboardService.RoadDetourFactor, 1);
            var factor = await traffic.GetFactorAsync(r.ZoneId, now.Hour + now.Minute / 60.0, ct);
            var est = traffic.Estimate(km.Value, (double)(r.SpeedKmh ?? (decimal)TrafficService.DefaultSpeedKmh), factor);
            eta = demo.ScaleEta(Math.Max(1, est.TotalMinutes));
        }
        return new CourierDeliveryVm(
            r.DeliveryId, r.OrderNo, r.Status, DeliveryStatuses.DisplayName(r.Status),
            TrackingService.ShortName(r.CustomerName), r.ZoneName, r.AddressLine,
            km, eta, r.PromisedAt, Late: r.PromisedAt is { } p && SlaEvaluator.IsOverdue(now, p),
            FoodNo: r.FoodNo, Restaurant: r.RestaurantName, RestaurantAddress: r.RestaurantAddress, PrepMinutes: r.PrepMinutes,
            CustomerPhone: PhoneFormat.Display(r.FoodPhone));
    }

    private async Task FreeIfIdleAsync(int courierId, CancellationToken ct)
    {
        if (await db.Deliveries.AnyAsync(d => d.CourierId == courierId && DeliveryStatuses.Active.Contains(d.Status), ct)) return;
        var c = await db.Couriers.FirstAsync(x => x.CourierId == courierId, ct);
        if (c.Status == "Busy") { c.Status = "Available"; await db.SaveChangesAsync(ct); }
    }
}
