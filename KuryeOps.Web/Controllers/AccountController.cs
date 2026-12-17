using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Identity;
using KuryeOps.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

public class AccountController(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    ILogger<AccountController> logger) : Controller
{
    private const string InvalidLogin = "E-posta adresi ya da parola hatalı.";

    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(RoleRoutes.AfterLogin(CurrentRoles()));

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, InvalidLogin);
            return View(model);
        }

        var result = await signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            logger.LogWarning("Hesap kilitlendi: {UserId}", user.Id);
            ModelState.AddModelError(string.Empty, "Çok sayıda hatalı deneme yapıldı. Hesap 5 dakika kilitlendi.");
            return View(model);
        }
        if (result.IsNotAllowed)
        {
            ModelState.AddModelError(string.Empty, "Bu hesabın girişine izin verilmiyor.");
            return View(model);
        }
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, InvalidLogin);
            return View(model);
        }

        // Pasif kullanıcı doğru parolayla bile giremez. Kontrol parola doğrulandıktan sonra yapılır
        // ki hangi hesabın pasif olduğu dışarıdan anlaşılmasın.
        if (!user.IsActive)
        {
            await signInManager.SignOutAsync();
            ModelState.AddModelError(string.Empty, "Hesabınız pasif durumda. Yöneticiyle iletişime geçin.");
            return View(model);
        }

        if (!string.IsNullOrEmpty(model.ReturnUrl) && model.ReturnUrl != "/" && Url.IsLocalUrl(model.ReturnUrl))
            return LocalRedirect(model.ReturnUrl);

        return Redirect(RoleRoutes.AfterLogin(await userManager.GetRolesAsync(user)));
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    /// <summary>Yetkisiz rolün yönlendirildiği sayfa; durum kodu 403 (tarayıcı Türkçe sayfayı görür, istemciler reddi anlar).</summary>
    [HttpGet, AllowAnonymous]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private IEnumerable<string> CurrentRoles() =>
        User.FindAll(ClaimTypes.Role).Select(c => c.Value);
}
