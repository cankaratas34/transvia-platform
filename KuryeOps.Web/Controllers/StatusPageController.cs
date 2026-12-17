using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Site;
using KuryeOps.Web.Services.Status;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

public sealed record ServiceNoticeForm(string? Service, string? Title, string? Status, string? Note);
public sealed record ServiceNoticeUpdateForm(string? Status, string? Note);

public sealed class StatusPageViewModel
{
    public required StatusReport Report { get; init; }
    public required SiteContent Text { get; init; }
}

/// <summary>
/// Servis Durumu (/Durum): herkese açık, her sayı gerçek ölçümden (ServiceHealthSamples); ölçüm yoksa "—".
/// Veritabanı okunamıyorsa bellekteki son ölçümle açılır. Admin "Servis duyurusu" ile olay açar ve günceller.
/// </summary>
public sealed class StatusPageController(ServiceStatusQuery query, ISiteText texts, KuryeOpsDbContext db, TimeProvider clock,
    ILogger<StatusPageController> logger) : Controller
{
    [AllowAnonymous, HttpGet("/Durum")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View("~/Views/Status/Index.cshtml", new StatusPageViewModel { Report = await ReportAsync(ct), Text = texts.For(SiteLanguage.Current(HttpContext)) });

    [AllowAnonymous, HttpGet("/Durum.json")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Json(CancellationToken ct)
    {
        var r = await ReportAsync(ct);
        return base.Json(new
        {
            generatedUtc = r.NowUtc,
            lastCheckUtc = r.LastCheckUtc,
            overall = r.Overall,
            availability90 = r.Availability90 is { } a ? Math.Round(a, 3) : (double?)null,
            avgApiMs = r.AvgApiMs,
            incidents30 = r.Incidents30,
            services = r.Services.Select(s => new
            {
                service = s.Service, status = s.Status, responseMs = s.ResponseMs,
                availability90 = s.Availability90 is { } x ? Math.Round(x, 3) : (double?)null, days = s.Days
            }),
            apiLast24h = r.Chart.Select(p => new { hourUtc = p.HourUtc, avgMs = p.AvgMs, p95Ms = p.P95Ms }),
            current = r.Current.Select(Incident),
            past = r.Past.Select(Incident)
        });
    }

    private static object Incident(IncidentView i) => new
    {
        id = i.Id, service = i.Service, title = i.Title, status = i.Status, automatic = i.IsAutomatic,
        startedUtc = i.StartedUtc, resolvedUtc = i.ResolvedUtc,
        updates = i.Updates.Select(u => new { atUtc = u.AtUtc, status = u.Status, note = u.Note })
    };

    private async Task<StatusReport> ReportAsync(CancellationToken ct)
    {
        try
        {
            return await query.GetAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Servis durumu veritabanından okunamadı; bellekteki son ölçüm gösteriliyor.");
            return query.FromSnapshot();
        }
    }

    [Authorize(Roles = Roles.Admin), HttpGet("/Durum/Duyurular")]
    public async Task<IActionResult> Notices(CancellationToken ct)
    {
        var list = await db.ServiceIncidents.AsNoTracking().OrderBy(i => i.ResolvedUtc != null).ThenByDescending(i => i.StartedUtc).Take(50).ToListAsync(ct);
        return View("~/Views/Status/Notices.cshtml", list);
    }

    [Authorize(Roles = Roles.Admin), HttpPost("/Durum/Duyurular"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateNotice([FromForm] ServiceNoticeForm form, CancellationToken ct)
    {
        var title = form.Title?.Trim();
        var note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim();
        if (!StatusServiceCodes.All.Contains(form.Service) || !IncidentStatuses.All.Contains(form.Status)
            || string.IsNullOrEmpty(title) || title.Length > 200 || note is { Length: > 2000 })
        {
            TempData["Flash"] = "Duyuru kaydedilmedi: hizmet, başlık (en fazla 200 karakter) ve durum zorunlu; not en fazla 2000 karakter.";
            return Redirect("/Durum/Duyurular");
        }
        var now = clock.GetUtcNow().UtcDateTime;
        db.ServiceIncidents.Add(new ServiceIncident
        {
            Service = form.Service!, Title = title, Status = form.Status!, IsAutomatic = false, StartedUtc = now,
            ResolvedUtc = form.Status == IncidentStatuses.Resolved ? now : null,
            Updates = IncidentUpdates.Append(null, new IncidentUpdate(now, form.Status!, note))
        });
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "Servis duyurusu yayımlandı.";
        return Redirect("/Durum/Duyurular");
    }

    [Authorize(Roles = Roles.Admin), HttpPost("/Durum/Duyurular/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateNotice(int id, [FromForm] ServiceNoticeUpdateForm form, CancellationToken ct)
    {
        var incident = await db.ServiceIncidents.FirstOrDefaultAsync(i => i.ServiceIncidentId == id, ct);
        if (incident is null) return NotFound();
        var note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim();
        if (!IncidentStatuses.All.Contains(form.Status) || note is { Length: > 2000 })
        {
            TempData["Flash"] = "Güncelleme kaydedilmedi: geçerli bir durum seçin; not en fazla 2000 karakter.";
            return Redirect("/Durum/Duyurular");
        }
        var now = clock.GetUtcNow().UtcDateTime;
        incident.Status = form.Status!;
        incident.ResolvedUtc = form.Status == IncidentStatuses.Resolved ? incident.ResolvedUtc ?? now : null;
        incident.Updates = IncidentUpdates.Append(incident.Updates, new IncidentUpdate(now, form.Status!, note));
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "Servis duyurusu güncellendi.";
        return Redirect("/Durum/Duyurular");
    }
}
