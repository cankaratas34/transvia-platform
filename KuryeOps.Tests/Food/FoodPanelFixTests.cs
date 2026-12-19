using System.Net;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Food;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KuryeOps.Tests.Food;

/// <summary>Faz 3: "Kurye adına" adımları (madde 6), /Yemek görünümü (madde 1, 2, 4), hazırlık 5'er dakika (madde 3).</summary>
public class FoodPanelFixTests
{
    // ------------------------------------------------------------------ madde 6: kurye adına

    [Fact]
    public async Task Admin_Dispatcher_And_Platform_Manager_Advance_On_Behalf_Of_The_Courier_In_Order()
    {
        var c = await StartAsync();
        var placed = await Accepted(c);
        var merchant = c.Host.Db.Restaurants.Single(r => r.Code == "YR-A01").MerchantId;

        // Admin: Siparişi aldı.
        var (s1, _, r1) = await Post(c, placed.TrackingNo, DeliveryStatuses.PickedUp, Roles.Admin);
        Assert.Equal(HttpStatusCode.Redirect, s1);
        Assert.Equal("/Yemek?tab=" + FoodTabs.Active, r1.Headers.Location!.OriginalString);
        Assert.Equal(FoodStatuses.PickedUp, Status(c));

        // Dispatcher: Yola çıktı.
        var (s2, _, _) = await Post(c, placed.TrackingNo, DeliveryStatuses.OnTheWay, Roles.Dispatcher);
        Assert.Equal(HttpStatusCode.Redirect, s2);
        Assert.Equal(FoodStatuses.OnTheWay, Status(c));

        // Platform yöneticisi (company_manager claim'li firma kullanıcısı): Teslim edildi.
        c.Host.ExtraHeaders["X-Test-Manager"] = "1";
        var (s3, _, _) = await Post(c, placed.TrackingNo, DeliveryStatuses.Delivered, Roles.MerchantStaff, merchant);
        c.Host.ExtraHeaders.Remove("X-Test-Manager");
        Assert.Equal(HttpStatusCode.Redirect, s3);
        Assert.Equal(FoodStatuses.Delivered, Status(c));

        // Her adım denetim kaydında: "kurye adına", kullanıcı ve kurye adı.
        var logs = c.Host.Db.AuditLogs.AsNoTracking().Where(a => a.ActionName == FoodOnBehalfService.AuditAction).OrderBy(a => a.AuditLogId).ToList();
        Assert.Equal(3, logs.Count);
        var courier = c.Host.Db.FoodOrders.Include(f => f.FoodCourier!).ThenInclude(x => x.Courier).AsNoTracking().Single().FoodCourier!.Courier.FullName;
        Assert.All(logs, l =>
        {
            Assert.Contains("kurye adına", l.Detail);
            Assert.Contains("test@kuryeops.local", l.Detail);
            Assert.Contains(courier, l.Detail);
        });
        Assert.Contains("Siparişi aldı", logs[0].Detail);
        Assert.Contains("Teslim edildi", logs[2].Detail);
        // Kuryenin düğmesiyle aynı yol: olay kurye adıyla, durum makinesinden.
        Assert.Contains(c.Host.Db.DeliveryEvents.AsNoTracking(), e => e.NewStatus == DeliveryStatuses.PickedUp && e.CreatedBy!.Contains(courier));
    }

    [Theory]
    [InlineData(Roles.RestaurantStaff, false)]
    [InlineData(Roles.MerchantStaff, false)]   // firma kullanıcısı ama platform yöneticisi değil
    public async Task Restaurant_Staff_And_Other_Company_Users_Get_404_And_No_Button(string role, bool manager)
    {
        var c = await StartAsync();
        var placed = await Accepted(c);
        var restaurant = c.Host.Db.Restaurants.Single(r => r.Code == "YR-A01");
        if (manager) c.Host.ExtraHeaders["X-Test-Manager"] = "1";
        if (role == Roles.RestaurantStaff) c.Host.ExtraHeaders["X-Test-Restaurant"] = restaurant.RestaurantId.ToString();

        var (page, html, _) = await c.Host.GetAsync("/Yemek?tab=" + FoodTabs.Active, role, restaurant.MerchantId);
        Assert.Equal(HttpStatusCode.OK, page);
        Assert.Contains(placed.TrackingNo, html);
        Assert.DoesNotContain("kurye-adina", html);
        Assert.DoesNotContain("Kurye adına", html);

        // Geçerli antiforgery belirteciyle (sayfadaki çıkış formundan): engel yetkiden gelir, belirteçten değil.
        var (status, _, _) = await c.Host.PostFormAsync("/Yemek?tab=" + FoodTabs.Active, $"/Yemek/{placed.TrackingNo}/kurye-adina", role, restaurant.MerchantId,
            new Dictionary<string, string> { ["to"] = DeliveryStatuses.PickedUp });
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal(FoodStatuses.CourierAssigned, Status(c));
        Assert.Empty(c.Host.Db.AuditLogs.AsNoTracking().Where(a => a.ActionName == FoodOnBehalfService.AuditAction));
    }

