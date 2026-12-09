using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class VwOrderSummary
{
    public int OrderId { get; set; }

    public string OrderNo { get; set; } = null!;

    public string CustomerName { get; set; } = null!;

    public string ZoneName { get; set; } = null!;

    public string StatusName { get; set; } = null!;

    public string PolicyName { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? PromisedAt { get; set; }

    public decimal TotalAmount { get; set; }

    public int? MinutesLeft { get; set; }
}
