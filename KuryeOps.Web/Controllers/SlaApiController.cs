using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Sla;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Üst menüdeki SLA rozeti: açık SLA olayı sayısı (5 sn'de bir okunur).</summary>
[ApiController]
[Route("api/sla")]
[Authorize(Roles = Roles.Operations)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SlaApiController(SlaMonitor monitor) : ControllerBase
{
    [HttpGet("open-count")]
    public async Task<IActionResult> OpenCount(CancellationToken ct) => Ok(new { count = await monitor.OpenCountAsync(ct) });
}
