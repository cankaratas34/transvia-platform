using System.Text.Json;

namespace KuryeOps.Web.Services.Demo.Seed;

/// <summary>
/// docs/seed/demo-seed.json'un okunan biçimi. Dosyada parola yoktur; tarihler "bugüne göre fark"tır (İstanbul).
/// Yalnızca yükleyicinin kullandığı alanlar tanımlıdır; bilinmeyen alanlar yok sayılır.
/// </summary>
public sealed class DemoSeed
{
    public List<SeedHub> HubsNew { get; set; } = [];
    public List<SeedCompany> Companies { get; set; } = [];
    public List<SeedVehicle> Vehicles { get; set; } = [];
    public List<SeedPlatformUser> PlatformUsers { get; set; } = [];
    public List<SeedCourier> CouriersNew { get; set; } = [];
    public List<OrderProfile> OrderProfiles { get; set; } = [];
    public List<SeedShowcaseOrder> ShowcaseOrders { get; set; } = [];
    public List<SeedReschedule> RescheduleRequests { get; set; } = [];
    public List<SeedCargo> CargoShipments { get; set; } = [];
    public List<string> SeaMilestones { get; set; } = [];
    public List<SeedSeaBooking> SeaBookings { get; set; } = [];
    public List<string> AirMilestones { get; set; } = [];
    public List<SeedAirShipment> AirShipments { get; set; } = [];
    public List<SeedTrain> Trains { get; set; } = [];
    public List<SeedRailShipment> RailShipments { get; set; } = [];
    public List<SeedQuote> QuoteRequests { get; set; } = [];
    public List<SeedNotification> Notifications { get; set; } = [];
    public SeedServiceStatus? ServiceStatus { get; set; }
    public SeedChecks Checks { get; set; } = new();
}

public sealed class SeedHub
{
    public string Code { get; set; } = ""; public string Name { get; set; } = ""; public string Type { get; set; } = "";
    public string City { get; set; } = ""; public string District { get; set; } = ""; public decimal Lat { get; set; } public decimal Lon { get; set; }
}

public sealed class SeedStore
{
    public string District { get; set; } = ""; public decimal Lat { get; set; } public decimal Lon { get; set; } public string Address { get; set; } = "";
}

public sealed class SeedUser
{
    public string FullName { get; set; } = ""; public string Email { get; set; } = ""; public string Role { get; set; } = "";
    public bool IsCompanyManager { get; set; }
}

public sealed class SeedCompany
{
    public string Slug { get; set; } = ""; public string Name { get; set; } = ""; public string? Plan { get; set; } public string? Sector { get; set; }
    public List<string>? Modes { get; set; } public bool Existing { get; set; } public SeedStore? Store { get; set; } public string? TaxNo { get; set; }
    public List<SeedUser> Users { get; set; } = [];
    /// <summary>Hub kodları; mevcut firmalarda metin ("mevcut sözleşmelere dokunma") olduğu için JsonElement.</summary>
    public JsonElement HubContracts { get; set; }

    public IReadOnlyList<string> HubCodes => HubContracts.ValueKind == JsonValueKind.Array
        ? HubContracts.EnumerateArray().Select(e => e.GetString() ?? "").Where(s => s.Length > 0).ToList() : [];
}

public sealed class SeedVehicle
{
    public string Plate { get; set; } = ""; public string Type { get; set; } = ""; public int CapacityKg { get; set; }
    public string Company { get; set; } = ""; public string? HomeHub { get; set; } public string Status { get; set; } = "";
}

public sealed class SeedPlatformUser
{
    public string FullName { get; set; } = ""; public string Email { get; set; } = ""; public string Role { get; set; } = ""; public string? Mode { get; set; }
}

public sealed class SeedCourier
{
    public string FullName { get; set; } = ""; public string Vehicle { get; set; } = ""; public string? HomeHub { get; set; } public string State { get; set; } = "";
}

public sealed class OrderProfile
{
    public string Company { get; set; } = ""; public string Prefix { get; set; } = ""; public int StartSeq { get; set; }
    public int PerWeekday { get; set; } public int PerWeekend { get; set; }
    public List<double> HourWeights { get; set; } = [];
    public Dictionary<string, double> DistrictWeights { get; set; } = [];
    public Dictionary<string, double> Outcome { get; set; } = [];
    public List<decimal> OrderValueTry { get; set; } = [];
    public List<int> AvgMinutes { get; set; } = [];
    public int SlaMinutes { get; set; } public int HistoryDays { get; set; }
    public List<string> CourierPool { get; set; } = [];
    public Dictionary<string, double> Ratings { get; set; } = [];
    public int RngSeed { get; set; }
}

public sealed class SeedPlace
{
    public string? Neighborhood { get; set; } public string District { get; set; } = ""; public decimal Lat { get; set; } public decimal Lon { get; set; }
}

public sealed class SeedShowcaseOrder
{
    public string Number { get; set; } = ""; public string Company { get; set; } = ""; public string Status { get; set; } = ""; public string? Courier { get; set; }
    public SeedPlace? Pickup { get; set; } public SeedPlace Dropoff { get; set; } = new(); public string RecipientName { get; set; } = "";
    public string RecipientPhoneLast4 { get; set; } = ""; public int CreatedMinutesAgo { get; set; } public int PromisedMinutes { get; set; }
}

