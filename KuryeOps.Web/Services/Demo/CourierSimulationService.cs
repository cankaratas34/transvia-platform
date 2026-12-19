using System.Collections.Concurrent;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Demo;

/// <summary>appsettings "Demo" bölümü.</summary>
public sealed class CourierSimulationOptions
{
    public const string Section = "Demo";

    /// <summary>Kuryeler rota boyunca hareket etsin mi (yalnızca Development'ta açılır).</summary>
    public bool LiveSimulation { get; set; }

    /// <summary>Açılışta örnek veri "şimdi"ye göre yenilensin mi.</summary>
    public bool RefreshOnStartup { get; set; }

    /// <summary>Sunumda beklemeyi kısaltmak için hız çarpanı (1 = gerçek hız).</summary>
    public double SpeedFactor { get; set; } = 8;

    /// <summary>
    /// Ekranda gösterilecek ETA: canlı simülasyon kuryeyi SpeedFactor kat hızlı sürdüğü için gerçek ETA bu katsayıya bölünür;
    /// simülasyon kapalıyken değişmez.
    /// </summary>
    public int ScaleEta(int minutes) =>
        LiveSimulation && SpeedFactor > 1 ? Math.Max(1, (int)Math.Ceiling(minutes / SpeedFactor)) : minutes;

    public int IntervalSeconds { get; set; } = 5;

