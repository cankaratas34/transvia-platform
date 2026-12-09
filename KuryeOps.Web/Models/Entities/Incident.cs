using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Incident
{
    public int IncidentId { get; set; }

    public int OrderId { get; set; }

    public int? DeliveryId { get; set; }

    public int? CourierId { get; set; }

    public int IncidentTypeId { get; set; }

    public string Severity { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public virtual ICollection<Compensation> Compensations { get; set; } = new List<Compensation>();

    public virtual Courier? Courier { get; set; }

    public virtual Delivery? Delivery { get; set; }

    public virtual IncidentType IncidentType { get; set; } = null!;

    public virtual Order Order { get; set; } = null!;
}
