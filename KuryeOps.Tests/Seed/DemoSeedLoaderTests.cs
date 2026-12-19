using System.Text.Json;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Site;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Demo.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KuryeOps.Tests.Seed;

/// <summary>Faz C: yalnız ekleme, iki kez çalışınca sayı değişmez, korunan kayıtlar aynı kalır, checks bölümü test olarak.</summary>
public class DemoSeedLoaderTests
{
    private const string Password = "Test-Seed-Parola-9!";

    /// <summary>Identity yerine bellek içi kullanıcı deposu; şifreyi saklar ki loga sızmadığı sınansın.</summary>
    internal sealed class FakeUsers : ISeedUsers
    {
        public readonly Dictionary<string, (string Id, string FullName, string Password, List<string> Roles, Dictionary<string, string> Claims)> Users = new(StringComparer.OrdinalIgnoreCase);
        public Task<string?> IdOfAsync(string email, CancellationToken ct = default) => Task.FromResult(Users.TryGetValue(email, out var u) ? u.Id : null);
        public Task<string> CreateAsync(string email, string fullName, string password, IReadOnlyList<string> roles, IReadOnlyDictionary<string, string> claims, CancellationToken ct = default)
        {
            var id = "u-" + (Users.Count + 1);
            Users[email] = (id, fullName, password, roles.ToList(), claims.ToDictionary());
            return Task.FromResult(id);
        }
        public Task<IReadOnlyList<string>> IdsForMerchantAsync(int merchantId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Users.Values.Where(u => u.Claims.GetValueOrDefault(AppClaims.MerchantId) == merchantId.ToString()).Select(u => u.Id).ToList());
        public Task<IReadOnlyList<string>> IdsInRoleAsync(string role, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Users.Values.Where(u => u.Roles.Contains(role)).Select(u => u.Id).ToList());
    }

    internal sealed class RecordingLogger : ILogger<DemoSeedLoader>
    {
        public readonly List<string> Lines = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    private sealed class MissingTables(params string[] missing) : ISchemaProbe
    {
        public Task<bool> HasTableAsync(string table, CancellationToken ct = default) => Task.FromResult(!missing.Contains(table));
        public Task<bool> HasColumnAsync(string table, string column, CancellationToken ct = default) => Task.FromResult(!missing.Contains(table + "." + column));
    }

    internal sealed record Fixture(KuryeOpsDbContext Db, DemoSeedLoader Loader, FakeUsers Users, RecordingLogger Log);

