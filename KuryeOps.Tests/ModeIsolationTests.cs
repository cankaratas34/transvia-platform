using System.Net;
using System.Security.Claims;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Modes;

namespace KuryeOps.Tests;

/// <summary>
/// Mod izolasyonu (plan Review Focus 1, 2, 4): her rol yalnızca kendi taşıma modunu görür; Admin hepsini.
/// Firmaya bağlı kullanıcıda modlar ayrıca firmanın paketiyle sınırlanır.
/// </summary>
public class ModeIsolationTests
{
    private static readonly IReadOnlyList<RouteEntry> Routes = RouteCatalog.FromAssembly(typeof(RouteCatalog).Assembly);

    /// <summary>Rol → izinli modlar tablosu (kaynak: plan Task 1).</summary>
    public static TheoryData<string, string[]> RoleModeTable => new()
    {
        { Roles.Admin, [OpsModes.Courier, OpsModes.Cargo, OpsModes.Sea, OpsModes.Air, OpsModes.Rail] },
        { Roles.Dispatcher, [OpsModes.Courier] },
        { Roles.Courier, [OpsModes.Courier] },
        { Roles.CargoOperator, [OpsModes.Cargo] },
        { Roles.CargoCourier, [OpsModes.Cargo] },
        { Roles.SeaOperator, [OpsModes.Sea] },
        { Roles.AirOperator, [OpsModes.Air] },
        { Roles.RailOperator, [OpsModes.Rail] },
        { Roles.Customer, [] },
    };

    [Theory]
    [MemberData(nameof(RoleModeTable))]
    public void Role_maps_to_its_own_modes_only(string role, string[] expected) =>
        Assert.Equal(expected.OrderBy(x => x), ModeRoles.ModesOf([role]).OrderBy(x => x));

    /// <summary>Her mod ekranının giriş adresi.</summary>
    private static readonly (string Mode, string Key)[] ModeScreens =
    [
        (OpsModes.Courier, "GET /Courier"),
        (OpsModes.Courier, "GET /Dashboard/Index"),
        (OpsModes.Courier, "GET /Orders/Index"),
        (OpsModes.Sea, "GET /Deniz"),
        (OpsModes.Sea, "GET /Deniz/Yeni"),
        (OpsModes.Air, "GET /Hava"),
        (OpsModes.Air, "GET /Hava/Yeni"),
        (OpsModes.Rail, "GET /Demiryolu"),
        (OpsModes.Rail, "GET /Demiryolu/Yeni"),
        (OpsModes.Cargo, "GET /Kargo"),
        (OpsModes.Cargo, "GET /Kargo/harita"),
        (OpsModes.Cargo, "GET /Kargo/Kargocu"),
        (OpsModes.Cargo, "POST /Kargo/{id:int}/durum"),
    ];

    /// <summary>Rol × mod ekranı matrisi: rolün modunda olmayan hiçbir ekrana öznitelik düzeyinde girilemez.</summary>
    [Theory]
    [MemberData(nameof(RoleModeTable))]
    public void Role_cannot_reach_screens_of_other_modes(string role, string[] modes)
    {
        var leaks = new List<string>();
        foreach (var (mode, key) in ModeScreens)
        {
            var route = Routes.SingleOrDefault(r => r.Key == key) ?? throw new InvalidOperationException(key + " bulunamadı");
            if (!modes.Contains(mode) && route.Allows(role)) leaks.Add($"{role} → {key} ({mode})");
        }
        Assert.True(leaks.Count == 0, string.Join("\n", leaks));
    }

    [Theory]
    [InlineData(Roles.SeaOperator, "GET /Deniz")]
    [InlineData(Roles.AirOperator, "GET /Hava")]
    [InlineData(Roles.RailOperator, "GET /Demiryolu")]
    [InlineData(Roles.Courier, "GET /Courier")]
    [InlineData(Roles.Dispatcher, "GET /Dashboard/Index")]
    [InlineData(Roles.CargoOperator, "GET /Kargo")]
    [InlineData(Roles.CargoCourier, "GET /Kargo/Kargocu")]
    public void Role_reaches_its_own_mode_screen(string role, string key) =>
        Assert.True(Routes.Single(r => r.Key == key).Allows(role), $"{role} kendi ekranına ({key}) giremiyor");

