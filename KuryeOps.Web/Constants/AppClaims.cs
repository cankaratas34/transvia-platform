namespace KuryeOps.Web.Constants;

/// <summary>Uygulamaya özel claim adları.</summary>
public static class AppClaims
{
    /// <summary>
    /// Mağaza kimliği. API anahtarıyla gelen isteklerde ApiKey şeması, MerchantStaff kullanıcılarında
    /// AspNetUserClaims tablosu üretir; iki taraf aynı adı kullanır.
    /// </summary>
    public const string MerchantId = "merchant_id";
}
