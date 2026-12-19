using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Site;
using KuryeOps.Web.Services.Sla;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Reports;

public sealed record ReportResult(ReportDef Def, IReadOnlyList<object?[]> Rows);

/// <summary>Özet değeri ve aynı uzunluktaki önceki aralığın değeri (veri yoksa null).</summary>
public sealed record SummaryValue(SummaryDef Def, double? Value, double? Previous)
{
    /// <summary>Önceki döneme göre yüzde değişim; önceki değer yok ya da sıfırsa null ("karşılaştırma yok").</summary>
    public double? ChangePercent => Value is { } v && Previous is { } p && p != 0 ? Math.Round((v - p) / Math.Abs(p) * 100, 1) : null;
}

public sealed record ReportPage(string Mode, ReportRange Range, ReportRange Previous, IReadOnlyList<SummaryValue> Summary,
    IReadOnlyList<ReportResult> Cards, ReportResult Records);

public interface IReportEngine
{
    Task<ReportPage> BuildAsync(string mode, ReportRange range, ReportScope scope, PanelStrings tx, CancellationToken ct);
}

/// <summary>
/// Rapor hesapları (TUR3 madde 15). Hepsi veritabanından, firma kapsamlı (<see cref="ReportScope.MerchantId"/>).
/// Kurye siparişleri İstanbul yerel saatini, kargo ve yük UTC tutar: aralık sınırları buna göre çevrilir, ekranda ve CSV'de saatler İstanbul'dur.
/// Tanımlar "Nasıl hesaplanır" metinlerinde (rep.*.how) ve aşağıdaki yorumlarda aynıdır.
/// </summary>
public sealed class ReportEngine(KuryeOpsDbContext db, TimeProvider clock) : IReportEngine
{
    /// <summary>Kargoda zamanında teslim: kabulden en fazla 72 saat (<see cref="ModeReportService.CargoOnTime"/>).</summary>
    public static readonly TimeSpan CargoLimit = ModeReportService.CargoOnTime;
    /// <summary>Uçuş zamanında: gerçekleşen kalkış planlanandan en fazla 15 dakika sonra.</summary>
    public static readonly TimeSpan FlightTolerance = TimeSpan.FromMinutes(15);

    private static readonly string[] Problem = [DeliveryStatuses.Failed, DeliveryStatuses.Returned];

    public static ReportRange PreviousOf(ReportRange r) => new(r.From.AddDays(-r.Days), r.From.AddDays(-1));

    public async Task<ReportPage> BuildAsync(string mode, ReportRange range, ReportScope scope, PanelStrings tx, CancellationToken ct)
    {
        var prev = PreviousOf(range);
        var (summary, cards, records) = await ComputeAsync(mode, range, scope.MerchantId, tx, ct);
        var (prevSummary, _, _) = await ComputeAsync(mode, prev, scope.MerchantId, tx, ct);
        var defs = ReportCatalog.Summaries[mode];
        var values = defs.Select((d, i) => new SummaryValue(d, summary[i], prevSummary[i])).ToList();
        return new ReportPage(mode, range, prev, values, cards, records);
    }

