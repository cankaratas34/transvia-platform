using System.IO.Compression;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Reports;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Raporlar (TUR3 madde 15): sekmeler planın modları, tarih aralığı <see cref="ReportRules"/>, kartlar <see cref="ReportCatalog"/>,
/// hesap <see cref="IReportEngine"/>. Admin ve Dispatcher tüm firmalar; firma kullanıcısı yalnızca kendi firması (claim; sorgu parametresi okunmaz).
/// CSV ve zip aynı hesaptan, aynı biçimle (<see cref="ReportFormat"/>) üretilir.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
[Route("Raporlar")]
public sealed class ReportsController(IReportEngine engine, IModeAccess modes, IFeatureGate features,
    IPlanDenialFactory denials, IPanelText text, TimeProvider clock) : Controller
{
    public const int PageSize = 25;

    private bool IsStaffOnly => User.IsInRole(Roles.MerchantStaff) && !User.IsInRole(Roles.Admin) && !User.IsInRole(Roles.Dispatcher);

    private async Task<ReportScope> ScopeAsync(CancellationToken ct)
    {
        int? merchant = IsStaffOnly ? (int.TryParse(User.FindFirst(AppClaims.MerchantId)?.Value, out var m) ? m : 0) : null;
        return new ReportScope(merchant, await modes.AllowedAsync(User, ct));
    }

    private async Task<bool> PlanAllowsAsync(ReportScope scope, CancellationToken ct) =>
        scope.MerchantId is not { } id || await features.IsEnabledAsync(id, Features.Reports, ct);

    private static IReadOnlyList<string> Tabs(ReportScope scope) => OpsModes.All.Where(scope.Modes.Contains).ToList();

    /// <summary>Hızlı aralık: bugun, 7g, 30g, buay, gecenay. Tanınmayan değer yok sayılır.</summary>
    public static (DateOnly From, DateOnly To)? Quick(string? key, DateOnly today) => key switch
    {
        "bugun" => (today, today),
        "7g" => (today.AddDays(-6), today),
        "30g" => (today.AddDays(-29), today),
        "buay" => (new DateOnly(today.Year, today.Month, 1), today),
        "gecenay" => (new DateOnly(today.Year, today.Month, 1).AddMonths(-1), new DateOnly(today.Year, today.Month, 1).AddDays(-1)),
        _ => null
    };

    private ReportRangeResult Range(string? from, string? to, string? aralik)
    {
        var today = ReportRules.TodayIstanbul(clock);
        if (Quick(aralik, today) is { } q) return new ReportRangeResult(new ReportRange(q.From, q.To), null);
        return ReportRules.Parse(from, to, today);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? from, string? to, string? mode, string? aralik, int sayfa = 1, CancellationToken ct = default)
    {
        var tx = text.For(HttpContext);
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
                : tx.F("rep.mode_denied", tx["mode." + mode]));
        }
        var parsed = Range(from, to, aralik);
        var page = await engine.BuildAsync(mode, parsed.Range, scope, tx, ct);
        var total = page.Records.Rows.Count;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        sayfa = Math.Clamp(sayfa, 1, pages);
        return View(new ReportsPageViewModel(page, tabs, ReportRules.TodayIstanbul(clock), parsed.ErrorKey, aralik, sayfa, pages, PageSize, tx));
    }

    [HttpGet("csv/{code}")]
    public async Task<IActionResult> Csv(string code, string? from, string? to, string? aralik, CancellationToken ct)
    {
        var def = ReportCatalog.Find(code);
        if (def is null) return NotFound();
        var (status, page) = await LoadAsync(def.Mode, from, to, aralik, ct);
        if (page is null) return status;
        var tx = text.For(HttpContext);
        var report = page.Cards.FirstOrDefault(c => c.Def.Code == code) ?? page.Records;
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = $"attachment; filename=\"{ReportFormat.FileName(code, page.Range)}\"";
        await ReportCsvWriter.WriteAsync(Response.Body, report, tx, ct);
        return new EmptyResult();
    }

    /// <summary>Seçili modun bütün kartları ve kayıt listesi, her biri ayrı CSV, tek zip.</summary>
    [HttpGet("zip")]
    public async Task<IActionResult> Zip(string? mode, string? from, string? to, string? aralik, CancellationToken ct)
    {
        if (mode is null || !OpsModes.All.Contains(mode)) return NotFound();
        var (status, page) = await LoadAsync(mode, from, to, aralik, ct);
        if (page is null) return status;
        var tx = text.For(HttpContext);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var report in page.Cards.Append(page.Records))
            {
                var entry = zip.CreateEntry(ReportFormat.FileName(report.Def.Code, page.Range), CompressionLevel.Fastest);
                await using var s = entry.Open();
                await ReportCsvWriter.WriteAsync(s, report, tx, ct);
            }
        }
        return File(ms.ToArray(), "application/zip", ReportFormat.FileName("raporlar-" + mode, page.Range, "zip"));
    }

    private async Task<(IActionResult Status, ReportPage? Page)> LoadAsync(string mode, string? from, string? to, string? aralik, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (!await PlanAllowsAsync(scope, ct) || !Tabs(scope).Contains(mode)) return (StatusCode(StatusCodes.Status403Forbidden), null);
        var parsed = Range(from, to, aralik);
        var tx = text.For(HttpContext);
        if (parsed.ErrorKey is { } err) return (BadRequest(tx[err]), null);
        return (Ok(), await engine.BuildAsync(mode, parsed.Range, scope, tx, ct));
    }
}

public sealed record ReportsPageViewModel(ReportPage Page, IReadOnlyList<string> Tabs, DateOnly Today, string? RangeErrorKey, string? Quick,
    int RecordPage, int RecordPages, int PageSize, PanelStrings Tx);