    /// <summary>
    /// Simülasyonun hiç ilerletmediği siparişler (sunum vitrini). Açılışta docs/seed/demo-seed.json'daki vitrin siparişleriyle
    /// (KO-69001…KO-69008) doldurulur; ayrıca Demo:FrozenOrderNos ile eklenebilir. Gerçek kurye konumu ve elle geçişler etkilenmez.
    /// </summary>
    public HashSet<string> FrozenOrderNos { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<string> ShowcaseNumbers(Seed.DemoSeed seed) =>
        seed.ShowcaseOrders.Select(o => o.Number).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();

    /// <summary>Yemek vitrini (YM-70001…): bağlı kurye siparişi ExternalRef = YM numarası olduğu için o numarayla dondurulur.</summary>
    public static IReadOnlyCollection<string> ShowcaseNumbers(Food.FoodSeed seed) =>
        seed.ShowcaseOrders.Select(o => o.No).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
}

/// <summary>
/// Demo hareketi: "Kurye teslim aldı" ve "Yolda" aşamasındaki kuryeyi OSRM rotası boyunca ilerletir,
/// konumu CourierLocations'a yazar. Teslim alan kurye ilk adımda yola çıkar; adrese varınca
/// teslim, durum makinesi üzerinden (kurye rolüyle) yapılır. Yemek kuryesi "Kurye atandı"dan itibaren aynı adımda,
/// FoodLiveService'in hesapladığı noktaya (düz çizgi, gerçek hız) yazılır.
/// </summary>
public sealed class CourierSimulationService(
    IServiceScopeFactory scopes,
    ILogger<CourierSimulationService> logger,
    CourierSimulationOptions options) : BackgroundService
{
    public const string Actor = "Simülasyon";

    /// <summary>Veritabanındaki konum, simülasyonun bıraktığı yerden bu kadar uzaksa rota yeniden alınır (ör. veri yenilendi).</summary>
    private const double ResyncKm = 0.05;

    private sealed class Trip(RouteProgress route, GeoPoint destination)
    {
        public RouteProgress Route { get; } = route;
        public GeoPoint Destination { get; } = destination;
        public double TravelledKm { get; set; }
        public GeoPoint Position { get; set; }
    }

    private readonly ConcurrentDictionary<int, Trip> trips = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.IntervalSeconds));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await TickAsync(interval, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Kurye simülasyonu adımı başarısız.");
            }
        }
    }

    /// <summary>Tek adım: her aktif teslimat için kuryeyi geçen süre kadar ilerletir.</summary>
    public async Task TickAsync(TimeSpan elapsed, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<KuryeOpsDbContext>();
        var routes = sp.GetRequiredService<IRouteService>();
        var traffic = sp.GetRequiredService<ITrafficService>();
        var machine = sp.GetRequiredService<IOrderStateMachine>();
        var presence = sp.GetRequiredService<ICourierPresence>();
        var realtime = sp.GetService<KuryeOps.Web.Services.Realtime.IRealtimePublisher>();
        var now = TrTime.Now(sp.GetRequiredService<TimeProvider>());

        var moving = await db.Deliveries.AsNoTracking()
            .Where(d => d.CourierId != null && (d.Status == DeliveryStatuses.PickedUp || d.Status == DeliveryStatuses.OnTheWay
                        || (d.Status == DeliveryStatuses.Assigned && d.Order.FoodOrder != null)))
            .Select(d => new
            {
                IsFood = d.Order.FoodOrder != null,
                d.DeliveryId,
                d.OrderId,
                d.Order.OrderNo,
                d.Order.ExternalRef,
                d.Status,
                d.Order.TrackingToken,
                CourierId = d.CourierId!.Value,
                d.Order.DeliveryAddress.ZoneId,
                Lat = d.Order.DeliveryAddress.Lat ?? d.Order.DeliveryAddress.Zone.CenterLat,
                Lng = d.Order.DeliveryAddress.Lng ?? d.Order.DeliveryAddress.Zone.CenterLng,
                SpeedKmh = d.Courier!.Vehicle != null ? (decimal?)d.Courier.Vehicle.VehicleType.AvgSpeedKmh : null
            })
            .ToListAsync(ct);

        // Vitrin siparişleri sunum boyunca olduğu aşamada kalır: yola çıkarılmaz, hareket ettirilmez, teslim edilmez.
        // Yemek vitrini (YM-7000x) bağlı siparişin ExternalRef'iyle tanınır.
        if (options.FrozenOrderNos.Count > 0)
            moving = moving.Where(m => !options.FrozenOrderNos.Contains(m.OrderNo) && !(m.ExternalRef != null && options.FrozenOrderNos.Contains(m.ExternalRef))).ToList();
        foreach (var gone in trips.Keys.Except(moving.Select(m => m.DeliveryId)).ToList())
            trips.TryRemove(gone, out _);

        // Yemek kuryesi: konum duruma ve geçen süreye göre (FoodLiveService, düz çizgi, Yemek:CourierSpeedKmh). Cihaz konumu
        // dikkate alınmaz, OSRM rotası alınmaz. Siparişi alan kurye yola çıkar, müşteriye varınca teslim eder.
        var foodMoving = moving.Where(m => m.IsFood).ToList();
        if (foodMoving.Count > 0)
        {
            var live = new Food.FoodLiveService(db, sp.GetRequiredService<TimeProvider>(), sp.GetService<Food.FoodOptions>(), options);
            foreach (var d in foodMoving)
            {
                if (d.Status == DeliveryStatuses.PickedUp)
                {
                    var departed = await machine.TransitionAsync(d.OrderId, DeliveryStatuses.OnTheWay, Roles.Courier, Actor,
                        Food.FoodDisplay.Notes["food.ev.departed"], ct);
                    if (!departed.Ok) continue;
                }
                var state = await live.ForOrderAsync(d.OrderId, ct);
                if (state?.Courier is not { } at) continue;
                db.CourierLocations.Add(new CourierLocation
                {
                    CourierId = d.CourierId,
                    Lat = Math.Round((decimal)at.Lat, 6),
                    Lng = Math.Round((decimal)at.Lng, 6),
                    SpeedKmh = Math.Round((decimal)live.Speed, 1),
                    RecordedAt = now
                });
                await db.SaveChangesAsync(ct);
                if (realtime is not null) await realtime.CourierMovedAsync(d.CourierId, [d.TrackingToken], ct);

                if (state.Status == FoodStatuses.OnTheWay && state.RemainingKm is < 0.01)
                {
                    var result = await machine.TransitionAsync(d.OrderId, DeliveryStatuses.Delivered, Roles.Courier, Actor,
                        Food.FoodDisplay.Notes["food.ev.delivered"], ct);
                    if (result.Ok) await FreeCourierAsync(db, d.CourierId, ct);
                    else logger.LogWarning("Simülasyon teslimi yapılamadı ({OrderId}): {Error}", d.OrderId, result.Error);
                }
            }
            moving = moving.Where(m => !m.IsFood).ToList();
        }
        if (moving.Count == 0) return;

        var courierIds = moving.Select(m => m.CourierId).Distinct().ToList();
        var latest = (await db.CourierLocations.AsNoTracking()
                .Where(l => courierIds.Contains(l.CourierId))
                .GroupBy(l => l.CourierId)
                .Select(g => g.OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId).First())
                .ToListAsync(ct))
            .ToDictionary(l => l.CourierId, l => new GeoPoint((double)l.Lat, (double)l.Lng));

        foreach (var d in moving)
        {
            // Telefondan gerçek konum gönderen kurye simülasyona bırakılmaz: yerini ve aşamalarını kendisi bildirir.
            if (presence.HasRecentRealDevice(d.CourierId, now))
            {
                trips.TryRemove(d.DeliveryId, out _);
                continue;
            }
            if (!latest.TryGetValue(d.CourierId, out var position)) continue; // konumu bilinmeyen kurye hareket ettirilmez
            var destination = new GeoPoint((double)d.Lat, (double)d.Lng);

            // Teslim alan kurye yola çıkar.
            if (d.Status == DeliveryStatuses.PickedUp)
            {
                var departed = await machine.TransitionAsync(d.OrderId, DeliveryStatuses.OnTheWay, Roles.Courier, Actor, "Yola çıktı (simülasyon)", ct);
                if (!departed.Ok) continue;
            }

            if (!trips.TryGetValue(d.DeliveryId, out var trip) ||
                GeoPoint.DistanceKm(trip.Position, position) > ResyncKm ||
                GeoPoint.DistanceKm(trip.Destination, destination) > ResyncKm)
            {
                var route = await routes.GetRouteAsync([position, destination], ct);
                trip = new Trip(new RouteProgress(route.Points), destination) { Position = position };
                trips[d.DeliveryId] = trip;
            }

            var factor = await traffic.GetFactorAsync(d.ZoneId, now.Hour + now.Minute / 60.0, ct);
            var realSpeed = (double)(d.SpeedKmh ?? (decimal)TrafficService.DefaultSpeedKmh) / (double)Math.Max(1m, factor);
            trip.TravelledKm += realSpeed * options.SpeedFactor * elapsed.TotalHours;
            trip.Position = trip.Route.PointAt(trip.TravelledKm);

            db.CourierLocations.Add(new CourierLocation
            {
                CourierId = d.CourierId,
                Lat = Math.Round((decimal)trip.Position.Lat, 6),
                Lng = Math.Round((decimal)trip.Position.Lng, 6),
                SpeedKmh = Math.Round((decimal)realSpeed, 1),
                RecordedAt = now
            });
            await db.SaveChangesAsync(ct);
            if (realtime is not null) await realtime.CourierMovedAsync(d.CourierId, [d.TrackingToken], ct);

            if (trip.TravelledKm >= trip.Route.LengthKm)
            {
                var result = await machine.TransitionAsync(d.OrderId, DeliveryStatuses.Delivered, Roles.Courier, Actor, "Teslim edildi (simülasyon)", ct);
                if (result.Ok)
                {
                    trips.TryRemove(d.DeliveryId, out _);
                    await FreeCourierAsync(db, d.CourierId, ct);
                }
                else
                {
                    logger.LogWarning("Simülasyon teslimi yapılamadı ({OrderId}): {Error}", d.OrderId, result.Error);
                }
            }
        }
    }

    /// <summary>Başka aktif işi kalmayan kurye müsait olur.</summary>
    private static async Task FreeCourierAsync(KuryeOpsDbContext db, int courierId, CancellationToken ct)
    {
        var busy = await db.Deliveries.AnyAsync(x => x.CourierId == courierId && DeliveryStatuses.Active.Contains(x.Status), ct);
        if (busy) return;
        var courier = await db.Couriers.FindAsync([courierId], ct);
        if (courier is { Status: "Busy" })
        {
            courier.Status = "Available";
            await db.SaveChangesAsync(ct);
        }
    }
}
