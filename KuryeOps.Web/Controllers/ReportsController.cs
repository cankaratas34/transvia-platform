using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Operasyon raporları: tarih aralığı (<see cref="ReportRules"/>), SVG grafikler, her grafik için CSV.
/// Admin ve Dispatcher tüm firmalar; firma kullanıcısı yalnızca kendi firması (paketinde raporlar varsa).
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
[Route("Raporlar")]
public sealed class ReportsController(IReportService reports, IModeAccess modes, IFeatureGate features, TimeProvider clock) : Controller
{
    private bool IsStaffOnly => User.IsInRole(Roles.MerchantStaff) && !User.IsInRole(Roles.Admin) && !User.IsInRole(Roles.Dispatcher);

    /// <summary>Firma kullanıcısında claim'deki firma; claim yoksa 0 (hiçbir sipariş eşleşmez). Sorgu parametresi okunmaz.</summary>
    private async Task<ReportScope> ScopeAsync(CancellationToken ct)
    {
        int? merchant = IsStaffOnly ? (int.TryParse(User.FindFirst(AppClaims.MerchantId)?.Value, out var m) ? m : 0) : null;
        return new ReportScope(merchant, await modes.AllowedAsync(User, ct));
    }

    private async Task<bool> PlanAllowsAsync(ReportScope scope, CancellationToken ct) =>
        scope.MerchantId is not { } id || await features.IsEnabledAsync(id, Features.Reports, ct);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? from, string? to, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (!await PlanAllowsAsync(scope, ct))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("Upgrade");
        }
        var today = ReportRules.TodayIstanbul(clock);
        var parsed = ReportRules.Parse(from, to, today);
        ViewData["RangeError"] = parsed.Error;
        ViewData["Today"] = today;
        return View(await reports.BuildAsync(parsed.Range, scope, ct));
    }

    [HttpGet("csv/{key}")]
    public async Task<IActionResult> Csv(string key, string? from, string? to, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (!await PlanAllowsAsync(scope, ct)) return StatusCode(StatusCodes.Status403Forbidden);
        var parsed = ReportRules.Parse(from, to, ReportRules.TodayIstanbul(clock));
        if (parsed.Error is not null) return BadRequest(parsed.Error);
        var range = parsed.Range;
        var table = ReportCsv.Tables(await reports.BuildAsync(range, scope, ct)).FirstOrDefault(t => t.Key == key);
        if (table is null) return NotFound();
        return File(ReportCsv.Write(table), "text/csv; charset=utf-8", $"transvia-{key}-{range.From:yyyyMMdd}-{range.To:yyyyMMdd}.csv");
    }
}
