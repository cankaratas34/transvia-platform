using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Cargo;

namespace KuryeOps.Tests.Cargo;

/// <summary>Kargo ağı: 2 şube, 1 aktarma merkezi, 2 bölge (KDK-1, USK-1), iki kargocu. Mağaza 1 ve 2 FreightTestDb'den.</summary>
public static class CargoTestDb
{
    public const string Courier1 = "u-kargocu-1";   // Kadıköy Sahil
    public const string Courier2 = "u-kargocu-2";   // Üsküdar Merkez

    public static KuryeOpsDbContext Create(string plan = "growth")
    {
        var db = FreightTestDb.Create(plan);
        SeedNetwork(db);
        return db;
    }

    public static void SeedNetwork(KuryeOpsDbContext db)
    {
        db.CargoHubs.AddRange(
            new CargoHub { CargoHubId = 1, Code = "IST-KDK", HubName = "Kadıköy Şubesi", Kind = "Branch", District = "Kadıköy", AddressLine = "Moda Cad. 42", Lat = 40.9869m, Lon = 29.0261m, IsActive = true },
            new CargoHub { CargoHubId = 2, Code = "IST-USK", HubName = "Üsküdar Şubesi", Kind = "Branch", District = "Üsküdar", AddressLine = "Hakimiyeti Milliye 18", Lat = 41.0256m, Lon = 29.0153m, IsActive = true },
            new CargoHub { CargoHubId = 3, Code = "IST-TRF", HubName = "Anadolu Aktarma Merkezi", Kind = "Transfer", District = "Tuzla", AddressLine = "Lojistik Cad. 3", Lat = 40.8762m, Lon = 29.3578m, IsActive = true });
        db.DistributionZones.AddRange(
            new DistributionZone { DistributionZoneId = 1, Code = "KDK-1", ZoneName = "Kadıköy Sahil", District = "Kadıköy", CargoHubId = 1, IsActive = true },
            new DistributionZone { DistributionZoneId = 2, Code = "USK-1", ZoneName = "Üsküdar Merkez", District = "Üsküdar", CargoHubId = 2, IsActive = true });
        db.DistributionZoneAreas.AddRange(
            new DistributionZoneArea { DistributionZoneAreaId = 1, DistributionZoneId = 1, District = "Kadıköy", Neighbourhood = "Caferağa", CenterLat = 40.9848m, CenterLon = 29.0253m },
            new DistributionZoneArea { DistributionZoneAreaId = 2, DistributionZoneId = 1, District = "Kadıköy", Neighbourhood = "Osmanağa", CenterLat = 40.9904m, CenterLon = 29.0296m },
            new DistributionZoneArea { DistributionZoneAreaId = 3, DistributionZoneId = 2, District = "Üsküdar", Neighbourhood = "Mimar Sinan", CenterLat = 41.0256m, CenterLon = 29.0153m });
        db.CargoCourierZones.AddRange(
            new CargoCourierZone { CargoCourierZoneId = 1, UserId = Courier1, CourierName = "Murat Aydın", DistributionZoneId = 1, IsActive = true },
            new CargoCourierZone { CargoCourierZoneId = 2, UserId = Courier2, CourierName = "Elif Şahin", DistributionZoneId = 2, IsActive = true });
        db.SaveChanges();
    }

    public static CargoService Service(KuryeOpsDbContext db) => new(db, new UtcFixedTime(FreightTestDb.Now));

    public static CreateCargoRequest Request(string district = "Kadıköy", string neighbourhood = "Caferağa") =>
        new("Moda Kitabevi", "+90 216 111 11 11", "Ayşe Yılmaz", "+90 532 000 00 00", district, neighbourhood, "Moda Cad. No:5 D:3", 1.2m, 3m, "IST-KDK");

    public static readonly CargoScope Operator = new(Roles.CargoOperator, null, null);
    public static CargoScope Staff(int merchant) => new(Roles.MerchantStaff, merchant, null);
    public static CargoScope Courier(string userId) => new(Roles.CargoCourier, null, userId);
}

