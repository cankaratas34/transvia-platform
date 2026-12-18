using System.Text;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Reports;

namespace KuryeOps.Tests;

public class ReportServiceTests
{
    // 7 Aralık 2026 Pazartesi.
    private static readonly DateTime Mon = new(2026, 12, 7);

    /// <summary>
    /// Pazartesi: 3 sipariş (2 zamanında, 1 geç teslim) — Emre; Salı: 1 teslim edilemedi (Müşteri yok) — Seda, 1 iptal.
    /// Aralık dışı (6 Aralık) 1 teslim. Tüm söz 45 dk.
    /// </summary>
    private static KuryeOpsDbContext Seed()
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Delivered");
        db.Orders.RemoveRange(db.Orders); db.SaveChanges();
        db.Couriers.AddRange(
            new Courier { CourierId = 1, FullName = "Emre Kaya", Phone = "1", MaxActiveOrders = 4, Status = "Available", IsActive = true },
            new Courier { CourierId = 2, FullName = "Seda Tunç", Phone = "2", MaxActiveOrders = 4, Status = "Available", IsActive = true });
        db.FailureReasons.Add(new FailureReason { FailureReasonId = 1, ReasonName = "Müşteri adreste yok" });
        db.IncidentTypes.Add(new IncidentType { IncidentTypeId = 1, TypeName = "SLA gecikmesi", Code = "SLA_LATE" });

