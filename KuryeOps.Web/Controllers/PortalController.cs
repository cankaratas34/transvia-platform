using KuryeOps.Web.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Müşteri portalı. Şimdilik yer tutucu; içerik sonraki görevde.</summary>
[Authorize(Roles = Roles.Customer + "," + Roles.Admin)]
public class PortalController : Controller
{
    public IActionResult Index() => View();
}
