using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class RoutePlan
{
    public int RoutePlanId { get; set; }

    public int CourierId { get; set; }

    public DateOnly PlanDate { get; set; }

    public string Status { get; set; } = null!;

    public decimal? TotalDistanceKm { get; set; }

    public int? EstimatedMinutes { get; set; }

    public virtual Courier Courier { get; set; } = null!;

    public virtual ICollection<RouteStop> RouteStops { get; set; } = new List<RouteStop>();
}
