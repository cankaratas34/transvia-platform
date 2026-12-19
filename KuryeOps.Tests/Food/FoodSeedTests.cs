using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Food;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Food;

/// <summary>YEMEK-KURYESI.md Faz 1: seed iki kez çalışır, sayılar değişmez; her restoranın menüsü var; vitrin siparişleri kendi yakasında.</summary>
public class FoodSeedTests
{
    private static string Counts(FoodFixture f) => string.Join(",",
        f.Db.Merchants.Count(), f.Db.FoodDistricts.Count(), f.Db.FoodNeighborhoods.Count(), f.Db.Restaurants.Count(), f.Db.MenuItems.Count(),
        f.Db.Couriers.Count(), f.Db.FoodCouriers.Count(), f.Db.FoodCustomers.Count(), f.Db.FoodOrders.Count(), f.Db.FoodOrderItems.Count(),
        f.Db.Orders.Count(), f.Users.Users.Count);

    [Fact]
    public async Task Seed_Twice_Keeps_Counts_From_The_File()
    {
        if (!FoodFixture.SeedAvailable) return;
        using var f = new FoodFixture();
        var first = await f.SeedAsync();
        var counts = Counts(f);
        var second = await f.SeedAsync();

        Assert.Equal(counts, Counts(f));
        Assert.Equal(0, second.Inserted.Values.Sum());
        Assert.True(first.Inserted.Values.Sum() > 0);
        Assert.Equal(20, f.Db.Restaurants.Count());
        Assert.Equal(8, f.Db.FoodCouriers.Count());
        Assert.Equal(17, f.Db.FoodDistricts.Count());
        Assert.Equal(2, f.Db.FoodCustomers.Count());
        Assert.Single(f.Db.Merchants, m => m.Slug == "sicak-sepet" && m.FoodModuleEnabled == true);
    }

    [Fact]
    public async Task Every_Restaurant_Has_A_Menu_And_Showcase_Orders_Stay_On_Their_Side()
    {
        if (!FoodFixture.SeedAvailable) return;
        using var f = new FoodFixture();
        await f.SeedAsync();

        Assert.All(f.Db.Restaurants.Include(r => r.MenuItems).ToList(), r => Assert.NotEmpty(r.MenuItems));
        var showcase = f.Db.FoodOrders.Include(o => o.Restaurant).Include(o => o.FoodNeighborhood).ThenInclude(n => n.FoodDistrict)
            .Include(o => o.FoodCourier).Include(o => o.FoodCustomer).ThenInclude(c => c.FoodNeighborhood).ThenInclude(n => n.FoodDistrict)
            .Where(o => o.TrackingNo.StartsWith("YM-700")).ToList();
        Assert.Equal(6, showcase.Count);
        foreach (var o in showcase)
        {
            Assert.Equal(o.Restaurant.Side, o.FoodNeighborhood.FoodDistrict.Side);
            Assert.Equal(o.Restaurant.Side, o.FoodCustomer.FoodNeighborhood.FoodDistrict.Side);
            if (o.FoodCourier is not null) Assert.Equal(o.Restaurant.Side, o.FoodCourier.Side);
            Assert.NotNull(o.OrderId);
        }
        var byNo = showcase.ToDictionary(o => o.TrackingNo, o => o.Status);
        Assert.Equal(FoodStatuses.Received, byNo["YM-70001"]);
        Assert.Equal(FoodStatuses.Preparing, byNo["YM-70002"]);
        Assert.Equal(FoodStatuses.CourierAssigned, byNo["YM-70003"]);
        Assert.Equal(FoodStatuses.OnTheWay, byNo["YM-70004"]);
        Assert.Equal(FoodStatuses.Delivered, byNo["YM-70005"]);
        Assert.Equal(FoodStatuses.Delivered, byNo["YM-70006"]);
        Assert.Equal(FoodFixture.Now.AddMinutes(-3), f.Db.FoodOrders.Single(o => o.TrackingNo == "YM-70001").CreatedAt);
    }

    [Fact]
    public async Task History_Follows_The_Profile_And_Has_No_Future_Records()
    {
        if (!FoodFixture.SeedAvailable) return;
        using var f = new FoodFixture();
        await f.SeedAsync();
        var history = f.Db.FoodOrders.Include(o => o.Restaurant).Include(o => o.FoodNeighborhood).ThenInclude(n => n.FoodDistrict)
            .Include(o => o.FoodOrderItems).Where(o => o.TrackingNo.StartsWith("YM-1")).ToList();

        // 14 gün × 2 yaka × yaklaşık 14 sipariş.
        Assert.InRange(history.Count, 14 * 2 * 11, 14 * 2 * 17);
        Assert.All(history, o =>
        {
            Assert.True((o.DeliveredAt ?? o.CancelledAt ?? o.CreatedAt) < FoodFixture.Now);
            Assert.True(o.CreatedAt >= FoodFixture.Now.Date.AddDays(-14));
            Assert.Equal(o.Restaurant.Side, o.FoodNeighborhood.FoodDistrict.Side);
            Assert.InRange(o.FoodOrderItems.Count, 1, 5);
            Assert.True(o.TotalAmount >= o.Restaurant.MinBasket);
            Assert.Contains(o.Status, new[] { FoodStatuses.Delivered, FoodStatuses.Cancelled });
        });
        var delivered = history.Count(o => o.Status == FoodStatuses.Delivered) / (double)history.Count;
        Assert.InRange(delivered, 0.90, 0.995);
        var late = history.Count(o => o.DeliveredAt > o.PromisedAt) / (double)history.Count(o => o.Status == FoodStatuses.Delivered);
        Assert.InRange(late, 0.06, 0.18);
    }

