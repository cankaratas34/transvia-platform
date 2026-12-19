using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Couriers;
using KuryeOps.Web.Services.Food;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Kurye mobil ekranı: bana atanmış teslimatlar ve tek dokunuşla aşama. Kendi düzenini (_CourierLayout) kullanır.
/// Başka kuryenin teslimatı her işlemde 404 döner (varlığı sızdırılmaz).
/// </summary>
[Authorize(Roles = Roles.Courier + "," + Roles.Admin)]
[Route("Courier")]
public sealed class CourierController(ICourierWorkService work, IRoutePlanner planner, KuryeOps.Web.Services.Site.IPanelText text) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    /// <summary>Yemek kuryesinde "Konumumu paylaş" gizlenir (sunucu da konumu yok sayar).</summary>
    public const string HideShareLocation = "HideShareLocation";

    public override async Task OnActionExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context,
        Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
    {
        ViewData[HideShareLocation] = await work.IsFoodCourierAsync(UserId, HttpContext.RequestAborted);
        await next();
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var list = await work.ListMineAsync(UserId, ct);
        // 2+ aktif teslimatta durak sırası her açılışta güncel konuma göre yeniden planlanır (RoutePlans/RouteStops).
        var plan = list.Count >= 2 ? await planner.PlanForUserAsync(UserId, ct) : null;
        // Admin'in kurye kaydı olmaz; ekranı görebilir ama listesi boştur.
        return View(new CourierHomeViewModel(User.IsInRole(Roles.Courier), list, plan));
    }

    [HttpGet("Delivery/{id:int}")]
    public async Task<IActionResult> Delivery(int id, CancellationToken ct)
    {
        var model = await work.GetMineAsync(UserId, id, ct);
        return model is null ? NotFound() : View(model);
    }

    [HttpPost("Delivery/{id:int}/Advance"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Advance(int id, CourierAdvanceInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Flash(id, ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage, "bad");

        var result = await work.AdvanceAsync(UserId, id, input.ToStatus!, input.FailureReasonId, input.Note, ct);
        if (!result.Ok && result.Error == CourierWorkService.NotFound) return NotFound();
        if (!result.Ok) return Flash(id, result.Error ?? "İşlem yapılamadı.", "bad");

        // Yemek siparişinde numara YM-, metin yemek dilinde ("YM-80406: Siparişi aldı."); kargo siparişi değişmez.
        var status = result.NewStatusCode ?? input.ToStatus!;
        var no = Request.Form["OrderNo"].ToString();
        if (Request.Form["Kind"] == "food")
        {
            var tx = text.For(HttpContext);
            TempData["Flash"] = tx.F("food.courier.flash", no, FoodDisplay.StatusLabel(tx, status));
        }
        else TempData["Flash"] = $"{(no.Length > 0 ? no + ": " : "")}{DeliveryStatuses.DisplayName(status)}.";
        TempData["FlashKind"] = result.NewStatusCode == DeliveryStatuses.Failed ? "warn" : "ok";
        return result.NewStatusCode is DeliveryStatuses.Delivered or DeliveryStatuses.Failed
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Delivery), new { id });
    }

    private RedirectToActionResult Flash(int id, string message, string kind)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = kind;
        return RedirectToAction(nameof(Delivery), new { id });
    }
}
