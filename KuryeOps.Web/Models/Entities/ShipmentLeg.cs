using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ShipmentLeg
{
    public int ShipmentLegId { get; set; }

    public int ShipmentId { get; set; }

    public int Seq { get; set; }

    public int FromLocationId { get; set; }

    public int ToLocationId { get; set; }

    public int? TransportUnitId { get; set; }

    public DateTime? PlannedDeparture { get; set; }

    public DateTime? PlannedArrival { get; set; }

    public DateTime? ActualDeparture { get; set; }

    public DateTime? ActualArrival { get; set; }

    public virtual Location FromLocation { get; set; } = null!;

    public virtual Shipment Shipment { get; set; } = null!;

    public virtual Location ToLocation { get; set; } = null!;

    public virtual TransportUnit? TransportUnit { get; set; }
}
