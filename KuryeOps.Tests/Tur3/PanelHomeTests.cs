using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Home;
using KuryeOps.Web.Services.Modes;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 13: panel ana sayfası. Kartlar pakete göre, sayılar veritabanından ve firma izolasyonlu.</summary>
public class PanelHomeTests
{
    // 10 Aralık 2026 09:00 UTC = 12:00 İstanbul.
    private static readonly UtcFixedTime Clock = new(FreightTestDb.Now);
    private static readonly DateTime NowLocal = new(2026, 12, 10, 12, 0, 0);

    private static KuryeOpsDbContext Db()
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Created");          // KO-1, mağaza 1
        FreightTestDb.Seed(db, "scale", seedMerchants: false);
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Üsküdar Market", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        var o1 = db.Orders.Single(o => o.OrderId == 1);
        o1.CreatedAt = NowLocal.AddHours(-2); o1.PromisedAt = NowLocal.AddHours(-1);        // aktif ve gecikmiş
        void Add(int id, int merchant, string status, DateTime? promised, DateTime? delivered = null)
        {
            db.Orders.Add(new Order
            {
                OrderId = id, OrderNo = "KO-" + id, CustomerId = 1, MerchantId = merchant, DeliveryAddressId = 1, PackageTypeId = 1, SlaPolicyId = 1,
                OrderStatusId = TestDb.StatusId(db, status), WeightKg = 1, CreatedAt = NowLocal.AddHours(-3), PromisedAt = promised,
                TrackingToken = new string((char)('a' + id), 64), RowVersion = new byte[8]
            });
            db.Deliveries.Add(new Delivery { DeliveryId = id, OrderId = id, Status = status, DeliveredAt = delivered });
        }
        Add(2, 1, "OnTheWay", NowLocal.AddHours(1));                                         // aktif, yolda
        Add(3, 1, "Delivered", NowLocal.AddHours(-1), NowLocal.AddHours(-2));                // bugün teslim
        Add(4, 1, "Delivered", NowLocal.AddDays(-1), NowLocal.AddDays(-1));                  // dün teslim
        Add(5, 2, "OnTheWay", NowLocal.AddHours(-1));                                        // başka firma
        // Kargo: mağaza 1'de 1 açık ve 3 günden eski (geciken), mağaza 2'de 1 açık.
        db.CargoShipments.AddRange(
            Cargo(1, 1, "AtBranch", FreightTestDb.Now.AddDays(-4)),
            Cargo(2, 2, "OutForDelivery", FreightTestDb.Now.AddHours(-2)));
        // Deniz: mağaza 1'de yolda bir sevkiyat.
        db.Shipments.Add(new Shipment
        {
            ShipmentId = 1, MerchantId = 1, Mode = "sea", ReferenceNo = "BKG-1", TrackingToken = new string('s', 64), OriginLocationId = 1, DestinationLocationId = 3,
            Shipper = "A", Consignee = "B", CargoDescription = "C", Pieces = 1, WeightKg = 1, FreeDays = 1, CurrentMilestoneSeq = 5, Status = "InTransit", CreatedAt = FreightTestDb.Now.AddDays(-3)
        });
        db.SaveChanges();
        return db;
    }

    private static CargoShipment Cargo(int id, int merchant, string status, DateTime created) => new()
    {
        CargoShipmentId = id, MerchantId = merchant, TrackingNo = "KG-" + id, TrackingToken = new string((char)('k' + id), 64), SenderName = "A", RecipientName = "B",
        District = "Kadıköy", Neighbourhood = "Moda", AddressLine = "X", Lat = 41, Lon = 29, WeightKg = 1, Desi = 1, Status = status, OriginHubId = 1,
        CreatedAt = created, UpdatedAt = created
    };

    [Fact]
    public async Task Kpis_Count_Only_Own_Company_And_Open_Modes()
    {
        using var db = Db();
        var service = new PanelHomeService(db, FreightTestDb.Plans(db), Clock);

        var home = await service.BuildAsync(1, OpsModes.All, null, default);

        var courier = home.Modes.Single(m => m.Mode == "courier");
        Assert.Equal((2, 1, 1, 1), (courier.Active, courier.Moving, courier.Late, courier.DeliveredToday));
        var cargo = home.Modes.Single(m => m.Mode == "cargo");
        Assert.Equal((1, 0, 1), (cargo.Active, cargo.Moving, cargo.Late));
        var sea = home.Modes.Single(m => m.Mode == "sea");
        Assert.Equal((1, 1), (sea.Active, sea.Moving));
        Assert.Equal(4, home.Active);
        Assert.Equal(2, home.Late);
        Assert.Equal("Moda Kitabevi", home.MerchantName);
        Assert.Equal("Scale", home.PlanName);

        // Yalnızca kurye modu açıksa toplamlar yalnızca kuryeden gelir.
        var starter = await service.BuildAsync(1, [OpsModes.Courier], null, default);
        Assert.Equal(2, starter.Active);
        Assert.All(starter.Modes.Where(m => m.Mode != "courier"), m => Assert.False(m.Open));
        Assert.Equal("Growth", starter.Modes.Single(m => m.Mode == "cargo").MinPlan);
        Assert.Equal("Scale", starter.Modes.Single(m => m.Mode == "rail").MinPlan);
    }

    [Fact]
    public async Task Attention_And_Feed_Are_Company_Scoped()
    {
        using var db = Db();
        db.DeliveryEvents.Add(new DeliveryEvent { DeliveryEventId = 1, DeliveryId = 5, NewStatus = "OnTheWay", CreatedAt = NowLocal.AddMinutes(-5) });
        db.DeliveryEvents.Add(new DeliveryEvent { DeliveryEventId = 2, DeliveryId = 2, NewStatus = "OnTheWay", CreatedAt = NowLocal.AddMinutes(-10) });
        db.SaveChanges();
        var service = new PanelHomeService(db, FreightTestDb.Plans(db), Clock);

        var home = await service.BuildAsync(1, OpsModes.All, null, default);

        Assert.Contains(home.Attention, a => a.Key == "attn.order_late" && (string)a.Args[0] == "KO-1");
        Assert.DoesNotContain(home.Attention, a => a.Args.Contains("KO-5"));
        Assert.Contains(home.Attention, a => a.Key == "attn.cargo_late" && (int)a.Args[0] == 1);
        Assert.Equal(["KO-2"], home.Feed.Where(f => f.Mode == "courier").Select(f => f.Reference));

        var other = await service.BuildAsync(2, OpsModes.All, null, default);
        Assert.Equal(["KO-5"], other.Feed.Where(f => f.Mode == "courier").Select(f => f.Reference));
        Assert.DoesNotContain(other.Attention, a => a.Key == "attn.cargo_late");
    }

    [Fact]
    public async Task Nothing_Needs_Attention_Message_When_Empty()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (status, html, _) = await host.GetAsync("/Panel", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Şu an dikkat gerektiren bir şey yok.", html);
        Assert.Contains("<title>Ana sayfa", html);
    }

    [Theory]
    [InlineData("scale", 5)]
    [InlineData("growth", 4)]
    [InlineData("starter", 1)]
    public async Task Cards_Follow_The_Plan(string plan, int open)
    {
        var host = await FreightWebHost.StartAsync(plan);
        var (status, html, _) = await host.GetAsync("/Panel", Roles.MerchantStaff, 1);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(open, Regex.Matches(html, "data-open=\"true\"").Count);
        Assert.Equal(5 - open, Regex.Matches(html, "data-open=\"false\"").Count);
        if (plan == "starter")
        {
            Assert.Matches("data-mode-card=\"courier\" data-open=\"true\"", html);
            Assert.Contains("Growth paketle açılır", html);
            Assert.Contains("Scale paketle açılır", html);
        }
    }

    [Fact]
    public async Task English_Cookie_Is_Ignored_Panel_Stays_Turkish()
    {
        var host = await FreightWebHost.StartAsync("scale");
        host.ExtraHeaders["Cookie"] = "Transvia.Lang=en";
        var (_, html, _) = await host.GetAsync("/Panel", Roles.MerchantStaff, 1);
        Assert.Contains("Şu an dikkat gerektiren bir şey yok.", html);
        Assert.Contains("Aktif sevkiyat", html);
        Assert.DoesNotContain("Nothing needs attention right now.", html);
        Assert.DoesNotContain("/dil/", html);   // dil düğmesi yok
    }

    [Fact]
    public async Task Courier_Cannot_Open_Panel_Home()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (status, _, _) = await host.GetAsync("/Panel", Roles.Courier);
        Assert.NotEqual(HttpStatusCode.OK, status);
    }

    [Fact]
    public void Sector_Switch_Is_Gone_And_Accent_Is_Fixed()
    {
        var layout = KuryeOps.Tests.Site.SiteFiles.Read("Views/Shared/_Layout.cshtml");
        Assert.DoesNotContain("Sektör profili", layout);
        Assert.DoesNotContain("asp-controller=\"Sector\"", layout);
        Assert.Contains("--accent:@Brand.Accent", layout);
        Assert.Null(typeof(KuryeOps.Web.Controllers.HomeController).Assembly.GetType("KuryeOps.Web.Controllers.SectorController"));
        Assert.DoesNotContain(".seg ", KuryeOps.Tests.Site.SiteFiles.Read("wwwroot/css/site.css"));
    }
}

