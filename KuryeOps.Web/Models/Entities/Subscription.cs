using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Subscription
{
    public int SubscriptionId { get; set; }

    public int MerchantId { get; set; }

    public int PlanId { get; set; }

    public DateTime StartedAt { get; set; }

    public string Status { get; set; } = null!;

    public virtual Merchant Merchant { get; set; } = null!;

    public virtual Plan Plan { get; set; } = null!;
}
