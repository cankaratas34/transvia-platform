using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class MilestoneTemplate
{
    public int MilestoneTemplateId { get; set; }

    public string Mode { get; set; } = null!;

    public int Seq { get; set; }

    public string Code { get; set; } = null!;

    public string NameTr { get; set; } = null!;

    public string Source { get; set; } = null!;

    public string AutoRule { get; set; } = null!;

    public string Effect { get; set; } = null!;

    public string? ButtonTr { get; set; }

    public string? AutoLocationCode { get; set; }

    public virtual ICollection<ShipmentMilestone> ShipmentMilestones { get; set; } = new List<ShipmentMilestone>();
}
