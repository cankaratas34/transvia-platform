namespace KuryeOps.Web.Constants;

/// <summary>Girişten sonra her rolün açılış sayfası.</summary>
public static class RoleRoutes
{
    public const string Dashboard = "/Dashboard";
    public const string Courier = "/Courier";
    public const string Portal = "/Portal";
    public const string Orders = "/Orders";

    /// <summary>Birden fazla rolü olan kullanıcıda en yetkili rolün sayfası seçilir.</summary>
    public static string HomeFor(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (set.Contains(Roles.Admin) || set.Contains(Roles.Dispatcher)) return Dashboard;
        if (set.Contains(Roles.MerchantStaff)) return Orders;
        if (set.Contains(Roles.CargoOperator)) return "/Kargo";
        if (set.Contains(Roles.CargoCourier)) return "/Kargo/Kargocu";
        if (set.Contains(Roles.SeaOperator)) return "/Deniz";
        if (set.Contains(Roles.AirOperator)) return "/Hava";
        if (set.Contains(Roles.RailOperator)) return "/Demiryolu";
        if (set.Contains(Roles.Courier)) return Courier;
        if (set.Contains(Roles.Customer)) return Portal;
        return "/Account/AccessDenied";
    }
}
