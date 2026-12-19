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

    /// <summary>Kargo operatörü (şube/aktarma): kargo kabul eder, durumları işler. Yalnızca Kargo modu.</summary>
    public const string CargoOperator = "CargoOperator";
    /// <summary>Kargocu (dağıtım): yalnızca kendi bölgesindeki kargolar; dağıtıma çıktı / teslim / teslim edilemedi.</summary>
    public const string CargoCourier = "CargoCourier";
    /// <summary>Deniz, hava ve demiryolu operasyon personeli: yalnızca kendi modu, kilometre taşı işaretler.</summary>
    public const string SeaOperator = "SeaOperator";
    public const string AirOperator = "AirOperator";
    public const string RailOperator = "RailOperator";
    /// <summary>Restoran personeli: yalnızca Yemek ekranı ve yalnızca kendi restoranının siparişleri (claim restaurant_id).</summary>
    public const string RestaurantStaff = "RestaurantStaff";

    /// <summary>
    /// Identity rolü değildir; sistemin kendi yaptığı geçişler (ör. otomatik kurye atama)
    /// OrderStatusTransitions.AllowedRole içinde bu adla tanımlıdır.
    /// </summary>
    public const string System = "System";

    /// <summary>Operasyon paneline erişebilen roller.</summary>
    public const string Operations = Admin + "," + Dispatcher;

    /// <summary>Yük modlarında kilometre taşı işaretleyebilen roller (mod ayrımı ayrıca ModeRoles ile).</summary>
    public const string FreightOperators = Admin + "," + SeaOperator + "," + AirOperator + "," + RailOperator;

    public static readonly string[] All = [Admin, Dispatcher, Courier, Customer, MerchantStaff, CargoOperator, CargoCourier, SeaOperator, AirOperator, RailOperator, RestaurantStaff];
}
