using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Cargo;

namespace KuryeOps.Tests.Cargo;

/// <summary>
/// B7: firma yalnızca sözleşmeli şubelerini ve kendi araçlarını görür; başka firmanın aracı id ile 404, sözleşmesiz şubeden kabul reddedilir.
/// Slug'ı olmayan eski firmalar (Moda, Üsküdar) eski davranışı korur: tüm şubeler, araç yok.
/// </summary>
public class CargoVisibilityTests
{
    private const int Lale = 10, Cinar = 11;

    private static KuryeOpsDbContext Db()
    {
        var db = CargoTestDb.Create();
        db.Merchants.AddRange(
            new Merchant { MerchantId = Lale, MerchantName = "Lale Çiçekçilik", Slug = "lale-cicekcilik", IsActive = true },
            new Merchant { MerchantId = Cinar, MerchantName = "Çınar Mobilya", Slug = "cinar-mobilya", IsActive = true });
        db.MerchantCargoHubs.Add(new MerchantCargoHub { MerchantId = Cinar, CargoHubId = 2, ContractedAt = DateTime.UtcNow });
        db.CargoVehicles.AddRange(
            new CargoVehicle { CargoVehicleId = 1, PlateNo = "34 CNR 01", VehicleKind = "Kamyonet", CapacityKg = 1500, MerchantId = Cinar, HomeHubId = 2, Status = "Available" },
            new CargoVehicle { CargoVehicleId = 2, PlateNo = "34 LAL 01", VehicleKind = "Panelvan", CapacityKg = 800, MerchantId = Lale, Status = "Available" },
            new CargoVehicle { CargoVehicleId = 3, PlateNo = "34 TRV 01", VehicleKind = "Kamyon", CapacityKg = 8000, MerchantId = null, HomeHubId = 3, Status = "OnRoute" });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Merchant_sees_only_contracted_hubs()
    {
        var svc = CargoTestDb.Service(Db());
        Assert.Equal(["IST-USK"], (await svc.BranchesAsync(CargoTestDb.Staff(Cinar))).Select(b => b.Code));
        Assert.Empty(await svc.BranchesAsync(CargoTestDb.Staff(Lale)));
    }

    [Fact]
    public async Task Merchant_sees_only_own_vehicles_and_admin_sees_all()
    {
        var svc = CargoTestDb.Service(Db());
        Assert.Equal(["34 CNR 01"], (await svc.VehiclesAsync(CargoTestDb.Staff(Cinar))).Select(v => v.PlateNo));
        Assert.Equal(3, (await svc.VehiclesAsync(new CargoScope(Roles.Admin, null, null))).Count);
        Assert.Equal(3, (await svc.VehiclesAsync(CargoTestDb.Operator)).Count);
        Assert.Empty(await svc.VehiclesAsync(CargoTestDb.Courier("kargocu-1")));
    }

    [Fact]
    public async Task Cross_vehicle_by_id_is_null_for_service_and_404_on_page()
    {
        var svc = CargoTestDb.Service(Db());
        Assert.Null(await svc.VehicleAsync(2, CargoTestDb.Staff(Cinar)));
        Assert.NotNull(await svc.VehicleAsync(1, CargoTestDb.Staff(Cinar)));

        var host = await FreightWebHost.StartAsync();
        host.Db.Merchants.Add(new Merchant { MerchantId = Cinar, MerchantName = "Çınar Mobilya", Slug = "cinar-mobilya", IsActive = true });
        host.Db.Subscriptions.Add(new Subscription { MerchantId = Cinar, PlanId = 3, StartedAt = DateTime.UtcNow.AddMonths(-1), Status = "Active" });
        host.Db.CargoVehicles.AddRange(
            new CargoVehicle { CargoVehicleId = 1, PlateNo = "34 CNR 01", VehicleKind = "Kamyonet", CapacityKg = 1500, MerchantId = Cinar, Status = "Available" },
            new CargoVehicle { CargoVehicleId = 2, PlateNo = "34 LAL 01", VehicleKind = "Panelvan", CapacityKg = 800, MerchantId = Lale, Status = "Available" });
        await host.Db.SaveChangesAsync();
        var (status, html, _) = await host.GetAsync("/Kargo/araclar/2", "MerchantStaff", merchant: Cinar);
        Assert.Equal(HttpStatusCode.NotFound, status);
        (status, html, _) = await host.GetAsync("/Kargo/araclar", "MerchantStaff", merchant: Cinar);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("34 CNR 01", html);
        Assert.DoesNotContain("34 LAL 01", html);
        (status, html, _) = await host.GetAsync("/Kargo/araclar/1", "MerchantStaff", merchant: Cinar);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Kamyonet", html);
        (status, html, _) = await host.GetAsync("/Kargo/araclar", "Admin");
        Assert.Contains("34 LAL 01", html);
    }

    [Fact]
    public async Task Create_from_uncontracted_hub_or_foreign_vehicle_is_not_allowed()
    {
        var db = Db();
        var svc = CargoTestDb.Service(db);
        var r = CargoTestDb.Request() with { OriginHubCode = "IST-KDK" };
        var ex = await Assert.ThrowsAsync<CargoValidationException>(() => svc.CreateAsync(r, Cinar, "test"));
        Assert.Equal("Bu şube firmanızın sözleşmesinde yok.", ex.Message);
        ex = await Assert.ThrowsAsync<CargoValidationException>(() => svc.CreateAsync(r with { OriginHubCode = "IST-USK", VehicleId = 2 }, Cinar, "test"));
        Assert.Equal("Bu araç firmanıza ait değil.", ex.Message);
        var ok = await svc.CreateAsync(r with { OriginHubCode = "IST-USK", VehicleId = 1 }, Cinar, "test");
        Assert.Equal(1, db.CargoShipments.Single(c => c.CargoShipmentId == ok.CargoShipmentId).CargoVehicleId);
    }

    [Fact]
    public async Task Legacy_merchant_behaviour_is_unchanged()
    {
        var db = Db();
        var svc = CargoTestDb.Service(db);
        // Moda Kitabevi (MerchantId 1) slug'sız: tüm şubeler, araç yok, her şubeden kabul.
        Assert.Equal(2, (await svc.BranchesAsync(CargoTestDb.Staff(1))).Count);
        Assert.Empty(await svc.VehiclesAsync(CargoTestDb.Staff(1)));
        await svc.CreateAsync(CargoTestDb.Request() with { OriginHubCode = "IST-KDK" }, 1, "test");
    }

    [Fact]
    public async Task Map_respects_hub_visibility()
    {
        var svc = CargoTestDb.Service(Db());
        Assert.Equal(["IST-USK"], (await svc.MapAsync(CargoTestDb.Staff(Cinar))).Hubs.Select(h => h.Code));
        Assert.Empty((await svc.MapAsync(CargoTestDb.Staff(Lale))).Hubs);
        Assert.Equal(3, (await svc.MapAsync(CargoTestDb.Operator)).Hubs.Count);
        Assert.Equal(3, (await svc.MapAsync(CargoTestDb.Staff(1))).Hubs.Count);
    }
}
