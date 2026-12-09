using System.Diagnostics;
using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

public class HomeController : Controller
{
    /// <summary>Kök adres: girişliyse rolünün sayfasına, değilse giriş sayfasına yönlendirir.</summary>
    [AllowAnonymous]
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated != true)
            return RedirectToAction("Login", "Account");

        return Redirect(RoleRoutes.HomeFor(User.FindAll(ClaimTypes.Role).Select(c => c.Value)));
    }

    /// <summary>Gövdesiz hata kodları için sayfa (UseStatusCodePagesWithReExecute).</summary>
    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int code)
    {
        ViewData["Code"] = code;
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
