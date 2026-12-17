using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CargoEvent
{
    public long CargoEventId { get; set; }

    public int CargoShipmentId { get; set; }

    public string Status { get; set; } = null!;

    public int? CargoHubId { get; set; }

    public string? Note { get; set; }

    public string ActorRole { get; set; } = null!;

    public string? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual CargoHub? CargoHub { get; set; }

    public virtual CargoShipment CargoShipment { get; set; } = null!;
}
