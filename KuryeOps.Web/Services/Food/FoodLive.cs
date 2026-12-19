using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

/// <summary>appsettings "Yemek" bölümü.</summary>
public sealed class FoodOptions
{
    public const string Section = "Yemek";
    public const double DefaultSpeedKmh = 25;

    /// <summary>Yemek kuryesinin ortalama hızı (km/sa). Konum, kalan süre ve söz verilen saat bununla hesaplanır.</summary>
    public double CourierSpeedKmh { get; set; } = DefaultSpeedKmh;

    public double Speed => CourierSpeedKmh > 0 ? CourierSpeedKmh : DefaultSpeedKmh;
}

/// <summary>
/// Yemek kuryesinin konumu ve kalan süre: tek kaynak (madde 13, 15, 16). Saf fonksiyonlar, veritabanı ve saat yok.
/// Kurye cihazdan değil duruma göre konumlanır: "Kurye atandı" iken başlangıç noktasından restorana, "Siparişi aldı" iken
/// restoranda, "Yolda" iken restorandan müşteriye doğru düz çizgide ilerler, "Teslim edildi" olunca müşteri adresindedir.
/// Hareket, bacağın başlangıcından geçen süre ve hızla hesaplanır; varışta durur.
/// </summary>
public static class FoodMotion
{
    /// <summary>Kabul anındaki söz verilen saate eklenen pay (dakika).</summary>
    public const int PromiseBufferMinutes = 10;

    public static double TravelMinutes(double km, double speedKmh) => km <= 0 ? 0 : km / speedKmh * 60;

    /// <summary>from → to doğrusu üzerinde movedKm kadar ilerlemiş nokta (varışta to).</summary>
    public static GeoPoint Along(GeoPoint from, GeoPoint to, double movedKm)
    {
        var total = GeoPoint.DistanceKm(from, to);
        if (total <= 0 || movedKm >= total) return to;
        if (movedKm <= 0) return from;
        var f = movedKm / total;
        return new GeoPoint(from.Lat + (to.Lat - from.Lat) * f, from.Lng + (to.Lng - from.Lng) * f);
    }

    /// <summary>Bacakta geçen süreye göre konum.</summary>
    public static GeoPoint OnLeg(GeoPoint from, GeoPoint to, DateTime legStartedAt, DateTime now, double speedKmh) =>
        Along(from, to, Math.Max(0, (now - legStartedAt).TotalHours) * speedKmh);

