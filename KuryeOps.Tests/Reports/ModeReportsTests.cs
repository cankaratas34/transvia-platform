using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Reports;

namespace KuryeOps.Tests.Reports;

/// <summary>B6: kargo, deniz, hava ve demiryolu raporları; aralık, firma kapsamı, mod yetkisi.</summary>
public class ModeReportsTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly ReportRange Week = new(Today.AddDays(-6), Today);
    private static readonly DateTime In = new(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Out = new(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);
    private static readonly ReportScope Admin = ReportScope.All;
    private static readonly ReportScope Moda = new(1, ["courier", "cargo", "sea", "air", "rail"]);

    private static string Kpi(ModeReport r, string label) => r.Kpis.Single(k => k.Label == label).Value;

    private static KuryeOpsDbContext CargoDb()
    {
        var db = FreightTestDb.Create();
        db.CargoHubs.AddRange(
            new CargoHub { CargoHubId = 1, Code = "IST-KDK", HubName = "Kadıköy şubesi", Kind = "Branch", District = "Kadıköy", AddressLine = "x" },
            new CargoHub { CargoHubId = 2, Code = "IST-TRF", HubName = "Tuzla aktarma", Kind = "Transfer", District = "Tuzla", AddressLine = "x" });
        db.CargoVehicles.AddRange(
            new CargoVehicle { CargoVehicleId = 1, PlateNo = "34 ABC 01", VehicleKind = "Van", CapacityKg = 1000, MerchantId = 1, Status = "Available" },
            new CargoVehicle { CargoVehicleId = 2, PlateNo = "34 ABC 02", VehicleKind = "Van", CapacityKg = 1000, MerchantId = 2, Status = "Available" });
        var n = 0;
        void Add(int merchant, DateTime created, string status, DateTime? delivered = null, int? vehicle = null) =>
            db.CargoShipments.Add(new CargoShipment
            {
                CargoShipmentId = ++n, MerchantId = merchant, TrackingNo = $"KG-{n}", TrackingToken = $"t{n}", SenderName = "a", RecipientName = "b",
                District = "Kadıköy", Neighbourhood = "x", AddressLine = "x", WeightKg = 1, Desi = 1, Status = status, OriginHubId = 1,
                DestinationHubId = 2, CreatedAt = created, UpdatedAt = created, DeliveredAt = delivered, CargoVehicleId = vehicle, RowVersion = new byte[8]
            });
        Add(1, In, "Delivered", In.AddDays(1), vehicle: 1);      // zamanında
        Add(1, In.AddDays(-4), "Delivered", In);                 // 4 gün: geç
        Add(1, In, "AtTransfer", vehicle: 1);
        Add(1, Out, "Delivered", Out.AddDays(1));                // aralık dışı
        Add(2, In, "Delivered", In.AddHours(5), vehicle: 2);     // başka firma
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Cargo_kpis_count_only_range_and_respect_company()
    {
        var svc = new ModeReportService(CargoDb());
        var all = await svc.BuildAsync("cargo", Week, Admin, default);
        Assert.Equal("4", Kpi(all, "Gönderi"));
        var mine = await svc.BuildAsync("cargo", Week, Moda, default);
        Assert.Equal("3", Kpi(mine, "Gönderi"));
        Assert.Equal("%50", Kpi(mine, "Zamanında teslim (3 gün)"));
        Assert.Equal("2,0 gönderi/araç", Kpi(mine, "Araç kullanımı"));
        var hubs = mine.Tables.Single(t => t.Key == "cargo-hublar");
        Assert.Contains(hubs.Rows, r => (string)r[0]! == "Kadıköy şubesi" && (int)r[1]! == 3);
        Assert.Contains(mine.Tables.Single(t => t.Key == "cargo-asamalar").Rows, r => (string)r[0]! == "Aktarma merkezinde");
    }

    private static KuryeOpsDbContext FreightDb(string mode)
    {
        var db = FreightTestDb.Create();
        var tpl = db.MilestoneTemplates.Where(t => t.Mode == mode).OrderBy(t => t.Seq).ToList();
        var n = 100;
        int Add(int merchant, DateTime created, decimal kg, int? unit = null)
        {
            var id = ++n;
            db.Shipments.Add(new Shipment
            {
                ShipmentId = id, MerchantId = merchant, Mode = mode, ReferenceNo = $"R-{id}", TrackingToken = $"tok{id}", OriginLocationId = 1, DestinationLocationId = 2,
                Shipper = "a", Consignee = "b", CargoDescription = "c", Pieces = 1, WeightKg = kg, Status = "InTransit", CreatedAt = created,
                TransportUnitId = unit, RowVersion = new byte[8]
            });
            return id;
        }
        var a = Add(1, In, 1000, unit: 1);
        var b = Add(1, In.AddDays(-2), 500, unit: 1);
        Add(1, Out, 9000);
        Add(2, In, 7000, unit: 1);
        db.ShipmentEquipments.AddRange(
            new ShipmentEquipment { ShipmentId = a, Kind = "Container40HC", Number = "MSCU1" },
            new ShipmentEquipment { ShipmentId = a, Kind = "Container40HC", Number = "MSCU2" },
            new ShipmentEquipment { ShipmentId = b, Kind = "Container40HC", Number = "MSCU3" });
        // a: 2 saat gecikme; b: 4 saat gecikme.
        db.ShipmentMilestones.AddRange(
            new ShipmentMilestone { ShipmentId = a, MilestoneTemplateId = tpl[2].MilestoneTemplateId, Status = "Done", PlannedAt = In, ActualAt = In.AddHours(2) },
            new ShipmentMilestone { ShipmentId = b, MilestoneTemplateId = tpl[2].MilestoneTemplateId, Status = "Done", PlannedAt = In, ActualAt = In.AddHours(4) });
        if (mode == "rail")
        {
            var brd = tpl.Single(t => t.Code == "BRD").MilestoneTemplateId;
            var cus = tpl.Single(t => t.Code == "CUS").MilestoneTemplateId;
            db.ShipmentMilestones.AddRange(
                new ShipmentMilestone { ShipmentId = a, MilestoneTemplateId = brd, Status = "Done", ActualAt = In },
                new ShipmentMilestone { ShipmentId = a, MilestoneTemplateId = cus, Status = "Done", ActualAt = In.AddHours(6) });
        }
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Sea_report_counts_bookings_containers_and_port_delay()
    {
        var svc = new ModeReportService(FreightDb("sea"));
        Assert.Equal("3", Kpi(await svc.BuildAsync("sea", Week, Admin, default), "Booking"));
        var mine = await svc.BuildAsync("sea", Week, Moda, default);
        Assert.Equal("2", Kpi(mine, "Booking"));
        Assert.Equal("3", Kpi(mine, "Konteyner"));
        Assert.Equal("3,0 sa", Kpi(mine, "Ort. aşama gecikmesi"));
        Assert.Contains(mine.Tables, t => t.Key == "sea-asamalar");
    }

    [Fact]
    public async Task Air_report_counts_awb_weight_and_flights()
    {
        var svc = new ModeReportService(FreightDb("air"));
        var mine = await svc.BuildAsync("air", Week, Moda, default);
        Assert.Equal("2", Kpi(mine, "AWB"));
        Assert.Equal("1.500 kg", Kpi(mine, "Toplam ağırlık"));
        var flights = mine.Tables.Single(t => t.Key == "air-ucuslar");
        Assert.Contains(flights.Rows, r => (int)r[1]! == 2);
        Assert.Equal("3", Kpi(await svc.BuildAsync("air", Week, Admin, default), "AWB"));
    }

    [Fact]
    public async Task Rail_report_counts_wagons_and_border_wait()
    {
        var svc = new ModeReportService(FreightDb("rail"));
        var mine = await svc.BuildAsync("rail", Week, Moda, default);
        Assert.Equal("2", Kpi(mine, "Sevkiyat"));
        Assert.Equal("3", Kpi(mine, "Vagon"));
        Assert.Equal("6,0 sa", Kpi(mine, "Ort. sınır bekleme"));
        Assert.Contains(mine.Tables, t => t.Key == "rail-trenler");
        Assert.Equal("3", Kpi(await svc.BuildAsync("rail", Week, Admin, default), "Sevkiyat"));
    }

    [Fact]
    public async Task Empty_range_gives_zero_and_dash()
    {
        var svc = new ModeReportService(FreightTestDb.Create());
        var r = await svc.BuildAsync("sea", Week, Admin, default);
        Assert.Equal("0", Kpi(r, "Booking"));
        Assert.Equal("—", Kpi(r, "Ort. aşama gecikmesi"));
    }

    [Fact]
    public async Task Admin_sees_all_mode_tabs()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/Raporlar", "Admin");
        foreach (var m in new[] { "courier", "cargo", "sea", "air", "rail" }) Assert.Contains($"href=\"/Raporlar?mode={m}&", html);
        var (status, sea, _) = await host.GetAsync("/Raporlar?mode=sea", "Admin");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Booking", sea);
        Assert.Contains("data-report=\"d1\"", sea);
    }

    [Fact]
    public async Task Dispatcher_is_courier_only()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync("/Raporlar", "Dispatcher");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain("href=\"/Raporlar?mode=sea", html);
        (status, _, _) = await host.GetAsync("/Raporlar?mode=sea", "Dispatcher");
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await host.GetAsync("/Raporlar/csv/d1", "Dispatcher");
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Growth_company_cannot_open_rail_report()
    {
        var host = await FreightWebHost.StartAsync("growth");
        var (status, html, _) = await host.GetAsync("/Raporlar?mode=rail", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Moda Kitabevi Growth paketinde. Demiryolu taşımacılığı Scale paketinde kullanılabilir.", html);
        (status, html, _) = await host.GetAsync("/Raporlar?mode=sea", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain("href=\"/Raporlar?mode=rail", html);
    }

    [Fact]
    public async Task Starter_company_cannot_open_sea_report()
    {
        var host = await FreightWebHost.StartAsync("starter");
        var (status, _, _) = await host.GetAsync("/Raporlar?mode=sea", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Mode_csv_is_scoped_to_company()
    {
        var host = await FreightWebHost.StartAsync();
        host.Db.Shipments.AddRange(
            new Shipment { ShipmentId = 901, MerchantId = 1, Mode = "sea", ReferenceNo = "BKG-1", TrackingToken = "x1", OriginLocationId = 1, DestinationLocationId = 2, Shipper = "a", Consignee = "b", CargoDescription = "c", Pieces = 1, WeightKg = 1, Status = "Booked", CreatedAt = FreightTestDb.Now.AddHours(-1), RowVersion = new byte[8] },
            new Shipment { ShipmentId = 902, MerchantId = 2, Mode = "sea", ReferenceNo = "BKG-2", TrackingToken = "x2", OriginLocationId = 1, DestinationLocationId = 2, Shipper = "a", Consignee = "b", CargoDescription = "c", Pieces = 1, WeightKg = 1, Status = "InTransit", CreatedAt = FreightTestDb.Now.AddHours(-1), RowVersion = new byte[8] });
        await host.Db.SaveChangesAsync();
        var (status, csv, _) = await host.GetAsync("/Raporlar/csv/kayit-deniz", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("BKG-1", csv);
        Assert.Contains("Rezervasyon", csv);
        Assert.DoesNotContain("BKG-2", csv);
    }
}
