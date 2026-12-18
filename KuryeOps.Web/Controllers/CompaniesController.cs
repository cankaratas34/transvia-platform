using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Controllers;

public sealed record CompaniesViewModel(IReadOnlyList<CompanyRow> Companies, IReadOnlyList<PlanInfo> Plans, string? RevealKey = null, string? RevealFor = null);

/// <summary>Firmalar (Admin): mağaza başına paket, yapay zeka ek paketi, bu ayki kullanım, API anahtarı ve ay faturası.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("Firmalar")]
public sealed class CompaniesController(CompanyService companies, IPlanService plans, IApiKeyService keys, IBillingService billing, TimeProvider clock) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new CompaniesViewModel(await companies.ListAsync(ct), await plans.AllAsync(ct)));

    [HttpPost("{id:int}/paket"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePlan(int id, [FromForm] string? plan, CancellationToken ct)
    {
        var error = string.IsNullOrWhiteSpace(plan) ? "Paket seçin." : await companies.ChangePlanAsync(id, plan, UserId, ct);
        return Flash(error ?? "Paket değiştirildi. Yeni hız sınırı ve özellikler hemen geçerli.", error is null);
    }

    [HttpPost("{id:int}/yapay-zeka"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAi(int id, CancellationToken ct)
    {
        var state = await companies.ToggleAiAsync(id, UserId, ct);
        if (state is null) return NotFound();
        return Flash(state.Value ? "Yapay zeka asistanı ek paketi açıldı." : "Yapay zeka asistanı ek paketi kapatıldı.", true);
    }

    [HttpPost("{id:int}/anahtar"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateKey(int id, CancellationToken ct)
    {
        var list = await companies.ListAsync(ct);
        var company = list.FirstOrDefault(c => c.MerchantId == id);
        if (company is null) return NotFound();
        var (_, raw) = await keys.CreateAsync(id, $"Firmalar ekranı ({TrTime.Now(clock):dd.MM.yyyy HH:mm})", ct);
        // Ham anahtar yalnızca bu yanıtta görünür; önbelleğe alınmaz.
        Response.Headers.CacheControl = "no-store";
        return View(nameof(Index), new CompaniesViewModel(await companies.ListAsync(ct), await plans.AllAsync(ct), raw, company.Name));
    }

    [HttpPost("{id:int}/fatura"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Invoice(int id, CancellationToken ct)
    {
        try
        {
            var period = QuotaService.PeriodOf(TrTime.Now(clock));
            await billing.GenerateMonthlyInvoiceAsync(id, period, ct);
            var row = (await companies.ListAsync(ct)).FirstOrDefault(c => c.MerchantId == id);
            return Flash($"{period:MMMM yyyy} faturası hazır: {row?.InvoiceNo}. Faturalar ekranında görülebilir.", true);
        }
        catch (InvalidOperationException ex)
        {
            return Flash(ex.Message, false);
        }
    }

    private IActionResult Flash(string message, bool ok)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = ok ? "ok" : "bad";
        return RedirectToAction(nameof(Index));
    }
}
