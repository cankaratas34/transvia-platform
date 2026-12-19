using KuryeOps.Web.Constants;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Food;

/// <summary>Faz 3 kurye ekranı: yemek kartı "Restorana git", ilk düğme "Siparişi aldım", sonra mevcut teslimat akışı.</summary>
public class FoodCourierScreenTests
{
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
        public TrafficEstimate Estimate(double distanceKm, double speedKmh, decimal factor) =>
            new(distanceKm, speedKmh, factor, (int)Math.Ceiling(distanceKm / speedKmh * 60), (int)Math.Ceiling(distanceKm / speedKmh * 60));
    }

    [Fact]
    public async Task Courier_Goes_To_The_Restaurant_Then_Delivers_Through_The_Existing_Flow()
    {
        using var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create());
        var customer = f.Db.FoodCustomers.Single(c => c.Email == "elif@sicak-sepet.example").FoodCustomerId;
        var placed = await f.Food.PlaceAsync(new PlaceFoodOrder(customer, "YR-A01", [new FoodLine(f.Db.MenuItems.Single(m => m.ItemName == "Adana kebap").MenuItemId, 1)]), "t");
        await f.Food.AcceptAsync(placed.Order!.TrackingNo, null, f.Admin, "t");
        var courier = f.Db.FoodOrders.Include(o => o.FoodCourier!).ThenInclude(c => c.Courier).AsNoTracking().Single().FoodCourier!.Courier;

        var work = new CourierWorkService(f.Db, f.Machine, new CourierPresence(), new FlatTraffic(), new StraightRoutes(), f.Clock, new CourierSimulationOptions());
        var card = Assert.Single(await work.ListMineAsync(courier.UserId!));
        Assert.True(card.GoToRestaurant);
        Assert.Equal("Közcü", card.Restaurant);
        Assert.Equal("Göztepe, Kadıköy", card.RestaurantAddress);
        Assert.Equal(placed.Order.TrackingNo, card.FoodNo);

        var detail = await work.GetMineAsync(courier.UserId!, card.DeliveryId);
        Assert.Equal("Közcü", detail!.PickupName);
        Assert.Equal([40.985, 29.024], detail.Pickup!);
        Assert.Equal(DeliveryStatuses.PickedUp, detail.Next!.StatusCode);

        Assert.True((await work.AdvanceAsync(courier.UserId!, card.DeliveryId, DeliveryStatuses.PickedUp, null, null)).Ok);
        Assert.Equal(FoodStatuses.PickedUp, f.Db.FoodOrders.AsNoTracking().Single().Status);
        var after = Assert.Single(await work.ListMineAsync(courier.UserId!));
        Assert.False(after.GoToRestaurant);

        Assert.True((await work.AdvanceAsync(courier.UserId!, card.DeliveryId, DeliveryStatuses.OnTheWay, null, null)).Ok);
        Assert.True((await work.AdvanceAsync(courier.UserId!, card.DeliveryId, DeliveryStatuses.Delivered, null, null)).Ok);
        Assert.Equal(FoodStatuses.Delivered, f.Db.FoodOrders.AsNoTracking().Single().Status);
        Assert.Empty(await work.ListMineAsync(courier.UserId!));
    }
}
