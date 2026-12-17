using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ServiceHealthSample
{
    public long ServiceHealthSampleId { get; set; }

    public string Service { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int? ResponseMs { get; set; }

    public DateTime CheckedAtUtc { get; set; }
}