        var n = 0;
        void Add(DateTime created, string status, int? courier, int? deliveredAfter, int? failure = null)
        {
            n++;
            db.Orders.Add(new Order
            {
                OrderId = n, OrderNo = "KO-" + n, CustomerId = 1, MerchantId = 1, DeliveryAddressId = 1, PackageTypeId = 1, SlaPolicyId = 1,
                OrderStatusId = TestDb.StatusId(db, status), WeightKg = 1, TotalAmount = 100, CreatedAt = created, PromisedAt = created.AddMinutes(45),
                TrackingToken = new string((char)('a' + n), 64), RowVersion = new byte[8]
            });
            db.Deliveries.Add(new Delivery
            {
                DeliveryId = n, OrderId = n, CourierId = courier, Status = status, FailureReasonId = failure,
                DeliveredAt = deliveredAfter is int m ? created.AddMinutes(m) : null
            });
        }
        Add(Mon.AddHours(9), "Delivered", 1, 30);
        Add(Mon.AddHours(9.5), "Delivered", 1, 40);
        Add(Mon.AddHours(18), "Delivered", 1, 60);           // geç
        Add(Mon.AddDays(1).AddHours(12), "Failed", 2, null, 1);
        Add(Mon.AddDays(1).AddHours(13), "Cancelled", null, null);
        Add(Mon.AddDays(-1).AddHours(10), "Delivered", 2, 20); // aralık dışı
        db.Incidents.Add(new Incident { OrderId = 3, IncidentTypeId = 1, Severity = "High", Status = "Open", CreatedAt = Mon.AddHours(19) });
        db.SaveChanges();
        return db;
    }

    private static readonly ReportRange Week = new(DateOnly.FromDateTime(Mon), DateOnly.FromDateTime(Mon.AddDays(6)));

    [Fact]
    public async Task Daily_Trend_Counts_Created_Delivered_Failed_In_Range()
    {
        var r = await new ReportService(Seed()).BuildAsync(Week, default);

        Assert.Equal(7, r.Daily.Count);
        Assert.Equal((3, 3, 0), (r.Daily[0].Created, r.Daily[0].Delivered, r.Daily[0].Failed));
        Assert.Equal((2, 0, 2), (r.Daily[1].Created, r.Daily[1].Delivered, r.Daily[1].Failed));
        Assert.Equal(5, r.Summary.Orders);
    }

    [Fact]
    public async Task Sla_Compliance_Compares_Delivery_With_Promise()
    {
        var r = await new ReportService(Seed()).BuildAsync(Week, default);

        Assert.Equal(3, r.Summary.Delivered);
        Assert.Equal(66.7, r.Summary.OnTimePercent);
        Assert.Equal(43.3, r.Summary.AvgDeliveryMinutes);
        Assert.Equal(66.7, r.Daily[0].OnTimePercent);
        Assert.Null(r.Daily[1].OnTimePercent);
    }

    [Fact]
    public async Task Courier_Performance()
    {
        var r = await new ReportService(Seed()).BuildAsync(Week, default);

        var emre = r.Couriers.Single(c => c.Name == "Emre Kaya");
        Assert.Equal((3, 43.3, 66.7, 0), (emre.Delivered, emre.AvgMinutes, emre.OnTimePercent!.Value, emre.Failed));
        var seda = r.Couriers.Single(c => c.Name == "Seda Tunç");
        Assert.Equal((0, 1), (seda.Delivered, seda.Failed));
        Assert.Null(seda.OnTimePercent);
    }

    [Fact]
    public async Task Breakdowns_Zone_Merchant_Service_Level_And_Reasons()
    {
        var r = await new ReportService(Seed()).BuildAsync(Week, default);

        Assert.Equal(("Kadıköy", 5), (r.Zones.Single().Label, r.Zones.Single().Count));
        Assert.Equal(("Moda Kitabevi", 5, 500m), (r.Merchants.Single().Name, r.Merchants.Single().Orders, r.Merchants.Single().Revenue));
        Assert.Equal(5, r.ServiceLevels.Single().Count);
        Assert.Contains(r.Reasons, x => x.Label == "Teslim edilemedi: Müşteri adreste yok" && x.Count == 1);
        Assert.Contains(r.Reasons, x => x.Label == "Olay: SLA gecikmesi" && x.Count == 1);
    }

    [Fact]
    public async Task Heatmap_Buckets_By_Weekday_And_Hour()
    {
        var r = await new ReportService(Seed()).BuildAsync(Week, default);

        Assert.Equal(2, r.Heatmap[0][9]);    // Pazartesi 09:00 ve 09:30
        Assert.Equal(1, r.Heatmap[0][18]);
        Assert.Equal(1, r.Heatmap[1][12]);   // Salı
        Assert.Equal(5, r.Heatmap.Sum(d => d.Sum()));
    }

    [Fact]
    public void Range_Is_Normalized_And_Capped()
    {
        var swapped = ReportRange.Create(new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 9));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 9)), (swapped.From, swapped.To));
        var defaulted = ReportRange.Create(null, null, new DateOnly(2026, 12, 9));
        Assert.Equal((new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 9)), (defaulted.From, defaulted.To));
        var capped = ReportRange.Create(new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9));
        Assert.Equal(ReportRange.MaxDays, capped.To.DayNumber - capped.From.DayNumber + 1);
    }

    [Fact]
    public void Csv_Uses_Semicolons_Bom_And_Neutralizes_Formulas()
    {
        var table = new ReportTable("t", "Deneme", ["Ad", "Değer"], [["=HYPERLINK(\"x\")", 1.5m], ["Ali; \"Veli\"", null]]);

        var bytes = ReportCsv.Write(table);

        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.Equal("Ad;Değer\r\n\"'=HYPERLINK(\"\"x\"\")\";1,5\r\n\"Ali; \"\"Veli\"\"\";\r\n", text);
    }

    [Fact]
    public void Reports_Open_To_Operations_And_Merchant_Staff()
    {
        // Toplu düzeltme B5: firma kullanıcısı raporları kendi firmasıyla sınırlı görür (ReportScope).
        var attr = (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(KuryeOps.Web.Controllers.ReportsController), typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute))!;
        Assert.Equal(KuryeOps.Web.Constants.Roles.Operations + "," + KuryeOps.Web.Constants.Roles.MerchantStaff, attr.Roles);
    }

    [Theory]
    [InlineData(typeof(KuryeOps.Web.Controllers.SlaApiController))]
    public void Operations_Only(Type controller)
    {
        var attr = (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)Attribute.GetCustomAttribute(controller, typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute))!;
        Assert.Equal(KuryeOps.Web.Constants.Roles.Operations, attr.Roles);
    }
}

public class AccessDeniedTests
{
    [Fact]
    public void Access_Denied_Page_Returns_403()
    {
        var controller = (KuryeOps.Web.Controllers.AccountController)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(KuryeOps.Web.Controllers.AccountController));
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() };

        controller.AccessDenied();

        Assert.Equal(403, controller.Response.StatusCode);
    }
}
