using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ShipmentEquipment
{
    public int ShipmentEquipmentId { get; set; }

    public int ShipmentId { get; set; }

    public string Kind { get; set; } = null!;

    public string Number { get; set; } = null!;

    public string? SealNo { get; set; }

    public decimal? WeightKg { get; set; }

    public virtual Shipment Shipment { get; set; } = null!;

    public virtual ICollection<ShipmentDocument> ShipmentDocuments { get; set; } = new List<ShipmentDocument>();
}