    [Fact]
    public async Task Button_Shows_The_Next_Step_Only_For_Allowed_Roles()
    {
        var c = await StartAsync();
        var placed = await Accepted(c);
        var (_, html, _) = await c.Host.GetAsync("/Yemek?tab=" + FoodTabs.Active, Roles.Admin);
        Assert.Contains($"action=\"/Yemek/{placed.TrackingNo}/kurye-adina\"", html);
        Assert.Contains("Kurye adına: Siparişi aldı", html);
        Assert.DoesNotContain("Kurye adına: Teslim edildi", html);
        var (_, dispatcher, _) = await c.Host.GetAsync("/Yemek?tab=" + FoodTabs.Active, Roles.Dispatcher);
        Assert.Contains("Kurye adına: Siparişi aldı", dispatcher);
    }

    [Theory]
    [InlineData(DeliveryStatuses.OnTheWay)]    // atla
    [InlineData(DeliveryStatuses.Delivered)]   // atla
    [InlineData(DeliveryStatuses.Assigned)]    // geri
    [InlineData(DeliveryStatuses.Cancelled)]   // başka yol
    [InlineData("")]
    public async Task Out_Of_Order_Or_Backward_Steps_Are_Rejected(string to)
    {
        var c = await StartAsync();
        var placed = await Accepted(c);
        var (status, _, _) = await Post(c, placed.TrackingNo, to, Roles.Admin);
        Assert.NotEqual(HttpStatusCode.Redirect, status);   // 409 sayfası: güncel durumla yeniden çizilir
        Assert.Equal(FoodStatuses.CourierAssigned, Status(c));
        Assert.Empty(c.Host.Db.AuditLogs.AsNoTracking().Where(a => a.ActionName == FoodOnBehalfService.AuditAction));

        // Teslim edilmiş siparişte hiçbir adım yok.
        Assert.Null(FoodOnBehalfService.NextStep(FoodStatuses.Delivered));
        Assert.Null(FoodOnBehalfService.NextStep(FoodStatuses.Preparing));
    }

    // ------------------------------------------------------------------ madde 1, 2, 4: görünüm

    [Fact]
    public async Task Food_Screen_Has_No_Green_Dot_Tab_Or_Select_Border()
    {
        var c = await StartAsync();
        var (_, html, _) = await c.Host.GetAsync("/Yemek", Roles.Admin);
        Assert.DoesNotContain("<span class=\"dot\"", html);

        var css = Site.SiteFiles.Read("wwwroot/css/food.css");
        Assert.DoesNotContain(".ph h1 .dot", css);
        Assert.DoesNotContain("ok-15); box-shadow", css);
        Assert.Contains(".fd-tabs a[aria-current=\"page\"] { color: var(--ink); border-color: var(--accent); }", css);
        Assert.Contains(".fd .form-select:focus { border-color: var(--ink-35); box-shadow: none; }", css);
    }

    // ------------------------------------------------------------------ madde 3: hazırlık

    [Theory]
    [InlineData(8, 10)]
    [InlineData(12, 10)]
    [InlineData(16, 15)]
    [InlineData(18, 20)]
    [InlineData(22, 20)]
    [InlineData(24, 25)]
    [InlineData(25, 25)]
    [InlineData(2, 5)]
    [InlineData(120, 90)]
    public void Prep_Rounds_To_The_Nearest_Five(int minutes, int expected) => Assert.Equal(expected, FoodPrep.Round(minutes));

