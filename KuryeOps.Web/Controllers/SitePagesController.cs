using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Herkese açık ayrı sayfalar: hizmetlere genel bakış, beş hizmet sayfası, gönderi takibi, paketler, destek.
/// Üst menüden yeni sekmede açılır; içerik Resources/Site/pages.{tr|en}.json'dan.
/// </summary>
[AllowAnonymous]
public sealed class SitePagesController(ISiteText texts, ISitePages pages, IPlanService plans) : Controller
{
    private SitePageViewModel Model(string? mode = null, PlanTable? planTable = null)
    {
        var lang = SiteLanguage.Current(HttpContext);
        return new SitePageViewModel
        {
            Site = texts.For(lang), Pages = pages.For(lang), Clip = SitePageModes.ClipFor(mode), Mode = mode, Plans = planTable
        };
    }

    [HttpGet("/hizmetler")]
    public IActionResult Services() => View(Model());

    [HttpGet("/hizmetler/{mode}")]
    public IActionResult Service(string mode)
    {
        if (!SitePageModes.Slugs.Contains(mode)) return NotFound();
        return View(Model(mode));
    }

    [HttpGet("/gonderi-takibi")]
    public IActionResult Tracking() => View(Model());

    /// <summary>?plan=growth ile gelinirse teklif formunda o paket seçili gelir.</summary>
    [HttpGet("/paketler")]
    public async Task<IActionResult> Plans(string? plan, CancellationToken ct) =>
        View(await PlansModelAsync(HttpContext, texts, pages, plans, new QuoteInput { Plan = plan, Source = "paketler" }, null, ct));

    internal static async Task<SitePageViewModel> PlansModelAsync(HttpContext http, ISiteText texts, ISitePages pages, IPlanService plans,
        QuoteInput quote, IReadOnlyDictionary<string, string>? errors, CancellationToken ct)
    {
        var lang = SiteLanguage.Current(http);
        return new SitePageViewModel
        {
            Site = texts.For(lang), Pages = pages.For(lang), Clip = SitePageModes.ClipFor(null),
            Plans = PlanTableBuilder.Build(texts.For(lang), await plans.AllAsync(ct)),
            Quote = quote with { Source = "paketler" }, QuoteErrors = errors ?? new Dictionary<string, string>()
        };
    }

    [HttpGet("/destek")]
    public IActionResult Support() => View(Model());
}
