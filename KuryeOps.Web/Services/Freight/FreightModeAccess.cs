using System.Security.Claims;
using KuryeOps.Web.Services.Modes;

namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Kullanıcının hangi yük modu ekranlarını (deniz, hava, demiryolu) görebileceği. Kaynak <see cref="IModeAccess"/>:
/// Admin hepsini; mod operatörü yalnızca kendi modunu; mağaza personeli paketindeki modları. Menü ve ekran kapısı bunu kullanır.
/// </summary>
public interface IFreightModeAccess
{
    Task<IReadOnlyList<string>> EntitledAsync(ClaimsPrincipal user, CancellationToken ct = default);
    Task<bool> CanAccessAsync(ClaimsPrincipal user, string mode, CancellationToken ct = default);
}

public sealed class FreightModeAccess(IModeAccess modes) : IFreightModeAccess
{
    public async Task<IReadOnlyList<string>> EntitledAsync(ClaimsPrincipal user, CancellationToken ct = default) =>
        (await modes.AllowedAsync(user, ct)).Where(TransportModes.IsValid).ToList();

    public async Task<bool> CanAccessAsync(ClaimsPrincipal user, string mode, CancellationToken ct = default) =>
        TransportModes.IsValid(mode) && await modes.CanAccessAsync(user, mode, ct);
}
