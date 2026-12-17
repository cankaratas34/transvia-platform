using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CargoCourierZone
{
    public int CargoCourierZoneId { get; set; }

    public string UserId { get; set; } = null!;

    public string CourierName { get; set; } = null!;

    public int DistributionZoneId { get; set; }

    public bool IsActive { get; set; }

    public virtual DistributionZone DistributionZone { get; set; } = null!;
}
