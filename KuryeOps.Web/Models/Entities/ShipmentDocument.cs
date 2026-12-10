using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ShipmentDocument
{
    public int ShipmentDocumentId { get; set; }

    public int ShipmentId { get; set; }

    public string Kind { get; set; } = null!;

    public string Number { get; set; } = null!;

    public int? ShipmentEquipmentId { get; set; }

    public DateTime IssuedAt { get; set; }

    public DateTime? SupersededAt { get; set; }

    public virtual Shipment Shipment { get; set; } = null!;

    public virtual ShipmentEquipment? ShipmentEquipment { get; set; }
}
