using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Reports;
using KuryeOps.Web.Services.Status;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Demo.Seed;

/// <summary>Yükleme sonucu: bölüm başına eklenen satır, atlanan bölüm/satırlar, demo giriş e-postaları, eşleme notları.</summary>
public sealed record SeedReport(IReadOnlyDictionary<string, int> Inserted, IReadOnlyList<string> Skipped,
    IReadOnlyList<string> DemoEmails, IReadOnlyList<string> Notes);

public interface IDemoSeedLoader
{
    /// <summary>Şifreyi çağıran çözer (<see cref="SeedPassword"/>); yükleyici yalnızca Identity'ye iletir, hiçbir yere yazmaz.</summary>
    Task<SeedReport> LoadAsync(DemoSeed seed, string password, CancellationToken ct = default);
}

/// <summary>
/// docs/seed/demo-seed.json'u veritabanına yükler. Kurallar:
/// yalnızca ekleme (var olan satır değiştirilmez ya da silinmez); eşleme anahtarları firma slug/ad, kullanıcı e-postası,
/// şube kodu, araç plakası, sipariş no, sevkiyat referansı; iki kez çalışınca sayılar değişmez.
/// Tablo/sütun yoksa bölüm atlanır ve rapora yazılır. Tarihler bugüne göre fark (İstanbul), gelecek tarih yok.
/// Sipariş alanı yerel saat, kargo/yük/yeniden planlama/teklif/servis durumu UTC tutar.
/// </summary>
public sealed partial class DemoSeedLoader(KuryeOpsDbContext db, ISeedUsers users, ISchemaProbe schema, TimeProvider clock,
    ILogger<DemoSeedLoader> log) : IDemoSeedLoader
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // Seed'de geçen ama veritabanında olmayabilecek noktalar (kodla eşlenir, yoksa eklenir).
    private static readonly (string Kind, string Code, string Name, string Country, decimal Lat, decimal Lon, decimal Km)[] KnownLocations =
    [
        ("Port", "TRAMB", "İstanbul / Ambarlı", "TR", 41.0m, 28.98m, 15), ("Port", "GRPIR", "Pire", "GR", 37.94m, 23.64m, 15),
        ("Port", "ESVLC", "Valencia", "ES", 39.44m, -0.32m, 15), ("Port", "NLRTM", "Rotterdam", "NL", 51.97m, 3.95m, 15),
        ("Airport", "IST", "İstanbul Havalimanı", "TR", 41.26m, 28.75m, 8), ("Airport", "FRA", "Frankfurt", "DE", 50.03m, 8.57m, 8),
        ("Station", "TRMRS", "Mersin Garı", "TR", 36.8m, 34.64m, 5), ("Station", "TRMLT", "Malatya Garı", "TR", 38.35m, 38.31m, 5),
        ("Station", "TRERZ", "Erzurum Garı", "TR", 39.9m, 41.27m, 5), ("Station", "TRKRS", "Kars", "TR", 40.61m, 43.1m, 5),
        ("Border", "GEAHK", "Ahılkelek (sınır)", "GE", 41.4m, 43.49m, 10), ("Station", "AZBAK", "Bakü", "AZ", 40.4m, 49.87m, 5),
    ];

    /// <summary>Mersin–Bakü demiryolu koridoru: aradaki istasyonlar rotaya eklenir (Konya/Ankara üzerinden değil).</summary>
    public static readonly string[] RailCorridor = ["TRMRS", "TRMLT", "TRERZ", "TRKRS", "GEAHK", "AZBAK"];

    private static readonly Dictionary<string, (decimal Lat, decimal Lon)> DistrictCenters = new()
    {
        ["Ataşehir"] = (40.9923m, 29.1244m), ["Beyoğlu"] = (41.0369m, 28.9850m), ["Beşiktaş"] = (41.0430m, 29.0060m),
        ["Fatih"] = (41.0190m, 28.9400m), ["Kadıköy"] = (40.9900m, 29.0300m), ["Kartal"] = (40.8900m, 29.1900m),
        ["Maltepe"] = (40.9350m, 29.1550m), ["Ümraniye"] = (41.0165m, 29.1245m), ["Üsküdar"] = (41.0230m, 29.0150m),
        ["Şişli"] = (41.0600m, 28.9870m), ["Pendik"] = (40.8770m, 29.2330m), ["Tuzla"] = (40.8160m, 29.3000m),
    };

    private static readonly Dictionary<string, string> MilestoneAliases = new() { ["Tren hareket etti"] = "DEP" };

    private readonly Dictionary<string, int> inserted = new();
    private readonly List<string> skipped = [];
    private readonly List<string> notes = [];
    private readonly Dictionary<string, Merchant> companies = new();
    private readonly Dictionary<string, Zone> zones = new();
    private readonly Dictionary<string, Customer> customers = new(StringComparer.OrdinalIgnoreCase);
    private DateTime utcNow, localNow;
    private DateOnly today;

    public async Task<SeedReport> LoadAsync(DemoSeed seed, string password, CancellationToken ct = default)
    {
        utcNow = clock.GetUtcNow().UtcDateTime;
        localNow = TrTime.Now(clock);
        today = ReportRules.TodayIstanbul(clock);
        foreach (var key in new[] { "Merchants", "Subscriptions", "Zones", "CargoHubs", "MerchantCargoHubs", "CargoVehicles", "Users", "Couriers",
                     "Customers", "Orders", "Deliveries", "DeliveryEvents", "Ratings", "DeliveryRescheduleRequests", "DistributionZones", "CargoShipments", "CargoEvents",
                     "Locations", "Carriers", "TransportUnits", "Shipments", "QuoteRequests", "Notifications", "ServiceHealthSamples" })
            inserted[key] = 0;

        foreach (var z in await db.Zones.ToListAsync(ct)) zones.TryAdd(z.ZoneName, z);

        if (await HasAsync("Firmalar", ct, "Merchants", "Merchants.Slug", "Subscriptions")) await CompaniesAsync(seed, ct);
        else return Report(seed);   // firma yoksa sonraki bölümlerin hiçbiri eşlenemez

        if (await HasAsync("Şubeler", ct, "CargoHubs", "CargoHubs.City")) await HubsAsync(seed, ct);
        if (await HasAsync("Şube sözleşmeleri", ct, "MerchantCargoHubs")) await ContractsAsync(seed, ct);
        if (await HasAsync("Araçlar", ct, "CargoVehicles")) await VehiclesAsync(seed, ct);
        await UsersAsync(seed, password, ct);
        if (await HasAsync("Kuryeler", ct, "Couriers")) await CouriersAsync(seed, ct);
        var ordersReady = await HasAsync("Siparişler", ct, "Orders", "Deliveries", "Customers", "CustomerAddresses");
        if (ordersReady)
        {
            await HistoryAsync(seed, ct);
            var reschedule = await HasAsync("Yeniden planlama", ct, "DeliveryRescheduleRequests");
            await ShowcaseAsync(seed, reschedule, ct);
            if (reschedule) await RescheduleAsync(seed, ct);
        }
        if (await HasAsync("Kargo", ct, "CargoShipments", "CargoShipments.DestinationHubId", "CargoShipments.CargoVehicleId", "CargoEvents"))
            await CargoAsync(seed, ct);
        if (await HasAsync("Deniz, hava, demiryolu", ct, "Shipments", "ShipmentLegs", "ShipmentMilestones", "Locations", "TransportUnits"))
            await FreightAsync(seed, ct);
        if (await HasAsync("Teklif talepleri", ct, "QuoteRequests", "QuoteRequests.PlanCode")) await QuotesAsync(seed, ct);
        if (await HasAsync("Bildirimler", ct, "Notifications")) await NotificationsAsync(seed, ct);
        if (seed.ServiceStatus is not null && await HasAsync("Servis durumu", ct, "ServiceHealthSamples")) await ServiceStatusAsync(seed.ServiceStatus, ct);

        return Report(seed);
    }

    private SeedReport Report(DemoSeed seed)
    {
        var emails = seed.PlatformUsers.Select(u => u.Email).Concat(seed.Companies.SelectMany(c => c.Users).Select(u => u.Email)).ToList();
        log.LogInformation("Demo seed: {Inserted} satır eklendi, {Skipped} atlama, {Notes} not.", inserted.Values.Sum(), skipped.Count, notes.Count);
        return new SeedReport(new Dictionary<string, int>(inserted), skipped.ToList(), emails, notes.ToList());
    }

    private async Task<bool> HasAsync(string section, CancellationToken ct, params string[] needs)
    {
        foreach (var need in needs)
        {
            var parts = need.Split('.');
            var ok = parts.Length == 1 ? await schema.HasTableAsync(parts[0], ct) : await schema.HasColumnAsync(parts[0], parts[1], ct);
            if (ok) continue;
            skipped.Add($"{section}: {need} veritabanında yok, bölüm atlandı.");
            return false;
        }
        return true;
    }

    private void Count(string key, int n = 1) => inserted[key] = inserted.GetValueOrDefault(key) + n;

    // ---- Firmalar, şubeler, sözleşmeler, araçlar ------------------------------------------------------------------

    private async Task CompaniesAsync(DemoSeed seed, CancellationToken ct)
    {
        var merchants = await db.Merchants.AsNoTracking().ToListAsync(ct);
        var plans = await db.Plans.AsNoTracking().ToListAsync(ct);
        foreach (var c in seed.Companies)
        {
            var m = merchants.FirstOrDefault(x => x.Slug == c.Slug) ?? merchants.FirstOrDefault(x => x.Slug == null && SameName(x.MerchantName, c.Name));
            if (m is not null) { companies[c.Slug] = m; continue; }
            var zone = ZoneFor(c.Store?.District ?? "Kadıköy", c.Store?.Lat, c.Store?.Lon);
            m = new Merchant
            {
                MerchantName = c.Name, Slug = c.Slug, Zone = zone, AddressLine = c.Store?.Address, TaxNumber = c.TaxNo, IsActive = true
            };
            db.Merchants.Add(m);
            Count("Merchants");
            if (c.Plan is { } planName)
            {
                var plan = plans.FirstOrDefault(p => p.Code == planName.ToLowerInvariant());
                if (plan is null) notes.Add($"{c.Name}: '{planName}' paketi bulunamadı, paketsiz eklendi.");
                else
                {
                    db.Subscriptions.Add(new Subscription { Merchant = m, PlanId = plan.PlanId, StartedAt = utcNow.AddDays(-30), Status = "Active" });
                    Count("Subscriptions");
                }
            }
            companies[c.Slug] = m;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>"Moda Kitabevi A.Ş." ile "Moda Kitabevi" aynı firma sayılır.</summary>
    public static bool SameName(string a, string b) => NormalizeName(a) == NormalizeName(b);

    private static string NormalizeName(string s)
    {
        var n = s.Trim().ToLower(Tr);
        foreach (var suffix in new[] { " a.ş.", " a.ş", " ltd. şti.", " ltd. şti", " ltd.", " şti." })
            if (n.EndsWith(suffix, StringComparison.Ordinal)) n = n[..^suffix.Length].TrimEnd();
        return n;
    }

    private Zone ZoneFor(string district, decimal? lat = null, decimal? lon = null)
    {
        if (zones.TryGetValue(district, out var z)) return z;
        var (cLat, cLon) = DistrictCenters.TryGetValue(district, out var c) ? c : (lat ?? 41.0m, lon ?? 29.0m);
        z = new Zone { ZoneName = district, City = "İstanbul", CenterLat = cLat, CenterLng = cLon, IsActive = true, TrafficFactor = 1.0m };
        db.Zones.Add(z);
        Count("Zones");
        zones[district] = z;
        return z;
    }

    private async Task HubsAsync(DemoSeed seed, CancellationToken ct)
    {
        var codes = (await db.CargoHubs.AsNoTracking().Select(h => h.Code).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var h in seed.HubsNew.Where(h => !codes.Contains(h.Code)))
        {
            db.CargoHubs.Add(new CargoHub
            {
                Code = h.Code, HubName = h.Name, Kind = HubKind(h.Type), District = h.District, City = h.City,
                AddressLine = $"{h.District}, {h.City}", Lat = h.Lat, Lon = h.Lon, IsActive = true
            });
            Count("CargoHubs");
        }
        await db.SaveChangesAsync(ct);
    }

    private static string HubKind(string type) => type switch { "Depo" => "Depot", "Aktarma merkezi" => "Transfer", _ => "Branch" };

    private async Task<Dictionary<string, CargoHub>> HubMapAsync(CancellationToken ct) =>
        (await db.CargoHubs.AsNoTracking().ToListAsync(ct)).GroupBy(h => h.Code, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    private async Task ContractsAsync(DemoSeed seed, CancellationToken ct)
    {
        var hubs = await HubMapAsync(ct);
        var existing = (await db.MerchantCargoHubs.AsNoTracking().Select(x => new { x.MerchantId, x.CargoHubId }).ToListAsync(ct))
            .Select(x => (x.MerchantId, x.CargoHubId)).ToHashSet();
        foreach (var c in seed.Companies.Where(c => !c.Existing && companies.ContainsKey(c.Slug)))
            foreach (var code in c.HubCodes)
            {
                if (!hubs.TryGetValue(code, out var hub)) { skipped.Add($"Şube sözleşmesi: {c.Name} için {code} şubesi yok."); continue; }
                var id = companies[c.Slug].MerchantId;
                if (!existing.Add((id, hub.CargoHubId))) continue;
                db.MerchantCargoHubs.Add(new MerchantCargoHub { MerchantId = id, CargoHubId = hub.CargoHubId, ContractedAt = utcNow.AddDays(-60) });
                Count("MerchantCargoHubs");
            }
        await db.SaveChangesAsync(ct);
    }

    private async Task VehiclesAsync(DemoSeed seed, CancellationToken ct)
    {
        var hubs = await HubMapAsync(ct);
        var plates = (await db.CargoVehicles.AsNoTracking().Select(v => v.PlateNo).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var v in seed.Vehicles.Where(v => !plates.Contains(v.Plate)))
        {
            if (!companies.TryGetValue(v.Company, out var m)) { skipped.Add($"Araç {v.Plate}: {v.Company} firması yok."); continue; }
            db.CargoVehicles.Add(new CargoVehicle
            {
                PlateNo = v.Plate, VehicleKind = v.Type, CapacityKg = v.CapacityKg, MerchantId = m.MerchantId,
                HomeHubId = v.HomeHub is { } code && hubs.TryGetValue(code, out var hub) ? hub.CargoHubId : null,
                Status = v.Status switch { "Yolda" => "OnRoute", "Bakımda" => "Maintenance", _ => "Available" },
                CreatedAt = utcNow.AddDays(-90)
            });
            Count("CargoVehicles");
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- Kullanıcılar ve kuryeler ----------------------------------------------------------------------------------

    private async Task UsersAsync(DemoSeed seed, string password, CancellationToken ct)
    {
        foreach (var u in seed.PlatformUsers)
        {
            if (await users.IdOfAsync(u.Email, ct) is not null) continue;
            var role = u.Role == "ModeOperator"
                ? u.Mode switch { "sea" => Roles.SeaOperator, "air" => Roles.AirOperator, "rail" => Roles.RailOperator, _ => Roles.CargoOperator }
                : u.Role;
            await users.CreateAsync(u.Email, u.FullName, password, [role], new Dictionary<string, string>(), ct);
            Count("Users");
        }
        foreach (var c in seed.Companies)
            foreach (var u in c.Users)
            {
                if (!companies.TryGetValue(c.Slug, out var m) || await users.IdOfAsync(u.Email, ct) is not null) continue;
                var claims = new Dictionary<string, string> { [AppClaims.MerchantId] = m.MerchantId.ToString() };
                if (u.IsCompanyManager) claims[AppClaims.CompanyManager] = "true";
                await users.CreateAsync(u.Email, u.FullName, password, [Roles.MerchantStaff], claims, ct);
                Count("Users");
            }
    }

    private async Task CouriersAsync(DemoSeed seed, CancellationToken ct)
    {
        var known = (await db.Couriers.AsNoTracking().Select(c => c.FullName).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var states = seed.CouriersNew.ToDictionary(c => c.FullName, c => c.State);
        // Mevcut adlar, yeni kuryeler, profillerin kurye havuzu ve vitrin siparişlerinin kuryeleri; eksik olan eklenir.
        var names = seed.CouriersNew.Select(c => c.FullName)
            .Concat(seed.OrderProfiles.SelectMany(p => p.CourierPool))
            .Concat(seed.ShowcaseOrders.Select(o => o.Courier).OfType<string>())
            .Distinct().ToList();
        foreach (var name in names.Where(n => !known.Contains(n)))
        {
            var state = states.GetValueOrDefault(name, "Müsait");
            db.Couriers.Add(new Courier
            {
                FullName = name, Phone = PhoneFor(StableNumber(name) % 10000), MaxActiveOrders = 3,
                Status = state switch { "Meşgul" => "Busy", "Çevrimdışı" => "Offline", _ => "Available" },
                HireDate = today.AddDays(-120 - StableNumber(name) % 400), IsActive = true
            });
            Count("Couriers");
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- Siparişler -------------------------------------------------------------------------------------------------

    private sealed record OrderLookups(Dictionary<string, int> Statuses, int PackageTypeId, IReadOnlyList<SlaPolicy> Slas,
        Dictionary<string, int> Couriers, int? FailureReasonId);

    private async Task<OrderLookups?> LookupsAsync(CancellationToken ct)
    {
        var statuses = await db.OrderStatuses.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.OrderStatusId, ct);
        var packages = await db.PackageTypes.AsNoTracking().OrderBy(p => p.PackageTypeId).ToListAsync(ct);
        var slas = await db.SlaPolicies.AsNoTracking().OrderBy(s => s.TargetMinutes).ToListAsync(ct);
        if (statuses.Count == 0 || packages.Count == 0 || slas.Count == 0)
        {
            skipped.Add("Siparişler: sipariş durumu, paket tipi ya da SLA politikası tanımlı değil.");
            return null;
        }
        var couriers = (await db.Couriers.AsNoTracking().ToListAsync(ct)).GroupBy(c => c.FullName).ToDictionary(g => g.Key, g => g.Min(c => c.CourierId));
        var failure = await db.FailureReasons.AsNoTracking().OrderBy(f => f.FailureReasonId).Select(f => (int?)f.FailureReasonId).FirstOrDefaultAsync(ct);
        var package = packages.FirstOrDefault(p => p.TypeName == "Küçük koli") ?? packages[0];
        return new OrderLookups(statuses, package.PackageTypeId, slas, couriers, failure);
    }

    private static int SlaFor(IReadOnlyList<SlaPolicy> slas, int minutes) =>
        slas.OrderBy(s => Math.Abs(s.TargetMinutes - minutes)).ThenByDescending(s => s.TargetMinutes).First().SlaPolicyId;

    private async Task<HashSet<string>> ExistingOrderNosAsync(IReadOnlyCollection<string> numbers, CancellationToken ct) =>
        (await db.Orders.AsNoTracking().Where(o => numbers.Contains(o.OrderNo)).Select(o => o.OrderNo).ToListAsync(ct)).ToHashSet();

    private static readonly string[] FirstNames = ["Ayşe", "Mehmet", "Zeynep", "Can", "Elif", "Burak", "Selin", "Emre", "Deniz", "Ece", "Kaan", "Derya", "Onur", "Gizem", "Arda", "Nil"];
    private static readonly string[] LastNames = ["Yılmaz", "Kaya", "Demir", "Şahin", "Çelik", "Arslan", "Koç", "Öztürk", "Aydın", "Kurt", "Polat", "Erdem"];

    private async Task<Customer> CustomerAsync(string email, string fullName, string phone, string district, string addressLine,
        decimal? lat, decimal? lon, CancellationToken ct)
    {
        if (customers.TryGetValue(email, out var cached)) return cached;
        var c = await db.Customers.Include(x => x.CustomerAddresses).FirstOrDefaultAsync(x => x.Email == email, ct);
        if (c is null)
        {
            c = new Customer { FullName = fullName, Email = email, Phone = phone, CustomerType = "Individual", CreatedAt = localNow.AddDays(-60) };
            c.CustomerAddresses.Add(new CustomerAddress
            {
                Zone = ZoneFor(district), Title = "Ev", AddressLine = addressLine, Lat = lat, Lng = lon, IsDefault = true
            });
            db.Customers.Add(c);
            Count("Customers");
        }
        customers[email] = c;
        return c;
    }

    private async Task HistoryAsync(DemoSeed seed, CancellationToken ct)
    {
        if (await LookupsAsync(ct) is not { } lk) return;
        foreach (var p in seed.OrderProfiles)
        {
            if (!companies.TryGetValue(p.Company, out var m)) { skipped.Add($"Geçmiş siparişler: {p.Company} firması yok."); continue; }
            var generated = OrderGenerator.Generate(p, today, clock);
            var existing = await ExistingOrderNosAsync(generated.Select(g => g.OrderNo).ToList(), ct);
            var sla = SlaFor(lk.Slas, p.SlaMinutes);
            foreach (var (g, i) in generated.Select((g, i) => (g, i)).Where(x => !existing.Contains(x.g.OrderNo)))
            {
                var k = StableNumber(g.OrderNo) % 3;
                var email = $"{p.Company}.{Ascii(g.District)}.{k}@musteri.example";
                var name = $"{FirstNames[StableNumber(email) % FirstNames.Length]} {LastNames[StableNumber(email + "s") % LastNames.Length]}";
                var center = DistrictCenters.GetValueOrDefault(g.District, (41.0m, 29.0m));
                var customer = await CustomerAsync(email, name, PhoneFor(StableNumber(email) % 10000), g.District,
                    $"{g.District} Örnek Sk. No: {k + 1}", center.Item1, center.Item2, ct);
                var code = g.Outcome switch
                {
                    "failed" => "Failed", "cancelled" => "Cancelled", "returned" => "Returned", _ => "Delivered"
                };
                var end = Min(g.CreatedAt.AddMinutes(g.Minutes), localNow);
                var order = NewOrder(g.OrderNo, customer, m.MerchantId, lk, code, sla, g.Value, Math.Round(g.Minutes / 6m, 1), g.CreatedAt, g.PromisedAt);
                var courierId = code == "Cancelled" ? null : (int?)lk.Couriers.GetValueOrDefault(g.Courier);
                var delivery = new Delivery
                {
                    Order = order, Status = code, CourierId = courierId is 0 ? null : courierId,
                    AssignedAt = code == "Cancelled" ? null : Min(g.CreatedAt.AddMinutes(3), end),
                    PickedUpAt = code == "Cancelled" ? null : Min(g.CreatedAt.AddMinutes(Math.Min(12, g.Minutes / 2)), end),
                    DeliveredAt = g.Delivered ? end : null, EstimatedMinutes = p.SlaMinutes, TrafficFactor = 1.0m,
                    FailureReasonId = code is "Failed" or "Returned" ? lk.FailureReasonId : null
                };
                db.Orders.Add(order);
                db.Deliveries.Add(delivery);
                db.DeliveryEvents.Add(new DeliveryEvent { Delivery = delivery, OldStatus = null, NewStatus = code, CreatedAt = end, CreatedBy = "seed" });
                Count("Orders"); Count("Deliveries"); Count("DeliveryEvents");
                if (g.Rating is { } score)
                {
                    db.Ratings.Add(new Rating { Delivery = delivery, Customer = customer, Score = score, CreatedAt = end });
                    Count("Ratings");
                }
            }
            await db.SaveChangesAsync(ct);
        }
    }

    private Order NewOrder(string no, Customer customer, int merchantId, OrderLookups lk, string code, int sla, decimal total, decimal km,
        DateTime created, DateTime promised) => new()
    {
        OrderNo = no, Customer = customer, DeliveryAddress = customer.CustomerAddresses.First(), MerchantId = merchantId,
        PackageTypeId = lk.PackageTypeId, SlaPolicyId = sla, OrderStatusId = lk.Statuses[code], WeightKg = 1.5m, DistanceKm = km,
        DeliveryFee = 0, DiscountAmount = 0, TotalAmount = total, CreatedAt = created, PromisedAt = promised,
        TrackingToken = TrackingTokens.New(), RowVersion = new byte[8]
    };

    private static readonly string[] Flow = ["Created", "Preparing", "Packed", "Assigned", "PickedUp", "OnTheWay"];

    private async Task ShowcaseAsync(DemoSeed seed, bool rescheduleReady, CancellationToken ct)
    {
        if (await LookupsAsync(ct) is not { } lk) return;
        var existing = await ExistingOrderNosAsync(seed.ShowcaseOrders.Select(o => o.Number).ToList(), ct);
        // Onaylanmış yeniden planlama talebi olan siparişin söz verilen zamanı yeni pencerenin sonudur (RescheduleService ile aynı).
        var approved = rescheduleReady
            ? seed.RescheduleRequests.Where(r => r.Status == "Onaylandı").ToDictionary(r => r.Order, r => today.AddDays(r.RequestedDaysFromNow).ToDateTime(Window(r.Window).End))
            : [];
        foreach (var s in seed.ShowcaseOrders.Where(s => !existing.Contains(s.Number)))
        {
            if (!companies.TryGetValue(s.Company, out var m)) { skipped.Add($"Vitrin siparişi {s.Number}: {s.Company} firması yok."); continue; }
            var code = s.Status switch { "Yolda" => "OnTheWay", "Kurye atandı" => "Assigned", "Paketlendi" => "Packed", _ => "Created" };
            var created = localNow.AddMinutes(-s.CreatedMinutesAgo);
            var place = s.Dropoff;
            var customer = await CustomerAsync($"alici.{s.Number.ToLowerInvariant()}@musteri.example", s.RecipientName, PhoneFor(int.Parse(s.RecipientPhoneLast4)),
                place.District, $"{place.Neighborhood} Mah., Örnek Sk. No: 3, {place.District}", place.Lat, place.Lon, ct);
            var promised = approved.TryGetValue(s.Number, out var p) ? p : created.AddMinutes(s.PromisedMinutes);
            var order = NewOrder(s.Number, customer, m.MerchantId, lk, code, SlaFor(lk.Slas, s.PromisedMinutes), 250m + StableNumber(s.Number) % 900,
                3.2m, created, promised);
            var steps = Flow[..(Array.IndexOf(Flow, code) + 1)];
            var at = (int i) => created.AddMinutes((localNow - created).TotalMinutes * i / (steps.Length + 1));
            var courierId = s.Courier is { } name && lk.Couriers.TryGetValue(name, out var cid) ? cid : (int?)null;
            var delivery = new Delivery
            {
                Order = order, Status = code, CourierId = courierId, EstimatedMinutes = s.PromisedMinutes, TrafficFactor = 1.0m,
                AssignedAt = courierId is null ? null : at(Array.IndexOf(steps, "Assigned")),
                PickedUpAt = code == "OnTheWay" ? at(Array.IndexOf(steps, "PickedUp")) : null
            };
            db.Orders.Add(order);
            db.Deliveries.Add(delivery);
            Count("Orders"); Count("Deliveries");
            for (var i = 0; i < steps.Length; i++)
            {
                db.DeliveryEvents.Add(new DeliveryEvent
                {
                    Delivery = delivery, OldStatus = i == 0 ? null : steps[i - 1], NewStatus = steps[i], CreatedAt = at(i), CreatedBy = "seed"
                });
                Count("DeliveryEvents");
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static (TimeOnly Start, TimeOnly End) Window(string window)
    {
        var parts = window.Split('-', StringSplitOptions.TrimEntries);
        return (TimeOnly.ParseExact(parts[0], "HH:mm", CultureInfo.InvariantCulture), TimeOnly.ParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture));
    }

    private async Task RescheduleAsync(DemoSeed seed, CancellationToken ct)
    {
        var decider = seed.PlatformUsers.FirstOrDefault(u => u.Role == Roles.Dispatcher)?.Email;
        foreach (var r in seed.RescheduleRequests)
        {
            var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.OrderNo == r.Order, ct);
            if (order is null) { skipped.Add($"Yeniden planlama: {r.Order} siparişi yok."); continue; }
            if (await db.DeliveryRescheduleRequests.AnyAsync(x => x.OrderId == order.OrderId, ct)) continue;
            var (start, end) = Window(r.Window);
            var status = r.Status switch { "Onaylandı" => "Approved", "Reddedildi" => "Rejected", _ => "Pending" };
            var reason = r.Reason switch
            {
                "Evde olmayacağım" => "not_home",
                _ when r.Reason.Contains("adres", StringComparison.OrdinalIgnoreCase) => "other_address",
                _ when r.Reason.StartsWith("Yarın", StringComparison.Ordinal) => "other_day",
                _ => "other"
            };
            db.DeliveryRescheduleRequests.Add(new DeliveryRescheduleRequest
            {
                OrderId = order.OrderId, RequestedDate = today.AddDays(r.RequestedDaysFromNow), WindowStart = start, WindowEnd = end,
                ReasonCode = status == "Rejected" ? "other" : reason,
                Note = status == "Rejected" || reason == "not_home" ? null : r.Reason,
                Status = status, RejectReason = status == "Rejected" ? r.Reason : null,
                CreatedAt = utcNow.AddMinutes(-40), DecidedAt = status == "Pending" ? null : utcNow.AddMinutes(-15),
                DecidedBy = status == "Pending" ? null : decider
            });
            Count("DeliveryRescheduleRequests");
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- Kargo ------------------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, string> CargoStatusMap = new()
    {
        ["Kabul edildi"] = CargoStatuses.Accepted, ["Şubede"] = CargoStatuses.AtBranch, ["Aktarma merkezine yolda"] = CargoStatuses.ToTransfer,
        ["Aktarma merkezinde"] = CargoStatuses.AtTransfer, ["Dağıtım şubesinde"] = CargoStatuses.AtDistribution,
        ["Dağıtıma çıktı"] = CargoStatuses.OutForDelivery, ["Teslim edildi"] = CargoStatuses.Delivered,
        ["Teslim edilemedi"] = CargoStatuses.DeliveryFailed, ["Şubede bekliyor"] = CargoStatuses.HeldAtBranch,
    };

    private static string[] CargoPath(string status) => status switch
    {
        CargoStatuses.DeliveryFailed => [.. CargoStatuses.Steps[..6], CargoStatuses.DeliveryFailed],
        CargoStatuses.HeldAtBranch => [.. CargoStatuses.Steps[..5], CargoStatuses.HeldAtBranch],
        _ => CargoStatuses.Steps[..(Array.IndexOf(CargoStatuses.Steps, status) + 1)]
    };

    private async Task CargoAsync(DemoSeed seed, CancellationToken ct)
    {
        var hubs = await HubMapAsync(ct);
        var vehicles = await db.CargoVehicles.AsNoTracking().ToListAsync(ct);
        var refs = seed.CargoShipments.Select(c => c.Reference).ToList();
        var existing = (await db.CargoShipments.AsNoTracking().Where(c => refs.Contains(c.TrackingNo)).Select(c => c.TrackingNo).ToListAsync(ct)).ToHashSet();
        foreach (var c in seed.CargoShipments.Where(c => !existing.Contains(c.Reference)))
        {
            if (!companies.TryGetValue(c.Company, out var m)) { skipped.Add($"Kargo {c.Reference}: {c.Company} firması yok."); continue; }
            if (!(await ModesAsync(m.MerchantId, ct)).Contains(OpsModes.Cargo)) { skipped.Add($"Kargo {c.Reference}: {m.MerchantName} paketinde kargo yok."); continue; }
            if (!hubs.TryGetValue(c.OriginHub, out var origin)) { skipped.Add($"Kargo {c.Reference}: {c.OriginHub} şubesi yok."); continue; }
            if (!CargoStatusMap.TryGetValue(c.Status, out var status)) { skipped.Add($"Kargo {c.Reference}: '{c.Status}' durumu tanınmadı."); continue; }
            var dest = c.DestinationHub is { } d && hubs.TryGetValue(d, out var dh) ? dh : null;
            var vehicle = c.Vehicle is { } plate ? vehicles.FirstOrDefault(v => string.Equals(v.PlateNo, plate, StringComparison.OrdinalIgnoreCase)) : null;
            if (vehicle is not null && vehicle.MerchantId != m.MerchantId)
            {
                notes.Add($"Kargo {c.Reference}: {vehicle.PlateNo} başka firmanın aracı, araçsız eklendi.");
                vehicle = null;
            }
            var path = CargoPath(status);
            var created = c.CreatedDaysAgo == 0 ? utcNow.AddHours(-2 - StableNumber(c.Reference) % 3) : utcNow.AddDays(-c.CreatedDaysAgo).AddHours(-(StableNumber(c.Reference) % 6));
            var last = c.CreatedDaysAgo == 0 ? utcNow.AddMinutes(-20) : Min(created.AddHours(Math.Min(20 * path.Length, c.CreatedDaysAgo * 24 - 1)), utcNow.AddMinutes(-20));
            var at = (int i) => path.Length == 1 ? created : created.AddMinutes((last - created).TotalMinutes * i / (path.Length - 1));
            var near = dest ?? origin;
            var zone = await ZoneForCargoAsync(c, near, ct);
            var jitter = (StableNumber(c.Reference) % 200 - 100) / 10000m;
            var shipment = new CargoShipment
            {
                MerchantId = m.MerchantId, TrackingNo = c.Reference, TrackingToken = TrackingTokens.New(), SenderName = m.MerchantName,
                RecipientName = c.RecipientName, RecipientPhone = PhoneFor(int.Parse(c.RecipientPhoneLast4)), District = c.District,
                Neighbourhood = c.Neighborhood, AddressLine = $"{c.Neighborhood} Mah., Örnek Sk. No: 5, {c.District}/{c.City}",
                Lat = near.Lat + jitter, Lon = near.Lon - jitter, WeightKg = c.WeightKg, Desi = Math.Max(1, Math.Round(c.WeightKg * 0.8m, 2)),
                Status = status, OriginHubId = origin.CargoHubId, DestinationHubId = dest?.CargoHubId, CargoVehicleId = vehicle?.CargoVehicleId,
                DistributionZone = zone,
                CreatedAt = created, UpdatedAt = at(path.Length - 1), DeliveredAt = status == CargoStatuses.Delivered ? at(path.Length - 1) : null,
                RowVersion = new byte[8]
            };
            db.CargoShipments.Add(shipment);
            Count("CargoShipments");
            for (var i = 0; i < path.Length; i++)
            {
                var hubId = path[i] is CargoStatuses.Accepted or CargoStatuses.AtBranch or CargoStatuses.ToTransfer ? origin.CargoHubId
                    : path[i] == CargoStatuses.AtTransfer ? (int?)null : (dest ?? origin).CargoHubId;
                db.CargoEvents.Add(new CargoEvent
                {
                    CargoShipment = shipment, Status = path[i], CargoHubId = hubId, ActorRole = Roles.CargoOperator, CreatedBy = "seed", CreatedAt = at(i)
                });
                Count("CargoEvents");
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Kargonun dağıtım bölgesi ("bölge yok" görünmesin): (1) alıcının ilçe + mahallesi tanımlı bir bölgedeyse ve o bölge teslim
    /// şubesine bağlıysa o bölge; (2) teslim şubesinin (varış, yoksa kabul) etkin ilk bölgesi; (3) yoksa o şube için yeni bölge
    /// "DZ-{şube kodu}" (yalnız ekleme; aynı kodla ikinci kez eklenmez). Var olan bölgeye ya da mahalleye dokunulmaz.
    /// </summary>
    private async Task<DistributionZone> ZoneForCargoAsync(SeedCargo c, CargoHub hub, CancellationToken ct)
    {
        var area = await db.DistributionZoneAreas.Include(a => a.DistributionZone)
            .FirstOrDefaultAsync(a => a.District == c.District && a.Neighbourhood == c.Neighborhood && a.DistributionZone.IsActive
                                      && a.DistributionZone.CargoHubId == hub.CargoHubId, ct);
        if (area is not null) return area.DistributionZone;
        var local = db.DistributionZones.Local.Where(z => z.CargoHubId == hub.CargoHubId && z.IsActive).OrderBy(z => z.DistributionZoneId).FirstOrDefault();
        if (local is not null) return local;
        var existing = await db.DistributionZones.Where(z => z.CargoHubId == hub.CargoHubId && z.IsActive).OrderBy(z => z.DistributionZoneId).FirstOrDefaultAsync(ct);
        if (existing is not null) return existing;
        var code = ZoneCode(hub.Code);
        var zone = db.DistributionZones.Local.FirstOrDefault(z => z.Code == code) ?? await db.DistributionZones.FirstOrDefaultAsync(z => z.Code == code, ct);
        if (zone is not null) return zone;
        zone = new DistributionZone { Code = code, ZoneName = $"{hub.HubName} dağıtım", District = hub.District, CargoHubId = hub.CargoHubId, IsActive = true };
        db.DistributionZones.Add(zone);
        Count("DistributionZones");
        return zone;
    }

    /// <summary>"IST-ESY" → "DZ-ISTESY" (UQ_DistributionZones_Code, en fazla 12 karakter).</summary>
    public static string ZoneCode(string hubCode)
    {
        var compact = new string(hubCode.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return ("DZ-" + compact)[..Math.Min(12, 3 + compact.Length)];
    }

    private readonly Dictionary<int, HashSet<string>> modeCache = new();

    /// <summary>Firmanın etkin paketindeki modlar (kurye her pakette var).</summary>
    private async Task<HashSet<string>> ModesAsync(int merchantId, CancellationToken ct)
    {
        if (modeCache.TryGetValue(merchantId, out var cached)) return cached;
        var features = await db.Subscriptions.AsNoTracking().Where(s => s.MerchantId == merchantId && s.Status == "Active")
            .Select(s => s.Plan.FeaturesJson).FirstOrDefaultAsync(ct);
        var modes = new HashSet<string> { OpsModes.Courier };
        if (features is not null)
        {
            using var doc = JsonDocument.Parse(features);
            foreach (var mode in new[] { OpsModes.Cargo, TransportModes.Sea, TransportModes.Air, TransportModes.Rail })
                if (doc.RootElement.TryGetProperty("mode_" + mode, out var v) && v.ValueKind == JsonValueKind.True) modes.Add(mode);
        }
        return modeCache[merchantId] = modes;
    }

    // ---- Deniz, hava, demiryolu ---------------------------------------------------------------------------------------

    private sealed record FreightSeed(string Mode, string Reference, string Company, string Origin, string Destination, IReadOnlyList<string> Via,
        string Carrier, string UnitRef, string UnitName, string UnitKind, string Consignee, string Cargo, string CurrentMilestone,
        int BookedDaysAgo, int FreeDays, IReadOnlyList<string> MilestoneNames, Action<Shipment> Equip);

    private async Task FreightAsync(DemoSeed seed, CancellationToken ct)
    {
        var trains = seed.Trains.ToDictionary(t => t.Code);
        var list = new List<FreightSeed>();
        list.AddRange(seed.SeaBookings.Select(b => new FreightSeed(TransportModes.Sea, b.Reference, b.Company, b.Origin, b.Destination, b.Via,
            b.Carrier, "IMO98" + (StableNumber(b.Vessel) % 100000).ToString("00000"), b.Vessel, "Vessel", b.Consignee, b.Cargo, b.CurrentMilestone,
            b.BookedDaysAgo, b.FreeDays, seed.SeaMilestones, s =>
            {
                var eq = new ShipmentEquipment { Kind = ContainerKind(b.ContainerType), Number = b.Container, WeightKg = s.WeightKg };
                s.ShipmentEquipments.Add(eq);
                s.ShipmentDocuments.Add(new ShipmentDocument { Kind = "HBL", Number = "HBL-" + b.Reference, IssuedAt = s.CreatedAt });
            })));
        list.AddRange(seed.AirShipments.Select(a => new FreightSeed(TransportModes.Air, a.Awb, a.Company, a.Origin, a.Destination, [],
            a.Carrier, a.Flight.Replace(" ", ""), a.Flight, "Flight", a.Consignee, a.Cargo, a.CurrentMilestone, a.BookedDaysAgo, 0, seed.AirMilestones, s =>
            {
                s.ShipmentEquipments.Add(new ShipmentEquipment { Kind = "ULD", Number = a.Uld, WeightKg = s.WeightKg });
                s.ShipmentDocuments.Add(new ShipmentDocument { Kind = "AWB", Number = a.Awb, IssuedAt = s.CreatedAt });
            })));
        list.AddRange(seed.RailShipments.Select(r => new FreightSeed(TransportModes.Rail, r.Reference, r.Company, r.Origin, r.Destination, r.Via,
            trains.TryGetValue(r.Train, out var t) ? t.Carrier : "Orta Koridor Demiryolu", r.Train, trains.TryGetValue(r.Train, out var tn) ? tn.Name : r.Train,
            "Train", r.Consignee, r.Cargo, r.CurrentMilestone, r.BookedDaysAgo, r.FreeDays, [], s =>
            {
                for (var i = 0; i < r.Wagons.Count; i++)
                {
                    var eq = new ShipmentEquipment { Kind = "Wagon", Number = r.Wagons[i] };
                    s.ShipmentEquipments.Add(eq);
                    s.ShipmentDocuments.Add(new ShipmentDocument { Kind = r.Document, Number = $"{r.Document} {r.Reference}-{i + 1:00}", ShipmentEquipment = eq, IssuedAt = s.CreatedAt });
                }
            })));

        var refs = list.Select(f => f.Reference).ToList();
        var existing = (await db.Shipments.AsNoTracking().Where(s => refs.Contains(s.ReferenceNo)).Select(s => s.ReferenceNo).ToListAsync(ct)).ToHashSet();
        var templates = await db.MilestoneTemplates.AsNoTracking().OrderBy(t => t.Seq).ToListAsync(ct);
        foreach (var f in list.Where(f => !existing.Contains(f.Reference)))
        {
            if (!companies.TryGetValue(f.Company, out var m)) { skipped.Add($"Sevkiyat {f.Reference}: {f.Company} firması yok."); continue; }
            if (!(await ModesAsync(m.MerchantId, ct)).Contains(f.Mode)) { skipped.Add($"Sevkiyat {f.Reference}: {m.MerchantName} paketinde {f.Mode} yok."); continue; }
            var modeTemplates = templates.Where(t => t.Mode == f.Mode).ToList();
            var current = MatchMilestone(f, modeTemplates);
            if (current is null) { skipped.Add($"Sevkiyat {f.Reference}: '{f.CurrentMilestone}' kilometre taşı eşlenemedi."); continue; }

            var codes = new[] { f.Origin }.Concat(f.Via).Append(f.Destination).ToList();
            if (f.Mode == TransportModes.Rail) codes = ExpandRail(codes);
            var locations = new Dictionary<string, Location>();
            foreach (var code in codes.Distinct()) if (await LocationAsync(code, ct) is { } loc) locations[code] = loc;
            if (codes.FirstOrDefault(c => !locations.ContainsKey(c)) is { } missing) { skipped.Add($"Sevkiyat {f.Reference}: {missing} konumu yok."); continue; }
            var carrier = await CarrierAsync(f.Mode, f.Carrier, ct);
            var unit = await UnitAsync(f.Mode, f.UnitKind, f.UnitRef, f.UnitName, carrier, ct);

            var created = utcNow.AddDays(-f.BookedDaysAgo).AddHours(f.BookedDaysAgo == 0 ? -3 : -(StableNumber(f.Reference) % 6));
            var s = new Shipment
            {
                MerchantId = m.MerchantId, Mode = f.Mode, ReferenceNo = f.Reference, TrackingToken = TrackingTokens.New(),
                OriginLocation = locations[codes[0]], DestinationLocation = locations[codes[^1]], Carrier = carrier, TransportUnit = unit,
                Shipper = m.MerchantName, Consignee = f.Consignee, CargoDescription = f.Cargo, Pieces = Pieces(f.Cargo), WeightKg = Weight(f.Cargo),
                FreeDays = f.FreeDays, CurrentMilestoneSeq = current.Value, Status = ShipmentStatuses.Booked, CreatedAt = created, RowVersion = new byte[8]
            };
            for (var i = 1; i < codes.Count; i++)
                s.ShipmentLegs.Add(new ShipmentLeg { Seq = i, FromLocation = locations[codes[i - 1]], ToLocation = locations[codes[i]], TransportUnit = unit });
            f.Equip(s);

            var onRoute = codes.ToHashSet();
            var span = (utcNow.AddMinutes(-30) - created).TotalMinutes;
            foreach (var t in modeTemplates)
            {
                var skippedStop = t.AutoLocationCode is { } loc && !onRoute.Contains(loc);
                var done = !skippedStop && t.Seq <= current.Value;
                s.ShipmentMilestones.Add(new ShipmentMilestone
                {
                    MilestoneTemplateId = t.MilestoneTemplateId,
                    Status = skippedStop ? MilestoneStatus.Skipped : done ? MilestoneStatus.Actual : MilestoneStatus.Planned,
                    ActualAt = done ? created.AddMinutes(span * t.Seq / (current.Value + 1)) : null,
                    Source = done ? t.Source : null
                });
                if (!done) continue;
                s.Status = t.Effect switch
                {
                    nameof(MilestoneEffect.Depart) => ShipmentStatuses.InTransit,
                    nameof(MilestoneEffect.Arrive) => ShipmentStatuses.Arrived,
                    nameof(MilestoneEffect.Deliver) => ShipmentStatuses.Delivered,
                    _ => s.Status
                };
            }
            db.Shipments.Add(s);
            Count("Shipments");
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ad, parantez içi kod, seed listesindeki sıra, son olarak bilinen eş ad. Tam eşleşme dışındaki her eşleme nota yazılır.</summary>
    private int? MatchMilestone(FreightSeed f, IReadOnlyList<MilestoneTemplate> templates)
    {
        var name = f.CurrentMilestone.Trim();
        var bare = ParenCode().Replace(name, "").Trim();
        if (templates.FirstOrDefault(t => string.Equals(t.NameTr, name, StringComparison.OrdinalIgnoreCase)
                                          || string.Equals(t.NameTr, bare, StringComparison.OrdinalIgnoreCase)) is { } exact)
            return exact.Seq;
        var code = ParenCode().Match(name) is { Success: true } pm ? pm.Groups[1].Value : null;
        if (code is not null && templates.FirstOrDefault(t => t.Code == code) is { } byCode)
        {
            notes.Add($"{f.Reference}: '{name}' → '{byCode.NameTr}' (kod {code}).");
            return byCode.Seq;
        }
        var index = f.MilestoneNames.ToList().IndexOf(name);
        if (index >= 0 && templates.FirstOrDefault(t => t.Seq == index + 1) is { } byIndex)
        {
            notes.Add($"{f.Reference}: '{name}' → '{byIndex.NameTr}' (sıra {byIndex.Seq}).");
            return byIndex.Seq;
        }
        if (MilestoneAliases.TryGetValue(name, out var alias) && templates.FirstOrDefault(t => t.Code == alias) is { } byAlias)
        {
            notes.Add($"{f.Reference}: '{name}' → '{byAlias.NameTr}' (eş ad).");
            return byAlias.Seq;
        }
        return null;
    }

    [GeneratedRegex(@"\(([A-Z]{3})\)")]
    private static partial Regex ParenCode();

    /// <summary>Koridordaki ardışık iki nokta arasına aradaki istasyonlar eklenir (her iki yönde).</summary>
    public static List<string> ExpandRail(IReadOnlyList<string> codes)
    {
        var result = new List<string> { codes[0] };
        for (var i = 1; i < codes.Count; i++)
        {
            int a = Array.IndexOf(RailCorridor, codes[i - 1]), b = Array.IndexOf(RailCorridor, codes[i]);
            if (a >= 0 && b >= 0 && Math.Abs(a - b) > 1)
            {
                var step = Math.Sign(b - a);
                for (var k = a + step; k != b; k += step) result.Add(RailCorridor[k]);
            }
            result.Add(codes[i]);
        }
        return result;
    }

    private async Task<Location?> LocationAsync(string code, CancellationToken ct)
    {
        var loc = db.Locations.Local.FirstOrDefault(l => l.Code == code) ?? await db.Locations.FirstOrDefaultAsync(l => l.Code == code, ct);
        if (loc is not null) return loc;
        var known = KnownLocations.FirstOrDefault(k => k.Code == code);
        if (known.Code is null) return null;
        loc = new Location { Kind = known.Kind, Code = known.Code, LocationName = known.Name, Country = known.Country, Lat = known.Lat, Lon = known.Lon, GeofenceKm = known.Km };
        db.Locations.Add(loc);
        Count("Locations");
        return loc;
    }

    private async Task<Carrier> CarrierAsync(string mode, string name, CancellationToken ct)
    {
        var c = db.Carriers.Local.FirstOrDefault(x => x.Mode == mode && x.CarrierName == name)
                ?? await db.Carriers.FirstOrDefaultAsync(x => x.Mode == mode && x.CarrierName == name, ct);
        if (c is not null) return c;
        var initials = new string(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Ascii(w)[0]).ToArray()).ToUpperInvariant();
        var code = initials.Length > 4 ? initials[..4] : initials;
        var taken = (await db.Carriers.AsNoTracking().Select(x => x.Code).ToListAsync(ct)).Concat(db.Carriers.Local.Select(x => x.Code)).ToHashSet();
        for (var n = 2; taken.Contains(code); n++) code = initials[..Math.Min(3, initials.Length)] + n;
        c = new Carrier { Mode = mode, CarrierName = name, Code = code };
        db.Carriers.Add(c);
        Count("Carriers");
        return c;
    }

    private async Task<TransportUnit> UnitAsync(string mode, string kind, string reference, string name, Carrier carrier, CancellationToken ct)
    {
        var u = db.TransportUnits.Local.FirstOrDefault(x => x.Mode == mode && x.Ref == reference)
                ?? await db.TransportUnits.FirstOrDefaultAsync(x => x.Mode == mode && x.Ref == reference, ct);
        if (u is not null) return u;
        u = new TransportUnit { Mode = mode, Kind = kind, Ref = reference, UnitName = name, Carrier = carrier, IsSimulated = true };
        db.TransportUnits.Add(u);
        Count("TransportUnits");
        return u;
    }

    private static string ContainerKind(string type) =>
        type.Contains("40") ? (type.Contains("HC", StringComparison.OrdinalIgnoreCase) ? "Container40HC" : "Container40") : "Container20";

    /// <summary>"Dokuma kumaş, 18 palet, 16.800 kg" → 18 kap, 16800 kg.</summary>
    public static int Pieces(string cargo) =>
        PiecesRx().Match(cargo) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 1;

    public static decimal Weight(string cargo) =>
        WeightRx().Match(cargo) is { Success: true } m ? decimal.Parse(m.Groups[1].Value.Replace(".", ""), CultureInfo.InvariantCulture) : 1m;

    [GeneratedRegex(@"(\d+)\s+(palet|parça|vagon|koli|kap)")]
    private static partial Regex PiecesRx();

    [GeneratedRegex(@"([\d.]+)\s*kg")]
    private static partial Regex WeightRx();

    // ---- Teklifler, bildirimler, servis durumu ------------------------------------------------------------------------

    private async Task QuotesAsync(DemoSeed seed, CancellationToken ct)
    {
        var emails = seed.QuoteRequests.Select(q => q.Email).ToList();
        var existing = (await db.QuoteRequests.AsNoTracking().Where(q => emails.Contains(q.Email)).Select(q => q.Email).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var q in seed.QuoteRequests.Where(q => !existing.Contains(q.Email)))
        {
            db.QuoteRequests.Add(new QuoteRequest
            {
                FullName = q.ContactName, Company = q.CompanyName, Email = q.Email, Phone = q.Phone,
                Modes = q.Modes is { Count: > 0 } modes ? string.Join(',', modes) : null, Message = q.Message, Language = "tr",
                Status = q.Status switch { "Yeni" => "New", "Kabul edildi" or "Reddedildi" => "Closed", _ => "Contacted" },
                PlanCode = q.Package?.ToLowerInvariant(),
                CreatedAt = q.CreatedDaysAgo == 0 ? utcNow.AddHours(-1) : utcNow.AddDays(-q.CreatedDaysAgo)
            });
            Count("QuoteRequests");
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task NotificationsAsync(DemoSeed seed, CancellationToken ct)
    {
        foreach (var n in seed.Notifications)
        {
            IReadOnlyList<string> recipients;
            if (n.Company is null)
                recipients = (await users.IdsInRoleAsync(Roles.Dispatcher, ct)).Concat(await users.IdsInRoleAsync(Roles.Admin, ct)).Distinct().ToList();
            else if (companies.TryGetValue(n.Company, out var m)) recipients = await users.IdsForMerchantAsync(m.MerchantId, ct);
            else { skipped.Add($"Bildirim '{n.Type}': {n.Company} firması yok."); continue; }
            if (recipients.Count == 0) { notes.Add($"Bildirim '{n.Type}' ({n.Company ?? "platform"}): alıcı kullanıcı yok, eklenmedi."); continue; }

            var orderNo = OrderNoRx().Match(n.Text) is { Success: true } om ? om.Value : null;
            var orderId = orderNo is null ? null
                : await db.Orders.AsNoTracking().Where(o => o.OrderNo == orderNo).Select(o => (int?)o.OrderId).FirstOrDefaultAsync(ct);
            foreach (var userId in recipients)
            {
                if (await db.Notifications.AnyAsync(x => x.UserId == userId && x.Title == n.Type && x.Body == n.Text, ct)) continue;
                db.Notifications.Add(new Notification
                {
                    UserId = userId, OrderId = orderId, Title = n.Type, Body = n.Text, IsRead = false, Channel = "InApp",
                    DeliveryStatus = "Sent", CreatedAt = localNow.AddMinutes(-n.MinutesAgo)
                });
                Count("Notifications");
            }
        }
        await db.SaveChangesAsync(ct);
    }

    [GeneratedRegex(@"KO-\d+")]
    private static partial Regex OrderNoRx();

    /// <summary>Son N saatte hiç örnek yoksa doldurur; varsa dokunmaz.</summary>
    private async Task ServiceStatusAsync(SeedServiceStatus st, CancellationToken ct)
    {
        var from = utcNow.AddHours(-st.Hours);
        if (await db.ServiceHealthSamples.AnyAsync(x => x.CheckedAtUtc >= from, ct)) return;
        var interval = Math.Max(1, st.IntervalMinutes);
        foreach (var service in StatusServiceCodes.All)
        {
            var blips = st.Blips.Where(b => Ascii(b.ComponentHint).Contains(service, StringComparison.OrdinalIgnoreCase)).ToList();
            var i = 0;
            for (var at = from.AddMinutes(interval); at <= utcNow; at = at.AddMinutes(interval), i++)
            {
                var blip = blips.FirstOrDefault(b => at >= utcNow.AddHours(-b.HoursAgo) && at < utcNow.AddHours(-b.HoursAgo).AddMinutes(b.DurationMinutes));
                var level = blip is null ? HealthLevel.Operational : blip.State == "Kesinti" ? HealthLevel.Outage : HealthLevel.Degraded;
                db.ServiceHealthSamples.Add(new ServiceHealthSample
                {
                    Service = service, Status = level, CheckedAtUtc = at,
                    ResponseMs = level == HealthLevel.Outage ? null : 40 + (i * 37 + service.Length * 11) % 90 + (level == HealthLevel.Degraded ? 900 : 0)
                });
                Count("ServiceHealthSamples");
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- Yardımcılar --------------------------------------------------------------------------------------------------

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    /// <summary>Son dört hanesi verilen numara: +90 532 000 XX YY (örnek numara bloğu).</summary>
    public static string PhoneFor(int last4) { var s = last4.ToString("0000"); return $"+90 532 000 {s[..2]} {s[2..]}"; }

    /// <summary>Çalıştırmadan çalıştırmaya değişmeyen sayı (string.GetHashCode süreç başına rastgeledir).</summary>
    private static int StableNumber(string s)
    {
        unchecked
        {
            var h = 2166136261u;
            foreach (var ch in s) h = (h ^ ch) * 16777619u;
            return (int)(h & 0x7fffffff);
        }
    }

    private static string Ascii(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.ToLower(Tr))
            sb.Append(ch switch { 'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'â' => 'a', ' ' => '-', _ => ch });
        return sb.ToString();
    }
}
