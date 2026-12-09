using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FailureReason
{
    public int FailureReasonId { get; set; }

    public string ReasonName { get; set; } = null!;

    public virtual ICollection<Delivery> Deliveries { get; set; } = new List<Delivery>();
}
