using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 1: firma kendi müşterisinin telefonunu ve e-postasını açık görür; başka firma hiç görmez.</summary>
public class ContactVisibilityTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));

    private sealed class NoAssign : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    private static OrderPanelService Service(KuryeOpsDbContext db) =>
        new(db, new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(), Clock, NullLogger<OrderStateMachine>.Instance), Clock);

    private static KuryeOpsDbContext Seeded()
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Packed");
        var c = db.Customers.Single(x => x.CustomerId == 1);
        c.Email = "elif@ornek.com";
        db.Orders.Single(o => o.OrderId == 1).RecipientPhone = "+90 532 000 86 61";
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Başka Mağaza", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Own_Merchant_Sees_Full_Phone_And_Email()
    {
        using var db = Seeded();
        var d = await Service(db).DetailAsync(new PanelScope("MerchantStaff", 1), 1, default);

        Assert.Equal("+90 532 000 86 61", d!.Phone);
        Assert.Equal("elif@ornek.com", d.Email);
        Assert.DoesNotContain("*", d.Phone);
    }

    [Fact]
    public async Task Other_Merchant_Gets_Nothing()
    {
        using var db = Seeded();
        Assert.Null(await Service(db).DetailAsync(new PanelScope("MerchantStaff", 2), 1, default));
    }

    [Fact]
    public async Task Without_Recipient_Phone_Falls_Back_To_Customer_Card()
    {
        using var db = Seeded();
        db.Orders.Single(o => o.OrderId == 1).RecipientPhone = null;
        db.SaveChanges();

        var d = await Service(db).DetailAsync(new PanelScope("Dispatcher", null), 1, default);

        Assert.Equal("05330000001", d!.Phone);
    }

    [Fact]
    public void Public_Tracking_View_Has_No_Phone_Or_Email_Fields()
    {
        // Herkese açık takip modeli telefon/e-posta taşımaz: maskesiz veri sızamaz.
        var props = typeof(KuryeOps.Web.Services.Tracking.TrackingViewModel).GetProperties().Select(p => p.Name.ToLowerInvariant()).ToList();
        Assert.DoesNotContain(props, p => p.Contains("phone") || p.Contains("email"));
    }
}

/// <summary>Madde 2: takip bağlantıları App:PublicBaseUrl ile kurulur.</summary>
public class PublicUrlTests
{
    private sealed class NoServer : IServer
    {
        public IFeatureCollection Features { get; } = new FeatureCollection();
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() { }
    }

    private static IConfiguration Config(string? value) =>
        new ConfigurationBuilder().AddInMemoryCollection(value is null ? [] : [new("App:PublicBaseUrl", value)]).Build();

    [Fact]
    public async Task Email_Body_Uses_Public_Base_Url()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Created");
        db.Customers.Single(x => x.CustomerId == 1).Email = "elif@ornek.com";
        db.SaveChanges();
        var links = new TrackingLinks(Config("https://ornek.test"), new HttpContextAccessor(), new NoServer());

        await new NotificationService(db, links, new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0))).EnqueueStatusAsync(1, "Created", default);

        var mail = db.Notifications.Single(n => n.Channel == "Email");
        var token = db.Orders.Single(o => o.OrderId == 1).TrackingToken;
        Assert.Contains("https://ornek.test/t/" + token, mail.Body);
        Assert.DoesNotContain("localhost", mail.Body);
    }

    [Fact]
    public void Empty_Setting_Uses_Request_Address()
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "http";
        http.Request.Host = new HostString("192.168.1.20:5005");

        Assert.Equal("http://192.168.1.20:5005", PublicUrl.Base(Config(""), http.Request));
        Assert.Equal("https://ornek.test", PublicUrl.Base(Config("https://ornek.test/"), http.Request));
        Assert.Null(PublicUrl.Base(Config(""), null));
    }

    [Fact]
    public void Appsettings_Has_Empty_PublicBaseUrl_Key()
    {
        var path = Path.Combine(TestPaths.RepoRoot, "KuryeOps.Web", "appsettings.json");
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("", doc.RootElement.GetProperty("App").GetProperty("PublicBaseUrl").GetString());
    }
}
