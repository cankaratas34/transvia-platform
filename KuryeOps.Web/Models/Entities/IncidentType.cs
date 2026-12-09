using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class IncidentType
{
    public int IncidentTypeId { get; set; }

    public string TypeName { get; set; } = null!;

    public string? Code { get; set; }

    public virtual ICollection<Incident> Incidents { get; set; } = new List<Incident>();
}
