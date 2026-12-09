using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class PackageType
{
    public int PackageTypeId { get; set; }

    public string TypeName { get; set; } = null!;

    public decimal MaxWeightKg { get; set; }

    public bool IsFragile { get; set; }

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();
}
