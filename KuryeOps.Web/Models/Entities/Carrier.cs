using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Carrier
{
    public int CarrierId { get; set; }

    public string Mode { get; set; } = null!;

    public string CarrierName { get; set; } = null!;

    public string Code { get; set; } = null!;

    public virtual ICollection<Shipment> Shipments { get; set; } = new List<Shipment>();

    public virtual ICollection<TransportUnit> TransportUnits { get; set; } = new List<TransportUnit>();
}