public sealed class SeedReschedule
{
    public string Order { get; set; } = ""; public int RequestedDaysFromNow { get; set; } public string Window { get; set; } = "";
    public string Reason { get; set; } = ""; public string Status { get; set; } = "";
}

public sealed class SeedCargo
{
    public string Reference { get; set; } = ""; public string Company { get; set; } = ""; public string Status { get; set; } = "";
    public string RecipientName { get; set; } = ""; public string RecipientPhoneLast4 { get; set; } = ""; public string City { get; set; } = "";
    public string District { get; set; } = ""; public string Neighborhood { get; set; } = ""; public string OriginHub { get; set; } = "";
    public string? DestinationHub { get; set; } public string? Vehicle { get; set; } public int Parcels { get; set; } public decimal WeightKg { get; set; }
    public int CreatedDaysAgo { get; set; }
}

public sealed class SeedSeaBooking
{
    public string Reference { get; set; } = ""; public string Company { get; set; } = ""; public string Origin { get; set; } = ""; public string Destination { get; set; } = "";
    public List<string> Via { get; set; } = []; public string Vessel { get; set; } = ""; public string Carrier { get; set; } = ""; public string Container { get; set; } = "";
    public string ContainerType { get; set; } = ""; public string Consignee { get; set; } = ""; public string Cargo { get; set; } = "";
    public string CurrentMilestone { get; set; } = ""; public int BookedDaysAgo { get; set; } public int FreeDays { get; set; }
}

public sealed class SeedAirShipment
{
    public string Awb { get; set; } = ""; public string Company { get; set; } = ""; public string Flight { get; set; } = ""; public string Carrier { get; set; } = "";
    public string Origin { get; set; } = ""; public string Destination { get; set; } = ""; public string Uld { get; set; } = ""; public string Consignee { get; set; } = "";
    public string Cargo { get; set; } = ""; public string CurrentMilestone { get; set; } = ""; public int BookedDaysAgo { get; set; }
}

public sealed class SeedTrain
{
    public string Code { get; set; } = ""; public string Name { get; set; } = ""; public string Carrier { get; set; } = "";
}

public sealed class SeedRailShipment
{
    public string Reference { get; set; } = ""; public string Company { get; set; } = ""; public string Train { get; set; } = ""; public string Origin { get; set; } = "";
    public string Destination { get; set; } = ""; public List<string> Via { get; set; } = []; public string Consignee { get; set; } = ""; public string Cargo { get; set; } = "";
    public List<string> Wagons { get; set; } = []; public string Document { get; set; } = ""; public int FreeDays { get; set; }
    public string CurrentMilestone { get; set; } = ""; public int BookedDaysAgo { get; set; }
}

public sealed class SeedQuote
{
    public string CompanyName { get; set; } = ""; public string ContactName { get; set; } = ""; public string Email { get; set; } = ""; public string? Phone { get; set; }
    public string? Package { get; set; } public List<string>? Modes { get; set; } public string Message { get; set; } = ""; public string Status { get; set; } = "";
    public int CreatedDaysAgo { get; set; }
}

public sealed class SeedNotification
{
    public string Company { get; set; } = ""; public string Type { get; set; } = ""; public string Text { get; set; } = ""; public int MinutesAgo { get; set; }
}

public sealed class SeedBlip
{
    public string ComponentHint { get; set; } = ""; public double HoursAgo { get; set; } public int DurationMinutes { get; set; } public string State { get; set; } = "";
}

public sealed class SeedServiceStatus
{
    public int Hours { get; set; } public int IntervalMinutes { get; set; } public double UptimeTarget { get; set; } public List<SeedBlip> Blips { get; set; } = [];
}

public sealed class SeedChecks
{
    public Dictionary<string, List<string>> PlanRules { get; set; } = [];
    public SeedIsolation Isolation { get; set; } = new();
}

public sealed class SeedIsolation
{
    public Dictionary<string, List<string>> HubVisibility { get; set; } = [];
    public Dictionary<string, List<string>> MustNotSee { get; set; } = [];
    public Dictionary<string, List<string>> VehicleVisibility { get; set; } = [];
}

public static class DemoSeedFile
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip };

    /// <summary>Depo kökündeki docs/seed/demo-seed.json (içerik kökü KuryeOps.Web).</summary>
    public static string DefaultPath(string contentRoot) => Path.GetFullPath(Path.Combine(contentRoot, "..", "docs", "seed", "demo-seed.json"));

    /// <summary>Demo kontrol ekranındaki kısa sonuç iletisi.</summary>
    public static string Summary(SeedReport report)
    {
        var total = report.Inserted.Values.Sum();
        if (total == 0 && report.Skipped.Count == 0) return "Demo verisi zaten yüklü; yeni satır eklenmedi.";
        var text = $"Demo verisi yüklendi: {total.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))} satır eklendi.";
        return report.Skipped.Count == 0 ? text : text + $" {report.Skipped.Count} bölüm atlandı; ayrıntı için seed-demo komutunu çalıştırın.";
    }

    public static DemoSeed Load(string path) =>
        JsonSerializer.Deserialize<DemoSeed>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("Seed dosyası boş: " + path);
}
