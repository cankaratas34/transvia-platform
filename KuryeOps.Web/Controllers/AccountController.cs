using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Models.Identity;
using KuryeOps.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

public class AccountController(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    KuryeOpsDbContext db,
    ILogger<AccountController> logger) : Controller
{
    private const string InvalidLogin = "E-posta adresi ya da parola hatalı.";

    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(RoleRoutes.HomeFor(CurrentRoles()));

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

        return Redirect(RoleRoutes.HomeFor(await userManager.GetRolesAsync(user)));
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect(RoleRoutes.HomeFor(CurrentRoles()));

        return View(new RegisterViewModel());
    }

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var email = model.Email.Trim();
        var existingCustomer = await db.Customers.FirstOrDefaultAsync(c => c.Email == email);
        if (existingCustomer?.UserId is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "Bu e-posta adresiyle kayıtlı bir müşteri hesabı zaten var.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = model.FullName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim()
        };

        var created = await userManager.CreateAsync(user, model.Password);
        if (!created.Succeeded)
        {
            // Model düzeyinde eklenir ki parola kurallarının hepsi özet listesinde birlikte görünsün.
            foreach (var e in created.Errors)
                ModelState.AddModelError(string.Empty, e.Description);
            return View(model);
        }

        // Identity ve alan şeması ayrı DbContext'lerde; ikinci adım başarısız olursa ilk adım geri alınır.
        try
        {
            var roleResult = await userManager.AddToRoleAsync(user, Roles.Customer);
            if (!roleResult.Succeeded)
                throw new InvalidOperationException(string.Join("; ", roleResult.Errors.Select(e => e.Description)));

            if (existingCustomer is not null)
            {
                // Kaydı daha önce operasyon tarafından açılmış müşteri: hesabı mevcut kayda bağla.
                existingCustomer.UserId = user.Id;
            }
            else
            {
                db.Customers.Add(new Customer
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = email,
                    Phone = user.PhoneNumber,
                    CustomerType = "Individual"
                });
            }
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            logger.LogError(ex, "Müşteri kaydı tamamlanamadı, Identity kullanıcısı geri alınıyor: {Email}", email);
            await userManager.DeleteAsync(user);
            ModelState.AddModelError(string.Empty, "Kayıt tamamlanamadı. Lütfen biraz sonra tekrar deneyin.");
            return View(model);
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return Redirect(RoleRoutes.Portal);
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, AllowAnonymous]
    public IActionResult AccessDenied() => View();

    private IEnumerable<string> CurrentRoles() =>
        User.FindAll(ClaimTypes.Role).Select(c => c.Value);
}
