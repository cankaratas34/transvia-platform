using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CargoShipment
{
    public int CargoShipmentId { get; set; }

    public int MerchantId { get; set; }

    public string TrackingNo { get; set; } = null!;

    public string TrackingToken { get; set; } = null!;

    public string SenderName { get; set; } = null!;

    public string? SenderPhone { get; set; }

    public string RecipientName { get; set; } = null!;

    public string? RecipientPhone { get; set; }

    public string District { get; set; } = null!;

    public string Neighbourhood { get; set; } = null!;

    public string AddressLine { get; set; } = null!;

    public decimal Lat { get; set; }

    public decimal Lon { get; set; }

    public decimal WeightKg { get; set; }

    public decimal Desi { get; set; }

    public string Status { get; set; } = null!;

    public int OriginHubId { get; set; }

    public int? DistributionZoneId { get; set; }

    public string? CourierUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public int? DestinationHubId { get; set; }

    public int? CargoVehicleId { get; set; }

    public virtual ICollection<CargoEvent> CargoEvents { get; set; } = new List<CargoEvent>();

    public virtual CargoVehicle? CargoVehicle { get; set; }

    public virtual CargoHub? DestinationHub { get; set; }

    public virtual DistributionZone? DistributionZone { get; set; }

    public virtual Merchant Merchant { get; set; } = null!;

    public virtual CargoHub OriginHub { get; set; } = null!;
}
