using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Tracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Reschedule;

/// <summary>A10 ekranları: herkese açık form adımları, panelde onay/ret, takip sayfasında durum.</summary>
public class ReschedulePagesTests
{
    internal const string No = "KO-69991";
    private static readonly string Token = new('c', 64);

    /// <summary>Moda Kitabevi (MerchantId 1) için yolda bir kurye siparişi; alıcı telefonu ...4321.</summary>
    internal static void SeedOrder(KuryeOpsDbContext db, string status = "OnTheWay", string no = No, string? token = null, int merchantId = 1)
    {
        token ??= Token;
        if (!db.OrderStatuses.Any()) TestDb.SeedStatuses(db);
        if (!db.Zones.Any())
        {
            db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.99m, CenterLng = 29.03m, IsActive = true });
            db.PackageTypes.Add(new PackageType { PackageTypeId = 1, TypeName = "Küçük koli", MaxWeightKg = 5, IsFragile = false });
            db.SlaPolicies.Add(new SlaPolicy { SlaPolicyId = 1, PolicyName = "Ekspres", Code = "express", TargetMinutes = 30, WarnMinutes = 20 });
        }
        var id = db.Orders.Count() + 1;
        db.Customers.Add(new Customer { CustomerId = id, FullName = "Defne Tan", Phone = "+90 532 000 43 21", CustomerType = "Individual", CreatedAt = DateTime.UtcNow });
        db.CustomerAddresses.Add(new CustomerAddress { AddressId = id, CustomerId = id, ZoneId = 1, Title = "Ev", AddressLine = "Örnek Sk. 1", Lat = 40.99m, Lng = 29.03m, IsDefault = true });
        db.Orders.Add(new Order
        {
            OrderId = id, OrderNo = no, CustomerId = id, MerchantId = merchantId, DeliveryAddressId = id, PackageTypeId = 1, SlaPolicyId = 1,
            OrderStatusId = TestDb.StatusId(db, status), WeightKg = 1, CreatedAt = DateTime.UtcNow.AddMinutes(-20),
            PromisedAt = DateTime.UtcNow.AddMinutes(20), TrackingToken = token, RowVersion = new byte[8]
        });
        db.SaveChanges();
    }

    private static Dictionary<string, string> F(params (string K, string V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);

    private static string Tomorrow(FreightWebHost host) =>
        KuryeOps.Web.Services.Reschedule.RescheduleRules.TodayIstanbul(host.Clock).AddDays(1).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Empty_number_shows_red_warning()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/ara", "", null, F(("no", "")));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Matches("role=\"alert\"[^>]*>\\s*Takip numarası giriniz", html);
        Assert.Contains("aria-invalid=\"true\"", html);
    }

    [Fact]
    public async Task Found_number_asks_for_last4_and_final_order_is_refused()
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        SeedOrder(host.Db, "Delivered", "KO-69992", new string('d', 64));
        var (_, html, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/ara", "", null, F(("no", "ko-69991")));
        Assert.Contains("name=\"last4\"", html);
        (_, html, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/ara", "", null, F(("no", "KO-69992")));
        Assert.Contains("Bu sipariş için yeniden planlama yapılamaz.", html);
        Assert.DoesNotContain("name=\"last4\"", html);
    }

    [Fact]
    public async Task Unknown_number_and_wrong_phone_give_the_same_message()
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        var (_, wrong, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/dogrula", "", null, F(("no", No), ("last4", "1111")));
        var (_, unknown, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/dogrula", "", null, F(("no", "KO-00001"), ("last4", "1111")));
        const string msg = "Bilgiler eşleşmedi. Takip numarasını ve telefonun son 4 hanesini kontrol edin.";
        Assert.Contains(msg, wrong);
        Assert.Contains(msg, unknown);
    }

    [Fact]
    public async Task Form_cannot_be_opened_or_posted_without_verification()
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        var (status, _, res) = await host.GetAsync("/yeniden-planla/form", "");
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/yeniden-planla", res.Headers.Location!.OriginalString);
        (status, _, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/gonder", "", null,
            F(("date", Tomorrow(host)), ("window", "09:00-12:00"), ("reason", "not_home")));
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal(0, await host.Db.DeliveryRescheduleRequests.CountAsync());
    }

    [Fact]
    public async Task Full_flow_creates_pending_request()
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        var (status, _, res) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/dogrula", "", null, F(("no", No), ("last4", "4321")));
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/yeniden-planla/form", res.Headers.Location!.OriginalString);
        var (_, form, _) = await host.GetAsync("/yeniden-planla/form", "");
        var today = KuryeOps.Web.Services.Reschedule.RescheduleRules.TodayIstanbul(host.Clock);
        Assert.Contains($"min=\"{today:yyyy-MM-dd}\"", form);
        Assert.Contains($"max=\"{today.AddDays(7):yyyy-MM-dd}\"", form);
        Assert.Contains("value=\"other_address\"", form);
        string html;
        (status, html, _) = await host.PostFormAsync("/yeniden-planla/form", "/yeniden-planla/gonder", "", null,
            F(("date", Tomorrow(host)), ("window", "15:00-18:00"), ("reason", "other"), ("note", "Akşam evdeyim")));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Talebiniz alındı", html);
        Assert.Contains("href=\"/t/" + Token + "\"", html);
        var req = await host.Db.DeliveryRescheduleRequests.SingleAsync();
        Assert.Equal(("Pending", "other", "Akşam evdeyim"), (req.Status, req.ReasonCode, req.Note));
    }

    [Fact]
    public async Task Past_date_on_form_shows_error()
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/dogrula", "", null, F(("no", No), ("last4", "4321")));
        var (_, html, _) = await host.PostFormAsync("/yeniden-planla/form", "/yeniden-planla/gonder", "", null,
            F(("date", "2020-01-01"), ("window", "15:00-18:00"), ("reason", "other")));
        Assert.Contains("Bugünden en fazla 7 gün sonrasına kadar bir tarih seçin.", html);
        Assert.Equal(0, await host.Db.DeliveryRescheduleRequests.CountAsync());
    }

    [Fact]
    public async Task Steps_are_rate_limited_per_ip()
    {
        var host = await FreightWebHost.StartAsync();
        HttpStatusCode last = 0;
        for (var i = 0; i < 11; i++) (last, _, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/ara", "", null, F(("no", "KO-1")));
        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public async Task English_request_is_ignored_texts_stay_turkish()
    {
        var host = await FreightWebHost.StartAsync();
        await host.GetAsync("/dil/en?r=/", "");
        var (_, html, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/ara", "", null, F(("no", "")));
        Assert.Contains("Takip numarası giriniz", html);
        Assert.Contains("<html lang=\"tr\"", html);
    }

    [Fact]
    public async Task Merchant_staff_sees_only_own_requests_and_admin_approves()
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        SeedOrder(host.Db, "OnTheWay", "KO-69993", new string('e', 64), merchantId: 2);
        var svc = host.Services<KuryeOps.Web.Services.Reschedule.IRescheduleService>();
        var tomorrow = KuryeOps.Web.Services.Reschedule.RescheduleRules.TodayIstanbul(host.Clock).AddDays(1);
        await svc.CreateAsync(1, tomorrow, "09:00-12:00", "not_home", null);
        await svc.CreateAsync(2, tomorrow, "12:00-15:00", "other_day", null);

        var (status, html, _) = await host.GetAsync("/YenidenPlanlama", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(No, html);
        Assert.DoesNotContain("KO-69993", html);

        var otherId = (await host.Db.DeliveryRescheduleRequests.SingleAsync(r => r.OrderId == 2)).DeliveryRescheduleRequestId;
        (status, _, _) = await host.PostFormAsync("/YenidenPlanlama", $"/YenidenPlanlama/{otherId}/onayla", "MerchantStaff", 1, []);
        Assert.Equal(HttpStatusCode.NotFound, status);

        (status, html, _) = await host.GetAsync("/YenidenPlanlama", "Admin");
        Assert.Contains("KO-69993", html);
        (status, _, _) = await host.PostFormAsync("/YenidenPlanlama", $"/YenidenPlanlama/{otherId}/onayla", "Admin", null, []);
        Assert.Equal(HttpStatusCode.Redirect, status);
        await host.Db.Entry(await host.Db.DeliveryRescheduleRequests.SingleAsync(r => r.OrderId == 2)).ReloadAsync();
        Assert.Equal("Approved", (await host.Db.DeliveryRescheduleRequests.SingleAsync(r => r.OrderId == 2)).Status);

        var mineId = (await host.Db.DeliveryRescheduleRequests.SingleAsync(r => r.OrderId == 1)).DeliveryRescheduleRequestId;
        (status, _, _) = await host.PostFormAsync("/YenidenPlanlama", $"/YenidenPlanlama/{mineId}/reddet", "MerchantStaff", 1,
            new Dictionary<string, string> { ["reason"] = "Kurye yok" });
        Assert.Equal(HttpStatusCode.Redirect, status);
        var mine = await host.Db.DeliveryRescheduleRequests.SingleAsync(r => r.OrderId == 1);
        await host.Db.Entry(mine).ReloadAsync();
        Assert.Equal(("Rejected", "Kurye yok"), (mine.Status, mine.RejectReason));

        (status, _, _) = await host.GetAsync("/YenidenPlanlama", "Courier");
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Theory]
    [InlineData("bozuk referer")]
    [InlineData("/Orders/Details/1")]
    [InlineData("http://[::1")]
    [InlineData("https://kotu.example/YenidenPlanlama")]
    public async Task Decision_with_broken_or_foreign_referer_redirects_safely(string referer)
    {
        var host = await FreightWebHost.StartAsync();
        SeedOrder(host.Db);
        var svc = host.Services<KuryeOps.Web.Services.Reschedule.IRescheduleService>();
        await svc.CreateAsync(1, KuryeOps.Web.Services.Reschedule.RescheduleRules.TodayIstanbul(host.Clock).AddDays(1), "09:00-12:00", "not_home", null);
        var id = (await host.Db.DeliveryRescheduleRequests.SingleAsync()).DeliveryRescheduleRequestId;

        host.ExtraHeaders["Referer"] = referer;
        var (status, _, res) = await host.PostFormAsync("/YenidenPlanlama", $"/YenidenPlanlama/{id}/reddet", "Admin", null,
            new Dictionary<string, string> { ["reason"] = "Deneme" });
        Assert.Equal(HttpStatusCode.Redirect, status);
        var location = res.Headers.Location!.OriginalString;
        Assert.StartsWith("/", location);
        Assert.False(location.StartsWith("//"));
        Assert.Equal(referer == "/Orders/Details/1" ? "/Orders/Details/1" : "/YenidenPlanlama", location);
    }

    private sealed class StraightRoutes : IRouteService
    {
        public Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default) =>
            Task.FromResult(new RouteResult(waypoints, GeoPoint.PathKm(waypoints), "fallback"));
    }

    private sealed class FlatTraffic : ITrafficService
    {
        public Task<decimal> GetFactorAsync(int zoneId, double hour, CancellationToken ct = default) => Task.FromResult(1m);
        public Task<IReadOnlyDictionary<int, decimal>> GetFactorsAsync(double hour, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) => new(distanceKm, speedKmh, factor, 10, 10);
    }

    [Theory]
    [InlineData("OnTheWay", true)]
    [InlineData("Delivered", false)]
    [InlineData("Cancelled", false)]
    [InlineData("Returned", false)]
    public async Task Tracking_page_reschedule_link_only_for_open_orders(string orderStatus, bool linkShown)
    {
        var host = await FreightWebHost.StartAsync(configure: s =>
        {
            s.AddScoped<ITrackingService>(sp => new TrackingService(sp.GetRequiredService<KuryeOpsDbContext>(), new FlatTraffic(), new StraightRoutes(),
                sp.GetRequiredService<TimeProvider>(), new CourierSimulationOptions()));
        });
        SeedOrder(host.Db, orderStatus);
        var (status, html, _) = await host.GetAsync("/t/" + Token, "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(linkShown, html.Contains("href=\"/yeniden-planla\""));
    }

    [Fact]
    public async Task Tracking_page_shows_request_status()
    {
        var host = await FreightWebHost.StartAsync(configure: s =>
        {
            s.AddScoped<ITrackingService>(sp => new TrackingService(sp.GetRequiredService<KuryeOpsDbContext>(), new FlatTraffic(), new StraightRoutes(),
                sp.GetRequiredService<TimeProvider>(), new CourierSimulationOptions()));
        });
        SeedOrder(host.Db);
        var tomorrow = KuryeOps.Web.Services.Reschedule.RescheduleRules.TodayIstanbul(host.Clock).AddDays(1);
        await host.Services<KuryeOps.Web.Services.Reschedule.IRescheduleService>().CreateAsync(1, tomorrow, "09:00-12:00", "not_home", null);
        var (status, html, _) = await host.GetAsync("/t/" + Token, "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Yeniden planlama talebi", html);
        Assert.Contains("Bekliyor", html);
        Assert.Contains("09:00-12:00", html);
    }
}
