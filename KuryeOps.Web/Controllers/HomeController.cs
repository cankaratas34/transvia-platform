using System.Diagnostics;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

public class HomeController(ISiteText texts, IPlanService plans, IWebHostEnvironment env) : Controller
{
    /// <summary>Hero videoları (wwwroot/video). Dosyası olmayan klip atlanır; hiçbiri yoksa düz lacivert zemin.</summary>
    public static readonly string[] Clips = ["gemi", "ucak", "tren", "kamyon"];

    /// <summary>Kök adres: herkese açık açılış sitesi (Transvia). Girişli kullanıcı sağ üstte "Hesabım"ı görür.</summary>
    [AllowAnonymous]
    [HttpGet("/"), HttpGet("/Home"), HttpGet("/Home/Index")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await LandingAsync(null, false, null, null, ct));

    internal async Task<LandingViewModel> LandingAsync(string? trackingNo, bool notFound, QuoteInput? quote,
        IReadOnlyDictionary<string, string>? quoteErrors, CancellationToken ct) =>
        await Landing(HttpContext, texts, plans, env, trackingNo, notFound, quote, quoteErrors, ct);

    internal static async Task<LandingViewModel> Landing(HttpContext http, ISiteText texts, IPlanService plans, IWebHostEnvironment env,
        string? trackingNo, bool notFound, QuoteInput? quote, IReadOnlyDictionary<string, string>? quoteErrors, CancellationToken ct)
    {
        var text = texts.For(SiteLanguage.Current(http));
        var web = env.WebRootPath;
        var clips = Clips.Where(c => web is null || System.IO.File.Exists(Path.Combine(web, "video", c + ".mp4"))).ToList();
        return new LandingViewModel
        {
            Text = text, Plans = PlanTableBuilder.Build(text, await plans.AllAsync(ct)), HeroClips = clips,
            TrackingNo = trackingNo, TrackingNotFound = notFound, Quote = quote ?? new QuoteInput(),
            QuoteErrors = quoteErrors ?? new Dictionary<string, string>(),
            AccountUrl = http.User.Identity?.IsAuthenticated == true ? RoleRoutes.Account : null
        };
    }

    /// <summary>Gövdesiz hata kodları için sayfa (UseStatusCodePagesWithReExecute).</summary>
    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int code)
    {
        ViewData["Code"] = code;
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