    internal static Fixture Create(ISchemaProbe? probe = null)
    {
        var db = FreightTestDb.Create("scale");
        TestDb.SeedStatuses(db);
        db.Zones.AddRange(
            new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.99m, CenterLng = 29.03m, IsActive = true },
            new Zone { ZoneId = 2, ZoneName = "Üsküdar", City = "İstanbul", CenterLat = 41.02m, CenterLng = 29.02m, IsActive = true });
        db.PackageTypes.Add(new PackageType { PackageTypeId = 2, TypeName = "Küçük koli", MaxWeightKg = 5, IsFragile = false });
        db.SlaPolicies.AddRange(
            new SlaPolicy { SlaPolicyId = 1, PolicyName = "Ekspres", Code = "express", TargetMinutes = 30, WarnMinutes = 20 },
            new SlaPolicy { SlaPolicyId = 2, PolicyName = "Standart", Code = "standard", TargetMinutes = 90, WarnMinutes = 60 });
        db.FailureReasons.Add(new FailureReason { FailureReasonId = 1, ReasonName = "Müşteri adreste yok" });
        db.Couriers.Add(new Courier { CourierId = 1, FullName = "Burak Sönmez", Phone = "+90 500 000 00 01", MaxActiveOrders = 3, Status = "Available", HireDate = new DateOnly(2025, 1, 1), IsActive = true });
        db.CargoHubs.Add(new CargoHub { CargoHubId = 1, Code = "IST-KDK", HubName = "Kadıköy Şubesi", Kind = "Branch", District = "Kadıköy", AddressLine = "Moda Cad. 42", Lat = 40.98m, Lon = 29.02m, IsActive = true });
        // Korunan kayıtlar: hiçbir yükleme bunları değiştirmez.
        db.ApiKeys.Add(new ApiKey { ApiKeyId = 1, MerchantId = 1, Name = "deneme1", KeyPrefix = "ko_scale_ab", KeyHash = "HASH", IsActive = true, CreatedAt = new DateTime(2026, 12, 1) });
        db.Customers.Add(new Customer { CustomerId = 1, FullName = "Korunan Müşteri", Phone = "+90 532 000 00 00", CustomerType = "Individual", CreatedAt = new DateTime(2026, 12, 1) });
        db.CustomerAddresses.Add(new CustomerAddress { AddressId = 1, CustomerId = 1, ZoneId = 1, Title = "Ev", AddressLine = "x", IsDefault = true });
        foreach (var (id, no) in new[] { (1, "KO-30419"), (2, "KO-30757") })
            db.Orders.Add(new Order
            {
                OrderId = id, OrderNo = no, CustomerId = 1, MerchantId = 1, DeliveryAddressId = 1, PackageTypeId = 2, SlaPolicyId = 2,
                OrderStatusId = TestDb.StatusId(db, "OnTheWay"), WeightKg = 1, TotalAmount = 100, CreatedAt = new DateTime(2026, 12, 17, 10, 0, 0),
                PromisedAt = new DateTime(2026, 12, 17, 11, 0, 0), TrackingToken = new string('a', 63) + id, RowVersion = new byte[8], Notes = "korunan"
            });
        db.SaveChanges();
        var users = new FakeUsers();
        var log = new RecordingLogger();
        var loader = new DemoSeedLoader(db, users, probe ?? new MissingTables(), OrderGeneratorTests.Clock, log);
        return new Fixture(db, loader, users, log);
    }

    private static DemoSeed SeedFile => DemoSeedFile.Load(OrderGeneratorTests.SeedPath);

    internal static async Task<(Fixture F, SeedReport Report)> LoadedAsync()
    {
        var f = Create();
        var report = await f.Loader.LoadAsync(SeedFile, Password);
        return (f, report);
    }

    private static string Snapshot(KuryeOpsDbContext db) => JsonSerializer.Serialize(new
    {
        Keys = db.ApiKeys.AsNoTracking().Select(k => new { k.ApiKeyId, k.Name, k.KeyHash, k.IsActive, k.MerchantId, k.Scopes, k.LastUsedAt }).ToList(),
        Orders = db.Orders.AsNoTracking().Where(o => o.OrderNo == "KO-30419" || o.OrderNo == "KO-30757")
            .Select(o => new { o.OrderNo, o.OrderStatusId, o.PromisedAt, o.Notes, o.TotalAmount, o.MerchantId, o.TrackingToken }).ToList(),
        Merchants = db.Merchants.AsNoTracking().Where(m => m.MerchantId <= 2).Select(m => new { m.MerchantId, m.MerchantName, m.Slug, m.IsActive }).ToList(),
        Subs = db.Subscriptions.AsNoTracking().Where(s => s.MerchantId <= 2).Select(s => new { s.SubscriptionId, s.PlanId, s.Status }).ToList(),
        Couriers = db.Couriers.AsNoTracking().Where(c => c.CourierId == 1).Select(c => new { c.FullName, c.Status, c.Phone }).ToList()
    });

