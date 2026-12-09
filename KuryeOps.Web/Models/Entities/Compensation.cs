using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Compensation
{
    public int CompensationId { get; set; }

    public int IncidentId { get; set; }

    public int CustomerId { get; set; }

    public decimal Amount { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual Customer Customer { get; set; } = null!;

    public virtual Incident Incident { get; set; } = null!;
}
