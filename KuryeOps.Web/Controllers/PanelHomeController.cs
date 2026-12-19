using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Home;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Panelin ilk sayfası (/Panel): karşılama, KPI şeridi, mod kartları, dikkat gerekenler, paket kullanımı, son hareketler, hava durumu.
/// Girişten sonra, logodan ve mod ekranlarındaki "Ana panele dön" bağlantısından buraya gelinir.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff + "," + Roles.SeaOperator + "," + Roles.AirOperator + ","
                   + Roles.RailOperator + "," + Roles.CargoOperator)]
public sealed class PanelHomeController(PanelHomeService home, IModeAccess modes, KuryeOps.Web.Services.Food.IFoodAccess food) : Controller
{
    public const string Path = "/Panel";

    [HttpGet("/Panel")]
    public async Task<IActionResult> Index(string? hareket, CancellationToken ct)
    {
        var scope = PanelScope.For(User)!;
        var allowed = await modes.AllowedAsync(User, ct);
        var foodOn = await food.CanUseAsync(User, ct);
        var model = await home.BuildAsync(scope.MerchantId, allowed, hareket, ct, foodOn);
        ViewData["FeedMode"] = (OpsModes.IsValid(hareket) && allowed.Contains(hareket!)) || (foodOn && hareket == PanelHomeService.FoodMode) ? hareket : null;
        return View("~/Views/PanelHome/Index.cshtml", model);
    }
}