    private static Dictionary<string, int> Counts(KuryeOpsDbContext db) => new()
    {
        ["Merchants"] = db.Merchants.Count(), ["Subscriptions"] = db.Subscriptions.Count(), ["CargoHubs"] = db.CargoHubs.Count(),
        ["MerchantCargoHubs"] = db.MerchantCargoHubs.Count(), ["CargoVehicles"] = db.CargoVehicles.Count(), ["Couriers"] = db.Couriers.Count(),
        ["Orders"] = db.Orders.Count(), ["Deliveries"] = db.Deliveries.Count(), ["Customers"] = db.Customers.Count(),
        ["Reschedule"] = db.DeliveryRescheduleRequests.Count(), ["CargoShipments"] = db.CargoShipments.Count(), ["Shipments"] = db.Shipments.Count(),
        ["Milestones"] = db.ShipmentMilestones.Count(), ["Quotes"] = db.QuoteRequests.Count(), ["Notifications"] = db.Notifications.Count(),
        ["Health"] = db.ServiceHealthSamples.Count(), ["Locations"] = db.Locations.Count(), ["Zones"] = db.Zones.Count()
    };

    [Fact]
    public async Task Load_twice_same_counts_and_second_run_inserts_nothing()
    {
        var (f, first) = await LoadedAsync();
        Assert.Equal(1323, f.Db.Orders.Count(o => o.OrderNo.StartsWith("KO-6") && !o.OrderNo.StartsWith("KO-69")));
        Assert.Equal(8, f.Db.Orders.Count(o => o.OrderNo.StartsWith("KO-690")));
        Assert.True(first.Inserted.Values.Sum() > 1300);
        var before = Counts(f.Db);
        var usersBefore = f.Users.Users.Count;
        var second = await f.Loader.LoadAsync(SeedFile, Password);
        Assert.Equal(before, Counts(f.Db));
        Assert.Equal(usersBefore, f.Users.Users.Count);
        Assert.True(second.Inserted.Values.Sum() == 0,
            "İkinci çalıştırmada eklenen: " + string.Join(", ", second.Inserted.Where(x => x.Value > 0).Select(x => $"{x.Key}={x.Value}")));
    }

    /// <summary>TUR3 madde 9: havalimanı ekranı için IST→AMS, IST→LHR, ADB→IST, ESB→IST AWB'leri; ikinci yüklemede tekrar eklenmez.</summary>
    [Fact]
    public async Task Airport_awbs_are_seeded_once()
    {
        var f = Create();
        var next = f.Db.Locations.Max(l => l.LocationId) + 1;
        foreach (var (code, name) in new[] { ("AMS", "Amsterdam Schiphol"), ("LHR", "Londra Heathrow"), ("ADB", "İzmir Adnan Menderes"), ("ESB", "Ankara Esenboğa"), ("IST", "İstanbul Havalimanı") })
            if (!f.Db.Locations.Any(l => l.Code == code))
                f.Db.Locations.Add(new KuryeOps.Web.Models.Entities.Location { LocationId = next++, Kind = "Airport", Code = code, LocationName = name, Country = "TR", Lat = 40, Lon = 29, GeofenceKm = 8 });
        f.Db.SaveChanges();
        await f.Loader.LoadAsync(SeedFile, Password);
        await f.Loader.LoadAsync(SeedFile, Password);
        var lanes = f.Db.Shipments.Where(s => s.Mode == "air")
            .Select(s => s.OriginLocation.Code + "-" + s.DestinationLocation.Code).ToList();
        foreach (var lane in new[] { "IST-AMS", "IST-LHR", "ADB-IST", "ESB-IST" }) Assert.Equal(1, lanes.Count(l => l == lane));
    }

    [Fact]
    public async Task Does_not_modify_existing_rows_or_protected_orders()
    {
        var f = Create();
        var before = Snapshot(f.Db);
        await f.Loader.LoadAsync(SeedFile, Password);
        await f.Loader.LoadAsync(SeedFile, Password);
        Assert.Equal(before, Snapshot(f.Db));
        Assert.Equal(1, f.Db.ApiKeys.Count(k => k.Name == "deneme1"));
        // Yükleyici kaynağında güncelleme/silme çağrısı yok.
        var source = SiteFiles.Read("Services/Demo/Seed/DemoSeedLoader.cs");
        foreach (var banned in new[] { ".Update(", ".Remove(", ".RemoveRange(", "ExecuteUpdate", "ExecuteDelete", "UpdateRange(", "KO-30419", "KO-30757", "deneme1" })
            Assert.DoesNotContain(banned, source);
    }

