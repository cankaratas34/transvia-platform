namespace KuryeOps.Web.Models.Dashboard;

// /api/dashboard/... uçlarının döndürdüğü JSON biçimleri. Entity'ler dışarı açılmaz.

public sealed record LatLngDto(double Lat, double Lng);

public sealed record EtaDto(
    double DistanceKm,
    double SpeedKmh,
    decimal TrafficFactor,
    string TrafficLevel,
    int BaseMinutes,
    int TotalMinutes,
    int DelayMinutes,
    DateTime ArrivalAt);

public sealed record SlaDto(
    string State,
    string PolicyName,
    DateTime PromisedAt,
    int MinutesToPromise);

public sealed record DeliveryItemDto(
    int DeliveryId,
    string OrderNo,
    string Status,
    string StatusName,
    int CourierId,
    string CourierName,
    string CourierInitials,
    int CourierLoad,
    int CourierCapacity,
    string ZoneName,
    string CustomerName,
    LatLngDto? Courier,
    LatLngDto? Pickup,
    LatLngDto Destination,
    EtaDto Eta,
    SlaDto Sla);

public sealed record CourierMarkerDto(
    int CourierId,
    string FullName,
    string Initials,
    string Status,
    int ActiveDeliveries,
    int MaxActiveOrders,
    LatLngDto? Location,
    double? SpeedKmh,
    DateTime? RecordedAt);

public sealed record HubDto(int HubId, string HubName, LatLngDto Location);

public sealed record ZoneTrafficDto(int ZoneId, string ZoneName, LatLngDto Center, decimal TrafficFactor, string TrafficLevel);

public sealed record SummaryDto(
    int ActiveDeliveries,
    int AtRisk,
    int AvailableCouriers,
    decimal? OnTimeRate,
    int OnTimeSample);

public sealed record OverviewDto(
    double Hour,
    DateTime GeneratedAt,
    SummaryDto Summary,
    IReadOnlyList<DeliveryItemDto> Deliveries,
    IReadOnlyList<CourierMarkerDto> Couriers,
    IReadOnlyList<HubDto> Hubs,
    IReadOnlyList<ZoneTrafficDto> Zones);

public sealed record DetailRowDto(string Label, string Value);

public sealed record DeliveryEventDto(DateTime CreatedAt, string? OldStatus, string NewStatus, string StatusName, string? Note, string? CreatedBy);

public sealed record DeliveryDetailDto(
    DeliveryItemDto Delivery,
    string AddressLine,
    string? VehicleName,
    IReadOnlyList<DetailRowDto> Rows,
    IReadOnlyList<DeliveryEventDto> Events);

public sealed record RouteDto(int DeliveryId, string Source, double DistanceKm, IReadOnlyList<double[]> Points);

public sealed record TimelineEventDto(int DeliveryId, string OrderNo, DateTime At, double Hour, string Status, string Label, bool IsProblem);
