namespace KuryeOps.Web.Constants;

/// <summary>Uygulamaya özel claim adları.</summary>
public static class AppClaims
{
    /// <summary>
    /// Mağaza kimliği. API anahtarıyla gelen isteklerde ApiKey şeması, MerchantStaff kullanıcılarında
    /// AspNetUserClaims tablosu üretir; iki taraf aynı adı kullanır.
    /// </summary>
    public const string MerchantId = "merchant_id";

    /// <summary>Firma yöneticisi ("true"): yeniden planlama gibi firma bildirimleri önce yöneticilere gider.</summary>
    public const string CompanyManager = "company_manager";

    /// <summary>Restoran personelinin restoranı (Restaurants.RestaurantId). Yemek ekranı yalnızca bu restoranı gösterir.</summary>
    public const string RestaurantId = "restaurant_id";
}
