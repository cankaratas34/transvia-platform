using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Reschedule;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Teslimatı yeniden planla (herkese açık): 1) takip numarası, 2) alıcı telefonunun son 4 hanesi, 3) yeni gün ve saat aralığı.
/// Doğrulama sonucu 15 dakikalık korumalı çerezde (yalnızca sipariş kimliği); çerez olmadan form açılmaz, gönderilmez.
/// </summary>
[AllowAnonymous]
[Route("yeniden-planla")]
public sealed class RescheduleController(IRescheduleService service, ISiteText texts, ISitePages pages, IDataProtectionProvider protection,
    TimeProvider clock) : Controller
{
    public const string CookieName = "Transvia.Reschedule";
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(15);
    private IDataProtector Protector => protection.CreateProtector("Reschedule.v1");

    private RescheduleViewModel Model(string step, string? number = null, string? error = null) => new()
    {
        Site = texts.For(SiteLanguage.Current(HttpContext)), Pages = pages.For(SiteLanguage.Current(HttpContext)),
        Clip = SitePageModes.ClipFor("kurye"), Step = step, Number = number, Error = error,
        Today = RescheduleRules.TodayIstanbul(clock)
    };

    private PagesContent.RescheduleText T => pages.For(SiteLanguage.Current(HttpContext)).Reschedule;

    [HttpGet("")]
    public IActionResult Index(string? no, string? form) =>
        View("Index", Model("number", no?.Trim(), form == PublicFormAntiforgeryAttribute.Expired ? T.FormExpired : null));

    [HttpPost("ara"), PublicFormAntiforgery("/yeniden-planla"), EnableRateLimiting(HttpPipeline.ReschedulePolicy)]
    public async Task<IActionResult> Find([FromForm] string? no, CancellationToken ct) =>
        await service.FindAsync(no, ct) switch
        {
            RescheduleLookup.Empty => View("Index", Model("number", null, T.NoRequired)),
            RescheduleLookup.NotEligible => View("Index", Model("number", no!.Trim(), T.NotEligible)),
            RescheduleLookup.Found => View("Index", Model("verify", no!.Trim().ToUpperInvariant())),
            _ => View("Index", Model("number", no?.Trim(), T.NotFound))
        };

    [HttpPost("dogrula"), PublicFormAntiforgery("/yeniden-planla"), EnableRateLimiting(HttpPipeline.ReschedulePolicy)]
    public async Task<IActionResult> Verify([FromForm] string? no, [FromForm] string? last4, CancellationToken ct)
    {
        var (result, ticket) = await service.VerifyAsync(no, last4, ct);
        switch (result)
        {
            case RescheduleLookup.Found:
                var expires = clock.GetUtcNow().Add(TicketLifetime);
                Response.Cookies.Append(CookieName, Protector.Protect($"{ticket!.OrderId}|{expires.UtcTicks}"), new CookieOptions
                {
                    HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Strict, Secure = Request.IsHttps, Path = "/yeniden-planla",
                    Expires = expires
                });
                return Redirect("/yeniden-planla/form");
            case RescheduleLookup.Empty: return View("Index", Model("number", null, T.NoRequired));
            case RescheduleLookup.NotEligible: return View("Index", Model("number", no?.Trim(), T.NotEligible));
            case RescheduleLookup.Locked: return View("Index", Model("verify", no?.Trim().ToUpperInvariant(), T.Locked));
            default: return View("Index", Model("verify", no?.Trim().ToUpperInvariant(), T.Mismatch));
        }
    }

    /// <summary>Korumalı çerezden doğrulanmış sipariş kimliği; yoksa, bozuksa ya da süresi geçtiyse null.</summary>
    private int? VerifiedOrderId()
    {
        if (Request.Cookies[CookieName] is not { Length: > 0 } raw) return null;
        try
        {
            var parts = Protector.Unprotect(raw).Split('|');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var id) || !long.TryParse(parts[1], out var ticks)) return null;
            return ticks > clock.GetUtcNow().UtcTicks ? id : null;
        }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    [HttpGet("form")]
    public IActionResult Form() => VerifiedOrderId() is null ? Redirect("/yeniden-planla") : View("Index", Model("form"));

    [HttpPost("gonder"), PublicFormAntiforgery("/yeniden-planla"), EnableRateLimiting(HttpPipeline.ReschedulePolicy)]
    public async Task<IActionResult> Submit([FromForm] DateOnly? date, [FromForm] string? window, [FromForm] string? reason,
        [FromForm] string? note, CancellationToken ct)
    {
        if (VerifiedOrderId() is not { } orderId) return Redirect("/yeniden-planla");
        var result = date is { } d ? await service.CreateAsync(orderId, d, window, reason, note, ct) : RescheduleCreateResult.InvalidDate;
        if (result == RescheduleCreateResult.Created)
        {
            Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/yeniden-planla" });
            var latest = await service.TrackingTokenAsync(orderId, ct);
            return View("Index", Model("done") with { TrackingToken = latest });
        }
        var error = result switch
        {
            RescheduleCreateResult.InvalidDate => T.InvalidDate,
            RescheduleCreateResult.InvalidWindow => T.InvalidWindow,
            RescheduleCreateResult.InvalidReason => T.InvalidReason,
            RescheduleCreateResult.AlreadyPending => T.AlreadyPending,
            _ => T.NotEligible
        };
        return View("Index", Model("form", error: error) with { Date = date, Window = window, Reason = reason, Note = note });
    }
}
