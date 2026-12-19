using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

public sealed record FoodNeighborhoodDto(int Id, string Name);
public sealed record FoodDistrictDto(int Id, string Name, string Side, IReadOnlyList<FoodNeighborhoodDto> Neighborhoods);
public sealed record FoodMenuItemDto(int Id, string Name, decimal Price);
public sealed record FoodRestaurantDto(string Code, string Name, string Side, string District, string Neighborhood, string Cuisine,
    int PrepMinutes, decimal MinBasket, IReadOnlyList<FoodMenuItemDto>? Menu);
public sealed record FoodCustomerDto(string Email, string FullName, string Phone, string Side, int NeighborhoodId, string District,
    string Neighborhood, string AddressLine)
{
    /// <summary>Ekran biçimi ("+90 532 000 01 01"); Phone ham kalır.</summary>
    public string? PhoneDisplay => PhoneFormat.Display(Phone);
}
public sealed record FoodOrderLineDto(string Name, int Quantity, decimal UnitPrice);
public sealed record FoodOrderDto(string TrackingNo, string Status, int Step, string RestaurantCode, string RestaurantName,
    string RestaurantAddress, string District, string Neighborhood, string AddressLine, string Phone, string? CourierFirstName,
    DateTime CreatedAt, DateTime? PromisedAt, DateTime? DeliveredAt, string? CancelReason, decimal Total, IReadOnlyList<FoodOrderLineDto> Items,
    int? EtaMinutes = null, string? TrackingToken = null)
{
    /// <summary>Ekran biçimi ("+90 532 000 01 01"); Phone ham kalır.</summary>
    public string? PhoneDisplay => PhoneFormat.Display(Phone);
}

/// <summary>
/// Sıcak Sepet sitesinin okuduğu veriler (yemek API'si). Hepsi firmaya bağlıdır: anahtarın firmasının restoranları dışında
/// hiçbir şey görünmez. Müşterinin siparişi yalnızca kendi e-postasıyla okunur; başka müşterinin siparişi 404.
/// </summary>
public sealed class FoodQueries(KuryeOpsDbContext db, FoodLiveService? live = null)
{
    public async Task<bool> ModuleEnabledAsync(int merchantId, CancellationToken ct) =>
        await db.Merchants.AsNoTracking().AnyAsync(m => m.MerchantId == merchantId && m.FoodModuleEnabled == true, ct);

    public async Task<IReadOnlyList<FoodDistrictDto>> DistrictsAsync(CancellationToken ct) =>
        (await db.FoodDistricts.AsNoTracking().Include(d => d.FoodNeighborhoods).OrderBy(d => d.Side).ThenBy(d => d.DistrictName).ToListAsync(ct))
        .Select(d => new FoodDistrictDto(d.FoodDistrictId, d.DistrictName, d.Side,
            d.FoodNeighborhoods.OrderBy(n => n.NeighborhoodName).Select(n => new FoodNeighborhoodDto(n.FoodNeighborhoodId, n.NeighborhoodName)).ToList()))
        .ToList();

    public async Task<IReadOnlyList<FoodRestaurantDto>> RestaurantsAsync(int merchantId, string? side, CancellationToken ct) =>
        (await db.Restaurants.AsNoTracking().Include(r => r.FoodNeighborhood).ThenInclude(n => n.FoodDistrict)
            .Where(r => r.MerchantId == merchantId && r.IsActive && (side == null || r.Side == side))
            .OrderBy(r => r.Code).ToListAsync(ct))
        .Select(r => new FoodRestaurantDto(r.Code, r.RestaurantName, r.Side, r.FoodNeighborhood.FoodDistrict.DistrictName,
            r.FoodNeighborhood.NeighborhoodName, r.Cuisine, FoodPrep.Round(r.PrepMinutes), r.MinBasket, null))
        .ToList();

    public async Task<FoodRestaurantDto?> RestaurantAsync(int merchantId, string code, CancellationToken ct)
    {
        var r = await db.Restaurants.AsNoTracking().Include(x => x.FoodNeighborhood).ThenInclude(n => n.FoodDistrict).Include(x => x.MenuItems)
            .FirstOrDefaultAsync(x => x.MerchantId == merchantId && x.Code == code && x.IsActive, ct);
        return r is null ? null : new FoodRestaurantDto(r.Code, r.RestaurantName, r.Side, r.FoodNeighborhood.FoodDistrict.DistrictName,
            r.FoodNeighborhood.NeighborhoodName, r.Cuisine, FoodPrep.Round(r.PrepMinutes), r.MinBasket,
            r.MenuItems.Where(m => m.IsActive).OrderBy(m => m.MenuItemId).Select(m => new FoodMenuItemDto(m.MenuItemId, m.ItemName, m.Price)).ToList());
    }