public class CargoServiceTests
{
    [Fact]
    public async Task Create_assigns_zone_and_courier_from_recipient_neighbourhood()
    {
        using var db = CargoTestDb.Create();
        var created = await CargoTestDb.Service(db).CreateAsync(CargoTestDb.Request(), 1, "op@x");

        var s = db.CargoShipments.Single(x => x.CargoShipmentId == created.CargoShipmentId);
        Assert.Equal(1, s.DistributionZoneId);
        Assert.Equal(CargoTestDb.Courier1, s.CourierUserId);
        Assert.Equal(CargoStatuses.Accepted, s.Status);
        Assert.StartsWith("KG-", s.TrackingNo);
        Assert.Equal(64, s.TrackingToken.Length);
        Assert.Single(db.CargoEvents.Where(e => e.CargoShipmentId == s.CargoShipmentId && e.Status == CargoStatuses.Accepted));
        // Adres koordinatı bilinmiyorsa mahallenin merkezi kullanılır.
        Assert.Equal(40.9848m, s.Lat);
    }

    [Fact]
    public async Task Neighbourhood_match_ignores_case_and_turkish_letters()
    {
        using var db = CargoTestDb.Create();
        var created = await CargoTestDb.Service(db).CreateAsync(CargoTestDb.Request("KADIKÖY", "  osmanağa "), 1, null);
        Assert.Equal(1, db.CargoShipments.Single(x => x.CargoShipmentId == created.CargoShipmentId).DistributionZoneId);
    }

    [Fact]
    public async Task Unknown_neighbourhood_stays_without_zone_and_courier()
    {
        using var db = CargoTestDb.Create();
        var created = await CargoTestDb.Service(db).CreateAsync(CargoTestDb.Request("Beşiktaş", "Bebek"), 1, null);
        var s = db.CargoShipments.Single(x => x.CargoShipmentId == created.CargoShipmentId);
        Assert.Null(s.DistributionZoneId);
        Assert.Null(s.CourierUserId);
    }

    [Fact]
    public async Task Least_loaded_courier_of_the_zone_is_chosen()
    {
        using var db = CargoTestDb.Create();
        db.CargoCourierZones.Add(new CargoCourierZone { CargoCourierZoneId = 3, UserId = "u-yedek", CourierName = "Yedek", DistributionZoneId = 1, IsActive = true });
        db.SaveChanges();
        var svc = CargoTestDb.Service(db);
        var a = await svc.CreateAsync(CargoTestDb.Request(), 1, null);
        var b = await svc.CreateAsync(CargoTestDb.Request(), 1, null);
        var couriers = db.CargoShipments.Where(x => x.CargoShipmentId == a.CargoShipmentId || x.CargoShipmentId == b.CargoShipmentId)
            .Select(x => x.CourierUserId).ToHashSet();
        Assert.Equal(2, couriers.Count);
    }

    [Fact]
    public async Task Status_flow_is_ordered_and_idempotent()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var id = (await svc.CreateAsync(CargoTestDb.Request(), 1, null)).CargoShipmentId;

