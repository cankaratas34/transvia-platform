using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class DistributionZoneArea
{
    public int DistributionZoneAreaId { get; set; }

    public int DistributionZoneId { get; set; }

    public string District { get; set; } = null!;

    public string Neighbourhood { get; set; } = null!;

    public decimal CenterLat { get; set; }

    public decimal CenterLon { get; set; }

    public virtual DistributionZone DistributionZone { get; set; } = null!;
}
