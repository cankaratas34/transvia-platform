using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Taşıma modu ekranları: /Deniz, /Hava, /Demiryolu. Admin ve Dispatcher hepsini görür ve kilometre taşı işaretler;
/// mağaza personeli yalnızca paketindeki modları (salt okunur + booking). Paket dışı mod: 403 + yükseltme mesajı.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
public sealed class FreightController(IFreightModeAccess access, FeedStatus feeds) : Controller
{
    [HttpGet("/Deniz")]
    public Task<IActionResult> Sea(CancellationToken ct) => ScreenAsync(TransportModes.Sea, ct);

    [HttpGet("/Hava")]
    public Task<IActionResult> Air(CancellationToken ct) => ScreenAsync(TransportModes.Air, ct);

    [HttpGet("/Demiryolu")]
    public Task<IActionResult> Rail(CancellationToken ct) => ScreenAsync(TransportModes.Rail, ct);

    private async Task<IActionResult> ScreenAsync(string mode, CancellationToken ct)
    {
        var state = feeds.Get(mode);
        var canMark = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Dispatcher);
        ViewData["Mode"] = mode;
        if (!await access.CanAccessAsync(User, mode, ct))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("Upgrade", new FreightScreenViewModel(mode, TransportModes.Label(mode), feeds.Badge(mode), state.Degraded, false,
                FeatureGate.UpgradeMessage(Features.ForMode(mode))));
        }
        return View("Screen", new FreightScreenViewModel(mode, TransportModes.Label(mode), feeds.Badge(mode), state.Degraded, canMark));
    }
}
