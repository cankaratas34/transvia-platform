using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KuryeOps.Web.Controllers;

/// <summary>Açılış sitesinin herkese açık uçları: dil seçimi, takip kutusu, kurumsal teklif formu.</summary>
[AllowAnonymous]
public sealed class SiteController(ISiteText texts, IPlanService plans, IWebHostEnvironment env, ITrackingLookup lookup, IQuoteService quotes, ISitePages pages)
    : Controller
{
    /// <summary>
    /// Dil değiştirme kaldırıldı (uygulama yalnızca Türkçe). Eski bağlantılar ve yer imleri bozulmasın diye uç nokta durur ama
    /// hiçbir şeyi değiştirmez: dil çerezi yazılmaz, varsa eski çerez silinir, yalnızca yerel adrese geri döner (açık yönlendirme yok).
    /// </summary>
    [HttpGet("/dil/{lang}")]
    public IActionResult Language(string lang, string? r)
    {
        if (Request.Cookies.ContainsKey(SiteLanguage.CookieName)) Response.Cookies.Delete(SiteLanguage.CookieName);
        return Redirect(!string.IsNullOrEmpty(r) && Url.IsLocalUrl(r) ? r : "/");
    }

    /// <summary>Takip kutusu: numara bulunursa /t/{token}; bulunamazsa açılış sayfası "Bu numara ile gönderi bulunamadı" ile.</summary>
    [HttpGet("/t"), EnableRateLimiting(HttpPipeline.LookupPolicy)]
    public async Task<IActionResult> Lookup(string? no, CancellationToken ct)
    {
        if (await lookup.FindTokenAsync(no, ct) is { } token) return Redirect("/t/" + Uri.EscapeDataString(token));
        var model = await HomeController.Landing(HttpContext, texts, plans, env, no?.Trim() is { Length: <= TrackingLookup.MaxLength } n ? n : null, true, null, null, ct);
        return View("~/Views/Home/Index.cshtml", model);
    }

    /// <summary>Kurumsal teklif formu: CSRF, bal küpü (Website), istemci başına hız sınırı.</summary>
    [HttpPost("/Teklif"), ValidateAntiForgeryToken, EnableRateLimiting(HttpPipeline.QuotePolicy)]
    public async Task<IActionResult> Quote([FromForm] QuoteInput input, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(input.Website)) return Redirect("/Teklif/Tesekkurler");   // bota başarı gibi görünür, kaydedilmez
        var errors = await quotes.CreateAsync(input, SiteLanguage.Current(HttpContext), ct);
        if (errors.Count == 0) return Redirect("/Teklif/Tesekkurler");
        if (input.Source == "paketler")
            return View("~/Views/SitePages/Plans.cshtml", await SitePagesController.PlansModelAsync(HttpContext, texts, pages, plans, input, errors, ct));
        var model = await HomeController.Landing(HttpContext, texts, plans, env, null, false, input, errors, ct);
        return View("~/Views/Home/Index.cshtml", model);
    }

    [HttpGet("/Teklif/Tesekkurler")]
    public IActionResult Thanks() => View(texts.For(SiteLanguage.Current(HttpContext)));
}
