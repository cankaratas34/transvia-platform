using KuryeOps.Web.Models.Entities;

namespace KuryeOps.Web.Services.Freight;

/// <summary>Kilometre taşını kim yazdı: panelde elle, konum akışından otomatik, mağaza API'sinden.</summary>
public enum MilestoneSource { Manual, Auto, Api }

/// <summary>Kilometre taşı kaydının sonucu. API: Recorded 200, AlreadyRecorded/OutOfOrder/Conflict 409, NotAllowed 403, NotFound/UnknownCode 404.</summary>
public enum MilestoneResult { Recorded, AlreadyRecorded, OutOfOrder, NotAllowed, NotFound, UnknownCode, Conflict }

public sealed record CreateShipmentRequest(
    string Mode,
    string OriginCode,
    string DestinationCode,
    string Shipper,
    string Consignee,
    string CargoDescription,
    int Pieces,
    decimal WeightKg,
    int FreeDays,
    string? ReferenceNo = null,
    string? EquipmentKind = null,
    string? EquipmentNumber = null,
    string? DocumentNumber = null,
    string? TransportUnitRef = null,
    IReadOnlyList<string>? ViaCodes = null,
    IReadOnlyList<string>? Wagons = null,
    string? ExternalRef = null,
    DateTime? PlannedDepartureUtc = null,
    string? InternalNote = null);

public static class FreightErrors
{
    public const string ModeNotInPlan = "mode_not_in_plan";
    public const string Validation = "validation";
    public const string Duplicate = "duplicate_reference";
}

/// <summary>Sevkiyat oluşturma reddedildi. Code: <see cref="FreightErrors"/>; Message Türkçe.</summary>
public sealed class FreightValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public interface IShipmentService
{
    /// <summary>Sevkiyatı, ayaklarını, ekipmanını, belgelerini ve şablon başına "Planned" kilometre taşlarını oluşturur; kotaya 1 sipariş yazar.</summary>
    Task<Shipment> CreateAsync(CreateShipmentRequest r, int merchantId, CancellationToken ct = default);

    /// <summary>Sıradaki kilometre taşını işaretler. Sıra atlanamaz, aynı taş ikinci kez yazılmaz.</summary>
    Task<MilestoneResult> RecordMilestoneAsync(int shipmentId, string code, MilestoneSource source, string actorRole, string? userId,
        string? note, DateTime? atUtc, CancellationToken ct = default);

    /// <summary>TUR3 madde 8: son elle işaretlenen taşı geri alır (yalnızca bir adım). Teslim edildiyse ya da son taş otomatikse geri alınmaz.</summary>
    Task<(MilestoneResult Result, string? Code)> UndoLastAsync(int shipmentId, string actorRole, CancellationToken ct = default) =>
        Task.FromResult<(MilestoneResult, string?)>((MilestoneResult.NotAllowed, null));

    /// <summary>TUR3 madde 8: demiryolu durak varış ve ayrılış zamanları (UTC). Gelecek zaman kabul edilmez.</summary>
    Task<bool> SetLegTimesAsync(int shipmentId, int seq, DateTime? arrivalUtc, DateTime? departureUtc, CancellationToken ct = default) =>
        Task.FromResult(false);
}