    [Fact]
    public async Task Existing_companies_are_matched_not_duplicated()
    {
        var (f, _) = await LoadedAsync();
        Assert.Equal(1, f.Db.Merchants.Count(m => m.MerchantName.StartsWith("Moda Kitabevi")));
        Assert.Equal(1, f.Db.Merchants.Count(m => m.MerchantName == "Üsküdar Market"));
        Assert.Equal(7, f.Db.Merchants.Count());
        var lale = f.Db.Merchants.Single(m => m.Slug == "lale-cicekcilik");
        Assert.Equal("starter", f.Db.Subscriptions.Include(s => s.Plan).Single(s => s.MerchantId == lale.MerchantId).Plan.Code);
    }

    [Fact]
    public async Task Missing_table_section_is_skipped_and_reported()
    {
        var f = Create(new MissingTables("MerchantCargoHubs", "DeliveryRescheduleRequests"));
        var report = await f.Loader.LoadAsync(SeedFile, Password);
        Assert.Contains(report.Skipped, s => s.Contains("MerchantCargoHubs"));
        Assert.Contains(report.Skipped, s => s.Contains("DeliveryRescheduleRequests"));
        Assert.Equal(0, f.Db.MerchantCargoHubs.Count());
        Assert.Equal(0, f.Db.DeliveryRescheduleRequests.Count());
        Assert.True(f.Db.CargoVehicles.Any());
    }

    [Fact]
    public async Task Password_is_used_for_users_but_never_logged()
    {
        var (f, report) = await LoadedAsync();
        Assert.All(f.Users.Users.Values, u => Assert.Equal(Password, u.Password));
        Assert.DoesNotContain(f.Log.Lines, l => l.Contains(Password));
        Assert.Contains("selma.yavuz@lale-cicekcilik.example", report.DemoEmails);
        var selma = f.Users.Users["selma.yavuz@lale-cicekcilik.example"];
        Assert.Equal([Roles.MerchantStaff], selma.Roles);
        Assert.Equal("true", selma.Claims[AppClaims.CompanyManager]);
        Assert.Equal(f.Db.Merchants.Single(m => m.Slug == "lale-cicekcilik").MerchantId.ToString(), selma.Claims[AppClaims.MerchantId]);
        Assert.Equal([Roles.SeaOperator], f.Users.Users["deniz.operator@transvia.example"].Roles);
        Assert.Equal([Roles.Dispatcher], f.Users.Users["mert.cakir@transvia.example"].Roles);
    }

    [Fact]
    public void Generated_password_goes_only_to_local_file()
    {
        var dir = Directory.CreateTempSubdirectory("seedpw").FullName;
        var file = Path.Combine(dir, "seed-passwords.local.txt");
        var pw = SeedPassword.Resolve(null, file);
        Assert.Equal(20, pw.Length);
        Assert.Contains(pw, File.ReadAllText(file));
        Assert.Equal(pw, SeedPassword.Resolve(null, file));       // ikinci çalıştırma aynı şifreyi kullanır
        Assert.Equal("Ayar-Parola-1!", SeedPassword.Resolve("Ayar-Parola-1!", file));
        Assert.Contains("seed-passwords.local.txt", File.ReadAllText(Path.Combine(SiteFiles.Root, "..", ".gitignore")));
    }

