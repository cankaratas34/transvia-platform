using KuryeOps.Web.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Kurye mobil ekranı. Şimdilik yer tutucu; içerik sonraki görevde.</summary>
[Authorize(Roles = Roles.Courier + "," + Roles.Admin)]
public class CourierController : Controller
{
    public IActionResult Index() => View();
}
