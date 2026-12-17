using System.Text.Json;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Services.Status;

public static class IncidentStatuses
{
    public const string Investigating = "Investigating";
    public const string Identified = "Identified";
    public const string Fixing = "Fixing";
    public const string Resolved = "Resolved";
    public static readonly string[] All = [Investigating, Identified, Fixing, Resolved];
}

public sealed record IncidentUpdate(DateTime AtUtc, string Status, string? Note);

public static class IncidentUpdates
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static List<IncidentUpdate> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<IncidentUpdate>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    public static string Append(string? json, IncidentUpdate update)
    {
        var list = Read(json);
        list.Add(update);
        return JsonSerializer.Serialize(list, Json);
    }
}

/// <summary>
/// Ölçümleri yazar; hizmet "Kesinti" olunca otomatik olay açar ("&lt;hizmet&gt; hizmetinde kesinti"), düzelince kendiliğinden kapatır.
/// 90 günden eski örnekleri siler.
/// </summary>
public sealed class ServiceStatusRecorder(KuryeOpsDbContext db, TimeProvider clock)
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    /// <summary>Otomatik olay başlığı için Türkçe hizmet adları (sayfadaki adlar site metninden gelir).</summary>
    public static string TurkishName(string service) => service switch
    {
        StatusServiceCodes.Panel => "Transvia Panel",
        StatusServiceCodes.Tracking => "Gönderi takip sayfası",
        StatusServiceCodes.Api => "Sipariş ve gönderi API'si",
        StatusServiceCodes.Webhook => "Webhook teslimi",
        StatusServiceCodes.Realtime => "Canlı takip",
        StatusServiceCodes.Maps => "Harita katmanları",
        _ => service
    };

    /// <param name="atUtc">Ölçüm zamanı; veritabanı kapalıyken bekletilen ölçümler kendi zamanıyla yazılır.</param>
    public async Task RecordAsync(IReadOnlyList<ServiceCheck> checks, CancellationToken ct = default, DateTime? atUtc = null)
    {
        var now = atUtc ?? clock.GetUtcNow().UtcDateTime;
        foreach (var c in checks)
            db.ServiceHealthSamples.Add(new ServiceHealthSample { Service = c.Service, Status = c.Status, ResponseMs = c.ResponseMs, CheckedAtUtc = now });

        var open = await db.ServiceIncidents.Where(i => i.IsAutomatic && i.ResolvedUtc == null).ToListAsync(ct);
        foreach (var c in checks)
        {
            var incident = open.FirstOrDefault(i => i.Service == c.Service);
            if (c.Status == HealthLevel.Outage && incident is null)
            {
                db.ServiceIncidents.Add(new ServiceIncident
                {
                    Service = c.Service, Title = TurkishName(c.Service) + " hizmetinde kesinti", Status = IncidentStatuses.Investigating,
                    IsAutomatic = true, StartedUtc = now,
                    Updates = IncidentUpdates.Append(null, new IncidentUpdate(now, IncidentStatuses.Investigating, null))
                });
            }
            else if (c.Status != HealthLevel.Outage && incident is not null)
            {
                incident.Status = IncidentStatuses.Resolved;
                incident.ResolvedUtc = now;
                incident.Updates = IncidentUpdates.Append(incident.Updates, new IncidentUpdate(now, IncidentStatuses.Resolved, null));
            }
        }

        var cutoff = clock.GetUtcNow().UtcDateTime - Retention;
        db.ServiceHealthSamples.RemoveRange(await db.ServiceHealthSamples.Where(s => s.CheckedAtUtc < cutoff).Take(5000).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Son ölçüm bellekte. Veritabanı kapalıyken örnek yazılamaz ve okunamaz; sayfa güncel durumu buradan gösterir
/// (kabul: LocalDB durdurulunca /Durum kırmızıya döner).
/// </summary>
public sealed class StatusSnapshot
{
    private volatile Tuple<DateTime, IReadOnlyList<ServiceCheck>>? last;

    public void Set(DateTime atUtc, IReadOnlyList<ServiceCheck> checks) => last = Tuple.Create(atUtc, checks);

    public (DateTime AtUtc, IReadOnlyList<ServiceCheck> Checks)? Get() => last is { } l ? (l.Item1, l.Item2) : null;
}

/// <summary>
/// Veritabanına yazılamayan ölçümler (ör. veritabanının kendisi kapalıyken). Bağlantı dönünce kendi zamanlarıyla yazılır;
/// böylece kesinti olayı ve erişilebilirlik oranı kayda geçer. En fazla 2 saatlik (120 ölçüm) birikir.
/// </summary>
public sealed class StatusBacklog
{
    public const int Max = 120;
    private readonly Queue<(DateTime AtUtc, IReadOnlyList<ServiceCheck> Checks)> queue = new();

    public int Count { get { lock (queue) return queue.Count; } }

    public void Add(DateTime atUtc, IReadOnlyList<ServiceCheck> checks)
    {
        lock (queue)
        {
            queue.Enqueue((atUtc, checks));
            while (queue.Count > Max) queue.Dequeue();
        }
    }

    /// <summary>Sırayla yazar; yazılamayan ölçüm kuyrukta kalır ve hata yukarı iletilir.</summary>
    public async Task FlushAsync(ServiceStatusRecorder recorder, CancellationToken ct = default)
    {
        while (true)
        {
            (DateTime AtUtc, IReadOnlyList<ServiceCheck> Checks) next;
            lock (queue)
            {
                if (queue.Count == 0) return;
                next = queue.Peek();
            }
            await recorder.RecordAsync(next.Checks, ct, next.AtUtc);
            lock (queue) queue.Dequeue();
        }
    }
}

public sealed record ServiceRow(string Service, string? Status, int? ResponseMs, double? Availability90, IReadOnlyList<string?> Days);
public sealed record ChartPoint(DateTime HourUtc, int AvgMs, int P95Ms);
public sealed record IncidentView(int Id, string Service, string Title, string Status, bool IsAutomatic, DateTime StartedUtc, DateTime? ResolvedUtc,
    IReadOnlyList<IncidentUpdate> Updates);

/// <summary>Sayfanın tüm sayıları; ölçüm yoksa null ("—").</summary>
public sealed record StatusReport(DateTime NowUtc, DateTime? LastCheckUtc, string? Overall, double? Availability90, int? AvgApiMs, int Incidents30,
    IReadOnlyList<ServiceRow> Services, IReadOnlyList<ChartPoint> Chart, IReadOnlyList<IncidentView> Current, IReadOnlyList<IncidentView> Past);

/// <summary>
/// /Durum hesapları. Gün çubukları İstanbul günü (UTC+3) ile, her gün için o günün en kötü durumu; erişilebilirlik = Kesinti
/// olmayan örneklerin oranı. Son ölçüm 10 dakikadan eskiyse hizmetin güncel durumu bilinmiyor sayılır.
/// </summary>
public sealed class ServiceStatusQuery(KuryeOpsDbContext db, TimeProvider clock, StatusSnapshot snapshot)
{
    public const int Days = 90;
    public static readonly TimeSpan Stale = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan IstanbulOffset = TimeSpan.FromHours(3);

    public async Task<StatusReport> GetAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var since = now.AddDays(-Days);
        var today = (now + IstanbulOffset).Date;

        var daily = await db.ServiceHealthSamples.AsNoTracking()
            .Where(s => s.CheckedAtUtc >= since)
            .GroupBy(s => new { s.Service, Day = s.CheckedAtUtc.AddHours(3).Date })
            .Select(g => new
            {
                g.Key.Service, g.Key.Day, Total = g.Count(),
                Down = g.Count(x => x.Status == HealthLevel.Outage),
                Slow = g.Count(x => x.Status == HealthLevel.Degraded)
            }).ToListAsync(ct);

        var lastCheck = await db.ServiceHealthSamples.AsNoTracking().MaxAsync(s => (DateTime?)s.CheckedAtUtc, ct);
        var latest = lastCheck is { } lc && now - lc <= Stale
            ? (await db.ServiceHealthSamples.AsNoTracking().Where(s => s.CheckedAtUtc == lc).ToListAsync(ct))
                .Select(x => new ServiceCheck(x.Service, x.Status, x.ResponseMs)).ToList()
            : [];
        if (snapshot.Get() is { } snap && now - snap.AtUtc <= Stale && (lastCheck is null || snap.AtUtc > lastCheck))
        {
            latest = snap.Checks.ToList();
            lastCheck = snap.AtUtc;
        }

        var rows = StatusServiceCodes.All.Select(service =>
        {
            var mine = daily.Where(d => d.Service == service).ToList();
            var total = mine.Sum(d => d.Total);
            var days = Enumerable.Range(0, Days).Select(i =>
            {
                var day = today.AddDays(i - Days + 1);
                var d = mine.Where(x => x.Day == day).ToList();
                if (d.Count == 0) return null;
                return d.Sum(x => x.Down) > 0 ? HealthLevel.Outage : d.Sum(x => x.Slow) > 0 ? HealthLevel.Degraded : HealthLevel.Operational;
            }).ToList();
            var last = latest.FirstOrDefault(s => s.Service == service);
            return new ServiceRow(service, last?.Status, last?.ResponseMs,
                total == 0 ? null : 100.0 * (total - mine.Sum(d => d.Down)) / total, days);
        }).ToList();

        var allTotal = daily.Sum(d => d.Total);
        var known = rows.Where(r => r.Status is not null).Select(r => r.Status!).ToList();

        var apiSince = now.AddHours(-24);
        var api = await db.ServiceHealthSamples.AsNoTracking()
            .Where(s => s.Service == StatusServiceCodes.Api && s.CheckedAtUtc >= apiSince && s.ResponseMs != null)
            .Select(s => new { s.CheckedAtUtc, Ms = s.ResponseMs!.Value }).ToListAsync(ct);
        var chart = api.GroupBy(a => new DateTime(a.CheckedAtUtc.Year, a.CheckedAtUtc.Month, a.CheckedAtUtc.Day, a.CheckedAtUtc.Hour, 0, 0, DateTimeKind.Utc))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var sorted = g.Select(x => x.Ms).Order().ToList();
                var p95 = sorted[Math.Clamp((int)Math.Ceiling(sorted.Count * 0.95) - 1, 0, sorted.Count - 1)];
                return new ChartPoint(g.Key, (int)Math.Round(sorted.Average()), p95);
            }).ToList();

        var incidents = await db.ServiceIncidents.AsNoTracking()
            .Where(i => i.ResolvedUtc == null || i.ResolvedUtc >= now.AddDays(-30))
            .OrderByDescending(i => i.StartedUtc).ToListAsync(ct);
        IncidentView View(ServiceIncident i) => new(i.ServiceIncidentId, i.Service, i.Title, i.Status, i.IsAutomatic, i.StartedUtc, i.ResolvedUtc,
            IncidentUpdates.Read(i.Updates).OrderByDescending(u => u.AtUtc).ToList());
        var incidents30 = await db.ServiceIncidents.AsNoTracking().CountAsync(i => i.StartedUtc >= now.AddDays(-30), ct);

        return new StatusReport(now, lastCheck, known.Count == 0 ? null : HealthLevel.Worst(known),
            allTotal == 0 ? null : 100.0 * (allTotal - daily.Sum(d => d.Down)) / allTotal,
            api.Count == 0 ? null : (int)Math.Round(api.Average(a => a.Ms)), incidents30, rows, chart,
            incidents.Where(i => i.ResolvedUtc is null).Select(View).ToList(),
            incidents.Where(i => i.ResolvedUtc is not null).OrderByDescending(i => i.ResolvedUtc).Select(View).ToList());
    }

    /// <summary>Veritabanı okunamazken: yalnızca bellekteki son ölçüm; geçmiş ve oranlar "—".</summary>
    public StatusReport FromSnapshot()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var snap = snapshot.Get() is { } s && now - s.AtUtc <= Stale ? s : ((DateTime, IReadOnlyList<ServiceCheck>)?)null;
        var checks = snap?.Item2 ?? [];
        var rows = StatusServiceCodes.All.Select(service =>
        {
            var c = checks.FirstOrDefault(x => x.Service == service);
            return new ServiceRow(service, c?.Status, c?.ResponseMs, null, Enumerable.Repeat<string?>(null, Days).ToList());
        }).ToList();
        var known = checks.Select(c => c.Status).ToList();
        return new StatusReport(now, snap?.Item1, known.Count == 0 ? null : HealthLevel.Worst(known), null, null, 0, rows, [], [], []);
    }
}

