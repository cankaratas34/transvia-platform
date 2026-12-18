using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class DeliveryRescheduleRequest
{
    public int DeliveryRescheduleRequestId { get; set; }

    public int OrderId { get; set; }

    public DateOnly RequestedDate { get; set; }

    public TimeOnly WindowStart { get; set; }

    public TimeOnly WindowEnd { get; set; }

    public string ReasonCode { get; set; } = null!;

    public string? Note { get; set; }

    public string Status { get; set; } = null!;

    public string? RejectReason { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? DecidedBy { get; set; }

    public virtual Order Order { get; set; } = null!;
}
