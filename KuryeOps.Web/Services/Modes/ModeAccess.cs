using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;
using Microsoft.AspNetCore.Authorization;

namespace KuryeOps.Web.Services.Modes;

/// <summary>Transvia'nın beş taşıma modu. Kodlar paket özelliklerinde "mode_" önekiyle kullanılır.</summary>
public static class OpsModes
{
    public const string Courier = "courier";
    public const string Cargo = "cargo";
    public const string Sea = "sea";
    public const string Air = "air";
    public const string Rail = "rail";

    public static readonly string[] All = [Courier, Cargo, Sea, Air, Rail];

    public static bool IsValid(string? mode) => mode is Courier or Cargo or Sea or Air or Rail;

    public static string Label(string mode) => mode switch
    {
        Courier => "Kurye", Cargo => "Kargo", Sea => "Deniz", Air => "Hava", Rail => "Demiryolu", _ => mode
    };

    /// <summary>Modun ana ekranı.</summary>
    public static string PathOf(string mode) => mode switch
    {
        Courier => "/Courier", Cargo => "/Kargo", Sea => "/Deniz", Air => "/Hava", Rail => "/Demiryolu", _ => "/"
    };

    /// <summary>
    /// Kullanıcının bu moddaki ekranı: kurye modunda saha kuryesi /Courier, panel kullanıcıları sipariş paneli /Orders;
    /// kargo modunda kargocu /Kargo/Kargocu, diğerleri /Kargo.
    /// </summary>
    public static string ScreenFor(string mode, System.Security.Claims.ClaimsPrincipal user) => mode switch
    {
        Courier => user.IsInRole(KuryeOps.Web.Constants.Roles.Courier) && !user.IsInRole(KuryeOps.Web.Constants.Roles.Admin)
                   && !user.IsInRole(KuryeOps.Web.Constants.Roles.Dispatcher) && !user.IsInRole(KuryeOps.Web.Constants.Roles.MerchantStaff)
            ? "/Courier" : "/Orders",
        Cargo => user.IsInRole(KuryeOps.Web.Constants.Roles.CargoCourier) && !user.IsInRole(KuryeOps.Web.Constants.Roles.Admin)
                 && !user.IsInRole(KuryeOps.Web.Constants.Roles.CargoOperator) && !user.IsInRole(KuryeOps.Web.Constants.Roles.MerchantStaff)
            ? "/Kargo/Kargocu" : "/Kargo",
        _ => PathOf(mode)
    };

    /// <summary>Mod rengi (açılış sitesi ve menü rozetleri).</summary>
    public static string Color(string mode) => mode switch
    {
        Courier => "#FF7A1A", Cargo => "#7C83FF", Sea => "#2DD4BF", Air => "#F5A524", Rail => "#FB7185", _ => "#94A3B8"
    };
}

/// <summary>
/// Rol → mod tablosu: tek doğruluk kaynağı. Admin tüm modları görür; diğer roller yalnızca kendi modunu.
/// MerchantStaff firmanın paketindeki tüm modları görür (paket kısıtı <see cref="ModeAccess"/> içinde uygulanır).
/// </summary>
public static class ModeRoles
{
    private static readonly Dictionary<string, string[]> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        [Roles.Admin] = OpsModes.All,
        [Roles.MerchantStaff] = OpsModes.All,
        [Roles.Dispatcher] = [OpsModes.Courier],
        [Roles.Courier] = [OpsModes.Courier],
        [Roles.CargoOperator] = [OpsModes.Cargo],
        [Roles.CargoCourier] = [OpsModes.Cargo],
        [Roles.SeaOperator] = [OpsModes.Sea],
        [Roles.AirOperator] = [OpsModes.Air],
        [Roles.RailOperator] = [OpsModes.Rail],
    };

    public static IReadOnlyList<string> ModesOf(IEnumerable<string> roles)
    {
        var set = new HashSet<string>();
        foreach (var r in roles)
            if (Map.TryGetValue(r, out var modes)) set.UnionWith(modes);
        return OpsModes.All.Where(set.Contains).ToList();
    }

    public static IReadOnlyList<string> ModesOf(ClaimsPrincipal user) =>
        ModesOf(user.FindAll(ClaimTypes.Role).Select(c => c.Value));

    /// <summary>Modu görebilen roller (yetki matrisi ve politika için).</summary>
    public static IReadOnlyList<string> RolesFor(string mode) =>
        Map.Where(kv => kv.Value.Contains(mode)).Select(kv => kv.Key).ToList();

    /// <summary>Modun operasyon rolü (kilometre taşı / durum işleyen personel).</summary>
    public static string? OperatorOf(string mode) => mode switch
    {
        OpsModes.Sea => Roles.SeaOperator, OpsModes.Air => Roles.AirOperator, OpsModes.Rail => Roles.RailOperator,
        OpsModes.Cargo => Roles.CargoOperator, OpsModes.Courier => Roles.Dispatcher, _ => null
    };

    /// <summary>Kullanıcı bu modda operasyon yetkilisi mi (Admin ya da modun operatörü).</summary>
    public static bool IsOperator(ClaimsPrincipal user, string mode) =>
        user.IsInRole(Roles.Admin) || (OperatorOf(mode) is { } r && user.IsInRole(r));
}

