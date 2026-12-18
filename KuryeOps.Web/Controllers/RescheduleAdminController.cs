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
            case RescheduleDecision.AlreadyDecided: TempData["Flash"] = "Bu talep zaten sonuçlanmış."; break;
            case RescheduleDecision.InvalidReason: TempData["Flash"] = $"Ret nedeni en fazla {RescheduleRules.RejectReasonMax} karakter olabilir."; break;
            case RescheduleDecision.OrderClosed: TempData["Flash"] = "Sipariş teslim edilmiş, iptal ya da iade edilmiş; talep onaylanamaz. Reddedebilirsiniz."; break;
            case RescheduleDecision.Expired: TempData["Flash"] = "İstenen teslimat aralığı geçti; talep onaylanamaz. Reddedebilirsiniz."; break;
            default: TempData["Flash"] = approve ? "Talep onaylandı, teslimat zamanı güncellendi." : "Talep reddedildi."; break;
        }
        return Redirect(ReturnPath(Request.Headers.Referer.ToString(), Request.Host.Host, Url));
    }

    /// <summary>
    /// Geri dönülecek yerel adres: göreli yerel yol ya da bu sunucunun mutlak adresi. Bozuk, başka sunucuya ait ya da
    /// "//" ile başlayan Referer'da güvenli varsayılan (liste). Hiçbir girdide hata atmaz.
    /// </summary>
    internal static string ReturnPath(string? referer, string host, IUrlHelper url)
    {
        const string fallback = "/YenidenPlanlama";
        if (string.IsNullOrWhiteSpace(referer)) return fallback;
        if (url.IsLocalUrl(referer)) return referer;
        return Uri.TryCreate(referer, UriKind.Absolute, out var abs)
               && abs.Scheme is "http" or "https"
               && string.Equals(abs.Host, host, StringComparison.OrdinalIgnoreCase)
               && url.IsLocalUrl(abs.PathAndQuery)
            ? abs.PathAndQuery : fallback;
    }
}
