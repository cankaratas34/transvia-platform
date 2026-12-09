using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class UsageCounter
{
    public int UsageCounterId { get; set; }

    public int MerchantId { get; set; }

    public DateOnly PeriodStart { get; set; }

    public int OrderCount { get; set; }

    public int OverageOrders { get; set; }

    public int ApiCalls { get; set; }

    public int AiCalls { get; set; }

    public virtual Merchant Merchant { get; set; } = null!;
}
