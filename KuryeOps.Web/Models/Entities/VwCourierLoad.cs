using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class VwCourierLoad
{
    public int CourierId { get; set; }

    public string FullName { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int MaxActiveOrders { get; set; }

    public int? ActiveDeliveries { get; set; }
}
