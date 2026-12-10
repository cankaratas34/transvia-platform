using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;

namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Kullanıcının hangi taşıma modu ekranlarını görebileceği: Admin ve Dispatcher hepsini; mağaza personeli yalnızca
/// mağazasının paketindeki modları (Starter: hiçbiri, Growth: deniz + hava, Scale: hepsi). Menü ve ekran kapısı bunu kullanır.
/// </summary>
public interface IFreightModeAccess
{
    Task<IReadOnlyList<string>> EntitledAsync(ClaimsPrincipal user, CancellationToken ct = default);
    Task<bool> CanAccessAsync(ClaimsPrincipal user, string mode, CancellationToken ct = default);
}

public sealed class FreightModeAccess(IFeatureGate features) : IFreightModeAccess
{
    private IReadOnlyList<string>? cached;

    public async Task<IReadOnlyList<string>> EntitledAsync(ClaimsPrincipal user, CancellationToken ct = default)
    {
        if (cached is not null) return cached;
        if (user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Dispatcher)) return cached = TransportModes.All;
        if (!user.IsInRole(Roles.MerchantStaff) || !int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var merchantId))
            return cached = [];
        var list = new List<string>();
        foreach (var m in TransportModes.All)
            if (await features.IsEnabledAsync(merchantId, Features.ForMode(m), ct)) list.Add(m);
        return cached = list;
    }

    public async Task<bool> CanAccessAsync(ClaimsPrincipal user, string mode, CancellationToken ct = default) =>
        (await EntitledAsync(user, ct)).Contains(mode);
}