/// <summary>Madde 3, 4, 12: kabuk düzeltmeleri.</summary>
public class PanelShellFixTests
{
    [Theory]
    [InlineData("Views/RescheduleAdmin/Index.cshtml")]
    [InlineData("Views/Quotes/Index.cshtml")]
    [InlineData("Views/Status/Notices.cshtml")]
    public void Pages_Use_The_Panel_Shell(string view)
    {
        var html = KuryeOps.Tests.Site.SiteFiles.Read(view);
        Assert.Contains("<div class=\"page\"><div class=\"page-wide\">", html);
        Assert.Contains("class=\"ph\"", html);
        Assert.Contains("~/css/panel.css", html);
        Assert.DoesNotContain("page-head", html);
        Assert.DoesNotContain("table-responsive", html);
    }

    [Fact]
    public void Cargo_Vehicles_Link_Is_A_Button_And_Assistant_Has_Room()
    {
        var page = KuryeOps.Tests.Site.SiteFiles.Read("Views/Cargo/Index.cshtml");
        Assert.Matches("<a class=\"kg-btn\" href=\"/Kargo/araclar\">", page);
        var css = KuryeOps.Tests.Site.SiteFiles.Read("wwwroot/css/cargo.css");
        Assert.Contains("text-decoration: none", Regex.Match(css, @"\.kg-btn \{[^}]*\}").Value);
        Assert.Contains("84px", Regex.Match(css, @"\.kg \{[^}]*\}").Value);
    }

    [Fact]
    public void Freight_Toast_Sits_Bottom_Right()
    {
        var css = KuryeOps.Tests.Site.SiteFiles.Read("wwwroot/css/modes.css");
        var toast = Regex.Match(css, @"\.m-toast \{[^}]*\}").Value;
        Assert.Contains("position: fixed", toast);
        Assert.Contains("bottom: 84px", toast);
        Assert.DoesNotContain("translateX(-50%)", toast);
    }

    [Fact]
    public async Task Reschedule_Page_Renders_In_Shell()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (status, html, _) = await host.GetAsync("/YenidenPlanlama", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("class=\"fchips\"", html);
    }
}