    private Task<(double?[] Summary, IReadOnlyList<ReportResult> Cards, ReportResult Records)> ComputeAsync(
        string mode, ReportRange range, int? merchantId, PanelStrings tx, CancellationToken ct) => mode switch
    {
        OpsModes.Courier => CourierAsync(range, merchantId, tx, ct),
        OpsModes.Cargo => CargoAsync(range, merchantId, tx, ct),
        TransportModes.Sea or TransportModes.Air or TransportModes.Rail => FreightAsync(mode, range, merchantId, tx, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
    };

    private static ReportResult Result(string code, IEnumerable<object?[]> rows) => new(ReportCatalog.Find(code)!, rows.ToList());

    private static double? Avg(IEnumerable<double> xs) { var l = xs.ToList(); return l.Count == 0 ? null : Math.Round(l.Average(), 1); }
    private static double? Pct(int part, int whole) => whole == 0 ? null : Math.Round(100.0 * part / whole, 1);

    // ---------------- Kurye ----------------
    private sealed record CourierRow(string OrderNo, DateTime CreatedAt, DateTime Promised, DateTime? PromisedAt, string Status, string Zone,
        string? Courier, DateTime? AssignedAt, DateTime? DeliveredAt, string? Reason);

    private async Task<(double?[], IReadOnlyList<ReportResult>, ReportResult)> CourierAsync(ReportRange range, int? merchantId, PanelStrings tx, CancellationToken ct)
    {
        var start = range.From.ToDateTime(TimeOnly.MinValue);
        var end = range.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var rows = (await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end && (merchantId == null || o.MerchantId == merchantId))
            .Select(o => new
            {
                o.OrderNo, o.CreatedAt, o.PromisedAt, o.SlaPolicy.TargetMinutes, Status = o.OrderStatus.Code, Zone = o.DeliveryAddress.Zone.ZoneName,
                D = o.Deliveries.OrderByDescending(d => d.DeliveryId).Select(d => new
                {
                    Courier = d.Courier == null ? null : d.Courier.FullName, d.AssignedAt, d.DeliveredAt,
                    Reason = d.FailureReason == null ? null : d.FailureReason.ReasonName
                }).FirstOrDefault()
            })
            .OrderBy(o => o.CreatedAt).ToListAsync(ct))
            .Select(o => new CourierRow(o.OrderNo, o.CreatedAt, o.PromisedAt ?? o.CreatedAt.AddMinutes(o.TargetMinutes), o.PromisedAt, o.Status, o.Zone,
                o.D?.Courier, o.D?.AssignedAt, o.Status == DeliveryStatuses.Delivered ? o.D?.DeliveredAt : null, o.D?.Reason))
            .ToList();

        bool OnTime(CourierRow r) => SlaEvaluator.MetPromise(r.DeliveredAt!.Value, r.Promised);
        double? AvgMin(IEnumerable<CourierRow> rs) => Avg(rs.Where(r => r.DeliveredAt is not null && r.AssignedAt is not null)
            .Select(r => (r.DeliveredAt!.Value - r.AssignedAt!.Value).TotalMinutes));

        var delivered = rows.Where(r => r.DeliveredAt is not null).ToList();
        double?[] summary = [rows.Count, delivered.Count, Pct(delivered.Count(OnTime), delivered.Count), AvgMin(rows), rows.Count(r => Problem.Contains(r.Status))];

        var days = Enumerable.Range(0, range.Days).Select(range.From.AddDays).ToList();
        var byDay = rows.ToLookup(r => DateOnly.FromDateTime(r.CreatedAt));
        var cards = new List<ReportResult>
        {
            Result("k1", days.Select(d => new object?[] { d, byDay[d].Count(), byDay[d].Count(r => r.DeliveredAt is not null),
                byDay[d].Count(r => r.Status == DeliveryStatuses.Cancelled), byDay[d].Count(r => Problem.Contains(r.Status)) })),
            Result("k2", days.Select(d =>
            {
                var ok = byDay[d].Where(r => r.DeliveredAt is not null).ToList();
                var on = ok.Count(OnTime);
                return new object?[] { d, ok.Count, on, Pct(on, ok.Count) };
            })),
            Result("k3", rows.Where(r => r.Courier is not null).GroupBy(r => r.Courier!).Select(g =>
            {
                var ok = g.Where(r => r.DeliveredAt is not null).ToList();
                return new object?[] { g.Key, g.Count(), ok.Count, AvgMin(g), Pct(ok.Count(OnTime), ok.Count), g.Count(r => Problem.Contains(r.Status)) };
            }).OrderByDescending(r => (int)r[2]!).ThenBy(r => (string)r[0]!)),
            Result("k4", rows.GroupBy(r => r.Zone).Select(g => new object?[] { g.Key, g.Count(), AvgMin(g) }).OrderByDescending(r => (int)r[1]!)),
            Result("k5", rows.Where(r => Problem.Contains(r.Status)).Select(r => new object?[]
                { r.OrderNo, r.CreatedAt, r.Courier ?? "", r.Reason ?? Label(tx, OpsModes.Courier, r.Status) }))
        };
        var records = Result(ReportCatalog.Records[OpsModes.Courier].Code, rows.Select(r => new object?[]
            { r.OrderNo, r.CreatedAt, Label(tx, OpsModes.Courier, r.Status), r.Zone, r.Courier ?? "", r.PromisedAt, r.DeliveredAt }));
        return (summary, cards, records);
    }

