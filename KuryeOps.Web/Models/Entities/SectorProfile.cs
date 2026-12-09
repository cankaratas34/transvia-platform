using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class SectorProfile
{
    public int SectorProfileId { get; set; }

    public string Code { get; set; } = null!;

    public string ProfileName { get; set; } = null!;

    public string AccentColor { get; set; } = null!;

    public string UnitTerm { get; set; } = null!;

    public string ItemTerm { get; set; } = null!;

    public string MapLayer { get; set; } = null!;

    public bool IsActive { get; set; }

    public virtual ICollection<Merchant> Merchants { get; set; } = new List<Merchant>();

    public virtual ICollection<OrderStatusTransition> OrderStatusTransitions { get; set; } = new List<OrderStatusTransition>();
}