/// <summary>"Mode:{mod}" yetki politikaları: kullanıcının rolü bu modu kapsamalı.</summary>
public static class ModePolicy
{
    public const string Prefix = "Mode:";
    public const string Courier = Prefix + OpsModes.Courier;
    public const string Cargo = Prefix + OpsModes.Cargo;
    public const string Sea = Prefix + OpsModes.Sea;
    public const string Air = Prefix + OpsModes.Air;
    public const string Rail = Prefix + OpsModes.Rail;

    public static string Name(string mode) => Prefix + mode;

    /// <summary>Politika adından mod; politika mod politikası değilse null.</summary>
    public static string? ModeOf(string? policy) =>
        policy is not null && policy.StartsWith(Prefix, StringComparison.Ordinal) && OpsModes.IsValid(policy[Prefix.Length..])
            ? policy[Prefix.Length..] : null;
}

public sealed record ModeRequirement(string Mode) : IAuthorizationRequirement;

public sealed class ModeAuthorizationHandler : AuthorizationHandler<ModeRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ModeRequirement requirement)
    {
        if (ModeRoles.ModesOf(context.User).Contains(requirement.Mode)) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Kullanıcının girebileceği modlar = rolünün modları ∩ (firmaya bağlıysa) firmanın paketindeki modlar.
/// Kurye modu her pakette vardır; kargo, deniz, hava, demiryolu paket özelliğine (mode_*) bağlıdır. Admin her zaman hepsini görür.
/// </summary>
public interface IModeAccess
{
    Task<IReadOnlyList<string>> AllowedAsync(ClaimsPrincipal user, CancellationToken ct = default);
    Task<bool> CanAccessAsync(ClaimsPrincipal user, string mode, CancellationToken ct = default);
}

public sealed class ModeAccess(IFeatureGate features) : IModeAccess
{
    private IReadOnlyList<string>? cached;
    private ClaimsPrincipal? cachedFor;

    public async Task<IReadOnlyList<string>> AllowedAsync(ClaimsPrincipal user, CancellationToken ct = default)
    {
        if (cached is not null && ReferenceEquals(cachedFor, user)) return cached;
        var roleModes = ModeRoles.ModesOf(user);
        IReadOnlyList<string> result;
        if (user.IsInRole(Roles.Admin)) result = roleModes;
        else if (int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var merchantId))
        {
            var list = new List<string>();
            foreach (var m in roleModes)
                if (m == OpsModes.Courier || await features.IsEnabledAsync(merchantId, Features.ForMode(m), ct)) list.Add(m);
            result = list;
        }
        else if (user.IsInRole(Roles.MerchantStaff)) result = [];   // firması tanımsız personel hiçbir modu görmez
        else result = roleModes;
        cachedFor = user;
        return cached = result;
    }

    public async Task<bool> CanAccessAsync(ClaimsPrincipal user, string mode, CancellationToken ct = default) =>
        (await AllowedAsync(user, ct)).Contains(mode);
}

public static class ModeAccessServiceCollectionExtensions
{
    /// <summary>"Mode:{mod}" politikaları, işleyicisi ve <see cref="IModeAccess"/>.</summary>
    public static IServiceCollection AddModeAccess(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, ModeAuthorizationHandler>();
        services.AddScoped<IModeAccess, ModeAccess>();
        services.AddAuthorization(o =>
        {
            foreach (var m in OpsModes.All)
                o.AddPolicy(ModePolicy.Name(m), p => p.RequireAuthenticatedUser().AddRequirements(new ModeRequirement(m)));
        });
        return services;
    }
}