    [Theory]
    [InlineData(new[] { "SeaOperator" }, "/Deniz")]
    [InlineData(new[] { "AirOperator" }, "/Hava")]
    [InlineData(new[] { "RailOperator" }, "/Demiryolu")]
    [InlineData(new[] { "CargoOperator" }, "/Kargo")]
    [InlineData(new[] { "CargoCourier" }, "/Kargo/Kargocu")]
    [InlineData(new[] { "Courier" }, "/Courier")]
    public void Home_page_is_the_roles_own_mode(string[] roles, string expected) => Assert.Equal(expected, RoleRoutes.HomeFor(roles));

    // ---------- firma paketi ----------

    private static ClaimsPrincipal User(string role, int? merchant = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (merchant is { } m) claims.Add(new Claim(AppClaims.MerchantId, m.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    private static ModeAccess Access(string plan)
    {
        var db = FreightTestDb.Create(plan);
        return new ModeAccess(new FeatureGate(db, FreightTestDb.Plans(db)));
    }

    [Theory]
    [InlineData("starter", new[] { "courier" })]
    [InlineData("growth", new[] { "courier", "cargo", "sea", "air" })]
    [InlineData("scale", new[] { "courier", "cargo", "sea", "air", "rail" })]
    public async Task Company_modes_follow_the_plan(string plan, string[] expected) =>
        Assert.Equal(expected.OrderBy(x => x), (await Access(plan).AllowedAsync(User(Roles.MerchantStaff, 1))).OrderBy(x => x));

    [Fact]
    public async Task Operator_of_a_company_without_the_mode_is_refused()
    {
        Assert.Empty(await Access("starter").AllowedAsync(User(Roles.SeaOperator, 1)));
        Assert.Equal([OpsModes.Sea], await Access("growth").AllowedAsync(User(Roles.SeaOperator, 1)));
        // Firmaya bağlı olmayan platform operatörü: yalnızca kendi modu.
        Assert.Equal([OpsModes.Rail], await Access("starter").AllowedAsync(User(Roles.RailOperator)));
        Assert.Equal(OpsModes.All.Length, (await Access("starter").AllowedAsync(User(Roles.Admin))).Count);
    }

    // ---------- gerçek istekler (ekran, menü, veri uçları) ----------

    public static TheoryData<string, string, bool> FreightRequests()
    {
        var data = new TheoryData<string, string, bool>();
        var paths = new[] { ("/Deniz", "sea"), ("/Hava", "air"), ("/Demiryolu", "rail"), ("/yuk/sea/liste", "sea"), ("/yuk/air/liste", "air"), ("/yuk/rail/liste", "rail") };
        foreach (var role in new[] { Roles.Admin, Roles.Dispatcher, Roles.Courier, Roles.CargoOperator, Roles.CargoCourier, Roles.SeaOperator, Roles.AirOperator, Roles.RailOperator })
            foreach (var (path, mode) in paths)
                data.Add(role, path, ModeRoles.ModesOf([role]).Contains(mode));
        return data;
    }

    [Theory]
    [MemberData(nameof(FreightRequests))]
    public async Task Freight_screens_and_data_obey_role_modes(string role, string path, bool allowed)
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (status, _, _) = await host.GetAsync(path, role);
        if (allowed) Assert.Equal(HttpStatusCode.OK, status);
        else Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Sea_operator_menu_shows_only_sea()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (_, html, _) = await host.GetAsync("/Deniz", Roles.SeaOperator);
        Assert.Contains("href=\"/Deniz\"", html);
        foreach (var other in new[] { "/Hava", "/Demiryolu", "/Kargo", "/Courier", "/Orders" })
            Assert.DoesNotContain($"href=\"{other}\"", html);
    }

    [Fact]
    public async Task Sea_operator_can_mark_milestones_in_sea_only()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (_, sea, _) = await host.GetAsync("/Deniz", Roles.SeaOperator);
        Assert.DoesNotContain("Kilometre taşını yalnızca operasyon", sea);
        var (status, _, _) = await host.GetAsync("/yuk/air/tasitlar", Roles.SeaOperator);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await host.GetAsync("/yuk/sea/tasitlar", Roles.SeaOperator);
        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public void Plan_features_include_cargo_for_growth_and_scale()
    {
        Assert.Equal("mode_cargo", Features.ForMode(OpsModes.Cargo));
        Assert.Contains(Features.ModeCargo, Features.All);
    }
}
