using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Tracking;

/// <summary>
/// /t/{token} sayfasının verisi. Müşterinin hesabı yoktur; erişim yalnızca tahmin edilemez token iledir.
/// Bozuk ve bilinmeyen token aynı sonucu (null) verir, böylece hangi token'ların var olduğu sızmaz.
/// </summary>
public sealed class TrackingService(
    KuryeOpsDbContext db,
    ITrafficService traffic,
    IRouteService routes,
    TimeProvider clock,
    CourierSimulationOptions demo,
    KuryeOps.Web.Services.Site.IPanelText? panelText = null,
    FoodOptions? foodOptions = null) : ITrackingService
{
    private readonly KuryeOps.Web.Services.Site.IPanelText text = panelText ?? new KuryeOps.Web.Services.Site.PanelText();

    private const string DefaultAccent = "#ff7a1a";

    /// <summary>İlerleme çubuğu: Alındı → Hazırlanıyor → Paketlendi → Yolda → Teslim.</summary>
    public const string CourierChangedLabel = "Kurye değişti";
    private static readonly string[] StepLabels = ["Alındı", "Hazırlanıyor", "Paketlendi", "Yolda", "Teslim edildi"];

    private static int? StepOf(string status) => status switch
    {
        DeliveryStatuses.Created => 0,
        DeliveryStatuses.Preparing => 1,
        DeliveryStatuses.Packed or DeliveryStatuses.Assigned => 2,
        DeliveryStatuses.PickedUp or DeliveryStatuses.OnTheWay => 3,
        DeliveryStatuses.Delivered => 4,
        _ => null
    };

    private static readonly string[] Problems = [DeliveryStatuses.Failed, DeliveryStatuses.Cancelled, DeliveryStatuses.Returned];
    private static readonly string[] Moving = [DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay];

    public async Task<TrackingViewModel?> GetAsync(string token, CancellationToken ct, bool includeRoute = false, string lang = "tr")
    {
        if (!TrackingTokens.IsWellFormed(token)) return null;

        var o = await db.Orders.AsNoTracking()
            .Where(x => x.TrackingToken == token)
            .Select(x => new
            {
                x.OrderId,
                x.OrderNo,
                x.PromisedAt,
                Status = x.OrderStatus.Code,
                x.OrderStatus.IsFinal,
                Merchant = x.Merchant != null ? x.Merchant.MerchantName : null,
                Accent = x.Merchant != null && x.Merchant.SectorProfile != null ? x.Merchant.SectorProfile.AccentColor : null,
                x.DeliveryAddress.ZoneId,
                ZoneName = x.DeliveryAddress.Zone.ZoneName,
                Lat = x.DeliveryAddress.Lat ?? x.DeliveryAddress.Zone.CenterLat,
                Lng = x.DeliveryAddress.Lng ?? x.DeliveryAddress.Zone.CenterLng
            })
            .FirstOrDefaultAsync(ct);
        if (o is null) return null;

        var delivery = await db.Deliveries.AsNoTracking()
            .Where(d => d.OrderId == o.OrderId)
            .OrderByDescending(d => d.DeliveryId)
            .Select(d => new
            {
                d.DeliveryId,
                d.CourierId,
                d.DeliveredAt,
                CourierName = d.Courier != null ? d.Courier.FullName : null,
                VehicleType = d.Courier != null && d.Courier.Vehicle != null ? d.Courier.Vehicle.VehicleType.TypeName : null,
                Speed = d.Courier != null && d.Courier.Vehicle != null ? (decimal?)d.Courier.Vehicle.VehicleType.AvgSpeedKmh : null
            })
            .FirstOrDefaultAsync(ct);

        var events = delivery is null ? [] : await db.DeliveryEvents.AsNoTracking()
            .Where(e => e.DeliveryId == delivery.DeliveryId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.DeliveryEventId)
            .Select(e => new { e.CreatedAt, e.NewStatus, e.OldStatus })
            .ToListAsync(ct);

        // Yemek siparişi (Sıcak Sepet): numara, adımlar ve hareketler yemek dilinde (FoodTracking).
        var food = await db.FoodOrders.AsNoTracking().Where(f => f.OrderId == o.OrderId)
            .Select(f => new { f.TrackingNo, f.Status, f.PrepMinutes, f.Restaurant.RestaurantName })
            .FirstOrDefaultAsync(ct);

        var now = TrTime.Now(clock);
        var destination = new GeoPoint((double)o.Lat, (double)o.Lng);

        // İlerleme: olaylardan ulaşılan en ileri adım ve her adıma ilk ulaşılan zaman.
        var reached = events
            .Select(e => (Step: StepOf(e.NewStatus), e.CreatedAt))
            .Where(x => x.Step is not null)
            .GroupBy(x => x.Step!.Value)
            .ToDictionary(g => g.Key, g => g.Min(x => x.CreatedAt));
        var stepIndex = Math.Max(StepOf(o.Status) ?? -1, reached.Count == 0 ? 0 : reached.Keys.Max());
        var steps = StepLabels.Select((label, i) => new TrackingStep(label, reached.TryGetValue(i, out var at) ? at : null)).ToList();

        // Kurye: atandıktan sonra adı ve aracı; yoldayken konumu.
        TrackingCourier? courier = null;
        GeoPoint? position = null;
        int? etaMinutes = null;
        IReadOnlyList<double[]>? route = null;
        string? routeSource = null;
        var moving = Moving.Contains(o.Status);

        if (delivery?.CourierId is { } courierId && delivery.CourierName is not null && stepIndex >= 2 && o.Status != DeliveryStatuses.Packed)
        {
            if (moving && food is null)
            {
                var loc = await db.CourierLocations.AsNoTracking()
                    .Where(l => l.CourierId == courierId)
                    .OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId)
                    .Select(l => new { l.Lat, l.Lng })
                    .FirstOrDefaultAsync(ct);
                if (loc is not null) position = new GeoPoint((double)loc.Lat, (double)loc.Lng);
            }
            courier = new TrackingCourier(ShortName(delivery.CourierName), delivery.VehicleType,
                position is { } p ? [Math.Round(p.Lat, 5), Math.Round(p.Lng, 5)] : null);
        }

        if (position is { } from)
        {
            var factor = await traffic.GetFactorAsync(o.ZoneId, now.Hour + now.Minute / 60.0, ct);
            var km = GeoPoint.DistanceKm(from, destination) * DashboardService.RoadDetourFactor;
            var est = traffic.Estimate(km, (double)(delivery!.Speed ?? (decimal)TrafficService.DefaultSpeedKmh), factor);
            etaMinutes = demo.ScaleEta(Math.Max(1, est.TotalMinutes));

            if (includeRoute)
            {
                var r = await routes.GetRouteAsync([from, destination], ct);
                route = r.Points.Select(x => new[] { Math.Round(x.Lat, 5), Math.Round(x.Lng, 5) }).ToList();
                routeSource = r.Source;
            }
        }

        DateTime? deliveredAt = o.Status != DeliveryStatuses.Delivered ? null
            : delivery?.DeliveredAt ?? (reached.TryGetValue(4, out var d4) ? d4 : null);
        DateTime? expected = o.Status == DeliveryStatuses.Delivered ? deliveredAt
            : etaMinutes is { } m ? now.AddMinutes(m)
            : Problems.Contains(o.Status) ? null
            : o.PromisedAt;

        if (food is not null)
        {
            var tx = text.For(lang);
            // Konum ve süre tek kaynaktan (FoodLiveService): cihaz konumu ve kargo trafik tahmini kullanılmaz.
            var live = await new FoodLiveService(db, clock, foodOptions, demo).ForOrderAsync(o.OrderId, ct);
            double[] P(GeoPoint p) => [Math.Round(p.Lat, 5), Math.Round(p.Lng, 5)];
            courier = live?.Courier is { } cp && live.CourierName is { } cn ? new TrackingCourier(ShortName(cn), null, P(cp)) : null;
            var done = food.Status is FoodStatuses.Delivered or FoodStatuses.Cancelled;
            etaMinutes = done ? null : live?.EtaMinutes;
            expected = food.Status == FoodStatuses.Delivered ? deliveredAt
                : food.Status == FoodStatuses.Cancelled ? null
                : etaMinutes is { } em ? now.AddMinutes(em) : o.PromisedAt;
            var foodSteps = events
                .Select(e => (Step: FoodDisplay.StepOf(e.NewStatus), e.CreatedAt))
                .Where(x => x.Step is not null)
                .GroupBy(x => x.Step!.Value)
                .ToDictionary(g => g.Key, g => g.Min(x => x.CreatedAt));
            var foodIndex = food.Status == FoodStatuses.Cancelled
                ? (foodSteps.Count == 0 ? 0 : foodSteps.Keys.Max())
                : FoodStatuses.StepOf(food.Status) - 1;
            var facts = new FoodEventFacts(food.PrepMinutes, courier?.Name ?? (live?.CourierName is { } n0 ? ShortName(n0) : null), live?.CourierStartKm);
            var foodEvents = events
                .Select(e => (e.CreatedAt, e.NewStatus, Label: FoodDisplay.EventLabel(tx, e.OldStatus, e.NewStatus, facts)))
                .Where(e => e.Label is not null)
                .Select(e => new TrackingEvent(e.CreatedAt, e.NewStatus, e.Label!))
                .ToList();
            var label = FoodDisplay.StatusLabel(tx, food.Status);
            var delivered = food.Status == FoodStatuses.Delivered;
            var problem = food.Status == FoodStatuses.Cancelled;
            var headline = delivered ? label
                : problem ? label
                : etaMinutes is { } n ? (n <= 5 ? tx.F("food.trk.eta_soon", n) : tx.F("food.trk.eta", n))
                : expected is { } x ? tx.F("food.trk.expected", x.ToString("HH:mm"))
                : label;
            var sub = problem ? tx["food.trk.problem"]
                : label + (delivered && deliveredAt is { } dd ? $" · {dd:HH:mm}"
                    : etaMinutes is not null && expected is { } ea ? " · " + tx.F("food.trk.arrival", ea.ToString("HH:mm")) : "");
            // İç KO- numarası yemek müşterisine (sayfa ve 5 sn'lik veri) hiç gitmez.
            return new TrackingViewModel(
                food.TrackingNo, o.Merchant, o.Accent ?? DefaultAccent, o.Status, label, o.IsFinal, problem,
                FoodDisplay.StepLabels(tx).Select((l, i) => new TrackingStep(l, foodSteps.TryGetValue(i, out var at) ? at : null)).ToList(),
                Math.Max(0, foodIndex), foodEvents, etaMinutes, expected, deliveredAt, courier,
                live is null ? [Math.Round(destination.Lat, 5), Math.Round(destination.Lng, 5)] : P(live.Customer), o.ZoneName, null, null, now,
                IsFood: true, DisplayNo: OrderNumbers.DisplayOrderNumber(o.OrderNo, food.TrackingNo), Headline: headline, Sub: sub,
                Restaurant: live is null ? null : P(live.Restaurant), RestaurantName: food.RestaurantName,
                Leg: done ? null : live?.Leg?.Select(P).ToList(),
                Texts: TrackingTexts(tx));
        }

        return new TrackingViewModel(
            o.OrderNo,
            o.Merchant,
            o.Accent ?? DefaultAccent,
            o.Status,
            DeliveryStatuses.DisplayName(o.Status),
            o.IsFinal,
            Problems.Contains(o.Status),
            steps,
            stepIndex,
            // Aşama değişmeden yazılan olay kurye değişikliğidir (elle ya da arıza); iç not müşteriye gösterilmez.
            events.Select(e => new TrackingEvent(e.CreatedAt, e.NewStatus,
                e.OldStatus == e.NewStatus ? CourierChangedLabel : DeliveryStatuses.DisplayName(e.NewStatus))).ToList(),
            etaMinutes,
            expected,
            deliveredAt,
            courier,
            [Math.Round(destination.Lat, 5), Math.Round(destination.Lng, 5)],
            o.ZoneName,
            route,
            routeSource,
            now);
    }

    /// <summary>Yemek takip sayfasının istemcide de kullandığı metinler (istek dilinde).</summary>
    private static IReadOnlyDictionary<string, string> TrackingTexts(KuryeOps.Web.Services.Site.PanelStrings tx) =>
        new[] { "food.trk.updated", "food.trk.auto", "food.trk.courier", "food.map.restaurant", "food.map.address", "food.map.courier" }
            .ToDictionary(k => k[(k.IndexOf('.') + 1)..], k => tx[k]);

    /// <summary>"Emre Kaya" → "Emre K." (soyadın tamamı herkese açık sayfada gösterilmez).</summary>
    internal static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? fullName.Trim() : $"{parts[0]} {char.ToUpper(parts[^1][0], new System.Globalization.CultureInfo("tr-TR"))}.";
    }
}
