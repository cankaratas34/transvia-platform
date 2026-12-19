using System.Text.Json;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Demo.Seed;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

/// <summary>Vitrin siparişinin yeniden kurulan saatleri (vitrin-tazele çıktısı).</summary>
public sealed record FoodShowcaseTime(string TrackingNo, string Status, DateTime CreatedAt, DateTime? PromisedAt);

public sealed record FoodSeedReport(IReadOnlyDictionary<string, int> Inserted, IReadOnlyList<string> Notes, IReadOnlyList<string> DemoEmails);

/// <summary>
/// `seed-yemek`: docs/seed/yemek-seed.json'u yükler. Yalnızca ekler, var olan satırı değiştirmez; anahtarla eşler
/// (firma slug, ilçe adı, restoran kodu, kurye kodu, e-posta, takip no), ikinci çalıştırmada hiçbir satır eklenmez.
/// Geçmiş siparişler rngSeed ile deterministik; "az önce" siparişleri (YM-7000x) gerçek akıştan geçer
/// (bağlı kurye siparişi, durum makinesi, en yakın kurye). Şifre çağırandan gelir, hiçbir yere yazılmaz.
/// </summary>
public sealed class FoodSeedLoader(
    KuryeOpsDbContext db,
    ISeedUsers users,
    FoodOrderService food,
    IOrderStateMachine machine,
    TimeProvider clock,
    ILogger<FoodSeedLoader> logger,
    FoodOptions? foodOptions = null)
{
    private double Speed => (foodOptions ?? new FoodOptions()).Speed;

    public const int HistoryNumberBase = 10000;

    /// <summary>
    /// Açık vitrin siparişinin söz verilen saati en az "şimdi + bu kadar dakika" olur. Seed dosyasında YM-70004'ün sözü
    /// yüklendiği anda, YM-70003'ün sözü 3 dk sonra doluyor; tampon olmadan sunumda "Gecikti" görünürlerdi.
    /// </summary>
    public const int ShowcaseBufferMinutes = 45;
    private const string Actor = "seed-yemek";

    private readonly Dictionary<string, int> inserted = [];
    private readonly List<string> notes = [];

    private void Count(string table, int n = 1) => inserted[table] = inserted.GetValueOrDefault(table) + n;

    public static readonly Dictionary<string, string> ShowcaseStatus = new()
    {
        ["Yeni"] = FoodStatuses.Received,
        ["Hazırlanıyor"] = FoodStatuses.Preparing,
        ["Kurye restoranda bekliyor"] = FoodStatuses.CourierAssigned,
        ["Yolda"] = FoodStatuses.OnTheWay,
        ["Teslim edildi"] = FoodStatuses.Delivered
    };

    public async Task<FoodSeedReport> LoadAsync(FoodSeed seed, string password, CancellationToken ct = default)
    {
        inserted.Clear();
        notes.Clear();
        var merchant = await PlatformAsync(seed.Platform, ct);
        var hoods = await DistrictsAsync(seed.Districts, ct);
        var restaurants = await RestaurantsAsync(seed.Restaurants, merchant.MerchantId, hoods, ct);
        var couriers = await CouriersAsync(seed.Couriers, password, ct);
        var customers = await CustomersAsync(seed.Customers, hoods, ct);
        await UsersAsync(seed, merchant.MerchantId, restaurants, password, ct);
        await HistoryAsync(seed, restaurants, couriers, customers, hoods, ct);
        await ShowcaseAsync(seed.ShowcaseOrders, restaurants, customers, ct);

        var emails = new List<string> { seed.Platform.ManagerEmail };
        emails.AddRange(seed.RestaurantUsers.Select(u => u.Email));
        emails.AddRange(seed.Couriers.Select(c => CourierEmail(c.Code)));
        logger.LogInformation("Yemek seed: {Count} satır eklendi.", inserted.Values.Sum());
        return new FoodSeedReport(new Dictionary<string, int>(inserted), notes, emails);
    }

    /// <summary>Seed dosyasında kurye e-postası yok; giriş için koddan türetilir.</summary>
    public static string CourierEmail(string code) => code.ToLowerInvariant() + "@sicak-sepet.example";

    private DateTime Now()
    {
        var now = TrTime.Now(clock);
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    // ------------------------------------------------------------------ firma

    private async Task<Merchant> PlatformAsync(FoodSeedPlatform p, CancellationToken ct)
    {
        var merchant = await db.Merchants.FirstOrDefaultAsync(m => m.Slug == p.Slug, ct);
        if (merchant is not null)
        {
            if (merchant.FoodModuleEnabled != true) notes.Add($"{p.Slug} zaten var ve yemek modülü kapalı; var olan satır değiştirilmedi.");
            return merchant;
        }
        var zoneId = await db.Zones.Where(z => z.IsActive).OrderBy(z => z.ZoneId).Select(z => z.ZoneId).FirstAsync(ct);
        var profileId = await db.SectorProfiles.Where(s => s.Code == "courier").Select(s => (int?)s.SectorProfileId).FirstOrDefaultAsync(ct);
        merchant = new Merchant
        {
            MerchantName = p.Name, Slug = p.Slug, TaxNumber = p.TaxNumber, Email = p.ManagerEmail, ZoneId = zoneId,
            SectorProfileId = profileId, IsActive = true, FoodModuleEnabled = p.FoodModuleEnabled
        };
        db.Merchants.Add(merchant);
        await db.SaveChangesAsync(ct);
        Count("Merchants");
        var plan = await db.Plans.FirstOrDefaultAsync(x => x.Code == p.Plan.ToLowerInvariant(), ct);
        if (plan is not null)
        {
            db.Subscriptions.Add(new Subscription { MerchantId = merchant.MerchantId, PlanId = plan.PlanId, StartedAt = Now().AddDays(-30), Status = "Active" });
            await db.SaveChangesAsync(ct);
            Count("Subscriptions");
        }
        else notes.Add($"Paket bulunamadı: {p.Plan}");
        return merchant;
    }

    // ------------------------------------------------------------------ ilçe, mahalle, restoran, menü

    private async Task<Dictionary<(string District, string Name), FoodNeighborhood>> DistrictsAsync(List<FoodSeedDistrict> list, CancellationToken ct)
    {
        foreach (var d in list)
        {
            var district = await db.FoodDistricts.Include(x => x.FoodNeighborhoods).FirstOrDefaultAsync(x => x.DistrictName == d.Name, ct);
            if (district is null)
            {
                district = new FoodDistrict { DistrictName = d.Name, Side = d.Side, Lat = d.Lat, Lng = d.Lon };
                db.FoodDistricts.Add(district);
                Count("FoodDistricts");
            }
            foreach (var n in d.Neighborhoods.Where(n => district.FoodNeighborhoods.All(x => x.NeighborhoodName != n.Name)))
            {
                district.FoodNeighborhoods.Add(new FoodNeighborhood { NeighborhoodName = n.Name, Lat = n.Lat, Lng = n.Lon });
                Count("FoodNeighborhoods");
            }
        }
        await db.SaveChangesAsync(ct);
        return await db.FoodNeighborhoods.Include(n => n.FoodDistrict)
            .ToDictionaryAsync(n => (n.FoodDistrict.DistrictName, n.NeighborhoodName), ct);
    }

    private async Task<Dictionary<string, Restaurant>> RestaurantsAsync(List<FoodSeedRestaurant> list, int merchantId,
        Dictionary<(string, string), FoodNeighborhood> hoods, CancellationToken ct)
    {
        foreach (var r in list)
        {
            if (!hoods.TryGetValue((r.District, r.Neighborhood), out var hood)) { notes.Add($"{r.Code}: mahalle bulunamadı ({r.District}/{r.Neighborhood})."); continue; }
            var restaurant = await db.Restaurants.Include(x => x.MenuItems).FirstOrDefaultAsync(x => x.Code == r.Code, ct);
            if (restaurant is null)
            {
                restaurant = new Restaurant
                {
                    Code = r.Code, RestaurantName = r.Name, MerchantId = merchantId, FoodNeighborhoodId = hood.FoodNeighborhoodId, Side = r.Side,
                    Lat = r.Lat, Lng = r.Lon, Cuisine = r.Cuisine, PrepMinutes = FoodPrep.Round(r.PrepMinutes), MinBasket = r.MinBasket, IsActive = true
                };
                db.Restaurants.Add(restaurant);
                Count("Restaurants");
            }
            // Hazırlık 5 dakikalık adımla (madde 3): daha önce yüklenmiş restoran da yuvarlanır; satır sayısı değişmez.
            else if (restaurant.PrepMinutes != FoodPrep.Round(restaurant.PrepMinutes)) restaurant.PrepMinutes = FoodPrep.Round(restaurant.PrepMinutes);
            foreach (var m in r.Menu.Where(m => restaurant.MenuItems.All(x => x.ItemName != m.Name)))
            {
                restaurant.MenuItems.Add(new MenuItem { ItemName = m.Name, Price = m.Price, IsActive = true });
                Count("MenuItems");
            }
        }
        await db.SaveChangesAsync(ct);
        var codes = list.Select(r => r.Code).ToList();
        return await db.Restaurants.Include(r => r.MenuItems).Where(r => codes.Contains(r.Code)).ToDictionaryAsync(r => r.Code, ct);
    }

    // ------------------------------------------------------------------ kurye, müşteri, kullanıcı

    private async Task<Dictionary<string, FoodCourier>> CouriersAsync(List<FoodSeedCourier> list, string password, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(Now());
        for (var i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (await db.FoodCouriers.AnyAsync(x => x.Code == c.Code, ct)) continue;
            var email = CourierEmail(c.Code);
            var userId = await users.IdOfAsync(email, ct);
            if (userId is null)
            {
                userId = await users.CreateAsync(email, c.Name, password, [Roles.Courier], new Dictionary<string, string>(), ct);
                Count("AspNetUsers");
            }
            var courier = new Courier
            {
                UserId = userId, FullName = c.Name, Phone = $"+90532000{201 + i:D4}", MaxActiveOrders = 1, Status = "Available",
                HireDate = today.AddDays(-90 - i * 7), IsActive = true
            };
            db.Couriers.Add(courier);
            db.FoodCouriers.Add(new FoodCourier { Courier = courier, Code = c.Code, Side = c.Side, StartLat = c.StartLat, StartLng = c.StartLon });
            Count("Couriers");
            Count("FoodCouriers");
        }
        await db.SaveChangesAsync(ct);
        var codes = list.Select(c => c.Code).ToList();
        return await db.FoodCouriers.Where(c => codes.Contains(c.Code)).ToDictionaryAsync(c => c.Code, ct);
    }

    private async Task<Dictionary<string, FoodCustomer>> CustomersAsync(List<FoodSeedCustomer> list,
        Dictionary<(string, string), FoodNeighborhood> hoods, CancellationToken ct)
    {
        foreach (var c in list)
        {
            if (await db.FoodCustomers.AnyAsync(x => x.Email == c.Email, ct)) continue;
            if (!hoods.TryGetValue((c.District, c.Neighborhood), out var hood)) { notes.Add($"{c.Email}: mahalle bulunamadı."); continue; }
            db.FoodCustomers.Add(new FoodCustomer
            {
                Email = c.Email, FullName = c.Name, Phone = c.Phone, FoodNeighborhoodId = hood.FoodNeighborhoodId,
                AddressLine = c.AddressLine, CreatedAt = Now().AddDays(-60)
            });
            Count("FoodCustomers");
        }
        await db.SaveChangesAsync(ct);
        var emails = list.Select(c => c.Email).ToList();
        return await db.FoodCustomers.Include(c => c.FoodNeighborhood).ThenInclude(n => n.FoodDistrict)
            .Where(c => emails.Contains(c.Email)).ToDictionaryAsync(c => c.Email, ct);
    }

    private async Task UsersAsync(FoodSeed seed, int merchantId, Dictionary<string, Restaurant> restaurants, string password, CancellationToken ct)
    {
        var p = seed.Platform;
        if (await users.IdOfAsync(p.ManagerEmail, ct) is null)
        {
            await users.CreateAsync(p.ManagerEmail, p.ManagerName, password, [Roles.MerchantStaff],
                new Dictionary<string, string> { [AppClaims.MerchantId] = merchantId.ToString(), [AppClaims.CompanyManager] = "true" }, ct);
            Count("AspNetUsers");
        }
        foreach (var u in seed.RestaurantUsers)
        {
            if (!restaurants.TryGetValue(u.Restaurant, out var r) || await users.IdOfAsync(u.Email, ct) is not null) continue;
            await users.CreateAsync(u.Email, u.Name, password, [Roles.RestaurantStaff],
                new Dictionary<string, string> { [AppClaims.MerchantId] = merchantId.ToString(), [AppClaims.RestaurantId] = r.RestaurantId.ToString() }, ct);
            Count("AspNetUsers");
        }
    }

    // ------------------------------------------------------------------ geçmiş siparişler

    private async Task HistoryAsync(FoodSeed seed, Dictionary<string, Restaurant> restaurants, Dictionary<string, FoodCourier> couriers,
        Dictionary<string, FoodCustomer> customers, Dictionary<(string, string), FoodNeighborhood> hoods, CancellationToken ct)
    {
        var p = seed.OrderProfile;
        var rng = new Random(p.RngSeed);
        var now = Now();
        var today = now.Date;
        var hours = p.HourWeights.SelectMany(kv => Enumerable.Repeat(int.Parse(kv.Key), Math.Max(0, kv.Value))).ToArray();
        if (hours.Length == 0) hours = [12, 19];
        var existing = (await db.FoodOrders.AsNoTracking().Where(f => f.TrackingNo.StartsWith("YM-1")).Select(f => f.TrackingNo).ToListAsync(ct)).ToHashSet();
        var minItems = Math.Max(1, p.ItemsPerOrder.ElementAtOrDefault(0));
        var maxItems = Math.Max(minItems, p.ItemsPerOrder.ElementAtOrDefault(1));
        var seq = 0;
        var added = 0;
        var itemCount = 0;

        for (var day = p.Days; day >= 1; day--)
        {
            foreach (var side in FoodSides.All)
            {
                var sideRestaurants = restaurants.Values.Where(r => r.Side == side && r.MenuItems.Count > 0).OrderBy(r => r.Code).ToList();
                var sideCouriers = couriers.Values.Where(c => c.Side == side).OrderBy(c => c.Code).ToList();
                var customer = customers.Values.OrderBy(c => c.Email).FirstOrDefault(c => c.FoodNeighborhood.FoodDistrict.Side == side);
                var sideHoods = hoods.Values.Where(h => h.FoodDistrict.Side == side).OrderBy(h => h.FoodNeighborhoodId).ToList();
                var n = p.PerDayPerSide + rng.Next(-2, 3);
                for (var i = 0; i < n; i++)
                {
                    seq++;
                    // Rastgele sayılar her zaman aynı sırayla çekilir: atlanan sipariş sonrakileri değiştirmez.
                    var hour = hours[rng.Next(hours.Length)];
                    var minute = rng.Next(60);
                    var rIndex = rng.Next(1000);
                    var hIndex = rng.Next(1000);
                    var lineCount = rng.Next(minItems, maxItems + 1);
                    var picks = Enumerable.Range(0, 4).Select(_ => rng.Next(1000)).ToArray();
                    var outcome = rng.NextDouble();
                    var lateRoll = rng.NextDouble();
                    var prepJitter = rng.Next(-4, 5);
                    var acceptDelay = rng.Next(1, 4);
                    var pickupWait = rng.Next(1, 6);
                    var slack = rng.Next(0, 6);
                    var lateBy = rng.Next(4, 26);
                    var cIndex = rng.Next(1000);

                    var no = "YM-" + (HistoryNumberBase + seq);
                    if (existing.Contains(no) || sideRestaurants.Count == 0 || customer is null || sideHoods.Count == 0) continue;
                    var restaurant = sideRestaurants[rIndex % sideRestaurants.Count];
                    var hood = sideHoods[hIndex % sideHoods.Count];
                    var menu = restaurant.MenuItems.OrderBy(m => m.MenuItemId).ToList();
                    var lines = picks.Take(lineCount).Select(x => menu[x % menu.Count]).Distinct()
                        .Select(m => new FoodOrderItem { ItemName = m.ItemName, Quantity = 1, UnitPrice = m.Price }).ToList();
                    // Minimum sepetin altında kalmasın: en pahalı kalemin adedi en çok 4'e kadar artar, yetmezse menünün en pahalısı eklenir.
                    var top = lines.MaxBy(l => l.UnitPrice)!;
                    while (lines.Sum(l => l.UnitPrice * l.Quantity) < restaurant.MinBasket && top.Quantity < 4) top.Quantity++;
                    if (lines.Sum(l => l.UnitPrice * l.Quantity) < restaurant.MinBasket)
                    {
                        var best = menu.MaxBy(m => m.Price)!;
                        var extra = lines.FirstOrDefault(l => l.ItemName == best.ItemName);
                        if (extra is null) lines.Add(extra = new FoodOrderItem { ItemName = best.ItemName, Quantity = 0, UnitPrice = best.Price });
                        while (lines.Sum(l => l.UnitPrice * l.Quantity) < restaurant.MinBasket) extra.Quantity++;
                    }

                    var created = today.AddDays(-day).AddHours(hour).AddMinutes(minute);
                    var km = GeoPoint.DistanceKm(new GeoPoint((double)restaurant.Lat, (double)restaurant.Lng), new GeoPoint((double)hood.Lat, (double)hood.Lng));
                    var travel = FoodCourierPicker.TravelMinutes(km);
                    var prep = Math.Max(FoodOrderService.MinPrep, restaurant.PrepMinutes + prepJitter);
                    var accepted = created.AddMinutes(acceptDelay);
                    var order = new FoodOrder
                    {
                        TrackingNo = no, FoodCustomerId = customer.FoodCustomerId, RestaurantId = restaurant.RestaurantId,
                        CreatedAt = created, FoodNeighborhoodId = hood.FoodNeighborhoodId,
                        AddressLine = customer.FoodNeighborhoodId == hood.FoodNeighborhoodId ? customer.AddressLine : $"{hood.NeighborhoodName} Sk. No: {1 + hIndex % 60}",
                        Lat = hood.Lat, Lng = hood.Lng, TotalAmount = lines.Sum(l => l.UnitPrice * l.Quantity),
                        PromisedAt = accepted.AddMinutes(prep + travel)
                    };
                    foreach (var l in lines) order.FoodOrderItems.Add(l);

                    if (outcome < p.Canceled)
                    {
                        order.Status = FoodStatuses.Cancelled;
                        order.CancelledAt = created.AddMinutes(acceptDelay + 1);
                        order.CancelReason = FoodOrderService.RejectReason;
                    }
                    else
                    {
                        var pickedUp = accepted.AddMinutes(prep + pickupWait);
                        var delivered = pickedUp.AddMinutes(Math.Max(4, travel - slack));
                        if (lateRoll < p.Late) { if (delivered <= order.PromisedAt) delivered = order.PromisedAt.Value.AddMinutes(lateBy); }
                        else if (delivered > order.PromisedAt) delivered = order.PromisedAt.Value.AddMinutes(-1);
                        if (delivered <= pickedUp) delivered = pickedUp.AddMinutes(4);
                        order.Status = FoodStatuses.Delivered;
                        order.AcceptedAt = accepted;
                        order.PrepMinutes = prep;
                        order.PickedUpAt = pickedUp;
                        order.DeliveredAt = delivered;
                        if (sideCouriers.Count > 0) order.FoodCourierId = sideCouriers[cIndex % sideCouriers.Count].FoodCourierId;
                    }
                    // Gelecek tarihli kayıt yok: son zaman "şimdi"den sonraysa sipariş eklenmez.
                    if ((order.DeliveredAt ?? order.CancelledAt ?? created) >= now) continue;
                    db.FoodOrders.Add(order);
                    added++;
                    itemCount += lines.Count;
                }
            }
        }
        await db.SaveChangesAsync(ct);
        if (added > 0)
        {
            Count("FoodOrders", added);
            Count("FoodOrderItems", itemCount);
        }
    }

    // ------------------------------------------------------------------ "az önce" siparişleri

    private async Task ShowcaseAsync(List<FoodSeedShowcase> list, Dictionary<string, Restaurant> restaurants,
        Dictionary<string, FoodCustomer> customers, CancellationToken ct)
    {
        var scope = new FoodScope(true, null, null, Roles.Admin);
        // En ileri durumdakiler önce: teslim edilenin tetiklediği atama denemesi "Hazırlanıyor" vitrinini ilerletmesin.
        foreach (var s in list.OrderByDescending(x => ShowcaseStatus.TryGetValue(x.Status, out var st) ? FoodStatuses.StepOf(st) : 0).ThenBy(x => x.No))
        {
            if (await db.FoodOrders.AnyAsync(f => f.TrackingNo == s.No, ct)) continue;
            if (!restaurants.TryGetValue(s.Restaurant, out var restaurant) || !customers.TryGetValue(s.Customer, out var customer)
                || !ShowcaseStatus.TryGetValue(s.Status, out var target))
            {
                notes.Add($"{s.No}: restoran, müşteri ya da durum bulunamadı; atlandı.");
                continue;
            }
            var lines = new List<FoodLine>();
            foreach (var item in s.Items)
            {
                var name = item.ElementAtOrDefault(0).ValueKind == JsonValueKind.String ? item[0].GetString() : null;
                var qty = item.ElementAtOrDefault(1).ValueKind == JsonValueKind.Number ? item[1].GetInt32() : 1;
                var menu = restaurant.MenuItems.FirstOrDefault(m => m.ItemName == name);
                if (menu is null) { notes.Add($"{s.No}: menüde yok: {name}"); continue; }
                lines.Add(new FoodLine(menu.MenuItemId, qty));
            }
            var placed = await food.PlaceAsync(new PlaceFoodOrder(customer.FoodCustomerId, restaurant.Code, lines, TrackingNo: s.No), Actor, ct);
            if (!placed.Ok) { notes.Add($"{s.No}: sipariş açılamadı ({placed.ErrorKey})."); continue; }
            Count("FoodOrders");

            var step = FoodStatuses.StepOf(target);
            if (step >= 2) await food.AcceptAsync(s.No, null, scope, Actor, ct, assign: false);
            if (step >= 3 && await food.TryAssignAsync(placed.Order!.FoodOrderId, Actor, ct) is null)
                notes.Add($"{s.No}: boşta kurye yok; sipariş kurye bekliyor.");
            var orderId = placed.Order!.OrderId;
            if (orderId is { } oid && step >= 4)
            {
                await machine.TransitionAsync(oid, DeliveryStatuses.PickedUp, Roles.Courier, Actor, FoodDisplay.Notes["food.ev.picked"], ct);
                await machine.TransitionAsync(oid, DeliveryStatuses.OnTheWay, Roles.Courier, Actor, FoodDisplay.Notes["food.ev.departed"], ct);
            }
            if (orderId is { } did && step >= 6)
                await machine.TransitionAsync(did, DeliveryStatuses.Delivered, Roles.Courier, Actor, FoodDisplay.Notes["food.ev.delivered"], ct);

            // Zamanlar "minutesAgo"ya göre: yalnızca bu çalıştırmada eklenen satır.
            var row = await db.FoodOrders.Include(f => f.Restaurant).Include(f => f.Order).FirstAsync(f => f.TrackingNo == s.No, ct);
            Anchor(row, s.MinutesAgo, ShowcaseBufferMinutes);
            await RetimeEventsAsync(row, ct);
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// `vitrin-tazele`: var olan vitrin siparişlerinin saatlerini "şimdi"ye göre yeniden kurar. Durumlara dokunmaz, satır eklemez.
    /// Bağlı kurye siparişinin oluşturma ve söz saati de taşınır; eski saatlerle açılmış SLA olayları (tazminatsız) silinir.
    /// </summary>
    public async Task<IReadOnlyList<FoodShowcaseTime>> RefreshShowcaseAsync(List<FoodSeedShowcase> list, int bufferMinutes = ShowcaseBufferMinutes,
        CancellationToken ct = default)
    {
        var minutes = list.ToDictionary(s => s.No, s => s.MinutesAgo);
        var rows = await db.FoodOrders.Include(f => f.Restaurant).Include(f => f.Order)
            .Where(f => minutes.Keys.Contains(f.TrackingNo)).OrderBy(f => f.TrackingNo).ToListAsync(ct);
        foreach (var row in rows)
        {
            Anchor(row, minutes[row.TrackingNo], bufferMinutes);
            await RetimeEventsAsync(row, ct);
        }

        var orderIds = rows.Where(r => r.OrderId != null).Select(r => r.OrderId!.Value).ToList();
        db.Incidents.RemoveRange(await db.Incidents
            .Where(i => orderIds.Contains(i.OrderId)
                        && (i.IncidentType.Code == "SLA_RISK" || i.IncidentType.Code == "SLA_LATE") && !i.Compensations.Any())
            .ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        return rows.Select(r => new FoodShowcaseTime(r.TrackingNo, r.Status, r.CreatedAt, r.PromisedAt)).ToList();
    }

    /// <summary>Açık vitrin siparişlerinin en erken söz saati: bu saate kadar hiçbiri "Gecikti" görünmez. Açık sipariş yoksa null.</summary>
    public static DateTime? FreshUntil(IEnumerable<FoodShowcaseTime> rows) =>
        rows.Where(r => FoodStatuses.Open.Contains(r.Status)).Select(r => r.PromisedAt).Min();

    private void Anchor(FoodOrder row, int minutesAgo, int bufferMinutes)
    {
        var now = Now();
        var created = now.AddMinutes(-minutesAgo);
        var prep = row.Restaurant.PrepMinutes;
        row.CreatedAt = created;
        if (row.AcceptedAt is not null) row.AcceptedAt = created.AddMinutes(2);
        if (row.PickedUpAt is not null) row.PickedUpAt = Min(created.AddMinutes(2 + prep), now.AddMinutes(-1));
        if (row.DeliveredAt is not null) row.DeliveredAt = Min(created.AddMinutes(2 + prep + 12), now.AddMinutes(-1));
        var km = GeoPoint.DistanceKm(new GeoPoint((double)row.Restaurant.Lat, (double)row.Restaurant.Lng), new GeoPoint((double)row.Lat, (double)row.Lng));
        // Söz: kabul + hazırlık + restorandan müşteriye yol + 10 dk (FoodMotion, canlı siparişle aynı kural).
        var promised = FoodMotion.PromisedAt(created.AddMinutes(2), prep, km, Speed);
        // Açık vitrin siparişi sunum boyunca "Gecikti" görünmesin.
        if (FoodStatuses.Open.Contains(row.Status) && promised < now.AddMinutes(bufferMinutes)) promised = now.AddMinutes(bufferMinutes);
        row.PromisedAt = promised;
        if (row.Order is { } order)
        {
            order.CreatedAt = created;
            order.PromisedAt = promised;
        }
    }

    /// <summary>
    /// Vitrin siparişinin hareket ve teslimat saatlerini yeni zamanlara taşır: takip sayfası doğru saatleri gösterir, kuryenin konumu
    /// (FoodLiveService, bacağın başladığı hareket saatine göre) dünkü saatten hesaplanmaz.
    /// </summary>
    private async Task RetimeEventsAsync(FoodOrder row, CancellationToken ct)
    {
        if (row.OrderId is not { } orderId) return;
        var now = Now();
        var accepted = row.AcceptedAt ?? row.CreatedAt.AddMinutes(2);
        var assigned = Min(accepted.AddMinutes(1), now.AddMinutes(-1));
        var departed = row.PickedUpAt is { } pu ? Min(pu.AddMinutes(1), now.AddMinutes(-1)) : now;
        var at = new Dictionary<string, DateTime>
        {
            [DeliveryStatuses.Created] = row.CreatedAt,
            [DeliveryStatuses.Preparing] = accepted,
            [DeliveryStatuses.Packed] = assigned,
            [DeliveryStatuses.Assigned] = assigned,
            [DeliveryStatuses.PickedUp] = row.PickedUpAt ?? now,
            [DeliveryStatuses.OnTheWay] = departed,
            [DeliveryStatuses.Delivered] = row.DeliveredAt ?? now
        };
        var deliveries = await db.Deliveries.Where(d => d.OrderId == orderId).ToListAsync(ct);
        foreach (var d in deliveries)
        {
            if (d.AssignedAt is not null) d.AssignedAt = assigned;
            if (d.PickedUpAt is not null) d.PickedUpAt = row.PickedUpAt ?? d.PickedUpAt;
            if (d.DeliveredAt is not null) d.DeliveredAt = row.DeliveredAt ?? d.DeliveredAt;
        }
        var ids = deliveries.Select(d => d.DeliveryId).ToList();
        foreach (var e in await db.DeliveryEvents.Where(e => ids.Contains(e.DeliveryId)).ToListAsync(ct))
            if (at.TryGetValue(e.NewStatus, out var t)) e.CreatedAt = t;
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
