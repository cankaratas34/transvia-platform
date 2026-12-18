using System.Globalization;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Reports;

public sealed record Kpi(string Label, string Value, string? Note = null);

/// <summary>Kurye dışındaki bir modun raporu: üst göstergeler ve CSV'ye dönüşen tablolar (anahtar önekleri "cargo-", "sea-"...).</summary>
public sealed record ModeReport(string Mode, ReportRange Range, IReadOnlyList<Kpi> Kpis, IReadOnlyList<ReportTable> Tables);

public interface IModeReportService
{
    Task<ModeReport> BuildAsync(string mode, ReportRange range, ReportScope scope, CancellationToken ct);
}

/// <summary>
/// Kargo, deniz, hava ve demiryolu raporları. Aralık İstanbul günleridir; kayıtların oluşturulma zamanı UTC tutulur,
/// bu yüzden sınırlar <see cref="TrTime.ToUtc"/> ile çevrilir. Firma kapsamı <see cref="ReportScope.MerchantId"/>.
/// </summary>
public sealed class ModeReportService(KuryeOpsDbContext db) : IModeReportService
{
    /// <summary>Kargoda "zamanında teslim": kabulden teslime en fazla 3 gün.</summary>
    public static readonly TimeSpan CargoOnTime = TimeSpan.FromDays(3);

    public static readonly string[] Modes = [OpsModes.Cargo, TransportModes.Sea, TransportModes.Air, TransportModes.Rail];

    private static readonly CultureInfo Tr = new("tr-TR");

