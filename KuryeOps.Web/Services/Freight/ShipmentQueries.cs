using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Freight;

public sealed record LocationView(string Code, string Name, string Kind, double Lat, double Lon);

public sealed record MilestoneView(int Seq, string Code, string Name, string Status, bool IsAuto, string? AutoRule, string? Button,
    DateTime? PlannedAt, DateTime? ActualAt, string? RecordedSource, string? Note);

public sealed record EquipmentView(string Kind, string Number, string? SealNo);

public sealed record DocumentView(string Kind, string Number, string? EquipmentNumber, DateTime IssuedAt, bool Superseded);

public sealed record LegView(int Seq, string From, string To, DateTime? PlannedDeparture, DateTime? PlannedArrival, DateTime? ActualDeparture, DateTime? ActualArrival);

public sealed record UnitView(int Id, string Ref, string Name, string Kind, string? ExternalTrackId, bool IsSimulated);

/// <summary>
/// Sevkiyatın panel görünümü. İç not, takip token'ı ve demuraj yalnızca panelde (yetkili firma/operasyon) kullanılır;
/// API yanıtı ve müşteri takip sayfası bu modelden kendi alt kümesini seçer.
/// </summary>
public sealed record ShipmentView(
    int ShipmentId, string Reference, string Mode, string Status, int MerchantId, string MerchantName,
    LocationView Origin, LocationView Destination, IReadOnlyList<LocationView> Stops,
    string Shipper, string Consignee, string Cargo, int Pieces, decimal WeightKg, int FreeDays,
    string? CarrierName, UnitView? Unit,
    IReadOnlyList<EquipmentView> Equipment, IReadOnlyList<DocumentView> Documents, IReadOnlyList<LegView> Legs,
    IReadOnlyList<MilestoneView> Milestones, int CurrentMilestoneSeq,
    string TrackingToken, string? InternalNote, string? ExternalRef, DateTime CreatedAt,
    DateTime? DischargedAt, int? FreeDaysLeft, decimal DemurrageUsd)
{
    public MilestoneView? Next => Milestones.Where(m => m.Status == MilestoneStatus.Planned).MinBy(m => m.Seq);
    public string StatusLabel => ShipmentStatuses.Label(Status);
    public bool Departed => Milestones.Any(m => m.Status == MilestoneStatus.Actual && m.Code == "DEP");
}

public sealed record ShipmentListItem(int ShipmentId, string Reference, string Mode, string Status, string Origin, string Destination,
    string? NextMilestone, int Done, int Total, string MerchantName, string? UnitRef, DateTime CreatedAt);

public interface IShipmentQueries
{
    /// <summary>merchantId verilirse yalnızca o firmanın sevkiyatı (başkasınınki null → 404).</summary>
    Task<ShipmentView?> GetAsync(string reference, int? merchantId, CancellationToken ct = default);
    Task<ShipmentView?> GetByIdAsync(int shipmentId, int? merchantId, CancellationToken ct = default);
    Task<ShipmentView?> GetByTokenAsync(string token, CancellationToken ct = default);
    Task<IReadOnlyList<ShipmentListItem>> ListAsync(string? mode, int? merchantId, string? status = null, string? search = null, CancellationToken ct = default);
}

public sealed class ShipmentQueries(KuryeOpsDbContext db, TimeProvider clock) : IShipmentQueries
{
    public Task<ShipmentView?> GetAsync(string reference, int? merchantId, CancellationToken ct = default) =>
        LoadAsync(db.Shipments.Where(s => s.ReferenceNo == reference && (merchantId == null || s.MerchantId == merchantId)), ct);

    public Task<ShipmentView?> GetByIdAsync(int shipmentId, int? merchantId, CancellationToken ct = default) =>
        LoadAsync(db.Shipments.Where(s => s.ShipmentId == shipmentId && (merchantId == null || s.MerchantId == merchantId)), ct);

    public Task<ShipmentView?> GetByTokenAsync(string token, CancellationToken ct = default) =>
        Orders.TrackingTokens.IsWellFormed(token)
            ? LoadAsync(db.Shipments.Where(s => s.TrackingToken == token && s.Status != ShipmentStatuses.Cancelled), ct)
            : Task.FromResult<ShipmentView?>(null);

