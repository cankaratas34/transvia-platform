using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Food;

/// <summary>YEMEK-KURYESI.md Faz 3: /Yemek ekranı, restoran kapsamı sunucuda, menü bağlantısı, panel kartı, CSV.</summary>
public class FoodScreenTests
{
    /// <summary>Kurye sipariş akışının ihtiyaç duyduğu temel satırlar (FreightTestDb bunları içermez).</summary>
    internal static void CourierBasics(KuryeOpsDbContext db)
    {
        TestDb.SeedStatuses(db);
        if (!db.SectorProfiles.Any(p => p.Code == "courier"))
            db.SectorProfiles.Add(new SectorProfile { SectorProfileId = 1, Code = "courier", ProfileName = "Kurye", AccentColor = "#ff7a1a", UnitTerm = "Kurye", ItemTerm = "Sipariş", MapLayer = "city", IsActive = true });
        db.SaveChanges();
        var id = 1;
        foreach (var r in TestDb.Rules)
            db.OrderStatusTransitions.Add(new OrderStatusTransition
            {
                OrderStatusTransitionId = id++, SectorProfileId = 1, FromStatusId = TestDb.StatusId(db, r.From), ToStatusId = TestDb.StatusId(db, r.To), AllowedRole = r.Role
            });
        if (!db.Zones.Any())
            db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.9901m, CenterLng = 29.0293m, IsActive = true });
        db.PackageTypes.Add(new PackageType { PackageTypeId = 1, TypeName = "Küçük koli", MaxWeightKg = 5, IsFragile = false });
        db.SlaPolicies.Add(new SlaPolicy { SlaPolicyId = 1, PolicyName = "Ekspres", Code = "express", TargetMinutes = 30, WarnMinutes = 20 });
        db.SaveChanges();
    }

    private sealed record Ctx(FreightWebHost Host, int Merchant, int A01, int A02, int E01);

    private static async Task<Ctx> Start()
    {
        var h = await FreightWebHost.StartAsync("scale", s =>
        {
            s.AddScoped<FoodOrderService>();
            s.AddScoped<FoodQueries>();
            s.AddScoped<FoodBoardService>();
            s.AddScoped<IOrderTransitionObserver, FoodOrderSync>();
            s.AddScoped<FoodSeedLoader>();
        });
        CourierBasics(h.Db);
        await h.Services<FoodSeedLoader>().LoadAsync(MiniFoodSeed.Create(), "Test-Yemek-Parola-9!");
        int R(string code) => h.Db.Restaurants.Single(r => r.Code == code).RestaurantId;
        return new Ctx(h, h.Db.Merchants.Single(m => m.Slug == "sicak-sepet").MerchantId, R("YR-A01"), R("YR-A02"), R("YR-E01"));
    }

    private static async Task<string> Place(Ctx c, string restaurant, string item)
    {
        var db = c.Host.Db;
        var customer = db.FoodCustomers.Single(x => x.Email == (restaurant.StartsWith("YR-E") ? "mert@sicak-sepet.example" : "elif@sicak-sepet.example")).FoodCustomerId;
        var r = await c.Host.Services<FoodOrderService>().PlaceAsync(
            new PlaceFoodOrder(customer, restaurant, [new FoodLine(db.MenuItems.Single(m => m.ItemName == item).MenuItemId, 2)]), "test");
        Assert.True(r.Ok, r.ErrorKey);
        return r.Order!.TrackingNo;
    }

    private static void AsRestaurant(Ctx c, int restaurantId)
    {
        c.Host.ExtraHeaders.Clear();
        c.Host.ExtraHeaders["X-Test-Restaurant"] = restaurantId.ToString();
    }

    [Fact]
    public async Task Restaurant_User_Sees_Only_Own_Orders_And_Cannot_Accept_Others()
    {
        var c = await Start();
        var mine = await Place(c, "YR-A01", "Adana kebap");
        var other = await Place(c, "YR-A02", "Kıymalı pide");
        AsRestaurant(c, c.A01);

        var (status, html, _) = await c.Host.GetAsync("/Yemek", Roles.RestaurantStaff, c.Merchant);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(mine, html);
        Assert.DoesNotContain(other, html);
        Assert.DoesNotContain("Tüm restoranlar", html);
        // Sorgu dizesiyle başka restoran seçilemez.
        var (_, forced, _) = await c.Host.GetAsync("/Yemek?r=YR-A02", Roles.RestaurantStaff, c.Merchant);
        Assert.DoesNotContain(other, forced);

        var (post, _, _) = await c.Host.PostFormAsync("/Yemek", $"/Yemek/{other}/kabul", Roles.RestaurantStaff, c.Merchant, new() { ["prep"] = "20" });
        Assert.Equal(HttpStatusCode.NotFound, post);
        Assert.Equal(FoodStatuses.Received, c.Host.Db.FoodOrders.AsNoTracking().Single(f => f.TrackingNo == other).Status);
    }

    [Fact]
    public async Task Accept_From_The_Screen_Assigns_A_Courier_And_Twice_Gives_409()
    {
        var c = await Start();
        var no = await Place(c, "YR-A01", "Adana kebap");
        AsRestaurant(c, c.A01);

        var (first, _, _) = await c.Host.PostFormAsync("/Yemek", $"/Yemek/{no}/kabul", Roles.RestaurantStaff, c.Merchant, new() { ["prep"] = "25" });
        Assert.Equal(HttpStatusCode.Redirect, first);
        var row = c.Host.Db.FoodOrders.AsNoTracking().Single(f => f.TrackingNo == no);
        Assert.Equal(FoodStatuses.CourierAssigned, row.Status);
        Assert.Equal(25, row.PrepMinutes);

        var (second, _, _) = await c.Host.PostFormAsync("/Yemek", $"/Yemek/{no}/kabul", Roles.RestaurantStaff, c.Merchant, new() { ["prep"] = "25" });
        Assert.Equal(HttpStatusCode.Conflict, second);

        var (_, active, _) = await c.Host.GetAsync("/Yemek?tab=hazir", Roles.RestaurantStaff, c.Merchant);
        Assert.Contains("Kurye atandı", active);
        Assert.Contains(" km", active);
        Assert.Contains(c.Host.Db.AuditLogs, a => a.EntityId == no && a.ActionName == "Kabul");
    }

    [Fact]
    public async Task Reject_From_The_Screen_Cancels_The_Order()
    {
        var c = await Start();
        var no = await Place(c, "YR-E01", "Urfa kebap");
        AsRestaurant(c, c.E01);
        var (status, _, _) = await c.Host.PostFormAsync("/Yemek", $"/Yemek/{no}/reddet", Roles.RestaurantStaff, c.Merchant, new());
        Assert.Equal(HttpStatusCode.Redirect, status);
        var row = c.Host.Db.FoodOrders.AsNoTracking().Single(f => f.TrackingNo == no);
        Assert.Equal(FoodStatuses.Cancelled, row.Status);
        Assert.Equal("Restoran reddetti", row.CancelReason);
    }

    [Fact]
    public async Task Admin_Sees_All_Restaurants_With_A_Selector()
    {
        var c = await Start();
        var a = await Place(c, "YR-A01", "Adana kebap");
        var e = await Place(c, "YR-E01", "Urfa kebap");
        var (_, all, _) = await c.Host.GetAsync("/Yemek", Roles.Admin);
        Assert.Contains("Tüm restoranlar", all);
        Assert.Contains(a, all);
        Assert.Contains(e, all);
        var (_, one, _) = await c.Host.GetAsync("/Yemek?r=YR-E01", Roles.Admin);
        Assert.Contains(e, one);
        Assert.DoesNotContain(a, one);
    }

    [Fact]
    public async Task Food_Menu_And_Screen_Only_For_Firms_With_The_Module()
    {
        var c = await Start();
        // Moda Kitabevi (firma 1): yemek modülü kapalı.
        var (denied, deniedHtml, _) = await c.Host.GetAsync("/Yemek", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, denied);
        Assert.Contains("Yemek modülü kapalı", deniedHtml);
        var (_, home1, _) = await c.Host.GetAsync("/Panel", Roles.MerchantStaff, 1);
        Assert.DoesNotContain("href=\"/Yemek\"", home1);
        Assert.DoesNotContain("data-mode-card=\"food\"", home1);

        var (ok, _, _) = await c.Host.GetAsync("/Yemek", Roles.MerchantStaff, c.Merchant);
        Assert.Equal(HttpStatusCode.OK, ok);
        var (_, home, _) = await c.Host.GetAsync("/Panel", Roles.MerchantStaff, c.Merchant);
        Assert.Contains("href=\"/Yemek\"", home);
        Assert.Contains("data-mode-card=\"food\"", home);
        Assert.Contains("href=\"/Yemek/Yeni\"", home);
        // Madde 6 (yemek düzeltme): Dispatcher "kurye adına" adımları için /Yemek'i tüm restoranlarla görür.
        Assert.Equal(HttpStatusCode.OK, (await c.Host.GetAsync("/Yemek", Roles.Dispatcher)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Host.GetAsync("/Yemek", Roles.Courier)).Status);
    }

    [Fact]
    public async Task Panel_Home_Food_Card_Counts_Open_Orders_Without_Double_Counting_Courier()
    {
        var c = await Start();
        await Place(c, "YR-A01", "Adana kebap");
        await Place(c, "YR-E01", "Urfa kebap");
        var home = await c.Host.Services<KuryeOps.Web.Services.Home.PanelHomeService>()
            .BuildAsync(c.Merchant, ["courier"], null, default, food: true);
        var food = home.Modes.Single(m => m.Mode == "food");
        Assert.Equal(2, food.Active);
        Assert.Equal(0, home.Modes.Single(m => m.Mode == "courier").Active);
        Assert.Equal(2, home.Active);
        Assert.Contains(home.Feed, f => f.Mode == "food" && f.Reference.StartsWith("YM-"));
    }

    [Fact]
    public async Task Manual_Order_From_The_Panel_Respects_The_Side_Rule()
    {
        var c = await Start();
        var item = c.Host.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId;
        // Avrupa müşterisi Anadolu restoranından: sunucu reddeder (ekrandaki liste zaten yalnızca aynı yakayı gösterir).
        var (bad, badHtml, _) = await c.Host.PostFormAsync("/Yemek/Yeni?r=YR-A01", "/Yemek/Yeni", Roles.Admin, null,
            new() { ["Restaurant"] = "YR-A01", ["Customer"] = "mert@sicak-sepet.example", [$"Qty[{item}]"] = "1" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad);
        Assert.Contains("yakasına teslimat yapmıyor", badHtml);

        var (ok, _, res) = await c.Host.PostFormAsync("/Yemek/Yeni?r=YR-A01", "/Yemek/Yeni", Roles.Admin, null,
            new() { ["Restaurant"] = "YR-A01", ["Customer"] = "elif@sicak-sepet.example", [$"Qty[{item}]"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, ok);
        Assert.Single(c.Host.Db.FoodOrders.AsNoTracking());
    }

    [Fact]
    public async Task History_Csv_Uses_The_Report_Writer_And_The_Scope()
    {
        var c = await Start();
        var no = await Place(c, "YR-A01", "Adana kebap");
        var other = await Place(c, "YR-A02", "Kıymalı pide");
        foreach (var n in new[] { no, other })
            await c.Host.Services<FoodOrderService>().RejectAsync(n, new FoodScope(true, null, null, Roles.Admin), "test");
        AsRestaurant(c, c.A01);

        var (status, csv, res) = await c.Host.GetAsync("/Yemek/csv?from=2026-12-04&to=2026-12-10", Roles.RestaurantStaff, c.Merchant);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("text/csv", res.Content.Headers.ContentType!.MediaType);
        Assert.Contains("transvia-yemek-gecmis-2026-12-04-2026-12-10.csv", res.Content.Headers.ContentDisposition!.ToString());
        Assert.Contains(no, csv);
        Assert.DoesNotContain(other, csv);
        Assert.Contains("İptal edildi", csv);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Host.GetAsync("/Yemek/csv?from=2030-01-01", Roles.RestaurantStaff, c.Merchant)).Status);
    }
}
