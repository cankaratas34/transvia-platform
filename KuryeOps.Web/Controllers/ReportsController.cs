using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Operasyon raporları (Admin, Dispatcher): tarih aralığı, SVG grafikler, her grafik için CSV.</summary>
[Authorize(Roles = Roles.Operations)]
[Route("Raporlar")]
public sealed class ReportsController(IReportService reports, TimeProvider clock) : Controller
{
    private ReportRange Range(DateOnly? from, DateOnly? to) =>
        ReportRange.Create(from, to, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));

    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, CancellationToken ct) =>
        View(await reports.BuildAsync(Range(from, to), ct));

    [HttpGet("csv/{key}")]
    public async Task<IActionResult> Csv(string key, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var range = Range(from, to);
        var table = ReportCsv.Tables(await reports.BuildAsync(range, ct)).FirstOrDefault(t => t.Key == key);
        if (table is null) return NotFound();
        return File(ReportCsv.Write(table), "text/csv; charset=utf-8", $"kuryeops-{key}-{range.From:yyyyMMdd}-{range.To:yyyyMMdd}.csv");
    }
}