/// <summary>60 sn'de bir altı hizmeti ölçer ve yazar. Uygulama açılırken sunucu adresi hazır olsun diye ilk ölçüm 15 sn sonra.</summary>
public sealed class ServiceHealthSampler(IServiceScopeFactory scopes, StatusSnapshot snapshot, TimeProvider clock, IOptions<StatusOptions> options,
    ILogger<ServiceHealthSampler> logger) : BackgroundService
{
    private readonly StatusBacklog backlog = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); } catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, options.Value.IntervalSeconds)));
        do
        {
            IReadOnlyList<ServiceCheck>? checks = null;
            var at = clock.GetUtcNow().UtcDateTime;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                checks = await scope.ServiceProvider.GetRequiredService<ServiceHealthChecker>().CheckAllAsync(stoppingToken);
                snapshot.Set(at, checks);
                var recorder = scope.ServiceProvider.GetRequiredService<ServiceStatusRecorder>();
                await backlog.FlushAsync(recorder, stoppingToken);
                await recorder.RecordAsync(checks, stoppingToken, at);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                // Veritabanı kapalıyken örnek yazılamaz; sayfa son ölçümü 10 dk sonra "bilinmiyor" sayar.
                logger.LogWarning(ex, "Servis durumu ölçümü yazılamadı; bağlantı dönünce yazılacak.");
                if (checks is not null) backlog.Add(at, checks);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
