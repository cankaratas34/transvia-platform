using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Mağaza entegrasyonu (Admin): API anahtarı üretme/kapatma, webhook adresi tanımlama/kapatma.
/// Ham anahtar ve üretilen sır yalnızca oluşturulduğu yanıtta gösterilir; yönlendirme ya da TempData ile taşınmaz.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public sealed class ApiKeysController(IntegrationService integrations, IApiKeyService keys, KuryeOpsDbContext db, KuryeOps.Web.Services.Billing.IFeatureGate features) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await BuildAsync(ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = nameof(ApiKeysViewModel.NewKey))] CreateApiKeyInput input, CancellationToken ct)
    {
        if (ModelState.IsValid && !await MerchantExistsAsync(input.MerchantId, ct))
            ModelState.AddModelError("NewKey.MerchantId", "Mağaza bulunamadı.");
        if (!ModelState.IsValid) return View(nameof(Index), await BuildAsync(ct, newKey: input));

        var scopes = input.Scopes.Where(KuryeOps.Web.Services.Api.ApiScopes.All.Contains).Distinct().ToList();
        var (_, raw) = await keys.CreateAsync(input.MerchantId!.Value, input.Name, scopes.Count == 0 ? KuryeOps.Web.Services.Api.ApiScopes.All : scopes, ct);
        NoStore();
        return View(nameof(Index), await BuildAsync(ct,
            revealTitle: "Yeni API anahtarı",
            revealValue: raw,
            revealNote: "Bu anahtar yalnızca şimdi gösteriliyor; KuryeOps yalnızca özetini saklar. Mağazanın sunucusuna X-Api-Key başlığı olarak girin."));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        TempData["Flash"] = await integrations.DeactivateKeyAsync(id, ct) ? "Anahtar devre dışı bırakıldı." : "Anahtar bulunamadı.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateWebhook([Bind(Prefix = nameof(ApiKeysViewModel.NewWebhook))] CreateWebhookInput input, CancellationToken ct)
    {
        if (ModelState.IsValid && !await MerchantExistsAsync(input.MerchantId, ct))
            ModelState.AddModelError("NewWebhook.MerchantId", "Mağaza bulunamadı.");
        // Webhook mağazanın paketine bağlı bir özellik (Starter'da yok); Admin ayarlıyor olsa da mağazanın paketi belirler.
        else if (ModelState.IsValid && !await features.IsEnabledAsync(input.MerchantId!.Value, KuryeOps.Web.Services.Billing.Features.Webhooks, ct))
            ModelState.AddModelError("NewWebhook.MerchantId", KuryeOps.Web.Services.Billing.FeatureGate.UpgradeMessage(KuryeOps.Web.Services.Billing.Features.Webhooks));
        if (!ModelState.IsValid) return View(nameof(Index), await BuildAsync(ct, newWebhook: input));

        var (_, secret) = await integrations.CreateWebhookAsync(input.MerchantId!.Value, input.Url, input.Secret, ct);
        NoStore();
        return View(nameof(Index), await BuildAsync(ct,
            revealTitle: "Webhook imza sırrı",
            revealValue: secret,
            revealNote: "Mağaza, gelen isteklerin X-KuryeOps-Signature başlığını bu sırla HMAC-SHA256 hesaplayarak doğrular."));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeactivateWebhook(int id, CancellationToken ct)
    {
        TempData["Flash"] = await integrations.DeactivateWebhookAsync(id, ct) ? "Webhook adresi devre dışı bırakıldı." : "Webhook adresi bulunamadı.";
        return RedirectToAction(nameof(Index));
    }

    private Task<bool> MerchantExistsAsync(int? id, CancellationToken ct) =>
        db.Merchants.AnyAsync(m => m.MerchantId == id && m.IsActive, ct);

    private void NoStore() => Response.Headers.CacheControl = "no-store";

    private async Task<ApiKeysViewModel> BuildAsync(CancellationToken ct, CreateApiKeyInput? newKey = null, CreateWebhookInput? newWebhook = null,
        string? revealTitle = null, string? revealValue = null, string? revealNote = null)
    {
        var merchants = await db.Merchants.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.MerchantName)
            .Select(m => new SelectListItem(m.MerchantName, m.MerchantId.ToString()))
            .ToListAsync(ct);
        return new ApiKeysViewModel
        {
            Overview = await integrations.OverviewAsync(ct),
            Merchants = merchants,
            NewKey = newKey ?? new(),
            NewWebhook = newWebhook ?? new(),
            RevealTitle = revealTitle,
            RevealValue = revealValue,
            RevealNote = revealNote
        };
    }
}
