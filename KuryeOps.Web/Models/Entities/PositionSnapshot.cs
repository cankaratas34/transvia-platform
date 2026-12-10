using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class PositionSnapshot
{
    public long PositionSnapshotId { get; set; }

    public int TransportUnitId { get; set; }

    public decimal Lat { get; set; }

    public decimal Lon { get; set; }

    public decimal SpeedKmh { get; set; }

    public decimal Heading { get; set; }

    public int? AltitudeFt { get; set; }

    public DateTime RecordedAt { get; set; }

    public string Source { get; set; } = null!;

    public virtual TransportUnit TransportUnit { get; set; } = null!;
}
