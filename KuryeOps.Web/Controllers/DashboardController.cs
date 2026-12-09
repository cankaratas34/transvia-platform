using KuryeOps.Web.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Operasyon haritası. Sayfa Razor ile gelir, veriler /api/dashboard uçlarından okunur.</summary>
[Authorize(Roles = Roles.Operations)]
public class DashboardController : Controller
{
    public IActionResult Index() => View();
}
