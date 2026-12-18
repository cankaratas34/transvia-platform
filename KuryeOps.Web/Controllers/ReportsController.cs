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
public sealed class ReportsController(IReportService reports, IModeReportService modeReports, IModeAccess modes, IFeatureGate features,
    IPlanDenialFactory denials, TimeProvider clock) : Controller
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

    /// <summary>Sırayla kurye, kargo, deniz, hava, demiryolu; kullanıcının görebildikleri.</summary>
    private static IReadOnlyList<string> Tabs(ReportScope scope) => OpsModes.All.Where(scope.Modes.Contains).ToList();

    [HttpGet("")]
    public async Task<IActionResult> Index(string? from, string? to, string? mode, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (!await PlanAllowsAsync(scope, ct))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("Upgrade");
        }
        var tabs = Tabs(scope);
        mode = string.IsNullOrEmpty(mode) ? tabs.FirstOrDefault() ?? OpsModes.Courier : mode;
        if (!OpsModes.All.Contains(mode)) return NotFound();
        if (!tabs.Contains(mode))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("ModeDenied", scope.MerchantId is > 0 and var id
                ? (await denials.CreateAsync(id, mode, isAdmin: false, ct)).Message
                : $"{OpsModes.Label(mode)} raporu rolünüzde yok.");
        }
        var today = ReportRules.TodayIstanbul(clock);
        var parsed = ReportRules.Parse(from, to, today);
        ViewData["RangeError"] = parsed.Error;
        ViewData["Today"] = today;
        ViewData["Tabs"] = tabs;
        ViewData["Mode"] = mode;
        if (mode == OpsModes.Courier) return View(await reports.BuildAsync(parsed.Range, scope, ct));
        return View("Mode", await modeReports.BuildAsync(mode, parsed.Range, scope, ct));
    }

    [HttpGet("csv/{key}")]
    public async Task<IActionResult> Csv(string key, string? from, string? to, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (!await PlanAllowsAsync(scope, ct)) return StatusCode(StatusCodes.Status403Forbidden);
        var parsed = ReportRules.Parse(from, to, ReportRules.TodayIstanbul(clock));
        if (parsed.Error is not null) return BadRequest(parsed.Error);
        var range = parsed.Range;
        var mode = ModeReportService.Modes.FirstOrDefault(m => key.StartsWith(m + "-", StringComparison.Ordinal)) ?? OpsModes.Courier;
        if (!Tabs(scope).Contains(mode)) return StatusCode(StatusCodes.Status403Forbidden);
        var tables = mode == OpsModes.Courier
            ? ReportCsv.Tables(await reports.BuildAsync(range, scope, ct))
            : (await modeReports.BuildAsync(mode, range, scope, ct)).Tables;
        var table = tables.FirstOrDefault(t => t.Key == key);
        if (table is null) return NotFound();
        return File(ReportCsv.Write(table), "text/csv; charset=utf-8", $"transvia-{key}-{range.From:yyyyMMdd}-{range.To:yyyyMMdd}.csv");
    }
}
