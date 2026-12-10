using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.MerchantPortal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

public sealed class MyKeyInput
{
    [Required(ErrorMessage = "Anahtara bir ad verin.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Ad {2} ile {1} karakter arasında olmalı.")]
    [Display(Name = "Anahtar adı")]
    public string Name { get; set; } = "";

    /// <summary>Seçilen kapsamlar; hiçbiri seçilmezse tüm kapsamlar verilir.</summary>
    public List<string> Scopes { get; set; } = [.. KuryeOps.Web.Services.Api.ApiScopes.All];
}

public sealed class MyWebhookInput
{
    [Required(ErrorMessage = "Webhook adresi zorunludur.")]
    [StringLength(300, ErrorMessage = "Adres en fazla {1} karakter olabilir.")]
    [Display(Name = "Adres")]
    public string Url { get; set; } = "";
}

public sealed class MyIntegrationViewModel
{
    public required MerchantPortalOverview Overview { get; init; }
    public MyKeyInput NewKey { get; init; } = new();
    public MyWebhookInput NewWebhook { get; init; } = new();
    public string? RevealTitle { get; init; }
    public string? RevealValue { get; init; }
    public string? RevealNote { get; init; }
}

/// <summary>
/// Mağaza personelinin self-servis entegrasyon ekranı. Mağaza kimliği yalnızca oturumdaki "merchant_id" talebinden alınır;
/// formdan gelmez. Başka mağazanın anahtarı, adresi ya da gönderimi 404.
/// </summary>
[Authorize(Roles = Roles.MerchantStaff)]
[Route("Entegrasyonum")]
public sealed class MyIntegrationController(IMerchantPortalService portal, IWebHostEnvironment env) : Controller
{
    private int? MerchantId => int.TryParse(User.FindFirst(AppClaims.MerchantId)?.Value, out var id) ? id : null;
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        MerchantId is { } m && await portal.OverviewAsync(m, ct) is { } o ? View(new MyIntegrationViewModel { Overview = o }) : Forbid();

    [HttpPost("anahtar"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateKey([Bind(Prefix = nameof(MyIntegrationViewModel.NewKey))] MyKeyInput input, CancellationToken ct)
    {
        if (MerchantId is not { } m) return Forbid();
        if (!ModelState.IsValid) return await Page(m, ct, newKey: input);
        var (_, raw) = await portal.CreateKeyAsync(m, input.Name, input.Scopes, ct, UserId);
        NoStore();
        return await Page(m, ct, revealTitle: "Yeni API anahtarı", revealValue: raw,
            revealNote: "Anahtarı şimdi kopyalayıp sunucunuzun gizli ayarlarına koyun. Bu sayfadan çıkınca bir daha gösterilmez; KuryeOps yalnızca özetini saklar.");
    }

    [HttpPost("anahtar/{id:int}/iptal"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateKey(int id, CancellationToken ct)
    {
        if (MerchantId is not { } m) return Forbid();
        if (!await portal.DeactivateKeyAsync(m, id, ct, UserId)) return NotFound();
        return Flash("Anahtar iptal edildi. Bu anahtarla gelen istekler artık 401 alır.");
    }

    [HttpPost("webhook"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AddWebhook([Bind(Prefix = nameof(MyIntegrationViewModel.NewWebhook))] MyWebhookInput input, CancellationToken ct)
    {
        if (MerchantId is not { } m) return Forbid();
        if (ModelState.IsValid)
        {
            var result = await portal.AddWebhookAsync(m, input.Url, ct, env.IsDevelopment(), UserId);
            if (result.Ok)
            {
                NoStore();
                return await Page(m, ct, revealTitle: "Webhook imza sırrı", revealValue: result.Secret,
                    revealNote: "Gelen isteklerin X-KuryeOps-Signature başlığını bu sırla doğrulayın (örnekler API belgesinde). Bir daha gösterilmez.");
            }
            ModelState.AddModelError("NewWebhook.Url", result.Error!);
        }
        return await Page(m, ct, newWebhook: input);
    }

    [HttpPost("webhook/{id:int}/kapat"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateWebhook(int id, CancellationToken ct)
    {
        if (MerchantId is not { } m) return Forbid();
        if (!await portal.DeactivateWebhookAsync(m, id, ct, UserId)) return NotFound();
        return Flash("Webhook adresi kapatıldı; bekleyen gönderimler denenmeyecek.");
    }

    [HttpPost("gonderim/{id:long}/yeniden"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Resend(long id, CancellationToken ct)
    {
        if (MerchantId is not { } m) return Forbid();
        if (!await portal.ResendAsync(m, id, ct, UserId)) return NotFound();
        return Flash("Gönderim yeniden kuyruğa alındı (aynı eventId). Birkaç saniye içinde denenecek.");
    }

    [HttpPost("test"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SendTest(CancellationToken ct)
    {
        if (MerchantId is not { } m) return Forbid();
        var count = await portal.SendTestEventAsync(m, ct, UserId);
        return count == 0
            ? Flash("Aktif webhook adresi yok; önce bir adres ekleyin.", ok: false)
            : Flash($"İmzalı test olayı (order.test) {count} adrese kuyruğa alındı. Sonucu aşağıdaki geçmişte görebilirsiniz.");
    }

    private async Task<IActionResult> Page(int merchantId, CancellationToken ct, MyKeyInput? newKey = null, MyWebhookInput? newWebhook = null,
        string? revealTitle = null, string? revealValue = null, string? revealNote = null)
    {
        var overview = await portal.OverviewAsync(merchantId, ct);
        if (overview is null) return Forbid();
        return View(nameof(Index), new MyIntegrationViewModel
        {
            Overview = overview, NewKey = newKey ?? new(), NewWebhook = newWebhook ?? new(),
            RevealTitle = revealTitle, RevealValue = revealValue, RevealNote = revealNote
        });
    }

    private IActionResult Flash(string message, bool ok = true)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = ok ? "ok" : "bad";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Ham anahtar ya da sır içeren yanıt tarayıcıda ve aradaki önbelleklerde saklanmasın.</summary>
    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
    }
}
