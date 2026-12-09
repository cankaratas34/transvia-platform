using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Delivery
{
    public int DeliveryId { get; set; }

    public int OrderId { get; set; }

    public int CourierId { get; set; }

    public string Status { get; set; } = null!;

    public DateTime AssignedAt { get; set; }

    public DateTime? PickedUpAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public int? EstimatedMinutes { get; set; }

    public decimal? TrafficFactor { get; set; }

    public int? FailureReasonId { get; set; }

    public string? Note { get; set; }

    public virtual Courier Courier { get; set; } = null!;

    public virtual ICollection<DeliveryEvent> DeliveryEvents { get; set; } = new List<DeliveryEvent>();

    public virtual FailureReason? FailureReason { get; set; }

    public virtual ICollection<Incident> Incidents { get; set; } = new List<Incident>();

    public virtual Order Order { get; set; } = null!;

    public virtual Rating? Rating { get; set; }

    public virtual ICollection<RouteStop> RouteStops { get; set; } = new List<RouteStop>();
}
