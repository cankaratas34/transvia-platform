using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class SlaPolicy
{
    public int SlaPolicyId { get; set; }

    public string PolicyName { get; set; } = null!;

    public int TargetMinutes { get; set; }

    public int WarnMinutes { get; set; }

    public string? Code { get; set; }

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();
}
