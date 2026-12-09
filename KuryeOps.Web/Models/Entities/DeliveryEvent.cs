using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class DeliveryEvent
{
    public int DeliveryEventId { get; set; }

    public int DeliveryId { get; set; }

    public string? OldStatus { get; set; }

    public string NewStatus { get; set; } = null!;

    public string? Note { get; set; }

    public decimal? Lat { get; set; }

    public decimal? Lng { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public virtual Delivery Delivery { get; set; } = null!;
}