    /// <summary>Seed'deki gibi: YM-70004 31 dk önce verilmiş, sözü tam "şimdi" doluyor; YM-70003'ün 3 dk payı var.</summary>
    private static FoodSeed MiniWithShowcase()
    {
        var seed = MiniFoodSeed.Create(couriersPerSide: 3);
        seed.ShowcaseOrders =
        [
            Showcase("YM-70001", "YR-A02", 3, "Yeni", "Kıymalı pide"),
            Showcase("YM-70002", "YR-A01", 14, "Hazırlanıyor", "Adana kebap"),
            Showcase("YM-70003", "YR-A01", 26, "Kurye restoranda bekliyor", "Adana kebap"),
            Showcase("YM-70004", "YR-A02", 31, "Yolda", "Kıymalı pide"),
            Showcase("YM-70005", "YR-A02", 52, "Teslim edildi", "Kıymalı pide")
        ];
        return seed;
    }

    private static FoodSeedShowcase Showcase(string no, string restaurant, int minutesAgo, string status, string item) => new()
    {
        No = no, Customer = "elif@sicak-sepet.example", Restaurant = restaurant, MinutesAgo = minutesAgo, Status = status,
        Items = [[JsonSerializer.SerializeToElement(item), JsonSerializer.SerializeToElement(2)]]
    };

    [Fact]
    public async Task Showcase_Open_Orders_Are_Not_Late_Right_After_Seeding()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniWithShowcase());
        foreach (var o in f.Db.FoodOrders.AsNoTracking().Where(o => o.TrackingNo.StartsWith("YM-700")).ToList())
        {
            if (o.Status == FoodStatuses.Delivered) continue;
            Assert.True(o.PromisedAt >= FoodFixture.Now.AddMinutes(FoodSeedLoader.ShowcaseBufferMinutes), o.TrackingNo + " hemen gecikmiş görünmemeli");
        }
        Assert.Equal(FoodStatuses.OnTheWay, f.Db.FoodOrders.Single(o => o.TrackingNo == "YM-70004").Status);
    }

    [Fact]
    public async Task Refresh_Reanchors_Showcase_Times_To_Now_Without_Touching_Statuses()
    {
        using var f = new FoodFixture();
        var seed = MiniWithShowcase();
        await f.SeedAsync(seed);
        var before = f.Db.FoodOrders.AsNoTracking().Where(o => o.TrackingNo.StartsWith("YM-700")).ToDictionary(o => o.TrackingNo, o => o.Status);

        // Seed sabah yüklendi, sunum üç saat sonra.
        f.Clock.Advance(TimeSpan.FromHours(3));
        var now = FoodFixture.Now.AddHours(3);
        var rows = await f.Services.GetRequiredService<FoodSeedLoader>().RefreshShowcaseAsync(seed.ShowcaseOrders, bufferMinutes: 30);

        Assert.Equal(5, rows.Count);
        var after = f.Db.FoodOrders.AsNoTracking().Include(o => o.Order).Where(o => o.TrackingNo.StartsWith("YM-700")).ToList();
        Assert.Equal(before, after.ToDictionary(o => o.TrackingNo, o => o.Status));
        foreach (var o in after)
        {
            var spec = seed.ShowcaseOrders.Single(s => s.No == o.TrackingNo);
            Assert.Equal(now.AddMinutes(-spec.MinutesAgo), o.CreatedAt);
            Assert.True(o.DeliveredAt is null || o.DeliveredAt < now, o.TrackingNo);
            Assert.True(o.PickedUpAt is null || o.PickedUpAt < now, o.TrackingNo);
            if (o.Status == FoodStatuses.Delivered) continue;
            Assert.True(o.PromisedAt >= now.AddMinutes(30), o.TrackingNo + " sunum boyunca gecikmesiz");
            Assert.Equal(o.PromisedAt, o.Order!.PromisedAt);
        }
        Assert.Equal(rows.Where(r => r.Status != FoodStatuses.Delivered).Min(r => r.PromisedAt), FoodSeedLoader.FreshUntil(rows));
    }

    [Fact]
    public async Task Mini_Seed_Creates_Users_With_Roles_And_Restaurant_Claims()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create());
        await f.SeedAsync(MiniFoodSeed.Create());

        var a01 = f.Users.Users["a01@sicak-sepet.example"];
        Assert.Equal([Roles.RestaurantStaff], a01.Roles);
        Assert.Equal(f.Db.Restaurants.Single(r => r.Code == "YR-A01").RestaurantId.ToString(), a01.Claims[AppClaims.RestaurantId]);
        Assert.Contains(Roles.Courier, f.Users.Users[FoodSeedLoader.CourierEmail("YK-A01")].Roles);
        Assert.All(f.Db.FoodCouriers.Include(c => c.Courier).ToList(), c => Assert.NotNull(c.Courier.UserId));
        Assert.Equal(4, f.Db.FoodCouriers.Count());
        Assert.Equal(1, f.Db.Subscriptions.Count(s => s.Merchant.Slug == "sicak-sepet" && s.Status == "Active"));
    }
}
