using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Controllers;

public sealed record NewCompanyViewModel(NewCompanyInput Input, IReadOnlyList<PlanInfo> Plans, IReadOnlyList<(int Id, string Name)> Hubs,
    IReadOnlyDictionary<string, string> Errors, NewCompanyResult? Result = null, string? CompanyName = null);

public sealed record CompaniesViewModel(IReadOnlyList<CompanyRow> Companies, IReadOnlyList<PlanInfo> Plans, string? RevealKey = null, string? RevealFor = null);

/// <summary>Firmalar (Admin): mağaza başına paket, yapay zeka ek paketi, bu ayki kullanım, API anahtarı ve ay faturası.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("Firmalar")]
public sealed class CompaniesController(CompanyService companies, IPlanService plans, IApiKeyService keys, IBillingService billing, TimeProvider clock,
    CompanyOnboardingService onboarding, KuryeOps.Web.Data.KuryeOpsDbContext db) : Controller
{
    /// <summary>TUR3 madde 6: yeni firma formu.</summary>
    [HttpGet("yeni")]
    public async Task<IActionResult> New(CancellationToken ct) =>
        await NewFormAsync(new NewCompanyInput { PlanCode = "starter", CreateApiKey = true }, new Dictionary<string, string>(), ct);

    /// <summary>Başarıda geçici şifre ve (istenirse) API anahtarı yalnızca bu yanıtta gösterilir; önbelleğe alınmaz, loga yazılmaz.</summary>
    [HttpPost("yeni"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(NewCompanyInput input, CancellationToken ct)
    {
        var result = await onboarding.CreateAsync(input, UserId, ct);
        if (!result.Ok) return await NewFormAsync(input, result.Errors, ct);
        Response.Headers.CacheControl = "no-store";
        return View("Created", new NewCompanyViewModel(input, [], [], result.Errors, result, input.Name?.Trim()));
    }

    private async Task<IActionResult> NewFormAsync(NewCompanyInput input, IReadOnlyDictionary<string, string> errors, CancellationToken ct)
    {
        if (errors.Count > 0) Response.StatusCode = StatusCodes.Status400BadRequest;
        var hubs = (await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                db.CargoHubs.Where(h => h.IsActive).OrderBy(h => h.HubName).Select(h => new { h.CargoHubId, h.HubName }), ct))
            .Select(h => (h.CargoHubId, h.HubName)).ToList();
        return View("New", new NewCompanyViewModel(input, await plans.AllAsync(ct), hubs, errors));
    }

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
