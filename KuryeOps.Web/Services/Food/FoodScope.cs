using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

/// <summary>
/// Yemek ekranında kim neyi görür. Admin ve Dispatcher: her şey. Restoran personeli: yalnızca claim'deki restoran.
/// Firma kullanıcısı: firmasının yemek modülü açıksa firmasının tüm restoranları. Diğerleri: hiçbir şey.
/// </summary>
public sealed record FoodScope(bool All, int? MerchantId, int? RestaurantId, string ActorRole)
{
    public static readonly FoodScope None = new(false, 0, 0, "");

    public bool IsNone => !All && MerchantId is null or 0 && RestaurantId is null;

    public static FoodScope For(ClaimsPrincipal user)
    {
        if (user.IsInRole(Roles.Admin)) return new(true, null, null, Roles.Admin);
        // Dispatcher kurye operasyonunu yürütür; yemek siparişleri de kurye siparişidir ("kurye adına" adımları için).
        if (user.IsInRole(Roles.Dispatcher)) return new(true, null, null, Roles.Dispatcher);
        int? Claim(string type) => int.TryParse(user.FindFirst(type)?.Value, out var v) ? v : null;
        if (user.IsInRole(Roles.RestaurantStaff))
            return Claim(AppClaims.RestaurantId) is { } r ? new(false, Claim(AppClaims.MerchantId), r, Roles.RestaurantStaff) : None;
        if (user.IsInRole(Roles.MerchantStaff) && Claim(AppClaims.MerchantId) is { } m) return new(false, m, null, Roles.MerchantStaff);
        return None;
    }

    /// <summary>Kapsamdaki restoranlar.</summary>
    public IQueryable<Models.Entities.Restaurant> Restaurants(KuryeOpsDbContext db) =>
        All ? db.Restaurants
        : RestaurantId is { } r ? db.Restaurants.Where(x => x.RestaurantId == r)
        : MerchantId is { } m and > 0 ? db.Restaurants.Where(x => x.MerchantId == m && x.Merchant.FoodModuleEnabled == true)
        : db.Restaurants.Where(_ => false);
}

/// <summary>Yemek modülü açık mı: Admin her zaman; restoran personeli; firması FoodModuleEnabled olan firma kullanıcısı.</summary>
public interface IFoodAccess
{
    Task<bool> CanUseAsync(ClaimsPrincipal user, CancellationToken ct = default);
}

public sealed class FoodAccess(KuryeOpsDbContext db) : IFoodAccess
{
    private bool? cached;

    public async Task<bool> CanUseAsync(ClaimsPrincipal user, CancellationToken ct = default)
    {
        if (cached is { } c) return c;
        var scope = FoodScope.For(user);
        bool result;
        if (scope.All) result = true;
        else if (scope.RestaurantId is not null) result = true;
        else if (scope.MerchantId is { } m and > 0)
            result = await db.Merchants.AsNoTracking().AnyAsync(x => x.MerchantId == m && x.FoodModuleEnabled == true, ct);
        else result = false;
        return (cached = result).Value;
    }
}