    // ---------------- Kargo ----------------
    private async Task<(double?[], IReadOnlyList<ReportResult>, ReportResult)> CargoAsync(ReportRange range, int? merchantId, PanelStrings tx, CancellationToken ct)
    {
        var (start, end) = UtcBounds(range);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var rows = await db.CargoShipments.AsNoTracking()
            .Where(c => c.CreatedAt >= start && c.CreatedAt < end && (merchantId == null || c.MerchantId == merchantId))
            .OrderBy(c => c.CreatedAt)
            .Select(c => new { c.TrackingNo, c.CreatedAt, c.DeliveredAt, c.Status, Origin = c.OriginHub.HubName, Dest = c.DestinationHub == null ? null : c.DestinationHub.HubName })
            .ToListAsync(ct);
        var delivered = rows.Where(r => r.Status == CargoStatuses.Delivered && r.DeliveredAt is not null).ToList();
        double Hours(DateTime from, DateTime? to) => ((to ?? nowUtc) - from).TotalHours;
        // Geciken: teslim edildiyse kabulden teslime, edilmediyse kabulden şimdiye 72 saatten uzun.
        var late = rows.Where(r => Hours(r.CreatedAt, r.Status == CargoStatuses.Delivered ? r.DeliveredAt : null) > CargoLimit.TotalHours).ToList();
        string Pair(string o, string? d) => o + " → " + (d ?? "-");

        double?[] summary = [rows.Count, delivered.Count, Pct(delivered.Count(r => Hours(r.CreatedAt, r.DeliveredAt) <= CargoLimit.TotalHours), delivered.Count),
            Avg(delivered.Select(r => Hours(r.CreatedAt, r.DeliveredAt))), late.Count];
        var cards = new List<ReportResult>
        {
            Result("g1", rows.GroupBy(r => r.Status).OrderByDescending(g => g.Count()).Select(g => new object?[] { Label(tx, OpsModes.Cargo, g.Key), g.Count() })),
            Result("g2", rows.GroupBy(r => (r.Origin, r.Dest)).OrderByDescending(g => g.Count()).Select(g => new object?[] { g.Key.Origin, g.Key.Dest ?? "-", g.Count() })),
            Result("g3", delivered.GroupBy(r => Pair(r.Origin, r.Dest)).Select(g => new object?[]
                { g.Key, Avg(g.Select(r => Hours(r.CreatedAt, r.DeliveredAt))), Math.Round(g.Max(r => Hours(r.CreatedAt, r.DeliveredAt)), 1) })
                .OrderByDescending(r => (double)r[1]!)),
            Result("g4", late.OrderByDescending(r => Hours(r.CreatedAt, r.DeliveredAt)).Select(r => new object?[]
                { r.TrackingNo, Pair(r.Origin, r.Dest), Math.Round(Hours(r.CreatedAt, r.Status == CargoStatuses.Delivered ? r.DeliveredAt : null) - CargoLimit.TotalHours, 1) }))
        };
        var records = Result(ReportCatalog.Records[OpsModes.Cargo].Code, rows.Select(r => new object?[]
            { r.TrackingNo, TrTime.Local(r.CreatedAt), Label(tx, OpsModes.Cargo, r.Status), r.Origin, r.Dest ?? "", r.DeliveredAt is { } d ? TrTime.Local(d) : null }));
        return (summary, cards, records);
    }

    // ---------------- Deniz, hava, demiryolu ----------------
    private sealed record Ms(string Code, string Name, int Seq, DateTime? PlannedAt, DateTime? ActualAt);
    private sealed record Leg(int Seq, string To, DateTime? ActualArrival, DateTime? ActualDeparture);

