namespace KuryeOps.Web.Constants;

/// <summary>Uygulamadaki Identity rol adları. [Authorize(Roles = ...)] içinde bu sabitler kullanılır.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Dispatcher = "Dispatcher";
    public const string Courier = "Courier";
    public const string Customer = "Customer";

    /// <summary>Mağaza yetkilisi: yalnızca kendi mağazasının siparişlerini görür ve hazırlar.</summary>
    public const string MerchantStaff = "MerchantStaff";

    /// <summary>
    /// Identity rolü değildir; sistemin kendi yaptığı geçişler (ör. otomatik kurye atama)
    /// OrderStatusTransitions.AllowedRole içinde bu adla tanımlıdır.
    /// </summary>
    public const string System = "System";

    /// <summary>Operasyon paneline erişebilen roller.</summary>
    public const string Operations = Admin + "," + Dispatcher;

    public static readonly string[] All = [Admin, Dispatcher, Courier, Customer, MerchantStaff];
}
