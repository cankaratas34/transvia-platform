using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Sla;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Reports;

public interface IReportService
{
    Task<ReportBundle> BuildAsync(ReportRange range, CancellationToken ct);
    /// <summary>Kapsamlı rapor: <see cref="ReportScope.MerchantId"/> doluysa yalnızca o firmanın siparişleri ve olayları.</summary>
    Task<ReportBundle> BuildAsync(ReportRange range, ReportScope scope, CancellationToken ct);
}

/// <summary>
/// Raporlar tablolar üzerinde LINQ ile hesaplanır (view'lar InMemory testte çalışmaz). Aralıkta oluşturulan siparişler
/// tek sorguyla düz satırlara çekilir, gruplama bellekte yapılır: 92 günlük üst sınırla satır sayısı küçük kalır.
/// SLA uyumu: teslim zamanı söz verilen zamanda ya da önce (<see cref="SlaEvaluator.MetPromise"/>).
/// </summary>
public sealed class ReportService(KuryeOpsDbContext db) : IReportService
{
    private static readonly string[] ProblemStatuses = [DeliveryStatuses.Failed, DeliveryStatuses.Cancelled, DeliveryStatuses.Returned];

    private sealed record Row(int OrderId, DateTime CreatedAt, DateTime Promised, string Status, string Zone, string? Merchant,
        string Sla, decimal Total, int? CourierId, string? Courier, DateTime? DeliveredAt, string? FailureReason);

    public Task<ReportBundle> BuildAsync(ReportRange range, CancellationToken ct) => BuildAsync(range, ReportScope.All, ct);

    public async Task<ReportBundle> BuildAsync(ReportRange range, ReportScope scope, CancellationToken ct)
    {
        var start = range.From.ToDateTime(TimeOnly.MinValue);
        var end = range.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var merchantId = scope.MerchantId;

        var rows = (await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end)
            .Where(o => merchantId == null || o.MerchantId == merchantId)
            .Select(o => new
            {
                o.OrderId, o.CreatedAt, o.PromisedAt, o.SlaPolicy.TargetMinutes, Status = o.OrderStatus.Code, Zone = o.DeliveryAddress.Zone.ZoneName,
                Merchant = o.Merchant == null ? null : o.Merchant.MerchantName, Sla = o.SlaPolicy.PolicyName, o.TotalAmount,
                D = o.Deliveries.OrderByDescending(d => d.DeliveryId).Select(d => new
                {
                    d.CourierId, Courier = d.Courier == null ? null : d.Courier.FullName, d.DeliveredAt,
                    Reason = d.FailureReason == null ? null : d.FailureReason.ReasonName
                }).FirstOrDefault()
            }).ToListAsync(ct))
            .Select(o => new Row(o.OrderId, o.CreatedAt, o.PromisedAt ?? o.CreatedAt.AddMinutes(o.TargetMinutes), o.Status, o.Zone, o.Merchant, o.Sla,
                o.TotalAmount, o.D?.CourierId, o.D?.Courier, o.Status == DeliveryStatuses.Delivered ? o.D?.DeliveredAt : null, o.D?.Reason))
            .ToList();

        var incidents = await db.Incidents.AsNoTracking()
            .Where(i => i.CreatedAt >= start && i.CreatedAt < end)
            .Where(i => merchantId == null || i.Order.MerchantId == merchantId)
            .GroupBy(i => i.IncidentType.TypeName).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);

        var delivered = rows.Where(r => r.DeliveredAt is not null).ToList();
        var summary = new ReportSummary(rows.Count, delivered.Count, rows.Count(r => ProblemStatuses.Contains(r.Status)),
            OnTime(delivered), Avg(delivered));

        var daily = Enumerable.Range(0, range.Days).Select(i =>
        {
            var day = range.From.AddDays(i);
            var of = rows.Where(r => DateOnly.FromDateTime(r.CreatedAt) == day).ToList();
            var ok = of.Where(r => r.DeliveredAt is not null).ToList();
            return new DailyRow(day, of.Count, ok.Count, of.Count(r => ProblemStatuses.Contains(r.Status)), OnTime(ok));
        }).ToList();

        var couriers = rows.Where(r => r.CourierId is not null).GroupBy(r => (r.CourierId, r.Courier))
            .Select(g =>
            {
                var ok = g.Where(r => r.DeliveredAt is not null).ToList();
                return new CourierRow(g.Key.Courier ?? "—", ok.Count, g.Count(r => r.Status == DeliveryStatuses.Failed || r.Status == DeliveryStatuses.Returned),
                    Avg(ok), OnTime(ok));
            })
            .OrderByDescending(c => c.Delivered).ThenBy(c => c.Name, StringComparer.Create(Turkish, false)).ToList();

        var reasons = rows.Where(r => r.FailureReason is not null).GroupBy(r => r.FailureReason!)
            .Select(g => new CountRow("Teslim edilemedi: " + g.Key, g.Count()))
            .Concat(incidents.Select(i => new CountRow("Olay: " + i.Key, i.Count)))
            .OrderByDescending(c => c.Count).ToList();

        var heat = Enumerable.Range(0, 7).Select(_ => new int[24]).ToArray();
        foreach (var r in rows) heat[((int)r.CreatedAt.DayOfWeek + 6) % 7][r.CreatedAt.Hour]++;

        return new ReportBundle(range, summary, daily, couriers,
            Count(rows, r => r.Zone),
            reasons,
            rows.GroupBy(r => r.Merchant ?? "Mağazasız").Select(g => new MerchantRow(g.Key, g.Count(), g.Sum(r => r.Total)))
                .OrderByDescending(m => m.Orders).ToList(),
            heat,
            Count(rows, r => r.Sla));
    }

    private static readonly System.Globalization.CultureInfo Turkish = new("tr-TR");

    private static List<CountRow> Count(IEnumerable<Row> rows, Func<Row, string> key) =>
        rows.GroupBy(key).Select(g => new CountRow(g.Key, g.Count())).OrderByDescending(c => c.Count).ThenBy(c => c.Label, StringComparer.Create(Turkish, false)).ToList();

    private static double? OnTime(IReadOnlyCollection<Row> delivered) => delivered.Count == 0 ? null
        : Math.Round(100.0 * delivered.Count(r => SlaEvaluator.MetPromise(r.DeliveredAt!.Value, r.Promised)) / delivered.Count, 1);

    private static double? Avg(IReadOnlyCollection<Row> delivered) => delivered.Count == 0 ? null
        : Math.Round(delivered.Average(r => (r.DeliveredAt!.Value - r.CreatedAt).TotalMinutes), 1);
}
