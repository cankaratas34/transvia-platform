using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Sla;

public sealed record SlaScanResult(int Opened, int Closed);

/// <summary>
/// Açık siparişleri tarar: Risk ve Late için sipariş başına seviye başına tek olay (Incidents, tip SLA_RISK / SLA_LATE) açar;
/// sipariş akıştan çıkınca (teslim, iptal, teslim edilemedi, iade) açık SLA olaylarını kapatır.
/// Canlı ETA yerine geçen süreye bakar: izleme simülasyon hızından bağımsız ve tekrarlanabilir kalır.
/// </summary>
public sealed class SlaMonitor(KuryeOpsDbContext db, TimeProvider clock, KuryeOps.Web.Services.Realtime.IRealtimePublisher? realtime = null)
{
    public const string RiskCode = "SLA_RISK";
    public const string LateCode = "SLA_LATE";
    private static readonly string[] Codes = [RiskCode, LateCode];

    private static readonly string[] OpenStatuses =
    [
        DeliveryStatuses.Created, DeliveryStatuses.Preparing, DeliveryStatuses.Packed,
        DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay
    ];

    public Task<int> OpenCountAsync(CancellationToken ct) =>
        db.Incidents.CountAsync(i => i.Status != "Resolved" && Codes.Contains(i.IncidentType.Code), ct);

    public async Task<SlaScanResult> ScanAsync(CancellationToken ct)
    {
        var now = TrTime.Now(clock);
        var types = await db.IncidentTypes.AsNoTracking().Where(t => Codes.Contains(t.Code))
            .ToDictionaryAsync(t => t.Code!, t => t.IncidentTypeId, ct);
        if (types.Count < 2) return new SlaScanResult(0, 0);   // scripts_v3_admin.sql çalışmamış

        var orders = await db.Orders.AsNoTracking()
            .Where(o => OpenStatuses.Contains(o.OrderStatus.Code))
            .Select(o => new
            {
                o.OrderId, OrderNo = o.FoodOrder != null ? o.FoodOrder.TrackingNo : o.OrderNo, o.CreatedAt, o.PromisedAt, o.SlaPolicy.TargetMinutes, o.SlaPolicy.WarnMinutes,
                Delivery = db.Deliveries.Where(d => d.OrderId == o.OrderId).OrderByDescending(d => d.DeliveryId)
                    .Select(d => new { d.DeliveryId, d.CourierId }).FirstOrDefault(),
                Existing = db.Incidents.Where(i => i.OrderId == o.OrderId && Codes.Contains(i.IncidentType.Code)).Select(i => i.IncidentType.Code).ToList()
            }).ToListAsync(ct);

        var opened = 0;
        foreach (var o in orders)
        {
            var promised = o.PromisedAt ?? o.CreatedAt.AddMinutes(o.TargetMinutes);
            var level = SlaEvaluator.Evaluate(now, o.CreatedAt, promised, null, o.WarnMinutes);
            if (level == SlaLevel.OnTime) continue;
            var code = level == SlaLevel.Late ? LateCode : RiskCode;
            if (o.Existing.Contains(code)) continue;   // aynı seviye için ikinci olay açılmaz (kapanmış olsa da)

            db.Incidents.Add(new Incident
            {
                OrderId = o.OrderId, DeliveryId = o.Delivery?.DeliveryId, CourierId = o.Delivery?.CourierId,
                IncidentTypeId = types[code], Status = "Open", CreatedAt = now,
                Severity = level == SlaLevel.Late ? "High" : "Medium",
                Description = level == SlaLevel.Late
                    ? $"{o.OrderNo} söz verilen zamanı ({promised:HH:mm}) kaçırdı."
                    : $"{o.OrderNo} uyarı eşiğini ({o.WarnMinutes} dk) aştı; söz {promised:HH:mm}."
            });
            opened++;
        }

        var stale = await db.Incidents
            .Where(i => i.Status != "Resolved" && Codes.Contains(i.IncidentType.Code) && !OpenStatuses.Contains(i.Order.OrderStatus.Code))
            .ToListAsync(ct);
        foreach (var i in stale)
        {
            i.Status = "Resolved";
            i.ResolvedAt = now < i.CreatedAt ? i.CreatedAt : now;
        }

        if (opened + stale.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            if (realtime is not null) await realtime.SlaChangedAsync(ct);
        }
        return new SlaScanResult(opened, stale.Count);
    }
}

/// <summary>30 sn'de bir <see cref="SlaMonitor"/> taraması. Hata bir sonraki turu engellemez.</summary>
public sealed class SlaMonitorService(IServiceScopeFactory scopes, ILogger<SlaMonitorService> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<SlaMonitor>().ScanAsync(stoppingToken);
                if (result.Opened + result.Closed > 0)
                    log.LogInformation("SLA taraması: {Opened} olay açıldı, {Closed} kapandı.", result.Opened, result.Closed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "SLA taraması başarısız; bir sonraki turda tekrar denenecek.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
