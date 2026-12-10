using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Api.V1.Freight;

// /api/v1/shipments istek ve yanıt biçimleri. Entity dışarı açılmaz; iç not, takip token'ı ve ücretler yanıtta yok.

public sealed class CreateShipmentApiRequest
{
    /// <summary>sea | air | rail</summary>
    public string? Mode { get; set; }
    /// <summary>Çıkış noktası kodu (liman UN/LOCODE, havalimanı IATA, istasyon kodu).</summary>
    public string? Origin { get; set; }
    public string? Destination { get; set; }
    /// <summary>Ara liman / sınır kapısı kodları (sırasıyla).</summary>
    public List<string>? Via { get; set; }
    public string? Shipper { get; set; }
    public string? Consignee { get; set; }
    public string? Cargo { get; set; }
    public int Pieces { get; set; }
    public decimal WeightKg { get; set; }
    public int FreeDays { get; set; }
    /// <summary>İsteğe bağlı: booking no, AWB ya da senet no. Boşsa KuryeOps üretir.</summary>
    public string? Reference { get; set; }
    public string? ExternalRef { get; set; }
    public EquipmentInput? Equipment { get; set; }
    /// <summary>Demiryolu: vagon numaraları (her vagon için ayrı CIM senedi).</summary>
    public List<string>? Wagons { get; set; }
    /// <summary>HBL / AWB numarası (deniz/hava).</summary>
    public string? DocumentNumber { get; set; }
    /// <summary>Taşıt referansı: gemi IMO, uçuş no, tren no.</summary>
    public string? TransportRef { get; set; }
    public DateTime? PlannedDeparture { get; set; }
    /// <summary>Firmanın kendi notu; yalnızca panelde görünür, API yanıtında ve takip sayfasında yer almaz.</summary>
    public string? InternalNote { get; set; }

    public CreateShipmentRequest ToRequest() => new(
        Mode?.Trim().ToLowerInvariant() ?? "", Origin ?? "", Destination ?? "", Shipper ?? "", Consignee ?? "", Cargo ?? "",
        Pieces, WeightKg, FreeDays, Reference, Equipment?.Kind, Equipment?.Number, DocumentNumber, TransportRef, Via, Wagons, ExternalRef,
        PlannedDeparture is { } p ? p.ToUniversalTime() : null, InternalNote);
}

public sealed class EquipmentInput
{
    /// <summary>Container40HC | Container20 | ULD | Wagon | Platform</summary>
    public string? Kind { get; set; }
    public string? Number { get; set; }
}

public sealed class RecordMilestoneApiRequest
{
    /// <summary>Kilometre taşı kodu (ör. deniz DEP, hava RCS, demiryolu RCN).</summary>
    public string? Code { get; set; }
    /// <summary>Olayın gerçekleştiği an; boşsa şimdi. Gelecek bir zaman verilirse şimdi kabul edilir.</summary>
    public DateTimeOffset? OccurredAt { get; set; }
    public string? Note { get; set; }
}

public sealed record MilestoneDto(int Seq, string Code, string Name, string Status, bool Automatic, DateTime? ActualAt, string? Source);

public sealed record NextMilestoneDto(string Code, string Name, bool Automatic);

public sealed record PlaceDto(string Code, string Name, double Lat, double Lon);

public sealed record ShipmentResponse(
    string Reference, string Mode, string Status, string StatusLabel, string TrackingUrl, string? ExternalRef,
    PlaceDto Origin, PlaceDto Destination, IReadOnlyList<PlaceDto> Stops,
    string Cargo, int Pieces, decimal WeightKg, int FreeDays, int? FreeDaysLeft,
    string? Carrier, string? TransportRef,
    IReadOnlyList<EquipmentView> Equipment, IReadOnlyList<DocumentView> Documents,
    int CurrentMilestoneSeq, NextMilestoneDto? NextMilestone, IReadOnlyList<MilestoneDto> Milestones)
{
    public static ShipmentResponse From(ShipmentView v, string trackingUrl) => new(
        v.Reference, v.Mode, v.Status, v.StatusLabel, trackingUrl, v.ExternalRef,
        P(v.Origin), P(v.Destination), v.Stops.Select(P).ToList(),
        v.Cargo, v.Pieces, v.WeightKg, v.FreeDays, v.FreeDaysLeft,
        v.CarrierName, v.Unit?.Ref,
        v.Equipment, v.Documents,
        v.CurrentMilestoneSeq, v.Next is { } n ? new NextMilestoneDto(n.Code, n.Name, n.IsAuto) : null,
        v.Milestones.Select(m => new MilestoneDto(m.Seq, m.Code, m.Name, m.Status, m.IsAuto, m.ActualAt, m.RecordedSource)).ToList());

    private static PlaceDto P(LocationView l) => new(l.Code, l.Name, l.Lat, l.Lon);
}

public sealed record PositionResponse(string Reference, string? TransportRef, double Lat, double Lon, double SpeedKmh, double Heading,
    int? AltitudeFt, DateTime RecordedAt, string Source, string Badge);