    private async Task<(double?[], IReadOnlyList<ReportResult>, ReportResult)> FreightAsync(string mode, ReportRange range, int? merchantId, PanelStrings tx, CancellationToken ct)
    {
        var (start, end) = UtcBounds(range);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var shipments = await db.Shipments.AsNoTracking()
            .Where(s => s.Mode == mode && s.CreatedAt >= start && s.CreatedAt < end && (merchantId == null || s.MerchantId == merchantId))
            .OrderBy(s => s.CreatedAt)
            .Select(s => new { s.ShipmentId, s.ReferenceNo, s.CreatedAt, s.Status, s.WeightKg, Origin = s.OriginLocation.LocationName, Dest = s.DestinationLocation.LocationName,
                Unit = s.TransportUnit == null ? null : s.TransportUnit.UnitName })
            .ToListAsync(ct);
        var ids = shipments.Select(s => s.ShipmentId).ToList();
        var ms = (await db.ShipmentMilestones.AsNoTracking().Where(m => ids.Contains(m.ShipmentId))
                .Select(m => new { m.ShipmentId, m.MilestoneTemplate.Code, m.MilestoneTemplate.NameTr, m.MilestoneTemplate.Seq, m.PlannedAt, m.ActualAt }).ToListAsync(ct))
            .ToLookup(m => m.ShipmentId, m => new Ms(m.Code, tx.Map.TryGetValue($"st.{mode}.{m.Code}", out var n) ? n : m.NameTr, m.Seq, m.PlannedAt, m.ActualAt));
        var equipment = await db.ShipmentEquipments.AsNoTracking().Where(e => ids.Contains(e.ShipmentId)).Select(e => new { e.ShipmentId, e.Kind }).ToListAsync(ct);

        Ms? Get(int id, string code) => ms[id].FirstOrDefault(m => m.Code == code);
        double? Delay(int id, string code)
        {
            var m = Get(id, code);
            if (m?.PlannedAt is not { } p) return null;
            if (m.ActualAt is { } a) return (a - p).TotalHours;
            return p < nowUtc ? (nowUtc - p).TotalHours : null;
        }
        string Unit(string? u) => u ?? tx["rep.unassigned"];

        var moving = shipments.Count(s => s.Status == ShipmentStatuses.InTransit);
        var done = shipments.Count(s => s.Status == ShipmentStatuses.Delivered);
        var records = Result(ReportCatalog.Records[mode].Code, shipments.Select(s => new object?[]
            { s.ReferenceNo, TrTime.Local(s.CreatedAt), tx.Map.TryGetValue("st.ship." + s.Status, out var l) ? l : ShipmentStatuses.Label(s.Status), s.Origin, s.Dest, Unit(s.Unit), s.WeightKg }));
        var lanes = shipments.GroupBy(s => (s.Origin, s.Dest)).OrderByDescending(g => g.Count()).Select(g => new object?[] { g.Key.Origin, g.Key.Dest, g.Count() });

        // Aşama süresi: bir önceki gerçekleşen aşamadan bu aşamanın gerçekleşmesine kadar geçen saat.
        IEnumerable<object?[]> StageDurations() => shipments.SelectMany(s =>
        {
            var actual = ms[s.ShipmentId].Where(m => m.ActualAt is not null).OrderBy(m => m.Seq).ToList();
            return actual.Skip(1).Select((m, i) => (m.Seq, m.Name, Hours: (m.ActualAt!.Value - actual[i].ActualAt!.Value).TotalHours));
        }).GroupBy(x => (x.Seq, x.Name)).OrderBy(g => g.Key.Seq).Select(g => new object?[] { g.Key.Name, g.Count(), Avg(g.Select(x => x.Hours)) });

        switch (mode)
        {
            case TransportModes.Sea:
            {
                var arrDelays = shipments.Select(s => (s, d: Get(s.ShipmentId, "ARR") is { PlannedAt: { } p, ActualAt: { } a } ? (a - p).TotalHours : (double?)null)).ToList();
                double?[] summary = [shipments.Count, moving, done, Avg(arrDelays.Where(x => x.d is not null).Select(x => x.d!.Value)), equipment.Count];
                var cards = new List<ReportResult>
                {
                    Result("d1", lanes),
                    Result("d2", equipment.GroupBy(e => e.Kind).OrderByDescending(g => g.Count()).Select(g => new object?[] { g.Key, g.Count() })),
                    Result("d3", StageDurations()),
                    Result("d4", LateRows("ARR", 0))
                };
                return (summary, cards, records);
            }
            case TransportModes.Air:
            {
                var deps = shipments.Select(s => Get(s.ShipmentId, "DEP")).Where(m => m is { PlannedAt: not null, ActualAt: not null }).ToList();
                double?[] summary = [shipments.Count, moving, done, (double)shipments.Sum(s => s.WeightKg),
                    Pct(deps.Count(m => m!.ActualAt!.Value - m.PlannedAt!.Value <= FlightTolerance), deps.Count)];
                var manifest = shipments.Select(s => (rcs: Get(s.ShipmentId, "RCS")?.ActualAt, man: Get(s.ShipmentId, "MAN")?.ActualAt))
                    .Where(x => x.rcs is not null && x.man is not null).Select(x => (x.man!.Value - x.rcs!.Value).TotalHours).ToList();
                var cards = new List<ReportResult>
                {
                    Result("h1", lanes),
                    Result("h2", shipments.GroupBy(s => DateOnly.FromDateTime(TrTime.Local(s.CreatedAt))).OrderBy(g => g.Key).Select(g => new object?[] { g.Key, g.Sum(s => s.WeightKg) })),
                    Result("h3", manifest.Count == 0 ? [] : [new object?[] { manifest.Count, Avg(manifest) }]),
                    Result("h4", LateRows("DEP", FlightTolerance.TotalHours))
                };
                return (summary, cards, records);
            }
            default:
            {
                var legs = (await db.ShipmentLegs.AsNoTracking().Where(l => ids.Contains(l.ShipmentId))
                        .Select(l => new { l.ShipmentId, l.Seq, To = l.ToLocation.LocationName, l.ActualArrival, l.ActualDeparture }).ToListAsync(ct))
                    .ToLookup(l => l.ShipmentId, l => new Leg(l.Seq, l.To, l.ActualArrival, l.ActualDeparture));
                // Durak bekleme: bir ayağın gerçekleşen varışı ile sonraki ayağın gerçekleşen kalkışı arası.
                var dwell = shipments.SelectMany(s =>
                {
                    var ls = legs[s.ShipmentId].OrderBy(l => l.Seq).ToList();
                    return ls.Zip(ls.Skip(1)).Where(p => p.First.ActualArrival is not null && p.Second.ActualDeparture is not null)
                        .Select(p => (Stop: p.First.To, Hours: (p.Second.ActualDeparture!.Value - p.First.ActualArrival!.Value).TotalHours));
                }).ToList();
                var border = shipments.Select(s => (s, brd: Get(s.ShipmentId, "BRD")?.ActualAt, rcn: Get(s.ShipmentId, "RCN")?.ActualAt, cus: Get(s.ShipmentId, "CUS")?.ActualAt))
                    .Where(x => x.brd is not null || x.rcn is not null).ToList();
                var waits = border.Where(x => x.brd is not null && x.cus is not null && x.cus > x.brd).Select(x => (x.cus!.Value - x.brd!.Value).TotalHours).ToList();
                double?[] summary = [shipments.Count, moving, done, border.Count(x => x.rcn is not null), Avg(waits)];
                var cards = new List<ReportResult>
                {
                    Result("r1", lanes),
                    Result("r2", dwell.GroupBy(d => d.Stop).OrderByDescending(g => g.Average(d => d.Hours)).Select(g => new object?[] { g.Key, g.Count(), Avg(g.Select(d => d.Hours)) })),
                    Result("r3", border.Select(x => new object?[] { x.s.ReferenceNo, Local(x.brd), Local(x.rcn), Local(x.cus),
                        x.brd is not null && x.cus is not null && x.cus > x.brd ? Math.Round((x.cus!.Value - x.brd!.Value).TotalHours, 1) : null })),
                    Result("r4", LateRows("ARR", 0))
                };
                return (summary, cards, records);
            }
        }

        // Geciken sevkiyat: planlanan zamanı geçmiş aşama (gerçekleştiyse gerçek − plan, gerçekleşmediyse şimdi − plan), saat.
        IEnumerable<object?[]> LateRows(string code, double minHours) => shipments
            .Select(s => (s, d: Delay(s.ShipmentId, code))).Where(x => x.d is { } d && d > minHours).OrderByDescending(x => x.d)
            .Select(x => new object?[] { x.s.ReferenceNo, Unit(x.s.Unit), Math.Round(x.d!.Value, 1) });
    }

    private static DateTime? Local(DateTime? utc) => utc is { } u ? TrTime.Local(u) : null;

    private static (DateTime Start, DateTime End) UtcBounds(ReportRange r) =>
        (TrTime.ToUtc(r.From.ToDateTime(TimeOnly.MinValue)), TrTime.ToUtc(r.To.AddDays(1).ToDateTime(TimeOnly.MinValue)));

    public static string Label(PanelStrings tx, string mode, string code) =>
        tx.Map.TryGetValue($"st.{mode}.{code}", out var v) ? v
        : mode == OpsModes.Cargo ? CargoStatuses.Label(code) : DeliveryStatuses.DisplayName(code);
}
