using System.IO.Compression;
using System.Net;
using System.Text;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Reschedule;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Reports;
using KuryeOps.Web.Services.Site;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 15: raporlar. Seed'den beklenen sayılar, firma izolasyonu, CSV biçimi (BOM, ';', tırnak, formül), tarih kuralları, zip.</summary>
public class ReportsTests
{
    private static readonly UtcFixedTime Clock = new(FreightTestDb.Now);           // 10 Aralık 2026 12:00 İstanbul
    private static readonly DateTime NowLocal = new(2026, 12, 10, 12, 0, 0);
    private static readonly DateTime NowUtc = FreightTestDb.Now;
    private static readonly ReportRange Week = new(new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 10));
    private static readonly ReportScope Moda = new(1, ["courier", "cargo", "sea", "air", "rail"]);
    private static readonly PanelStrings Tr = new PanelText().For("tr");
    // Dil seçimi kapalı: PanelText her zaman Türkçe verir. EN kaynak dosyası korunduğu için doğrudan okunur.
    private static readonly PanelStrings En = new("en", PanelText.Load("en"));

    private static ReportEngine Engine(KuryeOpsDbContext db) => new(db, Clock);
    private static double? Sum(ReportPage p, string code) => p.Summary.Single(s => s.Def.Code == code).Value;
    private static ReportResult Card(ReportPage p, string code) => p.Cards.Single(c => c.Def.Code == code);

    private static KuryeOpsDbContext CourierDb()
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Created");                              // KO-1, mağaza 1
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Üsküdar Market", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        db.Orders.Single(o => o.OrderId == 1).CreatedAt = NowLocal.AddHours(-2);
        db.Couriers.Add(new Courier { CourierId = 77, FullName = "=HYPERLINK(\"x\")", Phone = "0", VehicleId = null, IsActive = true, Status = "Available" });
        void Add(int id, int merchant, string status, DateTime created, DateTime? promised, int? assignedMin = null, int? deliveredMin = null, int? courier = null)
        {
            db.Orders.Add(new Order
            {
                OrderId = id, OrderNo = "KO-" + id, CustomerId = 1, MerchantId = merchant, DeliveryAddressId = 1, PackageTypeId = 1, SlaPolicyId = 1,
                OrderStatusId = TestDb.StatusId(db, status), WeightKg = 1, CreatedAt = created, PromisedAt = promised,
                TrackingToken = new string((char)('a' + id), 64), RowVersion = new byte[8]
            });
            db.Deliveries.Add(new Delivery
            {
                DeliveryId = id, OrderId = id, Status = status, CourierId = courier,
                AssignedAt = assignedMin is { } a ? created.AddMinutes(a) : null, DeliveredAt = deliveredMin is { } d ? created.AddMinutes(d) : null
            });
        }
        var t = NowLocal.AddDays(-1);
        Add(2, 1, "Delivered", t, t.AddHours(2), assignedMin: 10, deliveredMin: 40, courier: 77);    // 30 dk, zamanında
        Add(3, 1, "Delivered", t, t.AddMinutes(60), assignedMin: 10, deliveredMin: 100, courier: 77); // 90 dk, geç
        Add(4, 1, "Failed", t, t.AddHours(1), assignedMin: 5, courier: 77);
        Add(5, 2, "Delivered", t, t.AddHours(2), assignedMin: 10, deliveredMin: 20);                   // başka firma
        Add(6, 1, "Delivered", new DateTime(2026, 11, 20, 10, 0, 0), null, 10, 20);                   // aralık dışı
        Add(7, 1, "Created", new DateTime(2026, 12, 1, 10, 0, 0), null);                                // önceki dönem
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Courier_summary_matches_seed_and_compares_previous_period()
    {
        var p = await Engine(CourierDb()).BuildAsync("courier", Week, Moda, Tr, default);
        Assert.Equal(4, Sum(p, "k-orders"));
        Assert.Equal(2, Sum(p, "k-delivered"));
        Assert.Equal(50, Sum(p, "k-sla"));
        Assert.Equal(60, Sum(p, "k-avg"));
        Assert.Equal(1, Sum(p, "k-problem"));
        Assert.Equal(300, p.Summary.Single(s => s.Def.Code == "k-orders").ChangePercent);     // 1 → 4
        Assert.Null(p.Summary.Single(s => s.Def.Code == "k-delivered").ChangePercent);        // önceki 0: karşılaştırma yok
        Assert.Equal(new DateOnly(2026, 11, 27), p.Previous.From);
        Assert.Equal(new DateOnly(2026, 12, 3), p.Previous.To);
        Assert.Equal(7, Card(p, "k1").Rows.Count);
        var k3 = Assert.Single(Card(p, "k3").Rows);
        Assert.Equal(new object?[] { "=HYPERLINK(\"x\")", 3, 2, 60.0, 50.0, 1 }, k3);
        Assert.Equal("KO-4", Assert.Single(Card(p, "k5").Rows)[0]);
        Assert.Equal(4, p.Records.Rows.Count);
        Assert.DoesNotContain(p.Records.Rows, r => (string)r[0]! == "KO-5");
        Assert.True(p.Summary.Count <= 5);
        Assert.InRange(p.Cards.Count, 4, 6);

        var all = await Engine(CourierDb()).BuildAsync("courier", Week, ReportScope.All, Tr, default);
        Assert.Equal(5, Sum(all, "k-orders"));
    }

    [Fact]
    public async Task Csv_has_bom_semicolon_quotes_formula_guard_and_same_rows_as_screen()
    {
        var p = await Engine(CourierDb()).BuildAsync("courier", Week, Moda, Tr, default);
        var k3 = Card(p, "k3");
        var bytes = await ReportCsvWriter.ToBytesAsync(k3, Tr, default);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Kurye;Atanan;Teslim edilen;Ort. süre (dk);SLA uyumu (%);Sorunlu", lines[0]);
        Assert.Equal(k3.Rows.Count + 1, lines.Length);
        Assert.Equal("\"'=HYPERLINK(\"\"x\"\")\";3;2;60;50;1", lines[1]);
        // Ekran tablosu aynı biçimden geçer: sayısal hücreler CSV ile birebir.
        for (var i = 1; i < k3.Def.Columns.Count; i++)
            Assert.Equal(lines[1].Split(';')[^(k3.Def.Columns.Count - i)], ReportFormat.Screen(k3.Rows[0][i], k3.Def.Columns[i].Kind, Tr.Culture));

        Assert.Equal("'+90", ReportCsvWriter.Escape("+90", ColKind.Text));
        Assert.Equal("'@a", ReportCsvWriter.Escape("@a", ColKind.Text));
        Assert.Equal("-3,5", ReportCsvWriter.Escape("-3,5", ColKind.Hours));
        Assert.Equal("\"a;b\"", ReportCsvWriter.Escape("a;b", ColKind.Text));
        Assert.Equal("12,5", ReportFormat.Cell(12.5, ColKind.Hours, Tr.Culture));
        Assert.Equal("12.5", ReportFormat.Cell(12.5, ColKind.Hours, En.Culture));
        Assert.Equal("2026-12-09 12:00", ReportFormat.Cell(new DateTime(2026, 12, 9, 12, 0, 0), ColKind.DateTime, Tr.Culture));
        Assert.Equal("transvia-k3-2026-12-04-2026-12-10.csv", ReportFormat.FileName("k3", Week));
    }

    [Fact]
    public async Task Cargo_sea_air_rail_numbers_match_seed()
    {
        var db = FreightTestDb.Create();
        db.CargoHubs.AddRange(
            new CargoHub { CargoHubId = 1, Code = "A", HubName = "Kadıköy şubesi", Kind = "Branch", District = "Kadıköy", AddressLine = "x" },
            new CargoHub { CargoHubId = 2, Code = "B", HubName = "Tuzla aktarma", Kind = "Transfer", District = "Tuzla", AddressLine = "x" });
        var n = 0;
        void Cargo(int merchant, DateTime created, string status, DateTime? delivered = null) =>
            db.CargoShipments.Add(new CargoShipment
            {
                CargoShipmentId = ++n, MerchantId = merchant, TrackingNo = $"KG-{n}", TrackingToken = $"t{n}", SenderName = "a", RecipientName = "b",
                District = "Kadıköy", Neighbourhood = "x", AddressLine = "x", WeightKg = 1, Desi = 1, Status = status, OriginHubId = 1,
                DestinationHubId = 2, CreatedAt = created, UpdatedAt = created, DeliveredAt = delivered, RowVersion = new byte[8]
            });
        var inRange = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
        Cargo(1, inRange, "Delivered", inRange.AddHours(24));        // zamanında
        Cargo(1, inRange.AddDays(-3), "Delivered", inRange.AddHours(8));  // 80 saat: geç
        Cargo(1, inRange, "AtTransfer");                              // 48 saat, henüz geç değil
        Cargo(2, inRange, "Delivered", inRange.AddHours(5));          // başka firma

        var tpl = db.MilestoneTemplates.ToList();
        int Tpl(string mode, string code) => tpl.Single(t => t.Mode == mode && t.Code == code).MilestoneTemplateId;
        var id = 500;
        int Ship(string mode, int merchant, string status, decimal kg)
        {
            db.Shipments.Add(new Shipment
            {
                ShipmentId = ++id, MerchantId = merchant, Mode = mode, ReferenceNo = $"{mode}-{id}", TrackingToken = $"tk{id}", OriginLocationId = 1, DestinationLocationId = 2,
                Shipper = "a", Consignee = "b", CargoDescription = "c", Pieces = 1, WeightKg = kg, Status = status, CreatedAt = inRange, RowVersion = new byte[8]
            });
            return id;
        }
        void Ms(int ship, int template, DateTime? planned, DateTime? actual) =>
            db.ShipmentMilestones.Add(new ShipmentMilestone { ShipmentId = ship, MilestoneTemplateId = template, Status = actual is null ? "Planned" : "Actual", PlannedAt = planned, ActualAt = actual });

        var s1 = Ship("sea", 1, "InTransit", 1000);
        var s2 = Ship("sea", 1, "Delivered", 2000);
        Ship("sea", 2, "InTransit", 9000);
        db.ShipmentEquipments.Add(new ShipmentEquipment { ShipmentId = s1, Kind = "40HC", Number = "C1" });
        Ms(s2, Tpl("sea", "ARR"), inRange, inRange.AddHours(6));
        Ms(s1, Tpl("sea", "ARR"), NowUtc.AddHours(-2), null);       // plan geçti, gerçekleşmedi: 2 saat

        var a1 = Ship("air", 1, "InTransit", 300);
        var a2 = Ship("air", 1, "Booked", 200);
        Ms(a1, Tpl("air", "RCS"), null, inRange);
        Ms(a1, Tpl("air", "MAN"), null, inRange.AddHours(3));
        Ms(a1, Tpl("air", "DEP"), inRange.AddHours(4), inRange.AddHours(4).AddMinutes(10));
        Ms(a2, Tpl("air", "DEP"), inRange.AddHours(4), inRange.AddHours(5));

        var r1 = Ship("rail", 1, "InTransit", 5000);
        Ms(r1, Tpl("rail", "BRD"), null, inRange);
        Ms(r1, Tpl("rail", "RCN"), null, inRange.AddHours(2));
        Ms(r1, Tpl("rail", "CUS"), null, inRange.AddHours(6));
        db.SaveChanges();

        var e = Engine(db);
        var cargo = await e.BuildAsync("cargo", Week, Moda, Tr, default);
        Assert.Equal(3, Sum(cargo, "g-count"));
        Assert.Equal(2, Sum(cargo, "g-delivered"));
        Assert.Equal(50, Sum(cargo, "g-ontime"));
        Assert.Equal(52, Sum(cargo, "g-transit"));
        Assert.Equal(1, Sum(cargo, "g-late"));
        Assert.Equal(new object?[] { "KG-2", "Kadıköy şubesi → Tuzla aktarma", 8.0 }, Assert.Single(Card(cargo, "g4").Rows));
        Assert.Equal(new object?[] { "Kadıköy şubesi", "Tuzla aktarma", 3 }, Assert.Single(Card(cargo, "g2").Rows));

        var sea = await e.BuildAsync("sea", Week, Moda, Tr, default);
        Assert.Equal(2, Sum(sea, "d-count"));
        Assert.Equal(1, Sum(sea, "d-onboard"));
        Assert.Equal(1, Sum(sea, "d-done"));
        Assert.Equal(6, Sum(sea, "d-delay"));
        Assert.Equal(1, Sum(sea, "d-containers"));
        Assert.Equal(["sea-" + s2, "sea-" + s1], Card(sea, "d4").Rows.Select(r => (string)r[0]!));
        Assert.DoesNotContain(sea.Records.Rows, r => (string)r[0]! == "sea-503");

        var air = await e.BuildAsync("air", Week, Moda, Tr, default);
        Assert.Equal(2, Sum(air, "h-count"));
        Assert.Equal(500, Sum(air, "h-weight"));
        Assert.Equal(50, Sum(air, "h-ontime"));
        Assert.Equal(new object?[] { 1, 3.0 }, Assert.Single(Card(air, "h3").Rows));
        Assert.Equal("air-" + a2, Assert.Single(Card(air, "h4").Rows)[0]);

        var rail = await e.BuildAsync("rail", Week, Moda, Tr, default);
        Assert.Equal(1, Sum(rail, "r-border"));
        Assert.Equal(6, Sum(rail, "r-wait"));
        Assert.Equal(6.0, Assert.Single(Card(rail, "r3").Rows)[4]);
    }

    [Fact]
    public void Quick_ranges()
    {
        var today = new DateOnly(2026, 12, 10);
        Assert.Equal((today, today), ReportsController.Quick("bugun", today));
        Assert.Equal((new DateOnly(2026, 12, 1), today), ReportsController.Quick("buay", today));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), ReportsController.Quick("gecenay", today));
        Assert.Null(ReportsController.Quick("x", today));
    }

    private static async Task<FreightWebHost> HostAsync()
    {
        var host = await FreightWebHost.StartAsync();
        ReschedulePagesTests.SeedOrder(host.Db);
        ReschedulePagesTests.SeedOrder(host.Db, "OnTheWay", "KO-69993", new string('e', 64), merchantId: 2);
        foreach (var o in host.Db.Orders) o.CreatedAt = NowLocal.AddHours(-1);
        await host.Db.SaveChangesAsync();
        return host;
    }

    [Fact]
    public async Task Page_csv_and_zip_are_scoped_and_consistent()
    {
        var host = await HostAsync();
        var (status, html, _) = await host.GetAsync("/Raporlar?aralik=7g", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-rp-range>Seçili aralık: 4 Ara 2026 - 10 Ara 2026, 7 gün.", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("Nasıl hesaplanır", html);
        Assert.Contains("Rakamları göster", html);
        Assert.Contains("href=\"/Raporlar/csv/kayit-kurye?from=2026-12-04&to=2026-12-10\"", html);
        Assert.Contains("Tüm raporları indir", html);
        Assert.DoesNotContain("KO-69993", html);

        var (_, csv, resp) = await host.GetAsync("/Raporlar/csv/kayit-kurye?from=2026-12-04&to=2026-12-10", "MerchantStaff", merchant: 1);
        Assert.Equal("text/csv", resp.Content.Headers.ContentType?.MediaType);
        Assert.Contains("transvia-kayit-kurye-2026-12-04-2026-12-10.csv", resp.Content.Headers.ContentDisposition?.ToString());
        var rows = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, rows.Length);                                   // başlık + kendi siparişi
        Assert.StartsWith(ReschedulePagesTests.No + ";2026-12-10 11:00;", rows[1]);
        foreach (var cell in rows[1].Split(';').Where(c => c.Length > 0)) Assert.Contains(cell, html);

        var zipResp = await SendRawAsync(host, "/Raporlar/zip?mode=courier&aralik=7g");
        Assert.Equal("application/zip", zipResp.Content.Headers.ContentType?.MediaType);
        using var zip = new ZipArchive(await zipResp.Content.ReadAsStreamAsync());
        Assert.Equal(6, zip.Entries.Count);
        Assert.Contains(zip.Entries, z => z.Name == "transvia-k1-2026-12-04-2026-12-10.csv");
    }

    private static async Task<HttpResponseMessage> SendRawAsync(FreightWebHost host, string path)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Add("X-Test-Role", "MerchantStaff");
        req.Headers.Add("X-Test-Merchant", "1");
        return await host.Client.SendAsync(req);
    }

    [Fact]
    public async Task Empty_range_disables_csv_and_bad_ranges_are_refused()
    {
        var host = await HostAsync();
        var (_, html, _) = await host.GetAsync("/Raporlar?from=2025-01-01&to=2025-01-07", "MerchantStaff", merchant: 1);
        Assert.Contains("Bu aralıkta kayıt yok. Aralığı genişletmeyi deneyin.", html);
        Assert.DoesNotContain("href=\"/Raporlar/csv/", html);
        Assert.Contains("aria-disabled=\"true\">CSV indir", html);

        (_, html, _) = await host.GetAsync("/Raporlar?from=2025-12-01&to=2026-12-10", "MerchantStaff", merchant: 1);
        Assert.Contains("En fazla 366 günlük aralık seçilebilir. Aralığı kısaltın.", html);
        var (status, _, _) = await host.GetAsync("/Raporlar/csv/k1?from=2025-12-01&to=2026-12-10", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        (status, _, _) = await host.GetAsync("/Raporlar/csv/k1?from=2026-12-10&to=2026-12-11", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        (status, _, _) = await host.GetAsync("/Raporlar/csv/yok", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task English_cookie_is_ignored_reports_stay_turkish()
    {
        var host = await HostAsync();
        host.ExtraHeaders["Cookie"] = "Transvia.Lang=en";
        var (_, html, _) = await host.GetAsync("/Raporlar", "MerchantStaff", merchant: 1);
        Assert.Contains("Nasıl hesaplanır", html);
        Assert.Contains("Tüm raporları indir", html);
        Assert.DoesNotContain("How it is calculated", html);
        var (_, csv, _) = await host.GetAsync("/Raporlar/csv/k3", "MerchantStaff", merchant: 1);
        Assert.StartsWith("Kurye;", csv.TrimStart('\uFEFF'));
        Assert.DoesNotContain("Courier;Assigned", csv);
    }

    [Fact]
    public void Every_report_has_texts_in_both_languages()
    {
        foreach (var tx in new[] { Tr, En })
        {
            foreach (var r in ReportCatalog.Reports)
                foreach (var k in new[] { "title", "what", "how" }) Assert.True(tx.Map.ContainsKey($"rep.{r.Code}.{k}"), $"{tx.Lang} rep.{r.Code}.{k}");
            foreach (var s in ReportCatalog.Summaries.Values.SelectMany(x => x))
                foreach (var k in new[] { "label", "meaning" }) Assert.True(tx.Map.ContainsKey($"sum.{s.Code}.{k}"), $"{tx.Lang} sum.{s.Code}.{k}");
            foreach (var c in ReportCatalog.Reports.Concat(ReportCatalog.Records.Values).SelectMany(r => r.Columns))
                Assert.True(tx.Map.ContainsKey("col." + c.Key), $"{tx.Lang} col.{c.Key}");
        }
        Assert.All(ReportCatalog.Summaries.Values, s => Assert.InRange(s.Count, 1, 5));
        Assert.All(ReportCatalog.Summaries.Keys, m => Assert.InRange(ReportCatalog.ForMode(m).Count, 4, 6));
    }
}
