using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CourierLocation
{
    public long CourierLocationId { get; set; }

    public int CourierId { get; set; }

    public decimal Lat { get; set; }

    public decimal Lng { get; set; }

    public decimal? SpeedKmh { get; set; }

    public DateTime RecordedAt { get; set; }

    public virtual Courier Courier { get; set; } = null!;
}
