using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class TrafficSnapshot
{
    public int TrafficSnapshotId { get; set; }

    public int ZoneId { get; set; }

    public byte HourOfDay { get; set; }

    public decimal TrafficFactor { get; set; }

    public virtual Zone Zone { get; set; } = null!;
}
