using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ShipmentCharge
{
    public int ShipmentChargeId { get; set; }

    public int ShipmentId { get; set; }

    public string Kind { get; set; } = null!;

    public decimal Amount { get; set; }

    public string Currency { get; set; } = null!;

    public DateTime AccruedAt { get; set; }

    public virtual Shipment Shipment { get; set; } = null!;
}
