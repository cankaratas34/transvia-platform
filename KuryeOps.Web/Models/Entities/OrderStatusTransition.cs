using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class OrderStatusTransition
{
    public int OrderStatusTransitionId { get; set; }

    public int SectorProfileId { get; set; }

    public int FromStatusId { get; set; }

    public int ToStatusId { get; set; }

    public string AllowedRole { get; set; } = null!;

    public virtual OrderStatus FromStatus { get; set; } = null!;

    public virtual SectorProfile SectorProfile { get; set; } = null!;

    public virtual OrderStatus ToStatus { get; set; } = null!;
}
