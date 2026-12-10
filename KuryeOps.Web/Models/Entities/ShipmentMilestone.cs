using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ShipmentMilestone
{
    public int ShipmentMilestoneId { get; set; }

    public int ShipmentId { get; set; }

    public int MilestoneTemplateId { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? PlannedAt { get; set; }

    public DateTime? ActualAt { get; set; }

    public string? Source { get; set; }

    public string? RecordedByUserId { get; set; }

    public string? Note { get; set; }

    public int? LocationId { get; set; }

    public virtual Location? Location { get; set; }

    public virtual MilestoneTemplate MilestoneTemplate { get; set; } = null!;

    public virtual Shipment Shipment { get; set; } = null!;
}
