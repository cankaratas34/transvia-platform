using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Reschedule;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Teslimatı yeniden planlama talepleri (panel): Admin/Dispatcher hepsi, firma kullanıcısı yalnızca kendi firması.</summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
[Route("YenidenPlanlama")]
public sealed class RescheduleAdminController(IRescheduleService service) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? status, CancellationToken ct)
    {
        ViewData["Status"] = status;
        return View(await service.ListAsync(RescheduleActor.For(User), status is "Pending" or "Approved" or "Rejected" ? status : null, ct));
    }

    [HttpPost("{id:int}/onayla"), ValidateAntiForgeryToken]
    public Task<IActionResult> Approve(int id, CancellationToken ct) => DecideAsync(id, true, null, ct);

    [HttpPost("{id:int}/reddet"), ValidateAntiForgeryToken]
    public Task<IActionResult> Reject(int id, [FromForm] string? reason, CancellationToken ct) => DecideAsync(id, false, reason, ct);

    private async Task<IActionResult> DecideAsync(int id, bool approve, string? reason, CancellationToken ct)
    {
        switch (await service.DecideAsync(id, approve, reason, RescheduleActor.For(User), ct))
        {
            case RescheduleDecision.NotFound: return NotFound();
            case RescheduleDecision.AlreadyDecided: TempData["Flash"] = "Bu talep daha önce yanıtlanmış."; break;
            case RescheduleDecision.InvalidReason: TempData["Flash"] = $"Ret nedeni en fazla {RescheduleRules.RejectReasonMax} karakter olabilir."; break;
            default: TempData["Flash"] = approve ? "Talep onaylandı, teslimat zamanı güncellendi." : "Talep reddedildi."; break;
        }
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } back && Url.IsLocalUrl(new Uri(back).PathAndQuery)
            ? new Uri(back).PathAndQuery : "/YenidenPlanlama");
    }
}
