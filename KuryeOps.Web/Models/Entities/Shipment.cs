using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Shipment
{
    public int ShipmentId { get; set; }

    public int MerchantId { get; set; }

    public string Mode { get; set; } = null!;

    public string ReferenceNo { get; set; } = null!;

    public string TrackingToken { get; set; } = null!;

    public int OriginLocationId { get; set; }

    public int DestinationLocationId { get; set; }

    public int? CarrierId { get; set; }

    public int? TransportUnitId { get; set; }

    public string Shipper { get; set; } = null!;

    public string Consignee { get; set; } = null!;

    public string CargoDescription { get; set; } = null!;

    public int Pieces { get; set; }

    public decimal WeightKg { get; set; }

    public int FreeDays { get; set; }

    public int CurrentMilestoneSeq { get; set; }

    public string Status { get; set; } = null!;

    public string? InternalNote { get; set; }

    public string? ExternalRef { get; set; }

    public DateTime CreatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual Carrier? Carrier { get; set; }

    public virtual Location DestinationLocation { get; set; } = null!;

    public virtual Merchant Merchant { get; set; } = null!;

    public virtual Location OriginLocation { get; set; } = null!;

    public virtual ICollection<ShipmentCharge> ShipmentCharges { get; set; } = new List<ShipmentCharge>();

    public virtual ICollection<ShipmentDocument> ShipmentDocuments { get; set; } = new List<ShipmentDocument>();

    public virtual ICollection<ShipmentEquipment> ShipmentEquipments { get; set; } = new List<ShipmentEquipment>();

    public virtual ICollection<ShipmentLeg> ShipmentLegs { get; set; } = new List<ShipmentLeg>();

    public virtual ICollection<ShipmentMilestone> ShipmentMilestones { get; set; } = new List<ShipmentMilestone>();

    public virtual TransportUnit? TransportUnit { get; set; }
}
