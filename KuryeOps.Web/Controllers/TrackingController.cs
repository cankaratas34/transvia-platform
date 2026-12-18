using KuryeOps.Web.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using KuryeOps.Web.Services.Tracking;
using KuryeOps.Web.Services.Freight;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Müşterinin giriş yapmadan kullandığı takip sayfası. Bozuk, bilinmeyen ya da başka biçimde geçersiz
/// her token aynı 404 sayfasını alır. Sayfa arama motorlarına kapalıdır ve önbelleğe alınmaz.
/// </summary>
[AllowAnonymous]
[Route("t")]
public sealed class TrackingController(ITrackingService tracking, IRatingService ratings, IShipmentTracking shipments,
    KuryeOps.Web.Services.Cargo.ICargoService cargo, KuryeOps.Web.Services.Reschedule.IRescheduleService reschedules) : Controller
{
    [HttpGet("{token}")]
    public async Task<IActionResult> Index(string token, CancellationToken ct)
    {
        Protect();
        var model = await tracking.GetAsync(token, ct);
        if (model is null && await ShipmentAsync(token, ct) is { } shipment)
        {
            ViewData["Token"] = token;
            ViewData["Mode"] = shipment.Mode;
            ViewData["Badge"] = shipment.Badge;
            ViewData["PublicTracking"] = true;
            return View("Shipment", shipment);
        }
        if (model is null && await cargo.TrackAsync(token, ct) is { } parcel)
            return View("Cargo", parcel);
        if (model is null) Response.StatusCode = StatusCodes.Status404NotFound;
        ViewData["Token"] = model is null ? null : token;
        if (model is not null) ViewData["Rating"] = await ratings.StateAsync(token, ct);
        if (model is not null) ViewData["Reschedule"] = await reschedules.LatestForTokenAsync(token, ct);
        return View(model);
    }

    /// <summary>Teslimden sonra bir kez puan (1-5) ve isteğe bağlı yorum. Sonuç, yenilemede tekrar gönderilmesin diye yönlendirmeyle gösterilir.</summary>
    [HttpPost("{token}/puan"), ValidateAntiForgeryToken]
    [EnableRateLimiting(HttpPipeline.TrackingPolicy)]
    public async Task<IActionResult> Rate(string token, [FromForm] int score, [FromForm] string? comment, CancellationToken ct)
    {
        Protect();
        var outcome = await ratings.RateAsync(token, score, comment, ct);
        if (outcome == RatingOutcome.NotFound) return NotFound();
        var code = outcome switch
        {
            RatingOutcome.Saved => "ok",
            RatingOutcome.AlreadyRated => "tekrar",
            RatingOutcome.NotDelivered => "erken",
            _ => "gecersiz"
        };
        return Redirect($"/t/{token}?puan={code}#puan");
    }

    /// <summary>Sayfanın 5 sn'de bir çektiği veri. route=true ise kuryeden adrese rota da döner.</summary>
    [HttpGet("{token}/data")]
    [EnableRateLimiting(HttpPipeline.TrackingPolicy)]
    public async Task<IActionResult> Data(string token, bool route, CancellationToken ct)
    {
        Protect();
        var model = await tracking.GetAsync(token, ct, includeRoute: route);
        if (model is null && await ShipmentAsync(token, ct) is { } shipment) return Json(shipment);
        if (model is null && await cargo.TrackAsync(token, ct) is { } parcel) return Json(parcel);
        return model is null
            ? Problem(title: "Takip bağlantısı bulunamadı", detail: "Bağlantı hatalı ya da artık geçerli değil.", statusCode: StatusCodes.Status404NotFound)
            : Json(model);
    }

    /// <summary>Sipariş değilse deniz/hava/demiryolu sevkiyatı; müşteriye yalnızca dar ShipmentTrackingView gider.</summary>
    private Task<ShipmentTrackingView?> ShipmentAsync(string token, CancellationToken ct) => shipments.GetAsync(token, ct);

    private void Protect()
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-store";
        // Token adreste olduğu için başka sitelere Referer ile gitmesin.
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
