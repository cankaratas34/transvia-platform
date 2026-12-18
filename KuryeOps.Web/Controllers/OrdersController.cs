using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Firma paneli: sipariş listesi, detay, aşama düğmeleri ve elle kurye atama.
/// Mağaza personeli yalnızca kendi mağazasının siparişlerini görür; başkasınınki 404'tür.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
public sealed class OrdersController(OrderPanelService panel, ITrackingLinks links, KuryeOps.Web.Services.Reschedule.IRescheduleService reschedules) : Controller
{
    private PanelScope Scope => PanelScope.For(User)!;
    /// <summary>Olay kaydındaki "yapan": çizelgede okunabilsin diye kullanıcı adı (e-posta).</summary>
    private string UserId => User.Identity?.Name ?? User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "panel";

    [HttpGet]
    public async Task<IActionResult> Index(string? filter, CancellationToken ct)
    {
        var orders = await panel.ListAsync(Scope, filter, ct);
        var options = new (string Value, string Text)[]
        {
            ("", "Tümü"), (OrderPanelService.WaitingFilter, "Atama bekliyor"),
            (DeliveryStatuses.Created, DeliveryStatuses.DisplayName(DeliveryStatuses.Created)),
            (DeliveryStatuses.Preparing, DeliveryStatuses.DisplayName(DeliveryStatuses.Preparing)),
            (DeliveryStatuses.Packed, DeliveryStatuses.DisplayName(DeliveryStatuses.Packed)),
            (DeliveryStatuses.Assigned, DeliveryStatuses.DisplayName(DeliveryStatuses.Assigned)),
            (DeliveryStatuses.OnTheWay, DeliveryStatuses.DisplayName(DeliveryStatuses.OnTheWay)),
            (DeliveryStatuses.Delivered, DeliveryStatuses.DisplayName(DeliveryStatuses.Delivered)),
            (DeliveryStatuses.Failed, DeliveryStatuses.DisplayName(DeliveryStatuses.Failed))
        };
        return View(new OrdersIndexViewModel
        {
            Orders = orders,
            Filter = filter,
            ShowMerchant = Scope.MerchantId is null,
            Filters = options.Select(o => new SelectListItem(o.Text, o.Value, o.Value == (filter ?? ""))).ToList()
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var detail = await panel.DetailAsync(Scope, id, ct);
        if (detail is null) return NotFound();
        ViewData["Reschedules"] = await reschedules.ForOrderAsync(id, KuryeOps.Web.Services.Reschedule.RescheduleActor.For(User), ct);
        return View(new OrderDetailsViewModel { Detail = detail, TrackingUrl = links.For(detail.TrackingToken) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Advance(int id, AdvanceInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Flash(id, "Hedef aşama seçilmedi.", ok: false);
        var result = await panel.AdvanceAsync(Scope, id, input.ToStatus, UserId, ct);
        if (result is null) return NotFound();
        return Respond(id, result, $"Sipariş \"{DeliveryStatuses.DisplayName(input.ToStatus)}\" aşamasına geçti.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher)]
    public async Task<IActionResult> Assign(int id, AssignInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Flash(id, "Kurye seçin.", ok: false);
        var result = await panel.AssignAsync(Scope, id, input.CourierId!.Value, UserId, ct);
        if (result is null) return NotFound();
        return Respond(id, result, "Kurye atandı.");
    }

    /// <summary>
    /// Form gönderimi PRG ile sayfaya döner; çakışmada (aynı anda başkası değiştirdi, aşama uygun değil)
    /// 409 ile Türkçe uyarı gösterilir. fetch ile çağrılırsa JSON döner.
    /// </summary>
    private IActionResult Respond(int id, TransitionResult result, string success)
    {
        var wantsJson = Request.Headers.Accept.ToString().Contains("application/json");
        if (wantsJson)
        {
            // Yetki hatası 403; diğer her ret (aşama uygun değil, aynı anda değişti) 409: istemcinin gördüğü durum eskimiştir.
            return result.Ok ? Ok(new { ok = true, status = result.NewStatusCode })
                : result.Error == OrderStateMachine.Forbidden ? StatusCode(StatusCodes.Status403Forbidden, new { ok = false, error = result.Error })
                : Conflict(new { ok = false, error = result.Error });
        }
        return Flash(id, result.Ok ? success : result.Error ?? "İşlem yapılamadı.", result.Ok, conflict: result.Error != OrderStateMachine.Forbidden);
    }

    private IActionResult Flash(int id, string message, bool ok, bool conflict = false)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = ok ? "ok" : conflict ? "warn" : "bad";
        return RedirectToAction(nameof(Details), new { id });
    }
}
