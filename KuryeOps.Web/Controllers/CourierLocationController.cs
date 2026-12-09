using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Couriers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Kurye tarayıcısının konum bildirimi (10 sn'de bir). Oturum çerezi ile; .NET 10'da cookie şeması [ApiController]
/// uç noktasında giriş sayfasına yönlendirmez, 401/403 döner. Gövde yalnızca JSON kabul edilir (form ile siteler arası istek 415).
/// </summary>
[ApiController]
[Route("api/courier/location")]
[Authorize(Roles = Roles.Courier)]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(KuryeOps.Web.Infrastructure.HttpPipeline.CourierLocationPolicy)]
public sealed class CourierLocationController(ICourierWorkService work) : ControllerBase
{
    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Post(CourierLocationInput input, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        if (!await work.ReportLocationAsync(userId, input.Lat!.Value, input.Lng!.Value, ct))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Kaynak bulunamadı", detail: "Bu hesaba bağlı kurye kaydı yok.");
        return NoContent();
    }
}
