using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests.Freight;

/// <summary>Yük taşımacılığı testleri için bellek içi veri: paketler (mod yetkileriyle), konumlar, şablonlar, iki mağaza.</summary>
public static class FreightTestDb
{
    public static readonly DateTime Now = new(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);

    public const string StarterFeatures = """{"webhooks":false,"reports":false,"sla":false,"priority_assignment":false,"mode_cargo":false,"mode_sea":false,"mode_air":false,"mode_rail":false}""";
    public const string GrowthFeatures = """{"webhooks":true,"reports":true,"sla":true,"priority_assignment":false,"mode_cargo":true,"mode_sea":true,"mode_air":true,"mode_rail":false}""";
    public const string ScaleFeatures = """{"webhooks":true,"reports":true,"sla":true,"priority_assignment":true,"mode_cargo":true,"mode_sea":true,"mode_air":true,"mode_rail":true}""";

    /// <summary>Mağaza 1 = verilen paket (Moda Kitabevi), mağaza 2 = Scale (başka firma).</summary>
    public static KuryeOpsDbContext Create(string plan = "scale", string? name = null)
    {
        var db = TestDb.Create(name);
        Seed(db, plan);
        return db;
    }

    public static void Seed(KuryeOpsDbContext db, string plan = "scale", bool seedMerchants = true)
    {
        db.Plans.AddRange(
            new Plan { PlanId = 1, Code = "starter", PlanName = "Starter", MonthlyPriceUsd = 49, MonthlyOrderQuota = 1000, RequestsPerMinute = 30, OverageUsdPerOrder = 0.05m, FeaturesJson = StarterFeatures, IsActive = true },
            new Plan { PlanId = 2, Code = "growth", PlanName = "Growth", MonthlyPriceUsd = 199, MonthlyOrderQuota = 10000, RequestsPerMinute = 120, OverageUsdPerOrder = 0.05m, FeaturesJson = GrowthFeatures, IsActive = true },
            new Plan { PlanId = 3, Code = "scale", PlanName = "Scale", MonthlyPriceUsd = 599, MonthlyOrderQuota = 50000, RequestsPerMinute = 600, OverageUsdPerOrder = 0.05m, FeaturesJson = ScaleFeatures, IsActive = true });
        if (seedMerchants)
        {
            db.Merchants.Add(new Merchant { MerchantId = 1, MerchantName = "Moda Kitabevi", IsActive = true });
            db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Üsküdar Market", IsActive = true });
        }
        db.Subscriptions.Add(new Subscription { MerchantId = 1, PlanId = plan switch { "starter" => 1, "growth" => 2, _ => 3 }, StartedAt = Now.AddMonths(-1), Status = "Active" });
        db.Subscriptions.Add(new Subscription { MerchantId = 2, PlanId = 3, StartedAt = Now.AddMonths(-1), Status = "Active" });

        var id = 1;
        foreach (var (kind, code, name, lat, lon, km) in Locations)
            db.Locations.Add(new Location { LocationId = id++, Kind = kind, Code = code, LocationName = name, Country = "TR", Lat = lat, Lon = lon, GeofenceKm = km });

        id = 1;
        foreach (var t in MilestoneCatalog.All)
            db.MilestoneTemplates.Add(new MilestoneTemplate
            {
                MilestoneTemplateId = id++, Mode = t.Mode, Seq = t.Seq, Code = t.Code, NameTr = t.NameTr,
                Source = t.Source.ToString(), AutoRule = t.AutoRule.ToString(), Effect = t.Effect.ToString(),
                ButtonTr = t.ButtonTr, AutoLocationCode = t.AutoLocationCode
            });

        db.Carriers.Add(new Carrier { CarrierId = 1, Mode = "sea", CarrierName = "Marmara Hat", Code = "MRL" });
        db.TransportUnits.AddRange(
            new TransportUnit { TransportUnitId = 1, Mode = "sea", Kind = "Vessel", Ref = "IMO9811000", UnitName = "MV Marmara Star", CarrierId = 1, IsSimulated = true },
            new TransportUnit { TransportUnitId = 2, Mode = "air", Kind = "Flight", Ref = "TK6652", UnitName = "TK6652", IsSimulated = true },
            new TransportUnit { TransportUnitId = 3, Mode = "rail", Kind = "Train", Ref = "BT-5521", UnitName = "BT-5521", IsSimulated = true });
        db.SaveChanges();
    }

