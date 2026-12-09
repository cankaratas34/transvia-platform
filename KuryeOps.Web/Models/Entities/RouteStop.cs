using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class RouteStop
{
    public int RouteStopId { get; set; }

    public int RoutePlanId { get; set; }

    public int DeliveryId { get; set; }

    public int StopOrder { get; set; }

    public DateTime? PlannedArrival { get; set; }

    public DateTime? ActualArrival { get; set; }

    public virtual Delivery Delivery { get; set; } = null!;

    public virtual RoutePlan RoutePlan { get; set; } = null!;
}
