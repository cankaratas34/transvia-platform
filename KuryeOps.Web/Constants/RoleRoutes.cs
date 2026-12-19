namespace KuryeOps.Web.Constants;

/// <summary>Girişten sonra her rolün açılış sayfası.</summary>
public static class RoleRoutes
{
    public const string Dashboard = "/Dashboard";
    public const string Courier = "/Courier";
    public const string Portal = "/Portal";
    public const string Orders = "/Orders";
    public const string Food = "/Yemek";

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
        if (set.Contains(Roles.RestaurantStaff)) return Food;
        if (set.Contains(Roles.Courier)) return Courier;
        if (set.Contains(Roles.Customer)) return Portal;
        return "/Account/AccessDenied";
    }

    public const string Account = "/Hesap";

    /// <summary>Panel ana sayfası (tur 3): girişten sonra, logodan ve "Ana panele dön" bağlantılarından gelinir.</summary>
    public const string PanelHome = "/Panel";

    /// <summary>Panel ana sayfasını görebilen roller.</summary>
    public static readonly string[] PanelRoles =
        [Roles.Admin, Roles.Dispatcher, Roles.MerchantStaff, Roles.SeaOperator, Roles.AirOperator, Roles.RailOperator, Roles.CargoOperator];

    /// <summary>
    /// Girişten sonra: panel rolleri ana sayfaya (/Panel). Saha kuryeleri (telefonda) doğrudan kendi ekranına, diğerleri rolünün sayfasına.
    /// </summary>
    public static string AfterLogin(IEnumerable<string> roles)
    {
        var list = roles.ToList();
        if (list.Any(r => PanelRoles.Contains(r, StringComparer.OrdinalIgnoreCase))) return PanelHome;
        return list.Count == 0 ? Account : HomeFor(list);
    }
}