    public Task<ModeReport> BuildAsync(string mode, ReportRange range, ReportScope scope, CancellationToken ct)
    {
        var start = TrTime.ToUtc(range.From.ToDateTime(TimeOnly.MinValue));
        var end = TrTime.ToUtc(range.To.AddDays(1).ToDateTime(TimeOnly.MinValue));
        return mode switch
        {
            OpsModes.Cargo => CargoAsync(range, scope, start, end, ct),
            TransportModes.Sea or TransportModes.Air or TransportModes.Rail => FreightAsync(mode, range, scope, start, end, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Kurye raporu IReportService'tedir.")
        };
    }

    private async Task<ModeReport> CargoAsync(ReportRange range, ReportScope scope, DateTime start, DateTime end, CancellationToken ct)
    {
        var merchantId = scope.MerchantId;
        var rows = await db.CargoShipments.AsNoTracking()
            .Where(c => c.CreatedAt >= start && c.CreatedAt < end && (merchantId == null || c.MerchantId == merchantId))
            .Select(c => new
            {
                c.Status, c.CreatedAt, c.DeliveredAt, c.CargoVehicleId,
                Origin = c.OriginHub.HubName, Destination = c.DestinationHub == null ? null : c.DestinationHub.HubName
            }).ToListAsync(ct);
        var vehicles = await db.CargoVehicles.AsNoTracking().CountAsync(v => merchantId == null || v.MerchantId == merchantId, ct);

        var delivered = rows.Where(r => r.DeliveredAt is not null).ToList();
        var onTime = delivered.Count == 0 ? null : (double?)100.0 * delivered.Count(r => r.DeliveredAt!.Value - r.CreatedAt <= CargoOnTime) / delivered.Count;
        var withVehicle = rows.Count(r => r.CargoVehicleId is not null);

        var hubs = rows.Select(r => (Hub: r.Origin, Out: 1, In: 0))
            .Concat(rows.Where(r => r.Destination is not null).Select(r => (Hub: r.Destination!, Out: 0, In: 1)))
            .GroupBy(x => x.Hub)
            .Select(g => (IReadOnlyList<object?>)[g.Key, g.Sum(x => x.Out), g.Sum(x => x.In)])
            .OrderByDescending(r => (int)r[1]! + (int)r[2]!).ToList();

        return new ModeReport(OpsModes.Cargo, range,
        [
            new Kpi("Gönderi", rows.Count.ToString(Tr)),
            new Kpi("Teslim edilen", delivered.Count.ToString(Tr)),
            new Kpi("Zamanında teslim (3 gün)", onTime is { } p ? "%" + p.ToString("0", Tr) : "—", "kabulden teslime en fazla 3 gün"),
            new Kpi("Araç kullanımı", vehicles == 0 ? "—" : ((double)withVehicle / vehicles).ToString("0.0", Tr) + " gönderi/araç", "araçlı gönderi ÷ araç sayısı")
        ],
        [
            Table("cargo-asamalar", "Aşama dağılımı", ["Aşama", "Gönderi"],
                rows.GroupBy(r => r.Status).OrderByDescending(g => g.Count()).Select(g => (IReadOnlyList<object?>)[CargoStatuses.Label(g.Key), g.Count()])),
            Table("cargo-hublar", "Şube ve aktarma hacmi", ["Şube", "Çıkış", "Varış"], hubs)
        ]);
    }

    private async Task<ModeReport> FreightAsync(string mode, ReportRange range, ReportScope scope, DateTime start, DateTime end, CancellationToken ct)
    {
        var merchantId = scope.MerchantId;
        var shipments = db.Shipments.AsNoTracking()
            .Where(s => s.Mode == mode && s.CreatedAt >= start && s.CreatedAt < end && (merchantId == null || s.MerchantId == merchantId));
        var rows = await shipments
            .Select(s => new { s.ShipmentId, s.Status, s.WeightKg, Unit = s.TransportUnit == null ? null : s.TransportUnit.UnitName })
            .ToListAsync(ct);
        var ids = rows.Select(r => r.ShipmentId).ToList();
        var equipment = await db.ShipmentEquipments.AsNoTracking().CountAsync(e => ids.Contains(e.ShipmentId), ct);
        var milestones = await db.ShipmentMilestones.AsNoTracking()
            .Where(m => ids.Contains(m.ShipmentId))
            .Select(m => new { m.ShipmentId, m.MilestoneTemplate.Code, m.MilestoneTemplate.NameTr, m.MilestoneTemplate.Seq, m.PlannedAt, m.ActualAt })
            .ToListAsync(ct);

        var delays = milestones.Where(m => m.PlannedAt is not null && m.ActualAt is not null)
            .Select(m => (m.Seq, m.NameTr, Hours: (m.ActualAt!.Value - m.PlannedAt!.Value).TotalHours)).ToList();
        var avgDelay = delays.Count == 0 ? "—" : delays.Average(d => d.Hours).ToString("0.0", Tr) + " sa";

        var stages = Table($"{mode}-asamalar", "Aşama dağılımı", ["Durum", "Sevkiyat"],
            rows.GroupBy(r => r.Status).OrderByDescending(g => g.Count()).Select(g => (IReadOnlyList<object?>)[ShipmentStatuses.Label(g.Key), g.Count()]));
        var delayTable = Table($"{mode}-gecikme", "Aşama gecikmesi (planlanana göre)", ["Aşama", "Ölçüm", "Ort. gecikme (sa)"],
            delays.GroupBy(d => (d.Seq, d.NameTr)).OrderBy(g => g.Key.Seq)
                .Select(g => (IReadOnlyList<object?>)[g.Key.NameTr, g.Count(), Math.Round(g.Average(d => d.Hours), 1)]));
        var units = Table($"{mode}-{(mode == TransportModes.Air ? "ucuslar" : mode == TransportModes.Rail ? "trenler" : "gemiler")}",
            mode == TransportModes.Air ? "Uçuş dağılımı" : mode == TransportModes.Rail ? "Tren dağılımı" : "Gemi dağılımı",
            [mode == TransportModes.Air ? "Uçuş" : mode == TransportModes.Rail ? "Tren" : "Gemi", "Sevkiyat", "Ağırlık (kg)"],
            rows.GroupBy(r => r.Unit ?? "Atanmamış").OrderByDescending(g => g.Count())
                .Select(g => (IReadOnlyList<object?>)[g.Key, g.Count(), g.Sum(r => r.WeightKg)]));

        IReadOnlyList<Kpi> kpis = mode switch
        {
            TransportModes.Sea =>
            [
                new Kpi("Booking", rows.Count.ToString(Tr)),
                new Kpi("Konteyner", equipment.ToString(Tr)),
                new Kpi("Ort. aşama gecikmesi", avgDelay, "liman çağrısı dahil, gerçekleşen − planlanan")
            ],
            TransportModes.Air =>
            [
                new Kpi("AWB", rows.Count.ToString(Tr)),
                new Kpi("Toplam ağırlık", rows.Sum(r => r.WeightKg).ToString("N0", Tr) + " kg"),
                new Kpi("Ort. aşama gecikmesi", avgDelay, "gerçekleşen − planlanan")
            ],
            _ =>
            [
                new Kpi("Sevkiyat", rows.Count.ToString(Tr)),
                new Kpi("Vagon", equipment.ToString(Tr)),
                new Kpi("Ort. sınır bekleme", BorderWait(milestones.Select(m => (m.ShipmentId, m.Code, m.ActualAt))), "sınıra varış → gümrük serbest"),
                new Kpi("Ort. aşama gecikmesi", avgDelay, "gerçekleşen − planlanan")
            ]
        };
        return new ModeReport(mode, range, kpis, [stages, units, delayTable]);
    }

    /// <summary>Demiryolu: sevkiyat başına BRD (sınıra ulaştı) ile CUS (gümrük serbest) arası; ikisi de gerçekleşmişse.</summary>
    private static string BorderWait(IEnumerable<(int ShipmentId, string Code, DateTime? ActualAt)> milestones)
    {
        var waits = milestones.GroupBy(m => m.ShipmentId).Select(g =>
        {
            var brd = g.FirstOrDefault(m => m.Code == "BRD").ActualAt;
            var cus = g.FirstOrDefault(m => m.Code == "CUS").ActualAt;
            return brd is not null && cus is not null && cus > brd ? (double?)(cus.Value - brd.Value).TotalHours : null;
        }).Where(h => h is not null).Select(h => h!.Value).ToList();
        return waits.Count == 0 ? "—" : waits.Average().ToString("0.0", Tr) + " sa";
    }

    private static ReportTable Table(string key, string title, string[] columns, IEnumerable<IReadOnlyList<object?>> rows) =>
        new(key, title, columns, rows.ToList());
}
