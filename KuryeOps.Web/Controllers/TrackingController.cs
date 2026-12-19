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
public sealed class TrackingController(ITrackingService tracking, IShipmentTracking shipments,
    KuryeOps.Web.Services.Cargo.ICargoService cargo, KuryeOps.Web.Services.Reschedule.IRescheduleService reschedules,
    KuryeOps.Web.Services.Site.ITrackingLookup lookup) : Controller
{
    private string Lang => KuryeOps.Web.Services.Site.SiteLanguage.Current(HttpContext);

    [HttpGet("{token}")]
    public async Task<IActionResult> Index(string token, CancellationToken ct)
    {
        Protect();
        // Yemek siparişi müşterinin bildiği numarayla da açılır: /t/YM-70004 → bağlı siparişin takip sayfası.
        if (token.StartsWith("YM-", StringComparison.OrdinalIgnoreCase))
        {
            if (await lookup.FindTokenAsync(token, ct) is { } found) return Redirect("/t/" + Uri.EscapeDataString(found));
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View((TrackingViewModel?)null);
        }
        var model = await tracking.GetAsync(token, ct, lang: Lang);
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
        // Yemek siparişinde yeniden planlama yoktur (bağlantı da gösterilmez).
        if (model is { IsFood: false }) ViewData["Reschedule"] = await reschedules.LatestForTokenAsync(token, ct);
        return View(model);
    }

    /// <summary>Sayfanın 5 sn'de bir çektiği veri. route=true ise kuryeden adrese rota da döner.</summary>
    [HttpGet("{token}/data")]
    [EnableRateLimiting(HttpPipeline.TrackingPolicy)]
    public async Task<IActionResult> Data(string token, bool route, CancellationToken ct)
    {
        Protect();
        var model = await tracking.GetAsync(token, ct, includeRoute: route, lang: Lang);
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