        Assert.Equal(CargoResult.OutOfOrder, (await svc.AdvanceAsync(id, CargoStatuses.AtTransfer, CargoTestDb.Operator, "op", null)).Result);
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, CargoStatuses.AtBranch, CargoTestDb.Operator, "op", null)).Result);
        Assert.Equal(CargoResult.AlreadyInStatus, (await svc.AdvanceAsync(id, CargoStatuses.AtBranch, CargoTestDb.Operator, "op", null)).Result);
        Assert.Single(db.CargoEvents.Where(e => e.CargoShipmentId == id && e.Status == CargoStatuses.AtBranch));
        Assert.Equal(CargoResult.UnknownStatus, (await svc.AdvanceAsync(id, "Teleported", CargoTestDb.Operator, "op", null)).Result);

        foreach (var st in new[] { CargoStatuses.ToTransfer, CargoStatuses.AtTransfer, CargoStatuses.AtDistribution, CargoStatuses.OutForDelivery, CargoStatuses.Delivered })
            Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, st, CargoTestDb.Operator, "op", null)).Result);
        var s = db.CargoShipments.Single(x => x.CargoShipmentId == id);
        Assert.Equal(CargoStatuses.Delivered, s.Status);
        Assert.NotNull(s.DeliveredAt);
        Assert.Equal(CargoResult.OutOfOrder, (await svc.AdvanceAsync(id, CargoStatuses.OutForDelivery, CargoTestDb.Operator, "op", null)).Result);
    }

    private static async Task<int> AtDistributionAsync(CargoService svc, string district = "Kadıköy", string neighbourhood = "Caferağa")
    {
        var id = (await svc.CreateAsync(CargoTestDb.Request(district, neighbourhood), 1, null)).CargoShipmentId;
        foreach (var st in new[] { CargoStatuses.AtBranch, CargoStatuses.ToTransfer, CargoStatuses.AtTransfer, CargoStatuses.AtDistribution })
            await svc.AdvanceAsync(id, st, CargoTestDb.Operator, "op", null);
        return id;
    }

    [Fact]
    public async Task Courier_can_only_set_delivery_statuses()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var early = (await svc.CreateAsync(CargoTestDb.Request(), 1, null)).CargoShipmentId;
        Assert.Equal(CargoResult.NotAllowed, (await svc.AdvanceAsync(early, CargoStatuses.AtBranch, CargoTestDb.Courier(CargoTestDb.Courier1), "k1", null)).Result);

        var id = await AtDistributionAsync(svc);
        var courier = CargoTestDb.Courier(CargoTestDb.Courier1);
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, CargoStatuses.OutForDelivery, courier, "k1", null)).Result);
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, CargoStatuses.Delivered, courier, "k1", null)).Result);
        Assert.Equal(Roles.CargoCourier, db.CargoEvents.Where(e => e.CargoShipmentId == id).OrderBy(e => e.CargoEventId).Last().ActorRole);
    }

    [Fact]
    public async Task Failed_delivery_waits_at_branch_and_goes_out_again()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var id = await AtDistributionAsync(svc);
        var courier = CargoTestDb.Courier(CargoTestDb.Courier1);
        await svc.AdvanceAsync(id, CargoStatuses.OutForDelivery, courier, "k1", null);
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, CargoStatuses.DeliveryFailed, courier, "k1", "Alıcı adreste yok")).Result);
        Assert.Equal(CargoResult.NotAllowed, (await svc.AdvanceAsync(id, CargoStatuses.HeldAtBranch, courier, "k1", null)).Result);
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, CargoStatuses.HeldAtBranch, CargoTestDb.Operator, "op", null)).Result);
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(id, CargoStatuses.OutForDelivery, courier, "k1", null)).Result);
        Assert.Equal("Alıcı adreste yok", db.CargoEvents.Single(e => e.CargoShipmentId == id && e.Status == CargoStatuses.DeliveryFailed).Note);
    }

    /// <summary>Review Focus 3: kargocu yalnızca kendi bölgesindeki kargoları görür; başka bölgeninki id ile de açılmaz.</summary>
    [Fact]
    public async Task Courier_sees_only_cargo_in_own_zone()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var mine = await AtDistributionAsync(svc);
        var other = await AtDistributionAsync(svc, "Üsküdar", "Mimar Sinan");
        var courier = CargoTestDb.Courier(CargoTestDb.Courier1);

        var list = await svc.ListAsync(courier, new CargoFilter());
        Assert.Contains(list, x => x.CargoShipmentId == mine);
        Assert.DoesNotContain(list, x => x.CargoShipmentId == other);
        Assert.Null(await svc.GetAsync(other, courier));
        Assert.Equal(CargoResult.NotFound, (await svc.AdvanceAsync(other, CargoStatuses.OutForDelivery, courier, "k1", null)).Result);
        var map = await svc.MapAsync(courier);
        Assert.DoesNotContain(map.Shipments, x => x.Id == other);
        Assert.Contains(map.Shipments, x => x.Id == mine);
    }

    [Fact]
    public async Task Courier_route_is_ordered_from_the_branch()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var far = await AtDistributionAsync(svc, "Kadıköy", "Osmanağa");
        var near = await AtDistributionAsync(svc, "Kadıköy", "Caferağa");
        var route = await svc.CourierRouteAsync(CargoTestDb.Courier(CargoTestDb.Courier1));
        Assert.Equal([near, far], route.Select(r => r.CargoShipmentId));
        Assert.Equal(1, route[0].Seq);
    }

    [Fact]
    public async Task Company_staff_sees_only_own_company_cargo()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var a = (await svc.CreateAsync(CargoTestDb.Request(), 1, null)).CargoShipmentId;
        var b = (await svc.CreateAsync(CargoTestDb.Request(), 2, null)).CargoShipmentId;
        var list = await svc.ListAsync(CargoTestDb.Staff(1), new CargoFilter());
        Assert.Equal([a], list.Select(x => x.CargoShipmentId));
        Assert.Null(await svc.GetAsync(b, CargoTestDb.Staff(1)));
        // TUR3 madde 8: firma kullanıcısı kendi kargosunu ilerletir, başka firmanınkini bulamaz.
        Assert.Equal(CargoResult.Recorded, (await svc.AdvanceAsync(a, CargoStatuses.AtBranch, CargoTestDb.Staff(1), "s", null)).Result);
        Assert.Equal(CargoResult.NotFound, (await svc.AdvanceAsync(b, CargoStatuses.AtBranch, CargoTestDb.Staff(1), "s", null)).Result);
    }

    [Fact]
    public async Task List_filters_by_status_zone_and_search()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var kdk = await AtDistributionAsync(svc);
        var usk = (await svc.CreateAsync(CargoTestDb.Request("Üsküdar", "Mimar Sinan"), 1, null)).CargoShipmentId;
        Assert.Equal([kdk], (await svc.ListAsync(CargoTestDb.Operator, new CargoFilter { Status = CargoStatuses.AtDistribution })).Select(x => x.CargoShipmentId));
        Assert.Equal([usk], (await svc.ListAsync(CargoTestDb.Operator, new CargoFilter { ZoneId = 2 })).Select(x => x.CargoShipmentId));
        var no = db.CargoShipments.Single(x => x.CargoShipmentId == usk).TrackingNo;
        Assert.Equal([usk], (await svc.ListAsync(CargoTestDb.Operator, new CargoFilter { Query = no.ToLowerInvariant() })).Select(x => x.CargoShipmentId));
    }

    [Fact]
    public async Task Map_shows_hubs_and_shipment_positions_by_status()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var id = await AtDistributionAsync(svc);
        var map = await svc.MapAsync(CargoTestDb.Operator);
        Assert.Equal(3, map.Hubs.Count);
        Assert.Contains(map.Hubs, h => h.Kind == "Transfer" && h.Name == "Anadolu Aktarma Merkezi");
        var pin = map.Shipments.Single(x => x.Id == id);
        // Dağıtım şubesinde: konum şube (Kadıköy) koordinatı.
        Assert.Equal(40.9869, pin.Lat, 3);
    }

    [Fact]
    public async Task Tracking_view_lists_steps_without_phone_or_address()
    {
        using var db = CargoTestDb.Create();
        var svc = CargoTestDb.Service(db);
        var id = await AtDistributionAsync(svc);
        var token = db.CargoShipments.Single(x => x.CargoShipmentId == id).TrackingToken;
        var view = await svc.TrackAsync(token);
        Assert.NotNull(view);
        Assert.Equal("Dağıtım şubesinde", view!.StatusLabel);
        Assert.Equal(7, view.Steps.Count);
        Assert.Equal(5, view.Steps.Count(s => s.Done));
        var json = System.Text.Json.JsonSerializer.Serialize(view);
        Assert.DoesNotContain("532 000", json);   // alıcı telefonu; takip no rastgele "532" içerebilir (eski kırılgan denetim)
        Assert.DoesNotContain("Moda Cad. No:5", json);
        Assert.Null(await svc.TrackAsync(new string('a', 64)));
        Assert.Null(await svc.TrackAsync("bozuk"));
    }
}