    public static readonly (string Kind, string Code, string Name, decimal Lat, decimal Lon, decimal Km)[] Locations =
    [
        ("Port", "TRAMB", "İstanbul / Ambarlı", 41.0m, 28.98m, 15),
        ("Port", "GRPIR", "Pire", 37.94m, 23.64m, 15),
        ("Port", "ESVLC", "Valencia", 39.44m, -0.32m, 15),
        ("Port", "NLRTM", "Rotterdam", 51.97m, 3.95m, 15),
        ("Port", "TRMER", "Mersin Limanı", 36.79m, 34.64m, 15),
        ("Airport", "IST", "İstanbul Havalimanı", 41.26m, 28.75m, 8),
        ("Airport", "FRA", "Frankfurt", 50.03m, 8.57m, 8),
        ("Station", "TRMRS", "Mersin Garı", 36.8m, 34.64m, 5),
        ("Border", "GEAHK", "Ahılkelek (sınır)", 41.4m, 43.49m, 10),
        ("Station", "AZBAK", "Bakü", 40.4m, 49.87m, 5),
    ];

    public static PlanService Plans(KuryeOpsDbContext db) => new(db, new MemoryCache(new MemoryCacheOptions()));

    public static ShipmentService Service(KuryeOpsDbContext db, IWebhookDispatcher? webhooks = null, TimeProvider? clock = null)
    {
        var plans = Plans(db);
        var time = clock ?? new UtcFixedTime(Now);
        return new ShipmentService(db, new FeatureGate(db, plans), new QuotaService(db, plans, time), webhooks ?? new NullWebhookDispatcher(),
            time, NullLogger<ShipmentService>.Instance);
    }

    public static CreateShipmentRequest SeaRequest(string? reference = null) => new(
        Mode: "sea", OriginCode: "TRAMB", DestinationCode: "NLRTM", Shipper: "Moda Kitabevi A.Ş.", Consignee: "Rotterdam Boekhandel",
        CargoDescription: "Kitap", Pieces: 22, WeightKg: 14200, FreeDays: 7, ReferenceNo: reference,
        EquipmentKind: "Container40HC", EquipmentNumber: "TCNU 4826157", DocumentNumber: "KO-2641-0093",
        TransportUnitRef: "IMO9811000", ViaCodes: ["GRPIR", "ESVLC"]);

    public static CreateShipmentRequest AirRequest() => new(
        Mode: "air", OriginCode: "IST", DestinationCode: "FRA", Shipper: "Moda Kitabevi A.Ş.", Consignee: "Frankfurt Lager",
        CargoDescription: "Fuar kitapları", Pieces: 12, WeightKg: 184, FreeDays: 0, ReferenceNo: null,
        EquipmentKind: "ULD", EquipmentNumber: "AKE 12345 AK", DocumentNumber: "235-4417 8821", TransportUnitRef: "TK6652");

    public static CreateShipmentRequest RailRequest() => new(
        Mode: "rail", OriginCode: "TRMRS", DestinationCode: "AZBAK", Shipper: "Moda Kitabevi A.Ş.", Consignee: "Bakü Kitap Dağıtım",
        CargoDescription: "Kitap", Pieces: 4, WeightKg: 96000, FreeDays: 2, ReferenceNo: null,
        EquipmentKind: "Wagon", EquipmentNumber: null, DocumentNumber: null, TransportUnitRef: "BT-5521", ViaCodes: ["GEAHK"],
        Wagons: ["33 80 4572 118-4", "33 80 4572 119-2", "33 80 4572 120-0"]);
}

/// <summary>UTC'de sabit saat; yerel saat dilimi İstanbul (+03).</summary>
public sealed class UtcFixedTime(DateTime utc) : TimeProvider
{
    public DateTime Utc { get; set; } = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
    public override DateTimeOffset GetUtcNow() => new(Utc);
    public void Advance(TimeSpan by) => Utc += by;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "TR", "TR");
}
