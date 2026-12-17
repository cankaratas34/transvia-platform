using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ServiceIncident
{
    public int ServiceIncidentId { get; set; }

    public string Service { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string Status { get; set; } = null!;

    public bool IsAutomatic { get; set; }

    public DateTime StartedUtc { get; set; }

    public DateTime? ResolvedUtc { get; set; }

    public string Updates { get; set; } = null!;
}