    [Fact]
    public async Task Every_seed_cargo_has_a_distribution_zone_of_its_delivery_hub()
    {
        var (f, _) = await LoadedAsync();
        var cargo = f.Db.CargoShipments.Include(c => c.DistributionZone).ToList();
        Assert.NotEmpty(cargo);
        Assert.All(cargo, c =>
        {
            Assert.True(c.DistributionZoneId is not null, c.TrackingNo + ": bölge yok");
            Assert.Equal(c.DestinationHubId ?? c.OriginHubId, c.DistributionZone!.CargoHubId);
        });
        // Bölge kodları tekil ve 12 karakteri aşmaz (UQ_DistributionZones_Code, NVARCHAR(12)).
        var codes = f.Db.DistributionZones.Select(z => z.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, c => Assert.True(c.Length <= 12, c));
        // İkinci yükleme yeni bölge eklemez.
        var zones = f.Db.DistributionZones.Count();
        await f.Loader.LoadAsync(SeedFile, Password);
        Assert.Equal(zones, f.Db.DistributionZones.Count());
    }

    [Fact]
    public async Task No_future_dates()
    {
        var (f, _) = await LoadedAsync();
        var local = OrderGeneratorTests.Clock.GetLocalNow().DateTime;
        var utc = OrderGeneratorTests.Clock.GetUtcNow().UtcDateTime;
        Assert.All(f.Db.Orders.ToList(), o => Assert.True(o.CreatedAt <= local, o.OrderNo));
        Assert.All(f.Db.Deliveries.ToList(), d => Assert.True((d.DeliveredAt ?? d.AssignedAt ?? DateTime.MinValue) <= local));
        Assert.All(f.Db.CargoShipments.ToList(), c => Assert.True(c.CreatedAt <= utc && (c.DeliveredAt ?? c.CreatedAt) <= utc, c.TrackingNo));
        Assert.All(f.Db.Shipments.ToList(), s => Assert.True(s.CreatedAt <= utc, s.ReferenceNo));
        Assert.All(f.Db.ShipmentMilestones.Where(m => m.ActualAt != null).ToList(), m => Assert.True(m.ActualAt <= utc));
        Assert.All(f.Db.QuoteRequests.ToList(), q => Assert.True(q.CreatedAt <= utc));
    }

    [Fact]
    public async Task Showcase_orders_and_reschedule_requests()
    {
        var (f, _) = await LoadedAsync();
        var o3 = f.Db.Orders.Include(o => o.Customer).Single(o => o.OrderNo == "KO-69003");
        Assert.Equal(SeedFile.ShowcaseOrders.Single(x => x.Number == "KO-69003").RecipientPhoneLast4, KuryeOps.Web.Services.Reschedule.RescheduleRules.Last4(o3.Customer.Phone));
        Assert.Equal(new DateTime(2026, 12, 19, 12, 0, 0), f.Db.Orders.Single(o => o.OrderNo == "KO-69005").PromisedAt);   // onaylı talep: yarın 10-12
        var reqs = f.Db.DeliveryRescheduleRequests.Include(r => r.Order).ToList();
        Assert.Equal(4, reqs.Count);
        Assert.Equal("Pending", reqs.Single(r => r.Order.OrderNo == "KO-69003").Status);
        Assert.Equal("Approved", reqs.Single(r => r.Order.OrderNo == "KO-69005").Status);
        Assert.Equal("Rejected", reqs.Single(r => r.Order.OrderNo == "KO-69008").Status);
        Assert.Equal("not_home", reqs.Single(r => r.Order.OrderNo == "KO-69003").ReasonCode);
    }

    [Fact]
    public async Task Checks_plan_rules_no_data_outside_company_plan()
    {
        var (f, _) = await LoadedAsync();
        var rules = SeedFile.Checks.PlanRules;
        foreach (var c in SeedFile.Companies.Where(c => c.Plan is not null))
        {
            var id = f.Db.Merchants.Single(m => m.Slug == c.Slug).MerchantId;
            var allowed = rules[c.Plan!];
            var modes = f.Db.Shipments.Where(s => s.MerchantId == id).Select(s => s.Mode).Distinct().ToList();
            if (f.Db.CargoShipments.Any(s => s.MerchantId == id)) modes.Add("cargo");
            Assert.All(modes, m => Assert.Contains(m, allowed));
        }
    }