    public async Task<IReadOnlyList<ShipmentListItem>> ListAsync(string? mode, int? merchantId, string? status = null, string? search = null, CancellationToken ct = default)
    {
        var q = db.Shipments.AsNoTracking().AsQueryable();
        if (mode is not null) q = q.Where(s => s.Mode == mode);
        if (merchantId is not null) q = q.Where(s => s.MerchantId == merchantId);
        if (status is not null) q = q.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var code = term.ToUpperInvariant();   // "ist".ToUpper() Türkçe kültürde "İST" olur
            q = q.Where(s => s.ReferenceNo.Contains(term) || s.OriginLocation.Code == code || s.DestinationLocation.Code == code
                             || (s.TransportUnit != null && s.TransportUnit.Ref.Contains(term)) || s.Consignee.Contains(term));
        }
        var rows = await q.OrderByDescending(s => s.CreatedAt).Take(200)
            .Select(s => new
            {
                s.ShipmentId, s.ReferenceNo, s.Mode, s.Status, Origin = s.OriginLocation.Code, Destination = s.DestinationLocation.Code,
                Next = s.ShipmentMilestones.Where(m => m.Status == MilestoneStatus.Planned).OrderBy(m => m.MilestoneTemplate.Seq).Select(m => m.MilestoneTemplate.NameTr).FirstOrDefault(),
                Done = s.ShipmentMilestones.Count(m => m.Status == MilestoneStatus.Actual),
                Total = s.ShipmentMilestones.Count(m => m.Status != MilestoneStatus.Skipped),
                s.Merchant.MerchantName, UnitRef = s.TransportUnit != null ? s.TransportUnit.Ref : null, s.CreatedAt
            }).ToListAsync(ct);
        return rows.Select(r => new ShipmentListItem(r.ShipmentId, r.ReferenceNo, r.Mode, r.Status, r.Origin, r.Destination, r.Next, r.Done, r.Total,
            r.MerchantName, r.UnitRef, r.CreatedAt)).ToList();
    }

    private async Task<ShipmentView?> LoadAsync(IQueryable<Shipment> q, CancellationToken ct)
    {
        var s = await q.AsNoTracking().AsSplitQuery()
            .Include(x => x.Merchant)
            .Include(x => x.OriginLocation).Include(x => x.DestinationLocation)
            .Include(x => x.Carrier).Include(x => x.TransportUnit)
            .Include(x => x.ShipmentEquipments)
            .Include(x => x.ShipmentDocuments)
            .Include(x => x.ShipmentLegs).ThenInclude(l => l.FromLocation)
            .Include(x => x.ShipmentLegs).ThenInclude(l => l.ToLocation)
            .Include(x => x.ShipmentMilestones).ThenInclude(m => m.MilestoneTemplate)
            .FirstOrDefaultAsync(ct);
        return s is null ? null : Map(s, clock.GetUtcNow().UtcDateTime);
    }

    public static LocationView Loc(Location l) => new(l.Code, l.LocationName, l.Kind, (double)l.Lat, (double)l.Lon);

    public static ShipmentView Map(Shipment s, DateTime nowUtc)
    {
        var legs = s.ShipmentLegs.OrderBy(l => l.Seq).ToList();
        var stops = legs.Count == 0
            ? new List<LocationView> { Loc(s.OriginLocation), Loc(s.DestinationLocation) }
            : legs.Select(l => Loc(l.FromLocation)).Append(Loc(legs[^1].ToLocation)).ToList();
        var equipment = s.ShipmentEquipments.OrderBy(e => e.ShipmentEquipmentId).ToList();
        var milestones = s.ShipmentMilestones.OrderBy(m => m.MilestoneTemplate.Seq).Select(m => new MilestoneView(
            m.MilestoneTemplate.Seq, m.MilestoneTemplate.Code, DisplayName(m.MilestoneTemplate, s), m.Status,
            m.MilestoneTemplate.Source == nameof(MilestoneTemplateSource.Auto), m.MilestoneTemplate.AutoRule, m.MilestoneTemplate.ButtonTr,
            m.PlannedAt is { } p ? Utc(p) : null, m.ActualAt is { } a ? Utc(a) : null, m.Source, m.Note)).ToList();

        var discharged = milestones.FirstOrDefault(m => m.Code == "DIS" && m.Status == MilestoneStatus.Actual)?.ActualAt;
        var container = equipment.FirstOrDefault(e => e.Kind.StartsWith("Container", StringComparison.Ordinal));
        int? left = discharged is { } d ? DemurrageCalculator.FreeDaysLeft(d, s.FreeDays, nowUtc) : null;
        var demurrage = discharged is { } dd && container is not null && s.Status != ShipmentStatuses.Delivered
            ? DemurrageCalculator.Accrued(dd, s.FreeDays, container.Kind, nowUtc) : 0m;

        return new ShipmentView(
            s.ShipmentId, s.ReferenceNo, s.Mode, s.Status, s.MerchantId, s.Merchant?.MerchantName ?? "",
            Loc(s.OriginLocation), Loc(s.DestinationLocation), stops,
            s.Shipper, s.Consignee, s.CargoDescription, s.Pieces, s.WeightKg, s.FreeDays,
            s.Carrier?.CarrierName,
            s.TransportUnit is { } u ? new UnitView(u.TransportUnitId, u.Ref, u.UnitName, u.Kind, u.ExternalTrackId, u.IsSimulated) : null,
            equipment.Select(e => new EquipmentView(e.Kind, e.Number, e.SealNo)).ToList(),
            s.ShipmentDocuments.OrderBy(d => d.SupersededAt != null ? 0 : 1).ThenBy(d => d.ShipmentDocumentId)
                .Select(d => new DocumentView(d.Kind, d.Number, equipment.FirstOrDefault(e => e.ShipmentEquipmentId == d.ShipmentEquipmentId)?.Number,
                    Utc(d.IssuedAt), d.SupersededAt != null)).ToList(),
            legs.Select(l => new LegView(l.Seq, l.FromLocation.LocationName, l.ToLocation.LocationName,
                N(l.PlannedDeparture), N(l.PlannedArrival), N(l.ActualDeparture), N(l.ActualArrival))).ToList(),
            milestones, s.CurrentMilestoneSeq, s.TrackingToken, s.InternalNote, s.ExternalRef, Utc(s.CreatedAt),
            discharged, left, demurrage);

        static DateTime? N(DateTime? v) => v is { } x ? Utc(x) : null;
    }

    /// <summary>Varış taşının adı sevkiyatın varış noktasından gelir ("Rotterdam varış" şablonu Mersin'e giden sevkiyatta "Mersin Limanı varış" olur).</summary>
    public static string DisplayName(MilestoneTemplate t, Shipment s) =>
        t.Effect == nameof(MilestoneEffect.Arrive) && s.DestinationLocation is { } d && t.Mode != TransportModes.Air
            ? $"{d.LocationName} varış" : t.NameTr;

    private static DateTime Utc(DateTime v) => DateTime.SpecifyKind(v, DateTimeKind.Utc);
}
