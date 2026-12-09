using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Sektör profilini seçer ve çereze yazar. Sadece görünümü (renk, terimler, harita katmanı) değiştirir.</summary>
/// Seçici yalnızca girişli düzende görünür; girişsiz istek giriş sayfasına yönlenir.
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff + "," + Roles.Customer)]
public class SectorController(ISectorProfileService profiles) : Controller
{
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Select(SectorSelectViewModel model)
    {
        var active = await profiles.GetActiveAsync(HttpContext.RequestAborted);
        if (ModelState.IsValid && active.Any(p => string.Equals(p.Code, model.Code, StringComparison.OrdinalIgnoreCase)))
        {
            Response.Cookies.Append(CookieNames.Sector, model.Code.ToLowerInvariant(), new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = TimeSpan.FromDays(365)
            });
        }

        return !string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)
            ? LocalRedirect(model.ReturnUrl)
            : RedirectToAction("Index", "Home");
    }
}