    /// <summary>"~N dk": en az 1, en yakın dakikaya yuvarlanır.</summary>
    public static int Round(double minutes) => Math.Max(1, (int)Math.Round(minutes, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Kapıya kalan süre (dakika). Alınmadan önce: max(kalan hazırlık, kuryenin restorana yolu) + restorandan müşteriye yol.
    /// Alındıktan sonra: kalan mesafe / hız.
    /// </summary>
    public static int EtaMinutes(string status, double prepRemainingMinutes, double courierToRestaurantKm, double restaurantToCustomerKm,
        double remainingKm, double speedKmh) => status switch
        {
            FoodStatuses.PickedUp or FoodStatuses.OnTheWay => Round(TravelMinutes(remainingKm, speedKmh)),
            _ => Round(Math.Max(Math.Max(0, prepRemainingMinutes), TravelMinutes(courierToRestaurantKm, speedKmh))
                       + TravelMinutes(restaurantToCustomerKm, speedKmh))
        };

    /// <summary>Söz verilen saat: başlangıç + hazırlık + restorandan müşteriye yol + 10 dk pay (yukarı yuvarlanmış dakika).</summary>
    public static DateTime PromisedAt(DateTime start, int prepMinutes, double restaurantToCustomerKm, double speedKmh) =>
        start.AddMinutes(prepMinutes + (int)Math.Ceiling(TravelMinutes(restaurantToCustomerKm, speedKmh)) + PromiseBufferMinutes);
}

/// <summary>Yemek siparişinin anlık durumu: haritadaki üç nokta, geçerli bacak ve kalan süre.</summary>
public sealed record FoodLiveState(
    int FoodOrderId,
    int? OrderId,
    string TrackingNo,
    string Status,
    GeoPoint Restaurant,
    GeoPoint Customer,
    /// <summary>Kurye "Kurye atandı"dan itibaren vardır; iptalde ve atama öncesinde null.</summary>
    GeoPoint? Courier,
    /// <summary>Kuryenin bacağa başladığı nokta ve restorana uzaklığı (hareket satırındaki "restorana X km").</summary>
    GeoPoint? CourierStart,
    double? CourierStartKm,
    /// <summary>Haritada çizilen geçerli bacak: alınmadan önce kurye → restoran, sonra kurye → müşteri.</summary>
    IReadOnlyList<GeoPoint>? Leg,
    /// <summary>Kapıya kalan süre; teslim ve iptalde null.</summary>
    int? EtaMinutes,
    /// <summary>Kuryenin kapıya kadar kalan yolu (restoran üzerinden), km.</summary>
    double? RemainingKm,
    string? CourierName,
    int? CourierId);

/// <summary>
/// Yemek konum ve süre mantığının veri tarafı. Takip sayfası, kurye ekranı, panel, Sıcak Sepet ve simülasyon bunu kullanır.
/// Kuryenin başlangıç noktası: atama anındaki son konum kaydı, yoksa seed başlangıç noktası. Vitrin siparişlerinde (dondurulmuş)
/// kurye bacağın ortasında sabit gösterilir; sunum boyunca kapıya varıp beklemez.
/// </summary>
public sealed class FoodLiveService(KuryeOpsDbContext db, TimeProvider clock, FoodOptions? options = null, CourierSimulationOptions? demo = null)
{
    public double Speed => (options ?? new FoodOptions()).Speed;

    public async Task<FoodLiveState?> ForOrderAsync(int orderId, CancellationToken ct = default)
    {
        var id = await db.FoodOrders.AsNoTracking().Where(f => f.OrderId == orderId).Select(f => (int?)f.FoodOrderId).FirstOrDefaultAsync(ct);
        return id is { } fid ? (await ForFoodOrdersAsync([fid], ct)).GetValueOrDefault(fid) : null;
    }

    public async Task<IReadOnlyDictionary<int, FoodLiveState>> ForFoodOrdersAsync(IReadOnlyCollection<int> foodOrderIds, CancellationToken ct = default)
    {
        if (foodOrderIds.Count == 0) return new Dictionary<int, FoodLiveState>();
        var rows = await db.FoodOrders.AsNoTracking().Where(f => foodOrderIds.Contains(f.FoodOrderId))
            .Select(f => new
            {
                f.FoodOrderId, f.OrderId, f.TrackingNo, f.Status, f.CreatedAt, f.AcceptedAt, f.PrepMinutes, f.PickedUpAt, f.Lat, f.Lng,
                RLat = f.Restaurant.Lat, RLng = f.Restaurant.Lng, RestaurantPrep = f.Restaurant.PrepMinutes,
                CourierId = f.FoodCourier != null ? (int?)f.FoodCourier.CourierId : null,
                CourierName = f.FoodCourier != null ? f.FoodCourier.Courier.FullName : null,
                StartLat = f.FoodCourier != null ? (decimal?)f.FoodCourier.StartLat : null,
                StartLng = f.FoodCourier != null ? (decimal?)f.FoodCourier.StartLng : null
            }).ToListAsync(ct);

        var orderIds = rows.Where(r => r.OrderId != null).Select(r => r.OrderId!.Value).ToList();
        var legEvents = await db.DeliveryEvents.AsNoTracking()
            .Where(e => orderIds.Contains(e.Delivery.OrderId) && (e.NewStatus == DeliveryStatuses.Assigned || e.NewStatus == DeliveryStatuses.OnTheWay))
            .Select(e => new { e.Delivery.OrderId, e.NewStatus, e.CreatedAt, e.DeliveryEventId })
            .ToListAsync(ct);
        DateTime? Last(int? orderId, string status) => orderId is null ? null
            : legEvents.Where(e => e.OrderId == orderId && e.NewStatus == status).OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.DeliveryEventId)
                .Select(e => (DateTime?)e.CreatedAt).FirstOrDefault();

        var now = TrTime.Now(clock);
        var result = new Dictionary<int, FoodLiveState>();
        foreach (var r in rows)
        {
            var restaurant = new GeoPoint((double)r.RLat, (double)r.RLng);
            var customer = new GeoPoint((double)r.Lat, (double)r.Lng);
            var restToCust = GeoPoint.DistanceKm(restaurant, customer);
            var frozen = demo?.FrozenOrderNos.Contains(r.TrackingNo) == true;
            var prepRemaining = r.Status == FoodStatuses.Received ? FoodPrep.Round(r.RestaurantPrep)
                : r.AcceptedAt is { } acc ? (acc.AddMinutes(r.PrepMinutes ?? FoodPrep.Round(r.RestaurantPrep)) - now).TotalMinutes : 0;

            GeoPoint? courier = null, start = null;
            double? startKm = null;
            var assignedAt = Last(r.OrderId, DeliveryStatuses.Assigned) ?? r.AcceptedAt ?? r.CreatedAt;
            if (r.CourierId is { } courierId && r.Status is not (FoodStatuses.Received or FoodStatuses.Preparing or FoodStatuses.Cancelled))
            {
                var s0 = await StartAsync(courierId, assignedAt, r.StartLat, r.StartLng, ct);
                start = s0;
                startKm = Math.Round(GeoPoint.DistanceKm(s0, restaurant), 1);
            }
            IReadOnlyList<GeoPoint>? leg = null;
            int? eta = null;
            double? remaining = null;
            switch (r.Status)
            {
                case FoodStatuses.Received or FoodStatuses.Preparing:
                    eta = FoodMotion.EtaMinutes(r.Status, prepRemaining, 0, restToCust, restToCust, Speed);
                    remaining = restToCust;
                    break;
                case FoodStatuses.CourierAssigned when start is { } from:
                {
                    var at = FoodMotion.OnLeg(from, restaurant, assignedAt, Clock(assignedAt, GeoPoint.DistanceKm(from, restaurant), frozen, now), Speed);
                    courier = at;
                    var toRestaurant = GeoPoint.DistanceKm(at, restaurant);
                    leg = [at, restaurant];
                    eta = FoodMotion.EtaMinutes(r.Status, prepRemaining, toRestaurant, restToCust, toRestaurant + restToCust, Speed);
                    remaining = toRestaurant + restToCust;
                    break;
                }
                case FoodStatuses.PickedUp:
                    courier = restaurant;
                    leg = [restaurant, customer];
                    eta = FoodMotion.EtaMinutes(r.Status, 0, 0, restToCust, restToCust, Speed);
                    remaining = restToCust;
                    break;
                case FoodStatuses.OnTheWay:
                {
                    var departedAt = Last(r.OrderId, DeliveryStatuses.OnTheWay) ?? r.PickedUpAt ?? now;
                    var at = FoodMotion.OnLeg(restaurant, customer, departedAt, Clock(departedAt, restToCust, frozen, now), Speed);
                    courier = at;
                    var left = GeoPoint.DistanceKm(at, customer);
                    leg = [at, customer];
                    eta = FoodMotion.EtaMinutes(r.Status, 0, 0, restToCust, left, Speed);
                    remaining = left;
                    break;
                }
                case FoodStatuses.Delivered:
                    courier = customer;
                    remaining = 0;
                    break;
            }
            result[r.FoodOrderId] = new FoodLiveState(r.FoodOrderId, r.OrderId, r.TrackingNo, r.Status, restaurant, customer, courier, start,
                startKm, leg, eta, remaining, r.CourierName, r.CourierId);
        }
        return result;
    }

    /// <summary>Vitrin siparişinde saat bacağın ortasında durur: kurye yolun yarısında, kalan süre sabit.</summary>
    private DateTime Clock(DateTime legStartedAt, double legKm, bool frozen, DateTime now)
    {
        if (!frozen) return now;
        var half = legStartedAt.AddMinutes(FoodMotion.TravelMinutes(legKm, Speed) / 2);
        return half < now ? half : now;
    }

    /// <summary>Atama anındaki son konum kaydı; yoksa seed başlangıç noktası.</summary>
    private async Task<GeoPoint> StartAsync(int courierId, DateTime assignedAt, decimal? startLat, decimal? startLng, CancellationToken ct)
    {
        var loc = await db.CourierLocations.AsNoTracking()
            .Where(l => l.CourierId == courierId && l.RecordedAt <= assignedAt)
            .OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId)
            .Select(l => new { l.Lat, l.Lng }).FirstOrDefaultAsync(ct);
        return loc is not null ? new GeoPoint((double)loc.Lat, (double)loc.Lng)
            : new GeoPoint((double)(startLat ?? 0), (double)(startLng ?? 0));
    }
}

/// <summary>
/// Hazırlık süresi 5 dakikalık adımlarla (madde 3): panel seçimi 5–90, varsayılan restoranın süresinin en yakın 5'e yuvarlanmışı.
/// Seed yükleyici restoranları da yuvarlanmış süreyle yazar; Sıcak Sepet aynı değeri gösterir.
/// </summary>
public static class FoodPrep
{
    public const int Step = 5, Min = 5, Max = 90;

    public static IReadOnlyList<int> Options { get; } = Enumerable.Range(1, Max / Step).Select(i => i * Step).ToList();

    /// <summary>En yakın 5'e (yarıda yukarı), 5 ile 90 arasında.</summary>
    public static int Round(int minutes) =>
        Math.Clamp((int)Math.Round(minutes / (double)Step, MidpointRounding.AwayFromZero) * Step, Min, Max);
}