    [Fact]
    public async Task Checks_hub_isolation()
    {
        var (f, _) = await LoadedAsync();
        var iso = SeedFile.Checks.Isolation;
        foreach (var (slug, expected) in iso.HubVisibility)
        {
            var id = f.Db.Merchants.Single(m => m.Slug == slug).MerchantId;
            var visible = await (await CargoVisibility.HubsAsync(f.Db, new CargoScope(Roles.MerchantStaff, id, null), default)).Select(h => h.Code).ToListAsync();
            Assert.Equal(expected.OrderBy(x => x), visible.OrderBy(x => x));
            if (iso.MustNotSee.TryGetValue(slug, out var hidden))
                Assert.All(hidden.Where(h => h != "*"), h => Assert.DoesNotContain(h, visible));
        }
    }

    [Fact]
    public async Task Checks_vehicle_isolation()
    {
        var (f, _) = await LoadedAsync();
        foreach (var (slug, expected) in SeedFile.Checks.Isolation.VehicleVisibility)
        {
            var id = f.Db.Merchants.Single(m => m.Slug == slug).MerchantId;
            var visible = await CargoVisibility.Vehicles(f.Db.CargoVehicles, new CargoScope(Roles.MerchantStaff, id, null)).Select(v => v.PlateNo).ToListAsync();
            Assert.Equal(expected.OrderBy(x => x), visible.OrderBy(x => x));
        }
    }

    [Fact]
    public async Task Rail_route_runs_via_malatya_and_erzurum()
    {
        var (f, report) = await LoadedAsync();
        var s = f.Db.Shipments.Single(x => x.ReferenceNo == "DY-26-52002");
        var stops = f.Db.ShipmentLegs.Where(l => l.ShipmentId == s.ShipmentId).OrderBy(l => l.Seq)
            .Select(l => l.FromLocation.Code).ToList();
        stops.Add(f.Db.Locations.Single(l => l.LocationId == s.DestinationLocationId).Code);
        Assert.Equal(["TRMRS", "TRMLT", "TRERZ", "TRKRS", "GEAHK", "AZBAK"], stops);
        Assert.DoesNotContain("TRKON", stops);
        Assert.DoesNotContain("TRANK", stops);
        Assert.DoesNotContain(report.Skipped, x => x.Contains("DY-26"));
        Assert.Equal(1, s.CurrentMilestoneSeq);
        Assert.Equal(3, f.Db.Shipments.Single(x => x.ReferenceNo == "DY-26-52001").CurrentMilestoneSeq);   // "Tren hareket etti" → İstasyondan hareket (DEP)
        Assert.Contains(report.Notes, n => n.Contains("Tren hareket etti"));
    }

    [Fact]
    public void Summary_message_says_what_happened()
    {
        var first = new SeedReport(new Dictionary<string, int> { ["Orders"] = 1331, ["Couriers"] = 6 }, ["Kargo: CargoShipments veritabanında yok, bölüm atlandı."], ["a@b.example"], []);
        Assert.Equal("Demo verisi yüklendi: 1.337 satır eklendi. 1 bölüm atlandı; ayrıntı için seed-demo komutunu çalıştırın.", DemoSeedFile.Summary(first));
        var again = new SeedReport(new Dictionary<string, int> { ["Orders"] = 0 }, [], [], []);
        Assert.Equal("Demo verisi zaten yüklü; yeni satır eklenmedi.", DemoSeedFile.Summary(again));
    }

    [Fact]
    public void Seed_paths_point_to_repo_files()
    {
        var web = Path.Combine(SiteFiles.Root);
        Assert.Equal(Path.GetFullPath(OrderGeneratorTests.SeedPath), DemoSeedFile.DefaultPath(web));
        Assert.EndsWith(SeedPassword.FileName, SeedPassword.PathFor(web));
        Assert.Equal(Path.GetFullPath(Path.Combine(web, "..")), Path.GetDirectoryName(SeedPassword.PathFor(web)));
    }
}
