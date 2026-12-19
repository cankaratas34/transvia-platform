using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class TransportUnit
{
    public int TransportUnitId { get; set; }

    public string Mode { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public string Ref { get; set; } = null!;

    public string UnitName { get; set; } = null!;

    public string? ExternalTrackId { get; set; }

    public int? CarrierId { get; set; }

    public bool IsSimulated { get; set; }

    public int? MerchantId { get; set; }

    public bool? IsHired { get; set; }

    public virtual Carrier? Carrier { get; set; }

    public virtual Merchant? Merchant { get; set; }

    public virtual ICollection<PositionSnapshot> PositionSnapshots { get; set; } = new List<PositionSnapshot>();

    public virtual ICollection<ShipmentLeg> ShipmentLegs { get; set; } = new List<ShipmentLeg>();

    public virtual ICollection<Shipment> Shipments { get; set; } = new List<Shipment>();
}
