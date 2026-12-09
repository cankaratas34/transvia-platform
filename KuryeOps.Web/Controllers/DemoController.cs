using KuryeOps.Web.Constants;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Demo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Sunum yardımcıları. Yalnızca Development ortamında ve Admin için vardır.</summary>
[DevelopmentOnly]
[Authorize(Roles = Roles.Admin)]
public class DemoController(DemoDataService demo, IWebHostEnvironment env) : Controller
{
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Refresh(string? returnUrl, CancellationToken ct)
    {
        if (!env.IsDevelopment()) return NotFound();

        await demo.RefreshAsync(ct);
        TempData["Flash"] = "Örnek veri şimdiki saate göre yenilendi.";
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Index", "Dashboard");
    }
}
