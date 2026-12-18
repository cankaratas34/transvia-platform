using System.Net;
using KuryeOps.Tests.Cargo;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Reschedule;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;

namespace KuryeOps.Tests.Security;

/// <summary>B8: firma kullanıcısı yönetim ekranlarını açamaz, menüde görmez; listeler ve detaylar yalnızca kendi firması.</summary>
public class MerchantIsolationTests
{
    private sealed class Links : KuryeOps.Web.Services.ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    [Theory]
    [InlineData("/Firmalar")]
    [InlineData("/Teklifler")]
    [InlineData("/Durum/Duyurular")]
    [InlineData("/Yonetim/denetim-kayitlari")]
    [InlineData("/Yonetim/magazalar")]
    [InlineData("/DemoKontrol")]
    [InlineData("/ApiKeys")]
    public async Task Merchant_cannot_open_admin_screens(string path)
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, _) = await host.GetAsync(path, "MerchantStaff", merchant: 1);
        Assert.True(status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"{path}: {status}");
    }

    [Fact]
    public async Task Merchant_menu_hides_admin_links()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync("/Raporlar", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        foreach (var href in new[] { "href=\"/Firmalar", "href=\"/Teklifler", "href=\"/Durum/Duyurular", "href=\"/DemoKontrol", "href=\"/ApiKeys",
                     "href=\"/Yonetim/denetim-kayitlari", "href=\"/Yonetim/magazalar", "href=\"/Yonetim/kuryeler" })
            Assert.DoesNotContain(href, html);
        // Tasarım gereği: firma kendi ürünlerini yönetir (ProductAdmin, firma kapsamlı).
        Assert.Contains("href=\"/Yonetim/urunler\"", html);
    }

    [Fact]
    public async Task Two_merchants_cannot_read_each_others_records_and_admin_sees_both()
    {
        // Kurye siparişleri
        var host = await FreightWebHost.StartAsync();
        ReschedulePagesTests.SeedOrder(host.Db);
        ReschedulePagesTests.SeedOrder(host.Db, "OnTheWay", "KO-69993", new string('e', 64), merchantId: 2);
        var links = new Links();
        var machine = new KuryeOps.Web.Services.Orders.OrderStateMachine(host.Db, new KuryeOps.Web.Services.Orders.CourierAssignmentService(host.Db, host.Clock),
            new KuryeOps.Web.Services.Notifications.NotificationService(host.Db, links, host.Clock), new KuryeOps.Web.Services.Webhooks.WebhookDispatcher(host.Db, links, host.Clock),
            host.Clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<KuryeOps.Web.Services.Orders.OrderStateMachine>.Instance);
        var orders = new OrderPanelService(host.Db, machine, host.Clock);
        Assert.Null(await orders.DetailAsync(new PanelScope(Roles.MerchantStaff, 1), 2, default));
        Assert.NotNull(await orders.DetailAsync(new PanelScope(Roles.MerchantStaff, 1), 1, default));
        Assert.NotNull(await orders.DetailAsync(new PanelScope(Roles.Admin, null), 2, default));
        var mine = await orders.ListAsync(new PanelScope(Roles.MerchantStaff, 1), null, default);
        Assert.DoesNotContain(mine, o => o.OrderNo == "KO-69993");
        Assert.Equal(2, (await orders.ListAsync(new PanelScope(Roles.Admin, null), null, default)).Count);

        // Kargo
        var db = CargoTestDb.Create("scale");
        var cargo = CargoTestDb.Service(db);
        var other = await cargo.CreateAsync(CargoTestDb.Request(), 2, "test");
        Assert.Null(await cargo.GetAsync(other.CargoShipmentId, CargoTestDb.Staff(1)));
        Assert.Empty(await cargo.ListAsync(CargoTestDb.Staff(1), new CargoFilter()));
        Assert.NotNull(await cargo.GetAsync(other.CargoShipmentId, CargoTestDb.Operator));

        // Deniz sevkiyatı
        var created = await host.Services<IShipmentService>().CreateAsync(FreightTestDb.SeaRequest(), 2, default);
        var panel = host.Services<FreightPanelService>();
        Assert.Null(await panel.GetAsync("sea", created.ReferenceNo, new PanelScope(Roles.MerchantStaff, 1), default));
        Assert.NotNull(await panel.GetAsync("sea", created.ReferenceNo, new PanelScope(Roles.Admin, null), default));
        var (_, seaPage, _) = await host.GetAsync("/Deniz?ref=" + created.ReferenceNo, "MerchantStaff", merchant: 1);
        Assert.DoesNotContain(created.ReferenceNo, seaPage);
    }

    [Fact]
    public async Task Inbox_shows_only_own_in_app_notifications()
    {
        var host = await FreightWebHost.StartAsync();
        host.Db.Notifications.AddRange(
            new Notification { UserId = "yonetici-1", Title = "Yeni yeniden planlama talebi", Body = "KO-69991", Channel = "InApp", Recipient = "yonetici-1", DeliveryStatus = "Sent", CreatedAt = FreightTestDb.Now },
            new Notification { UserId = "yonetici-2", Title = "Başkasına giden bildirim", Body = "x", Channel = "InApp", Recipient = "yonetici-2", DeliveryStatus = "Sent", CreatedAt = FreightTestDb.Now });
        await host.Db.SaveChangesAsync();
        host.User = "yonetici-1";
        var (status, html, _) = await host.GetAsync("/Notifications", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Yeni yeniden planlama talebi", html);
        Assert.DoesNotContain("Başkasına giden bildirim", html);
        Assert.Contains("1 okunmamış", html);

        (status, _, _) = await host.PostFormAsync("/Notifications", "/Notifications/okundu", "MerchantStaff", 1, []);
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal(0, await host.Services<IInbox>().UnreadAsync("yonetici-1"));
        Assert.Equal(1, await host.Services<IInbox>().UnreadAsync("yonetici-2"));
    }
}