    public async Task<FoodCustomerDto?> CustomerAsync(string email, CancellationToken ct)
    {
        var e = email.Trim().ToLowerInvariant();
        var c = await db.FoodCustomers.AsNoTracking().Include(x => x.FoodNeighborhood).ThenInclude(n => n.FoodDistrict)
            .FirstOrDefaultAsync(x => x.Email.ToLower() == e, ct);
        return c is null ? null : new FoodCustomerDto(c.Email, c.FullName, c.Phone, c.FoodNeighborhood.FoodDistrict.Side, c.FoodNeighborhoodId,
            c.FoodNeighborhood.FoodDistrict.DistrictName, c.FoodNeighborhood.NeighborhoodName, c.AddressLine);
    }

    public async Task<int?> CustomerIdAsync(string email, CancellationToken ct)
    {
        var e = email.Trim().ToLowerInvariant();
        return await db.FoodCustomers.AsNoTracking().Where(x => x.Email.ToLower() == e).Select(x => (int?)x.FoodCustomerId).FirstOrDefaultAsync(ct);
    }

    public async Task<FoodOrderDto?> OrderAsync(int merchantId, string trackingNo, string customerEmail, CancellationToken ct) =>
        (await OrdersAsync(merchantId, customerEmail, trackingNo, ct)).FirstOrDefault();

    public Task<IReadOnlyList<FoodOrderDto>> OrdersAsync(int merchantId, string customerEmail, CancellationToken ct) =>
        OrdersAsync(merchantId, customerEmail, null, ct);

    private async Task<IReadOnlyList<FoodOrderDto>> OrdersAsync(int merchantId, string customerEmail, string? trackingNo, CancellationToken ct)
    {
        var e = customerEmail.Trim().ToLowerInvariant();
        var q = db.FoodOrders.AsNoTracking()
            .Where(f => f.Restaurant.MerchantId == merchantId && f.FoodCustomer.Email.ToLower() == e);
        if (trackingNo is not null) q = q.Where(f => f.TrackingNo == trackingNo);
        var rows = await q.OrderByDescending(f => f.CreatedAt).Take(50)
            .Select(f => new
            {
                f.FoodOrderId, f.TrackingNo, f.Status, f.Restaurant.Code, f.Restaurant.RestaurantName,
                Token = f.Order != null ? f.Order.TrackingToken : null,
                RestaurantHood = f.Restaurant.FoodNeighborhood.NeighborhoodName, RestaurantDistrict = f.Restaurant.FoodNeighborhood.FoodDistrict.DistrictName,
                District = f.FoodNeighborhood.FoodDistrict.DistrictName, Hood = f.FoodNeighborhood.NeighborhoodName, f.AddressLine,
                f.FoodCustomer.Phone, Courier = f.FoodCourier != null ? f.FoodCourier.Courier.FullName : null,
                f.CreatedAt, f.PromisedAt, f.DeliveredAt, f.CancelReason, f.TotalAmount,
                Items = f.FoodOrderItems.OrderBy(i => i.FoodOrderItemId).Select(i => new FoodOrderLineDto(i.ItemName, i.Quantity, i.UnitPrice)).ToList()
            })
            .ToListAsync(ct);
        // Kalan süre takip sayfası ve kurye ekranıyla aynı hesap (FoodLiveService); kapanmış siparişte yok.
        var open = rows.Where(r => r.Status is not (FoodStatuses.Delivered or FoodStatuses.Cancelled)).Select(r => r.FoodOrderId).ToList();
        var states = live is null || open.Count == 0 ? new Dictionary<int, FoodLiveState>() : await live.ForFoodOrdersAsync(open, ct);
        return rows.Select(r => new FoodOrderDto(r.TrackingNo, r.Status, FoodStatuses.StepOf(r.Status), r.Code, r.RestaurantName,
                $"{r.RestaurantHood}, {r.RestaurantDistrict}", r.District, r.Hood, r.AddressLine, r.Phone, FirstName(r.Courier),
                r.CreatedAt, r.PromisedAt, r.DeliveredAt, r.CancelReason, r.TotalAmount, r.Items,
                states.GetValueOrDefault(r.FoodOrderId)?.EtaMinutes, r.Token))
            .ToList();
    }

    /// <summary>Müşteriye kuryenin yalnızca adı gösterilir.</summary>
    public static string? FirstName(string? fullName) => fullName?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
}