    [Fact]
    public async Task Prep_Select_Has_Five_Minute_Steps_And_The_Rounded_Default()
    {
        var c = await StartAsync();
        var r = c.Host.Db.Restaurants.Single(x => x.Code == "YR-A01");
        r.PrepMinutes = 22;   // eski veri: yuvarlanmamış
        c.Host.Db.SaveChanges();
        var placed = await FoodDisplayTests.Place(c.Host);

        var (_, html, _) = await c.Host.GetAsync("/Yemek?tab=" + FoodTabs.Incoming, Roles.Admin);
        var select = System.Text.RegularExpressions.Regex.Match(html, $"<select id=\"prep-{placed.TrackingNo}\".*?</select>", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        var values = System.Text.RegularExpressions.Regex.Matches(select, "value=\"(\\d+)\"").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(Enumerable.Range(1, 18).Select(i => i * 5).ToList(), values);
        Assert.Matches("value=\"20\" selected", select);

        // Seçmeden kabul: yuvarlanmış süre.
        Assert.True((await c.Host.Services<FoodOrderService>().AcceptAsync(placed.TrackingNo, null, new FoodScope(true, null, null, Roles.Admin), "t")).Ok);
        Assert.Equal(20, c.Host.Db.FoodOrders.AsNoTracking().Single().PrepMinutes);
        // Sıcak Sepet aynı değeri görür.
        Assert.Equal(20, (await c.Host.Services<FoodQueries>().RestaurantAsync(r.MerchantId, "YR-A01", default))!.PrepMinutes);
    }

    [Fact]
    public async Task Seed_Writes_Rounded_Prep_And_Stays_Idempotent()
    {
        using var f = new FoodFixture();
        var seed = MiniFoodSeed.Create();
        seed.Restaurants[0].PrepMinutes = 22;
        seed.Restaurants[1].PrepMinutes = 16;
        await f.SeedAsync(seed);
        Assert.All(f.Db.Restaurants.AsNoTracking(), r => Assert.Equal(0, r.PrepMinutes % 5));
        Assert.Equal(20, f.Db.Restaurants.Single(r => r.Code == "YR-A01").PrepMinutes);

        // Eski yüklemeden kalan yuvarlanmamış süre ikinci çalıştırmada düzelir; satır sayıları değişmez.
        var row = f.Db.Restaurants.Single(r => r.Code == "YR-A02");
        row.PrepMinutes = 16;
        f.Db.SaveChanges();
        var counts = (f.Db.Restaurants.Count(), f.Db.FoodOrders.Count(), f.Db.MenuItems.Count(), f.Db.FoodCouriers.Count());
        await f.SeedAsync(seed);
        Assert.Equal(counts, (f.Db.Restaurants.Count(), f.Db.FoodOrders.Count(), f.Db.MenuItems.Count(), f.Db.FoodCouriers.Count()));
        Assert.Equal(15, f.Db.Restaurants.AsNoTracking().Single(r => r.Code == "YR-A02").PrepMinutes);
    }

    [Fact]
    public async Task Real_Seed_Restaurants_All_Have_Five_Minute_Prep()
    {
        if (!FoodFixture.SeedAvailable) return;
        using var f = new FoodFixture();
        await f.SeedAsync();
        Assert.All(f.Db.Restaurants.AsNoTracking(), r => Assert.InRange(r.PrepMinutes, FoodPrep.Min, FoodPrep.Max));
        Assert.All(f.Db.Restaurants.AsNoTracking(), r => Assert.Equal(0, r.PrepMinutes % 5));
    }

    // ------------------------------------------------------------------ yardımcılar

    private static string Status(FoodDisplayTests.Ctx c) => c.Host.Db.FoodOrders.AsNoTracking().Single().Status;

    private static Task<(HttpStatusCode, string, HttpResponseMessage)> Post(FoodDisplayTests.Ctx c, string no, string to, string role, int? merchant = null) =>
        c.Host.PostFormAsync("/Yemek?tab=" + FoodTabs.Active, $"/Yemek/{no}/kurye-adina", role, merchant,
            new Dictionary<string, string> { ["to"] = to });

    private static async Task<KuryeOps.Web.Models.Entities.FoodOrder> Accepted(FoodDisplayTests.Ctx c)
    {
        var placed = await FoodDisplayTests.Place(c.Host);
        Assert.True((await c.Host.Services<FoodOrderService>().AcceptAsync(placed.TrackingNo, 20, new FoodScope(true, null, null, Roles.Admin), "t")).Ok);
        Assert.Equal(FoodStatuses.CourierAssigned, c.Host.Db.FoodOrders.AsNoTracking().Single().Status);
        return placed;
    }

    private static Task<FoodDisplayTests.Ctx> StartAsync() => FoodDisplayTests.StartAsync(s =>
    {
        s.TryAddScoped<IAuditService, AuditService>();
        s.TryAddSingleton<ICourierPresence, CourierPresence>();
        s.TryAddSingleton(new CourierSimulationOptions());
        s.AddScoped<IRouteService, StraightRoutes>();
        s.AddScoped<ICourierWorkService, CourierWorkService>();
        s.AddScoped<FoodOnBehalfService>();
        s.AddScoped<FoodLiveService>();
    });

    private sealed class StraightRoutes : IRouteService
    {
        public Task<RouteResult> GetRouteAsync(IReadOnlyList<GeoPoint> waypoints, CancellationToken ct = default) =>
            Task.FromResult(new RouteResult(waypoints, GeoPoint.PathKm(waypoints), "fallback"));
    }
}
